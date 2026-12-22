using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace ClockWidget
{
    // 배치 편집 중에 위젯 옆에 뜨는 작은 창. 지금 보이는 블록의 크기에 관한 설정만 보여 줌
    class LayoutPanel
    {
        class Option
        {
            public string Block, Label, Unit;
            public double Min, Max, Step;
            public Func<double> Get;
            public Action<double> Set;
        }

        readonly Settings cfg;
        readonly Func<string, bool> shown;      // 블록이 지금 보이는지
        readonly Action apply;                  // 위젯 다시 그리기
        readonly Action finish;                 // 배치 편집 끝내기
        readonly List<Option> options = new List<Option>();
        readonly List<KeyValuePair<Option, Slider>> rows = new List<KeyValuePair<Option, Slider>>();
        Window win;
        StackPanel list;
        string shownKey = null;
        bool syncing, closing;

        public LayoutPanel(Settings cfg, Func<string, bool> shown, Action apply, Action finish)
        {
            this.cfg = cfg;
            this.shown = shown;
            this.apply = apply;
            this.finish = finish;
            Text("Time", "시간");
            Text("Date", "날짜");
            Text("Day", "요일");
            Add("Analog", "아날로그 시계 지름", 40, 400, 1, "", delegate { return cfg.Styles["Analog"].Size; }, delegate(double v) { cfg.Styles["Analog"].Size = v; });
            Text("Alarm", "다음 알람");
            Text("System", "시스템 사용량");
            Add("System", "시스템 한 줄 개수", 1, 5, 1, "개", delegate { return cfg.SystemColumns; }, delegate(double v) { cfg.SystemColumns = (int)v; });
            Add("Shortcuts", "바로가기 아이콘 크기", 16, 96, 1, "", delegate { return cfg.ShortcutSize; }, delegate(double v) { cfg.ShortcutSize = v; });
            Add("Shortcuts", "바로가기 한 줄 개수", 1, 12, 1, "개",
                delegate { return cfg.Vertical ? cfg.ShortcutColumnsVertical : cfg.ShortcutColumns; },
                delegate(double v) { if (cfg.Vertical) cfg.ShortcutColumnsVertical = (int)v; else cfg.ShortcutColumns = (int)v; });
            Text("Calendar", "달력");
            Text("DDay", "D-day");
            Text("Checklist", "체크리스트");
            Add("Checklist", "할 일 한 줄 개수", 1, 6, 1, "개", delegate { return cfg.ChecklistColumns; }, delegate(double v) { cfg.ChecklistColumns = (int)v; });
            Text("Weather", "날씨");
            Text("Media", "재생 중인 곡");
            Add("", "전체 배율", 40, 400, 5, "%", delegate { return Math.Round(cfg.Scale * 100); }, delegate(double v) { cfg.Scale = v / 100; });
        }

        void Text(string kind, string name)
        {
            Add(kind, name + " 글자 크기", 8, 240, 1, "", delegate { return cfg.Styles[kind].Size; }, delegate(double v) { cfg.Styles[kind].Size = v; });
        }

        void Add(string block, string label, double min, double max, double step, string unit, Func<double> get, Action<double> set)
        {
            Option o = new Option();
            o.Block = block; o.Label = label; o.Min = min; o.Max = max; o.Step = step; o.Unit = unit; o.Get = get; o.Set = set;
            options.Add(o);
        }

        public bool IsOpen { get { return win != null; } }

        public void Open(Window clock)
        {
            if (win != null) { Refresh(); return; }
            win = new Window();
            win.Title = L.T("배치 편집");
            win.WindowStyle = WindowStyle.ToolWindow;
            win.ResizeMode = ResizeMode.NoResize;
            win.SizeToContent = SizeToContent.Height;
            win.Width = 380;
            win.Topmost = true;
            win.ShowInTaskbar = false;
            win.FontFamily = new FontFamily("Segoe UI, Malgun Gothic");
            win.FontSize = 13;
            win.Background = Program.MakeBrush("#FAFAFC");
            StackPanel root = new StackPanel();
            root.Margin = new Thickness(14, 10, 14, 12);
            TextBlock hint = new TextBlock();
            hint.Text = L.T("블록을 끌어서 옮기세요. Alt를 누르면 붙지 않습니다. 아래는 지금 보이는 블록의 크기 설정입니다.");
            hint.TextWrapping = TextWrapping.Wrap;
            hint.FontSize = 12;
            hint.Foreground = Program.MakeBrush("#6B7280");
            hint.Margin = new Thickness(0, 0, 0, 8);
            root.Children.Add(hint);
            list = new StackPanel();
            root.Children.Add(list);
            Button done = new Button();
            done.Content = L.T("편집 끝내기");
            done.Padding = new Thickness(14, 4, 14, 4);
            done.Margin = new Thickness(0, 10, 0, 0);
            done.HorizontalAlignment = HorizontalAlignment.Right;
            done.Click += delegate { finish(); };
            root.Children.Add(done);
            win.Content = root;
            // 창을 닫아도 편집이 끝남
            win.Closed += delegate { win = null; shownKey = null; if (!closing) finish(); };
            Build();
            win.Show();
            Place(clock);
        }

        public void Close()
        {
            if (win == null) return;
            closing = true;
            win.Close();
            closing = false;
        }

        // 위젯 오른쪽에, 자리가 없으면 왼쪽에 둠
        void Place(Window clock)
        {
            win.UpdateLayout();
            Rect area = SystemParameters.WorkArea;
            double x = clock.Left + clock.ActualWidth + 10;
            if (x + win.ActualWidth > area.Right) x = clock.Left - win.ActualWidth - 10;
            if (x < area.Left) x = area.Right - win.ActualWidth;
            win.Left = x;
            win.Top = Math.Max(area.Top, Math.Min(clock.Top, area.Bottom - win.ActualHeight));
        }

        // 위젯이 다시 그려진 뒤에 보이는 블록이 바뀌었으면 줄을 다시 만들고, 아니면 값만 맞춤
        public void Refresh()
        {
            if (win == null) return;
            win.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
            {
                if (win == null) return;
                if (Key() != shownKey) Build(); else Sync();
            }));
        }

        string Key()
        {
            List<string> keys = new List<string>();
            foreach (Option o in options) if (Visible(o) && !keys.Contains(o.Block)) keys.Add(o.Block);
            return string.Join(",", keys.ToArray()) + "|" + cfg.Vertical;
        }

        bool Visible(Option o) { return o.Block == "" || shown(o.Block); }

        void Build()
        {
            shownKey = Key();
            list.Children.Clear();
            rows.Clear();
            foreach (Option item in options)
            {
                if (!Visible(item)) continue;
                Option o = item;
                DockPanel row = new DockPanel();
                row.Margin = new Thickness(0, 3, 0, 3);
                TextBlock label = new TextBlock();
                label.Text = L.T(o.Label);
                label.Width = 150;
                label.VerticalAlignment = VerticalAlignment.Center;
                TextBox box = new TextBox();
                box.Width = 56;
                box.Margin = new Thickness(6, 0, 0, 0);
                box.TextAlignment = TextAlignment.Right;
                box.VerticalContentAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(box, Dock.Right);
                Slider slider = new Slider();
                slider.Minimum = o.Min;
                slider.Maximum = o.Max;
                slider.LargeChange = o.Step * 5;
                slider.VerticalAlignment = VerticalAlignment.Center;
                slider.ValueChanged += delegate
                {
                    if (syncing) return;
                    o.Set(Math.Round(slider.Value / o.Step) * o.Step);
                    cfg.Dirty = true;
                    NumberBox.Show(box, o.Get().ToString("0.#") + L.T(o.Unit));
                    apply();
                };
                NumberBox.Hook(box, slider, null, Sync);
                row.Children.Add(label);
                row.Children.Add(box);
                row.Children.Add(slider);
                row.Tag = box;
                list.Children.Add(row);
                rows.Add(new KeyValuePair<Option, Slider>(o, slider));
            }
            Sync();
        }

        void Sync()
        {
            if (win == null) return;
            syncing = true;
            try
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    Option o = rows[i].Key;
                    double v = o.Get();
                    if (!rows[i].Value.IsMouseCaptureWithin) rows[i].Value.Value = v;
                    NumberBox.Show((TextBox)((DockPanel)list.Children[i]).Tag, v.ToString("0.#") + L.T(o.Unit));
                }
            }
            finally { syncing = false; }
        }
    }
}
