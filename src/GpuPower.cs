using System;
using System.Runtime.InteropServices;

namespace ClockWidget
{
    // 그래픽 카드 전력(W). 윈도우는 전력을 주지 않으므로 그래픽 드라이버에 들어 있는 라이브러리를 씀
    //  - AMD: atiadlxx.dll(ADL)의 보드 전력, 없으면 칩 전력
    //  - NVIDIA: nvml.dll의 전력 사용량과 전력 제한
    // 관리자 권한이나 추가 설치가 필요 없음. 감시 스레드에서만 부름
    static class GpuPower
    {
        static bool tried;
        static Amd amd;
        static Nvidia nvidia;

        // 읽지 못하면 null. limit은 알 수 있으면 전력 제한(W), 모르면 0
        public static double? Read(out double limit)
        {
            limit = 0;
            if (!tried)
            {
                tried = true;
                amd = Amd.Open();
                nvidia = Nvidia.Open();
            }
            double? best = null;
            if (amd != null) best = Max(best, amd.Read());
            if (nvidia != null)
            {
                double nvLimit;
                double? w = nvidia.Read(out nvLimit);
                if (w != null && (best == null || w > best)) { best = w; limit = nvLimit; }
            }
            return best;
        }

        static double? Max(double? a, double? b)
        {
            if (a == null) return b;
            if (b == null) return a;
            return Math.Max(a.Value, b.Value);
        }

        // 드라이버 라이브러리에서 함수를 꺼냄. 없으면 null
        static T Function<T>(IntPtr lib, string name) where T : class
        {
            IntPtr p = GetProcAddress(lib, name);
            return p == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T;
        }

        // ---------- AMD (ADL) ----------
        class Amd
        {
            const int BoardPower = 73, AsicPower = 23, EdgeTemperature = 8;
            const int MaxSensors = 256, BufferSize = 4 + MaxSensors * 8;

            [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate IntPtr AllocCallback(int size);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int CreateFn(AllocCallback cb, int connectedOnly, out IntPtr context);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int CountFn(IntPtr context, out int count);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int QueryFn(IntPtr context, int adapter, IntPtr data);

            static readonly AllocCallback alloc = Allocate;     // 드라이버가 부를 수 있으므로 계속 붙잡아 둠
            static IntPtr Allocate(int size) { return Marshal.AllocHGlobal(size); }

            IntPtr context, buffer;
            int adapters;
            QueryFn query;

            public static Amd Open()
            {
                try
                {
                    IntPtr lib = LoadLibrary(IntPtr.Size == 8 ? "atiadlxx.dll" : "atiadlxy.dll");
                    if (lib == IntPtr.Zero) return null;
                    CreateFn create = Function<CreateFn>(lib, "ADL2_Main_Control_Create");
                    CountFn count = Function<CountFn>(lib, "ADL2_Adapter_NumberOfAdapters_Get");
                    Amd a = new Amd();
                    a.query = Function<QueryFn>(lib, "ADL2_New_QueryPMLogData_Get");
                    if (create == null || count == null || a.query == null) return null;
                    if (create(alloc, 1, out a.context) != 0) return null;
                    if (count(a.context, out a.adapters) != 0 || a.adapters <= 0) return null;
                    a.buffer = Marshal.AllocHGlobal(BufferSize);
                    return a;
                }
                catch (Exception) { return null; }
            }

            // 외장 그래픽 카드(가장자리 온도 센서가 있는 것)만 봄. 내장 그래픽의 칩 전력은 CPU까지 포함한 값이라 뺌
            public double? Read()
            {
                double? best = null;
                for (int i = 0; i < adapters; i++)
                {
                    for (int o = 0; o < BufferSize; o += 4) Marshal.WriteInt32(buffer, o, 0);
                    Marshal.WriteInt32(buffer, 0, BufferSize);
                    if (query(context, i, buffer) != 0) continue;
                    if (!Supported(EdgeTemperature)) continue;
                    int w = Supported(BoardPower) ? Value(BoardPower) : Supported(AsicPower) ? Value(AsicPower) : -1;
                    if (w > 0 && w < 2000 && (best == null || w > best)) best = w;
                }
                return best;
            }

            bool Supported(int sensor) { return Marshal.ReadInt32(buffer, 4 + sensor * 8) != 0; }
            int Value(int sensor) { return Marshal.ReadInt32(buffer, 8 + sensor * 8); }
        }

        // ---------- NVIDIA (NVML) ----------
        class Nvidia
        {
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int InitFn();
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int CountFn(out uint count);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int HandleFn(uint index, out IntPtr device);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int MilliwattFn(IntPtr device, out uint milliwatts);

            IntPtr[] devices;
            MilliwattFn power, powerLimit;

            public static Nvidia Open()
            {
                try
                {
                    // 요즘 드라이버는 System32에, 예전 드라이버는 NVSMI 폴더에 둠
                    IntPtr lib = LoadLibrary("nvml.dll");
                    if (lib == IntPtr.Zero)
                    {
                        string old = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                                                            @"NVIDIA Corporation\NVSMI\nvml.dll");
                        if (System.IO.File.Exists(old)) lib = LoadLibrary(old);
                    }
                    if (lib == IntPtr.Zero) return null;
                    InitFn init = Function<InitFn>(lib, "nvmlInit_v2");
                    CountFn count = Function<CountFn>(lib, "nvmlDeviceGetCount_v2");
                    HandleFn handle = Function<HandleFn>(lib, "nvmlDeviceGetHandleByIndex_v2");
                    Nvidia n = new Nvidia();
                    n.power = Function<MilliwattFn>(lib, "nvmlDeviceGetPowerUsage");
                    n.powerLimit = Function<MilliwattFn>(lib, "nvmlDeviceGetEnforcedPowerLimit");
                    if (init == null || count == null || handle == null || n.power == null) return null;
                    if (init() != 0) return null;
                    uint c;
                    if (count(out c) != 0 || c == 0) return null;
                    System.Collections.Generic.List<IntPtr> list = new System.Collections.Generic.List<IntPtr>();
                    for (uint i = 0; i < c; i++)
                    {
                        IntPtr d;
                        if (handle(i, out d) == 0) list.Add(d);
                    }
                    if (list.Count == 0) return null;
                    n.devices = list.ToArray();
                    return n;
                }
                catch (Exception) { return null; }
            }

            // 가장 많이 쓰는 카드
            public double? Read(out double limit)
            {
                limit = 0;
                double? best = null;
                foreach (IntPtr d in devices)
                {
                    uint mw;
                    if (power(d, out mw) != 0) continue;
                    double w = mw / 1000.0;
                    if (best != null && w <= best) continue;
                    best = w;
                    uint lmw;
                    limit = powerLimit != null && powerLimit(d, out lmw) == 0 ? lmw / 1000.0 : 0;
                }
                return best;
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibrary(string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr lib, string name);
    }
}
