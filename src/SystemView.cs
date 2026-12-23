using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace ClockWidget
{
    // 시계 안의 시스템 사용량 표시
    class SystemView
    {
        class Meter
        {
            public bool Seen;   // 한 번이라도 읽었으면 잠깐 못 읽어도 숨기지 않음
            public int Item;    // SystemMonitor의 읽을 항목(0이면 늘 읽음)
            public string Key, Name, Unit;
            public Func<bool> Enabled;
            public Func<SystemSample, double?> Read;
            public Func<SystemSample, string> Format;   // 값 글자를 따로 만들 때(막대 없음)
            public OutlinedText Value;
            public Border Fill;
            public FrameworkElement Cell;
            public double Scale = 100;  // 막대가 가득 차는 값. 전력(W)은 이 값과 지금까지 본 최고값 중 큰 쪽
            public double Peak;
        }

        // 막대 끝 값. 그래픽 카드 전력은 드라이버가 알려 준 전력 제한이 있으면 그 값
        double Full(Meter m, double v)
        {
            if (m.Unit != "W") return m.Scale;
            if (m.Name == "GPU 전력" && last.GpuPowerLimit > 0) return last.GpuPowerLimit;
            m.Peak = Math.Max(m.Peak, v);
            return Math.Max(m.Scale, m.Peak);
        }

        readonly Settings cfg;
        readonly UniformGrid grid;
        readonly SystemMonitor monitor;
        readonly List<Meter> meters = new List<Meter>();
        SystemSample last;
        double barWidth;

        public event Action Updated;

        // 항목 열쇠와 화면 이름(기본 순서)
        public static readonly string[] Keys = { "Cpu", "CpuPower", "Ram", "Gpu", "GpuTemp", "GpuPower", "PcTemp", "Vram", "Net" };
        public static readonly string[] Names = { "CPU", "CPU 전력", "RAM", "GPU", "GPU 온도", "GPU 전력", "PC 온도", "VRAM", "네트워크" };

        // 사용자가 정한 순서. 빠진 항목은 기본 순서대로 뒤에 붙임
        public static List<string> Order(Settings cfg)
        {
            List<string> list = new List<string>();
            foreach (string k in (cfg.SystemOrder ?? "").Split(','))
                if (Array.IndexOf(Keys, k.Trim()) >= 0 && !list.Contains(k.Trim())) list.Add(k.Trim());
            foreach (string k in Keys) if (!list.Contains(k)) list.Add(k);
            return list;
        }

        List<Meter> Ordered()
        {
            List<Meter> list = new List<Meter>();
            foreach (string k in Order(cfg)) foreach (Meter m in meters) if (m.Key == k) list.Add(m);
            return list;
        }

        public SystemView(Settings cfg, Window clock)
        {
            this.cfg = cfg;
            grid = (UniformGrid)clock.FindName("SystemGrid");
            Add("CPU", "%", 0, delegate { return cfg.SysCpu; }, delegate(SystemSample s) { return s.Cpu; });
            Add("CPU 전력", "W", SystemMonitor.CpuPower, delegate { return cfg.SysCpuPower; }, delegate(SystemSample s) { return s.CpuPower; });
            meters[meters.Count - 1].Scale = 120;
            Add("RAM", "%", 0, delegate { return cfg.SysRam; }, delegate(SystemSample s) { return s.Ram; });
            Add("GPU", "%", SystemMonitor.Gpu, delegate { return cfg.SysGpu; }, delegate(SystemSample s) { return s.Gpu; });
            Add("GPU 온도", "°C", SystemMonitor.GpuTemp, delegate { return cfg.SysGpuTemp; }, delegate(SystemSample s) { return s.GpuTemp; });
            Add("GPU 전력", "W", SystemMonitor.GpuPower, delegate { return cfg.SysGpuPower; }, delegate(SystemSample s) { return s.GpuPower; });
            meters[meters.Count - 1].Scale = 250;
            Add("PC 온도", "°C", SystemMonitor.PcTemp, delegate { return cfg.SysPcTemp; }, delegate(SystemSample s) { return s.PcTemp; });
            Add("VRAM", "%", SystemMonitor.Vram, delegate { return cfg.SysVram; }, delegate(SystemSample s) { return s.Vram; });
            Add("네트워크", "", SystemMonitor.Net, delegate { return cfg.SysNet; }, delegate(SystemSample s) { return s.NetDown; });
            meters[meters.Count - 1].Format = delegate(SystemSample s) { return "↓" + Speed(s.NetDown) + " ↑" + Speed(s.NetUp); };
            monitor = new SystemMonitor(delegate(SystemSample s)
            {
                clock.Dispatcher.BeginInvoke(new Action(delegate { last = s; Show(); if (Updated != null) Updated(); }));
            });
            clock.IsVisibleChanged += delegate { monitor.Active = clock.IsVisible && cfg.ShowSystem; };
        }

        // 초당 바이트를 짧게 (850K, 1.2M)
        static string Speed(double? bytes)
        {
            double b = bytes ?? 0;
            if (b < 1000) return b.ToString("0") + "B";
            if (b < 1000 * 1000) return (b / 1024).ToString(b < 10 * 1024 ? "0.0" : "0") + "K";
            return (b / 1024 / 1024).ToString(b < 10 * 1024 * 1024 ? "0.0" : "0") + "M";
        }

        void Add(string name, string unit, int item, Func<bool> enabled, Func<SystemSample, double?> read)
        {
            Meter m = new Meter();
            m.Key = Keys[Array.IndexOf(Names, name)];
            m.Name = name; m.Unit = unit; m.Item = item; m.Enabled = enabled; m.Read = read;
            meters.Add(m);
        }

        // 켜 두었지만 이 PC에서 읽지 못해 숨긴 항목 이름(끈 항목은 읽지 않으므로 넣지 않음)
        public string Unavailable
        {
            get
            {
                if (last == null) return "";
                List<string> names = new List<string>();
                foreach (Meter m in meters) if (m.Enabled() && Asked(m) && !m.Seen && m.Read(last) == null) names.Add(L.T(m.Name));
                return string.Join(", ", names.ToArray());
            }
        }

        public void Render(bool visible)
        {
            // 켠 항목만 읽게 함
            monitor.Want((cfg.SysGpu ? SystemMonitor.Gpu : 0) | (cfg.SysGpuTemp ? SystemMonitor.GpuTemp : 0) |
                         (cfg.SysPcTemp ? SystemMonitor.PcTemp : 0) | (cfg.SysVram ? SystemMonitor.Vram : 0) |
                         (cfg.SysNet ? SystemMonitor.Net : 0) | (cfg.SysCpuPower ? SystemMonitor.CpuPower : 0) |
                         (cfg.SysGpuPower ? SystemMonitor.GpuPower : 0));
            monitor.Active = visible && cfg.ShowSystem;
            grid.Children.Clear();
            foreach (Meter m in meters) m.Cell = null;
            if (!cfg.ShowSystem) { grid.Visibility = Visibility.Collapsed; return; }

            Dock dock;
            if (!Enum.TryParse(cfg.SystemDock, out dock)) dock = Dock.Bottom;
            DockPanel.SetDock(grid, dock);
            double gap = 0;     // 간격은 자동 배치 격자가 정함
            grid.Margin = new Thickness(dock == Dock.Right ? gap : 0, dock == Dock.Bottom ? gap : 0,
                                        dock == Dock.Left ? gap : 0, dock == Dock.Top ? gap : 0);
            TextStyle style = cfg.Styles["System"];
            Brush fg = Program.MakeBrush(cfg.BarColor != "" ? cfg.BarColor : OutlinedText.ColorOf(cfg, "System"));
            double size = style.Size;
            grid.RenderTransform = new TranslateTransform(style.OffsetX, style.OffsetY);
            barWidth = size * 7.4;
            double gx = Math.Max(0, cfg.SystemGapX) / 2, gy = Math.Max(0, cfg.SystemGapY) / 2;
            foreach (Meter m in Ordered())
            {
                if (!m.Enabled()) continue;
                OutlinedText name = Label(L.T(m.Name));
                name.Opacity = style.Color == "" ? 0.8 : 1;
                name.HorizontalAlignment = HorizontalAlignment.Left;
                m.Value = Label("…");
                DockPanel line = new DockPanel();
                StackPanel cell = new StackPanel();
                cell.Width = barWidth;
                cell.Margin = new Thickness(gx, gy, gx, gy);
                if (m.Format == null)
                {
                    DockPanel.SetDock(m.Value, Dock.Right);
                    line.Children.Add(m.Value);
                    line.Children.Add(name);
                    cell.Children.Add(line);
                }
                else
                {
                    // 값이 길어서 이름 아래 줄에 씀
                    cell.Children.Add(name);
                    m.Value.HorizontalAlignment = HorizontalAlignment.Left;
                    cell.Children.Add(m.Value);
                }
                m.Fill = null;
                if (cfg.SysBars && m.Format == null)
                {
                    double height = Math.Max(2, Math.Round(size / 4));
                    Border track = Bar(fg, barWidth, height);
                    track.Opacity = 0.22;
                    m.Fill = Bar(fg, 0, height);
                    m.Fill.HorizontalAlignment = HorizontalAlignment.Left;
                    Grid bar = new Grid();
                    bar.Margin = new Thickness(0, 2, 0, 0);
                    bar.Children.Add(track);
                    bar.Children.Add(m.Fill);
                    cell.Children.Add(bar);
                }
                m.Cell = cell;
                grid.Children.Add(cell);
            }
            Show();
        }

        OutlinedText Label(string text)
        {
            OutlinedText t = new OutlinedText();
            t.Apply(cfg, "System", 1, false);
            t.Text = text;
            return t;
        }

        static Border Bar(Brush fg, double width, double height)
        {
            Border b = new Border();
            b.Background = fg; b.Width = width; b.Height = height; b.CornerRadius = new CornerRadius(height / 2);
            return b;
        }

        // 마지막 값을 읽을 때 이 항목도 읽었는지(방금 켠 항목은 아직 읽지 않았음)
        bool Asked(Meter m) { return last != null && (m.Item & last.Items) == m.Item; }

        void Show()
        {
            int shown = 0;
            foreach (Meter m in Ordered())
            {
                if (m.Cell == null) continue;
                double? v = last == null ? null : m.Read(last);
                if (v != null) m.Seen = true;
                // 이 PC에서 한 번도 읽지 못한 항목만 숨김. 잠깐 읽지 못한 값 때문에 칸이 빠졌다 들어오며 배치가 흔들리지 않게 함
                bool hide = Asked(m) && v == null && !m.Seen;
                // UniformGrid는 숨긴 칸도 자리를 차지하므로 실제로 빼고 넣음
                if (hide) grid.Children.Remove(m.Cell);
                else if (!grid.Children.Contains(m.Cell)) grid.Children.Insert(shown, m.Cell);
                if (hide) continue;
                shown++;
                if (v == null) continue;
                m.Value.Text = m.Format != null ? m.Format(last) : v.Value.ToString("0") + m.Unit;
                if (m.Fill != null) m.Fill.Width = barWidth * Math.Min(1, Math.Max(0, v.Value) / Full(m, v.Value));
                if (m.Name == "RAM") m.Cell.ToolTip = string.Format("{0:0.0} / {1:0.0} GB", last.RamUsedGb, last.RamTotalGb);
                if (m.Name == "GPU 전력" && last.GpuPowerLimit > 0) m.Cell.ToolTip = string.Format(L.T("전력 제한 {0:0}W"), last.GpuPowerLimit);
                if (m.Name == "VRAM") m.Cell.ToolTip = string.Format("{0:0.0} / {1:0.0} GB", last.VramUsedGb, last.VramTotalGb);
            }
            grid.Columns = Math.Max(1, Math.Min(shown, cfg.SystemColumns));
            grid.Visibility = cfg.ShowSystem && shown > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
