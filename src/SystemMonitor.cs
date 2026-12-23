using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace ClockWidget
{
    // 읽을 수 없는 항목은 null
    class SystemSample
    {
        public double? Cpu, Ram, Gpu, GpuTemp, PcTemp, Vram, NetDown, NetUp, CpuPower, GpuPower;
        public double RamUsedGb, RamTotalGb, VramUsedGb, VramTotalGb;
        public double GpuPowerLimit;    // 그래픽 카드 전력 제한(W). 모르면 0
        public int Items;       // 이번에 읽으려 한 항목(SystemMonitor.Gpu 등)
    }

    // CPU, 메모리, GPU 사용량과 온도를 따로 도는 스레드에서 읽음. 관리자 권한이 필요 없는 방법만 사용
    class SystemMonitor
    {
        const int IntervalMs = 2000;

        // 읽을 항목(Want). CPU와 RAM은 가벼워서 늘 읽음
        public const int Gpu = 1, GpuTemp = 2, PcTemp = 4, Vram = 8, Net = 16, CpuPower = 32, GpuPower = 64, All = 127;

        readonly Action<SystemSample> report;
        readonly ManualResetEvent active = new ManualResetEvent(false);
        Thread thread;

        // 항목마다 따로 묶어서, 끈 항목은 모으지도 않음("GPU Engine(*)"은 특히 무거움)
        IntPtr gpuQuery, zoneQuery, vramQuery, netQuery, energyQuery;
        IntPtr gpuCounter, preciseCounter, zoneCounter, vramCounter, downCounter, upCounter, energyCounter;
        int collected;      // 지난번에 모은 묶음
        volatile int wanted = All;
        double vramTotal = -1;
        ulong lastIdle, lastTotal;

        public SystemMonitor(Action<SystemSample> report) { this.report = report; }

        // 화면 스레드에서 부름. 다음 읽기부터 반영됨
        public void Want(int items) { wanted = items; }

        // 화면에 보일 때만 읽음
        public bool Active
        {
            set
            {
                if (!value) { active.Reset(); return; }
                if (thread == null)
                {
                    thread = new Thread(Loop);
                    thread.IsBackground = true;
                    thread.Priority = ThreadPriority.BelowNormal;
                    thread.Start();
                }
                active.Set();
            }
        }

        void Loop()
        {
            try { OpenCounters(); } catch (Exception) { }
            ReadCpu();
            Thread.Sleep(500);
            while (true)
            {
                active.WaitOne();
                int want = wanted;
                SystemSample s = new SystemSample();
                s.Items = want;
                s.Cpu = Try(ReadCpu);
                try { ReadRam(s); } catch (Exception) { }
                // 초당 값(GPU 사용량, 네트워크)은 두 번 모아야 나오므로, 쉬던 묶음을 다시 켜면 잠깐 사이를 두고 한 번 더 모음
                int fresh = want & ~collected & (Gpu | Net | CpuPower);
                if (fresh != 0)
                {
                    if ((fresh & Gpu) != 0) Collect(gpuQuery);
                    if ((fresh & Net) != 0) Collect(netQuery);
                    if ((fresh & CpuPower) != 0) Collect(energyQuery);
                    Thread.Sleep(250);
                }
                if ((want & Gpu) != 0 && Collect(gpuQuery)) s.Gpu = Try(ReadGpu);
                if ((want & PcTemp) != 0 && Collect(zoneQuery)) s.PcTemp = Try(ReadZones);
                if ((want & Vram) != 0 && Collect(vramQuery)) { try { ReadVram(s); } catch (Exception) { } }
                if ((want & Net) != 0 && Collect(netQuery))
                {
                    s.NetDown = Try(delegate { return Busiest(downCounter); });
                    s.NetUp = Try(delegate { return Busiest(upCounter); });
                }
                if ((want & GpuTemp) != 0) s.GpuTemp = Try(ReadGpuTemperature);
                if ((want & CpuPower) != 0 && Collect(energyQuery)) s.CpuPower = Try(ReadCpuPower);
                if ((want & GpuPower) != 0)
                {
                    try { double limit; s.GpuPower = ClockWidget.GpuPower.Read(out limit); s.GpuPowerLimit = limit; }
                    catch (Exception) { }
                }
                collected = want;
                report(s);
                Thread.Sleep(IntervalMs);
            }
        }

        static bool Collect(IntPtr query)
        {
            return query != IntPtr.Zero && PdhCollectQueryData(query) == 0;
        }

        static double? Try(Func<double?> read)
        {
            try { return read(); } catch (Exception) { return null; }
        }

        // ---------- CPU / 메모리 ----------
        double? ReadCpu()
        {
            ulong idle, kernel, user;
            if (!GetSystemTimes(out idle, out kernel, out user)) return null;
            ulong total = kernel + user;    // kernel에는 idle이 포함됨
            double? result = null;
            if (lastTotal != 0 && total > lastTotal)
                result = Math.Max(0, Math.Min(100, 100.0 * (1 - (double)(idle - lastIdle) / (total - lastTotal))));
            lastIdle = idle;
            lastTotal = total;
            return result;
        }

        static void ReadRam(SystemSample s)
        {
            MEMORYSTATUSEX m = new MEMORYSTATUSEX();
            m.Length = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            if (!GlobalMemoryStatusEx(ref m)) return;
            const double gb = 1024.0 * 1024 * 1024;
            s.Ram = m.MemoryLoad;
            s.RamTotalGb = m.TotalPhys / gb;
            s.RamUsedGb = (m.TotalPhys - m.AvailPhys) / gb;
        }

        // ---------- 성능 카운터(GPU 사용량, 온도 센서) ----------
        void OpenCounters()
        {
            // 영어 이름으로 등록하면 한국어 윈도우에서도 동작함
            gpuQuery = Open(out gpuCounter, @"\GPU Engine(*)\Utilization Percentage");
            zoneQuery = Open(out preciseCounter, @"\Thermal Zone Information(*)\High Precision Temperature");
            if (zoneQuery != IntPtr.Zero && PdhAddEnglishCounter(zoneQuery, @"\Thermal Zone Information(*)\Temperature", IntPtr.Zero, out zoneCounter) != 0) zoneCounter = IntPtr.Zero;
            vramQuery = Open(out vramCounter, @"\GPU Adapter Memory(*)\Dedicated Usage");
            netQuery = Open(out downCounter, @"\Network Interface(*)\Bytes Received/sec");
            // CPU 전력: 윈도우가 CPU의 전력 센서(RAPL)를 "Energy Meter"로 보여 줌. 단위는 mW
            energyQuery = Open(out energyCounter, @"\Energy Meter(*)\Power");
            if (netQuery != IntPtr.Zero && PdhAddEnglishCounter(netQuery, @"\Network Interface(*)\Bytes Sent/sec", IntPtr.Zero, out upCounter) != 0) upCounter = IntPtr.Zero;
            // 켜 둔 묶음만 한 번 모아 둠(첫 읽기부터 초당 값이 나오게)
            int want = wanted;
            if ((want & Gpu) != 0) Collect(gpuQuery);
            if ((want & Net) != 0) Collect(netQuery);
            if ((want & CpuPower) != 0) Collect(energyQuery);
            collected = want;
        }

        // 카운터 하나로 묶음을 엶. 실패하면 IntPtr.Zero
        static IntPtr Open(out IntPtr counter, string path)
        {
            IntPtr q;
            counter = IntPtr.Zero;
            if (PdhOpenQuery(null, IntPtr.Zero, out q) != 0) return IntPtr.Zero;
            if (PdhAddEnglishCounter(q, path, IntPtr.Zero, out counter) != 0) counter = IntPtr.Zero;
            return q;
        }

        // 작업 관리자처럼 엔진별로 합한 뒤 가장 바쁜 엔진을 씀
        double? ReadGpu()
        {
            List<KeyValuePair<string, double>> items = ReadArray(gpuCounter);
            if (items == null) return null;
            Dictionary<string, double> engines = new Dictionary<string, double>();
            foreach (KeyValuePair<string, double> i in items)
            {
                int at = i.Key.IndexOf("luid_", StringComparison.Ordinal);
                string engine = at < 0 ? i.Key : i.Key.Substring(at);
                double sum;
                engines.TryGetValue(engine, out sum);
                engines[engine] = sum + i.Value;
            }
            double max = 0;
            foreach (double v in engines.Values) max = Math.Max(max, v);
            return Math.Min(100, max);
        }

        // 그래픽 카드 메모리. 사용량은 가장 많이 쓰는 그래픽 카드, 전체 크기는 드라이버가 알려 준 값
        void ReadVram(SystemSample s)
        {
            List<KeyValuePair<string, double>> items = ReadArray(vramCounter);
            if (items == null) return;
            double used = 0;
            foreach (KeyValuePair<string, double> i in items) used = Math.Max(used, i.Value);
            if (vramTotal < 0) vramTotal = VramSize();
            const double gb = 1024.0 * 1024 * 1024;
            s.VramUsedGb = used / gb;
            s.VramTotalGb = vramTotal / gb;
            if (vramTotal > 0) s.Vram = Math.Min(100, 100 * used / vramTotal);
        }

        static double VramSize()
        {
            double best = 0;
            using (Microsoft.Win32.RegistryKey c = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
            {
                if (c == null) return 0;
                foreach (string name in c.GetSubKeyNames())
                {
                    try
                    {
                        using (Microsoft.Win32.RegistryKey k = c.OpenSubKey(name))
                        {
                            object v = k == null ? null : k.GetValue("HardwareInformation.qwMemorySize");
                            if (v is long) best = Math.Max(best, (long)v);
                            else if (v is byte[] && ((byte[])v).Length >= 8) best = Math.Max(best, BitConverter.ToInt64((byte[])v, 0));
                        }
                    }
                    catch (Exception) { }   // 읽을 수 없는 하위 키는 건너뜀
                }
            }
            return best;
        }

        // 네트워크 연결 중 가장 많이 쓰는 것(가상 어댑터가 같은 양을 겹쳐 세지 않게)
        double? Busiest(IntPtr counter)
        {
            List<KeyValuePair<string, double>> items = ReadArray(counter);
            if (items == null || items.Count == 0) return null;
            double max = 0;
            foreach (KeyValuePair<string, double> i in items) max = Math.Max(max, i.Value);
            return max;
        }

        // CPU 패키지 전체 전력(W). 코어별 값은 패키지에 포함되므로 *_PKG만 더함(CPU가 여러 개면 합)
        double? ReadCpuPower()
        {
            List<KeyValuePair<string, double>> items = ReadArray(energyCounter);
            if (items == null) return null;
            double? sum = null;
            foreach (KeyValuePair<string, double> i in items)
                if (i.Key != null && i.Key.EndsWith("_PKG", StringComparison.OrdinalIgnoreCase)) sum = (sum ?? 0) + i.Value / 1000;
            return sum;
        }

        double? ReadZones()
        {
            return Hottest(ReadArray(preciseCounter), 0.1) ?? Hottest(ReadArray(zoneCounter), 1);
        }

        static double? Hottest(List<KeyValuePair<string, double>> items, double unit)
        {
            if (items == null) return null;
            double? best = null;
            foreach (KeyValuePair<string, double> i in items)
            {
                double c = i.Value * unit - 273.15;
                // 센서가 없는 PC는 고정된 엉뚱한 값을 주기도 하므로 거름
                if (c >= 20 && c <= 115 && (best == null || c > best)) best = c;
            }
            return best;
        }

        static List<KeyValuePair<string, double>> ReadArray(IntPtr counter)
        {
            const uint formatDouble = 0x200, moreData = 0x800007D2;
            const int itemSize = 24;        // 이름 포인터, 상태, 값. 32비트와 64비트에서 같음
            if (counter == IntPtr.Zero) return null;
            uint size = 0, count = 0;
            if (PdhGetFormattedCounterArray(counter, formatDouble, ref size, ref count, IntPtr.Zero) != moreData || size == 0) return null;
            IntPtr buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                if (PdhGetFormattedCounterArray(counter, formatDouble, ref size, ref count, buffer) != 0) return null;
                List<KeyValuePair<string, double>> list = new List<KeyValuePair<string, double>>();
                for (int i = 0; i < count; i++)
                {
                    IntPtr item = new IntPtr(buffer.ToInt64() + i * itemSize);
                    if ((uint)Marshal.ReadInt32(item, 8) > 1) continue;     // 유효하지 않은 값
                    string name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(item));
                    list.Add(new KeyValuePair<string, double>(name, BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item, 16))));
                }
                return list;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        // ---------- GPU 온도(작업 관리자와 같은 방법) ----------
        static double? ReadGpuTemperature()
        {
            const int adapterPerfData = 62, maxAdapters = 16;
            int infoSize = Marshal.SizeOf(typeof(ADAPTERINFO)), dataSize = Marshal.SizeOf(typeof(ADAPTER_PERFDATA));
            IntPtr adapters = Marshal.AllocHGlobal(infoSize * maxAdapters), data = Marshal.AllocHGlobal(dataSize);
            try
            {
                ENUMADAPTERS2 e = new ENUMADAPTERS2();
                e.Count = maxAdapters;
                e.Adapters = adapters;
                if (D3DKMTEnumAdapters2(ref e) != 0) return null;
                double? best = null;
                for (int i = 0; i < e.Count; i++)
                {
                    ADAPTERINFO a = (ADAPTERINFO)Marshal.PtrToStructure(new IntPtr(adapters.ToInt64() + i * infoSize), typeof(ADAPTERINFO));
                    Marshal.StructureToPtr(new ADAPTER_PERFDATA(), data, false);
                    QUERYADAPTERINFO q = new QUERYADAPTERINFO();
                    q.Adapter = a.Handle;
                    q.Type = adapterPerfData;
                    q.Data = data;
                    q.DataSize = (uint)dataSize;
                    if (D3DKMTQueryAdapterInfo(ref q) == 0)
                    {
                        ADAPTER_PERFDATA p = (ADAPTER_PERFDATA)Marshal.PtrToStructure(data, typeof(ADAPTER_PERFDATA));
                        double c = p.Temperature / 10.0;
                        if (c > 0 && c < 130 && (best == null || c > best)) best = c;
                    }
                    CLOSEADAPTER close = new CLOSEADAPTER();
                    close.Adapter = a.Handle;
                    D3DKMTCloseAdapter(ref close);
                }
                return best;
            }
            finally { Marshal.FreeHGlobal(adapters); Marshal.FreeHGlobal(data); }
        }

        // ---------- 윈도우 함수 ----------
        [StructLayout(LayoutKind.Sequential)]
        struct MEMORYSTATUSEX
        {
            public uint Length, MemoryLoad;
            public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct ADAPTERINFO { public uint Handle, LuidLow; public int LuidHigh; public uint Sources; public int Flags; }
        [StructLayout(LayoutKind.Sequential)]
        struct ENUMADAPTERS2 { public uint Count; public IntPtr Adapters; }
        [StructLayout(LayoutKind.Sequential)]
        struct QUERYADAPTERINFO { public uint Adapter; public int Type; public IntPtr Data; public uint DataSize; }
        [StructLayout(LayoutKind.Sequential)]
        struct CLOSEADAPTER { public uint Adapter; }
        [StructLayout(LayoutKind.Sequential, Pack = 8)]
        struct ADAPTER_PERFDATA
        {
            public uint PhysicalAdapterIndex;
            public ulong MemoryFrequency, MaxMemoryFrequency, MaxMemoryFrequencyOC, MemoryBandwidth, PcieBandwidth;
            public uint FanRpm, Power, Temperature;
            public byte PowerStateOverride;
        }

        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX status);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhOpenQueryW")]
        static extern uint PdhOpenQuery(string source, IntPtr user, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhAddEnglishCounterW")]
        static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
        [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW")]
        static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint size, ref uint count, IntPtr buffer);
        [DllImport("gdi32.dll")] static extern int D3DKMTEnumAdapters2(ref ENUMADAPTERS2 e);
        [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref QUERYADAPTERINFO q);
        [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref CLOSEADAPTER c);
    }
}
