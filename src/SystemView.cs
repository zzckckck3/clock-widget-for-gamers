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
            public string Name, Unit;
            public Func<bool> Enabled;
            public Func<SystemSample, double?> Read;
            public OutlinedText Value;
            public Border Fill;
            public FrameworkElement Cell;
        }

        readonly Settings cfg;
        readonly UniformGrid grid;
        readonly SystemMonitor monitor;
        readonly List<Meter> meters = new List<Meter>();
        SystemSample last;
        double barWidth;

        public event Action Updated;

        public SystemView(Settings cfg, Window clock)
        {
            this.cfg = cfg;
            grid = (UniformGrid)clock.FindName("SystemGrid");
            Add("CPU", "%", delegate { return cfg.SysCpu; }, delegate(SystemSample s) { return s.Cpu; });
            Add("RAM", "%", delegate { return cfg.SysRam; }, delegate(SystemSample s) { return s.Ram; });
            Add("GPU", "%", delegate { return cfg.SysGpu; }, delegate(SystemSample s) { return s.Gpu; });
            Add("GPU 온도", "°C", delegate { return cfg.SysGpuTemp; }, delegate(SystemSample s) { return s.GpuTemp; });
            Add("PC 온도", "°C", delegate { return cfg.SysPcTemp; }, delegate(SystemSample s) { return s.PcTemp; });
            monitor = new SystemMonitor(delegate(SystemSample s)
            {
                clock.Dispatcher.BeginInvoke(new Action(delegate { last = s; Show(); if (Updated != null) Updated(); }));
            });
            clock.IsVisibleChanged += delegate { monitor.Active = clock.IsVisible && cfg.ShowSystem; };
        }

        void Add(string name, string unit, Func<bool> enabled, Func<SystemSample, double?> read)
        {
            Meter m = new Meter();
            m.Name = name; m.Unit = unit; m.Enabled = enabled; m.Read = read;
            meters.Add(m);
        }

        // 이 PC에서 읽지 못한 항목 이름
        public string Unavailable
        {
            get
            {
                if (last == null) return "";
                List<string> names = new List<string>();
                foreach (Meter m in meters) if (m.Read(last) == null) names.Add(L.T(m.Name));
                return string.Join(", ", names.ToArray());
            }
        }

        public void Render(bool visible)
        {
            monitor.Active = visible && cfg.ShowSystem;
            grid.Children.Clear();
            foreach (Meter m in meters) m.Cell = null;
            if (!cfg.ShowSystem) { grid.Visibility = Visibility.Collapsed; return; }

            Dock dock;
            if (!Enum.TryParse(cfg.SystemDock, out dock)) dock = Dock.Bottom;
            DockPanel.SetDock(grid, dock);
            double gap = cfg.Freeform ? 0 : 12;     // 자유 배치에서는 자리를 직접 정하므로 간격 없음
            grid.Margin = new Thickness(dock == Dock.Right ? gap : 0, dock == Dock.Bottom ? gap : 0,
                                        dock == Dock.Left ? gap : 0, dock == Dock.Top ? gap : 0);
            TextStyle style = cfg.Styles["System"];
            Brush fg = Program.MakeBrush(cfg.BarColor != "" ? cfg.BarColor : OutlinedText.ColorOf(cfg, "System"));
            double size = style.Size;
            grid.RenderTransform = new TranslateTransform(style.OffsetX, style.OffsetY);
            barWidth = size * 7.4;
            foreach (Meter m in meters)
            {
                if (!m.Enabled()) continue;
                OutlinedText name = Label(L.T(m.Name));
                name.Opacity = style.Color == "" ? 0.8 : 1;
                name.HorizontalAlignment = HorizontalAlignment.Left;
                m.Value = Label("…");
                DockPanel.SetDock(m.Value, Dock.Right);
                DockPanel line = new DockPanel();
                line.Children.Add(m.Value);
                line.Children.Add(name);
                StackPanel cell = new StackPanel();
                cell.Width = barWidth;
                cell.Margin = new Thickness(6, 3, 6, 3);
                cell.Children.Add(line);
                m.Fill = null;
                if (cfg.SysBars)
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

        void Show()
        {
            int shown = 0;
            foreach (Meter m in meters)
            {
                if (m.Cell == null) continue;
                double? v = last == null ? null : m.Read(last);
                bool hide = last != null && v == null;
                // UniformGrid는 숨긴 칸도 자리를 차지하므로 실제로 빼고 넣음
                if (hide) grid.Children.Remove(m.Cell);
                else if (!grid.Children.Contains(m.Cell)) grid.Children.Insert(shown, m.Cell);
                if (hide) continue;
                shown++;
                if (v == null) continue;
                m.Value.Text = v.Value.ToString("0") + m.Unit;
                if (m.Fill != null) m.Fill.Width = barWidth * Math.Min(100, v.Value) / 100;
                if (m.Name == "RAM") m.Cell.ToolTip = string.Format("{0:0.0} / {1:0.0} GB", last.RamUsedGb, last.RamTotalGb);
            }
            bool side = !cfg.Freeform && (cfg.SystemDock == "Left" || cfg.SystemDock == "Right");
            grid.Columns = Math.Max(1, Math.Min(shown, cfg.Vertical || side ? 1 : cfg.SystemColumns));
            grid.Visibility = cfg.ShowSystem && shown > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
