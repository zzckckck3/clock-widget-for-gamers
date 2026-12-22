using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ClockWidget
{
    // 스톱워치 칸: 큰 분·초와 작은 1/100초, 상태에 맞는 둥근 버튼, 줄 맞춘 구간 기록
    class StopwatchView
    {
        const int MaxLaps = 5;
        static readonly Brush Fast = Program.MakeBrush("#3CCB7F"), Slow = Program.MakeBrush("#F0525A");

        // 아이콘 모양(10×10 기준)
        static readonly Geometry PlayIcon = Geometry.Parse("M1.5,0 L10,5 L1.5,10 Z");
        static readonly Geometry PauseIcon = Geometry.Parse("M1,0 H4 V10 H1 Z M6,0 H9 V10 H6 Z");
        static readonly Geometry LapIcon = Geometry.Parse("M1,0 H2.3 V10 H1 Z M2.3,0.6 H9.5 L7.6,3.2 L9.5,5.8 H2.3 Z");
        static readonly Geometry ResetIcon = Geometry.Parse("M8.6,6.4 A4,4 0 1 1 7.6,2.4 M8.4,0 V3 H5.4");

        readonly Settings cfg;
        readonly Action changed;        // 시작·정지가 바뀜(갱신 빠르기를 맞춤)
        readonly Stopwatch watch = new Stopwatch();
        readonly List<TimeSpan> laps = new List<TimeSpan>();
        readonly StackPanel panel;
        readonly OutlinedText main = new OutlinedText(), cents = new OutlinedText();
        readonly StackPanel buttons = new StackPanel();
        readonly Button primary, lap, reset;
        readonly Path primaryIcon;
        readonly Grid lapGrid = new Grid();
        readonly List<OutlinedText[]> lapRows = new List<OutlinedText[]>();
        Brush color = Brushes.White;

        public StopwatchView(Settings cfg, StackPanel panel, Action changed)
        {
            this.cfg = cfg;
            this.panel = panel;
            this.changed = changed;

            StackPanel digits = new StackPanel();
            digits.Orientation = Orientation.Horizontal;
            digits.HorizontalAlignment = HorizontalAlignment.Center;
            digits.Children.Add(main);
            digits.Children.Add(cents);
            digits.Cursor = Cursors.Hand;
            digits.Background = Brushes.Transparent;
            digits.ToolTip = L.T("눌러서 시작/정지");
            Blocks.OnClick(digits, Toggle);
            panel.Children.Add(digits);

            buttons.Orientation = Orientation.Horizontal;
            buttons.HorizontalAlignment = HorizontalAlignment.Center;
            buttons.Margin = new Thickness(0, 6, 0, 0);
            reset = MakeButton(ResetIcon, true, out primaryIcon);
            reset.Click += delegate { Reset(); };
            lap = MakeButton(LapIcon, false, out primaryIcon);
            lap.Click += delegate { Lap(); };
            primary = MakeButton(PlayIcon, false, out primaryIcon);
            primary.Click += delegate { Toggle(); };
            buttons.Children.Add(reset);
            buttons.Children.Add(lap);
            buttons.Children.Add(primary);
            panel.Children.Add(buttons);

            lapGrid.HorizontalAlignment = HorizontalAlignment.Center;
            lapGrid.Margin = new Thickness(0, 8, 0, 0);
            for (int c = 0; c < 3; c++) lapGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            panel.Children.Add(lapGrid);
            Update();
        }

        public bool Running { get { return watch.IsRunning; } }

        public void Toggle()
        {
            if (watch.IsRunning) watch.Stop(); else watch.Start();
            Update();
            changed();
        }

        public void Lap()
        {
            if (!watch.IsRunning) return;
            laps.Add(watch.Elapsed);
            RenderLaps();
        }

        public void Reset()
        {
            watch.Reset();
            laps.Clear();
            Update();
            RenderLaps();
            changed();
        }

        static string Format(TimeSpan t)
        {
            string s = string.Format("{0:00}:{1:00}", t.Minutes, t.Seconds);
            return t.TotalHours >= 1 ? (int)t.TotalHours + ":" + s : s;
        }

        static string Cents(TimeSpan t) { return "." + (t.Milliseconds / 10).ToString("00"); }

        // 화면 갱신(타이머마다)
        public void Update()
        {
            TimeSpan t = watch.Elapsed;
            main.Text = Format(t);
            cents.Text = Cents(t);
            bool started = watch.ElapsedTicks > 0;
            primaryIcon.Data = watch.IsRunning ? PauseIcon : PlayIcon;
            primary.ToolTip = watch.IsRunning ? L.T("정지") : started ? L.T("계속") : L.T("시작");
            lap.Visibility = watch.IsRunning ? Visibility.Visible : Visibility.Collapsed;
            reset.Visibility = !watch.IsRunning && started ? Visibility.Visible : Visibility.Collapsed;
        }

        // 글꼴, 색, 크기를 설정에 맞춤
        public void Apply()
        {
            bool v = cfg.Vertical;
            double mainRatio = v ? 0.7 : 1, centsRatio = v ? 0.35 : 0.5;
            main.Apply(cfg, "Watch", mainRatio, false);
            cents.Apply(cfg, "Watch", centsRatio, false);
            cents.Opacity = 0.7;
            color = Program.MakeBrush(OutlinedText.ColorOf(cfg, "Watch"));
            double size = Math.Max(22, Math.Round(cfg.Styles["Watch"].Size * (v ? 0.6 : 0.8)));
            foreach (Button b in new Button[] { reset, lap, primary })
            {
                b.Width = b.Height = size;
                b.Margin = new Thickness(4, 0, 4, 0);
                b.Foreground = color;
                b.BorderBrush = color;
                ((Path)b.Content).Width = ((Path)b.Content).Height = size * 0.38;
            }
            primary.Background = Faint(color, 0.22);
            RenderLaps();
            FixWidth(mainRatio, centsRatio, size);
        }

        // 상태(대기·실행·구간 기록)마다 창 너비가 바뀌지 않도록, 가장 넓은 내용에 맞춘 너비를 미리 잡아 둠.
        // 숫자는 모두 같은 폭으로 그리므로 59:59.99, 구간 99까지는 너비가 그대로임
        void FixWidth(double mainRatio, double centsRatio, double buttonSize)
        {
            double digitsW = TextWidth("00:00", mainRatio) + TextWidth(".00", centsRatio) + 1;   // 1 = 1/100초 왼쪽 여백
            double lapW = TextWidth(string.Format(L.T("구간 {0}"), 10), 0.4) + 12 + TextWidth("00:00.00", 0.4);
            if (!cfg.Vertical) lapW += 12 + TextWidth("00:00.00", 0.4);
            double buttonsW = 3 * (buttonSize + 8);
            panel.MinWidth = Math.Ceiling(Math.Max(digitsW, Math.Max(lapW, buttonsW)));
        }

        double TextWidth(string text, double ratio)
        {
            OutlinedText t = new OutlinedText();
            t.Apply(cfg, "Watch", ratio, false);
            t.Text = text;
            t.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return t.DesiredSize.Width;
        }

        // 1/100초가 숫자 아래쪽에 붙게 맞춤
        public void AlignCents()
        {
            main.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            cents.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double gap = main.DesiredSize.Height - cents.DesiredSize.Height;
            cents.Margin = new Thickness(1, Math.Max(0, gap * 0.78), 0, 0);
        }

        void RenderLaps()
        {
            lapGrid.Children.Clear();
            lapGrid.RowDefinitions.Clear();
            lapGrid.Visibility = laps.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (laps.Count == 0) return;
            TimeSpan fastest = TimeSpan.MaxValue, slowest = TimeSpan.Zero;
            for (int i = 0; i < laps.Count; i++)
            {
                TimeSpan d = laps[i] - (i > 0 ? laps[i - 1] : TimeSpan.Zero);
                if (d < fastest) fastest = d;
                if (d > slowest) slowest = d;
            }
            int row = 0;
            for (int i = laps.Count - 1; i >= 0 && row < MaxLaps; i--, row++)
            {
                TimeSpan d = laps[i] - (i > 0 ? laps[i - 1] : TimeSpan.Zero);
                lapGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Cell(row, 0, string.Format(L.T("구간 {0}"), i + 1), 0.55, null, HorizontalAlignment.Left);
                Brush mark = laps.Count < 2 ? null : d == fastest ? Fast : d == slowest ? Slow : null;
                Cell(row, 1, Format(d) + Cents(d), 1, mark, HorizontalAlignment.Right);
                if (!cfg.Vertical) Cell(row, 2, Format(laps[i]) + Cents(laps[i]), 0.55, null, HorizontalAlignment.Right);
            }
        }

        void Cell(int row, int col, string text, double opacity, Brush tint, HorizontalAlignment align)
        {
            OutlinedText t = new OutlinedText();
            t.Apply(cfg, "Watch", 0.4, false);
            if (tint != null) t.Tint(tint);
            t.Text = text;
            t.Opacity = opacity;
            t.HorizontalAlignment = align;
            t.Margin = new Thickness(col == 0 ? 0 : 12, 1, 0, 1);
            Grid.SetRow(t, row);
            Grid.SetColumn(t, col);
            lapGrid.Children.Add(t);
        }

        static Brush Faint(Brush b, double opacity)
        {
            Brush c = b.Clone();
            c.Opacity = opacity;
            c.Freeze();
            return c;
        }

        // 둥근 아이콘 버튼. 테두리와 아이콘은 글자 색을 따름
        Button MakeButton(Geometry icon, bool stroke, out Path path)
        {
            Button b = new Button();
            b.Focusable = false;
            b.Cursor = Cursors.Hand;
            b.Background = Brushes.Transparent;
            b.BorderThickness = new Thickness(1.2);
            b.Template = RoundTemplate();
            Path p = new Path();
            p.Data = icon;
            p.Stretch = Stretch.Uniform;
            p.SetBinding(stroke ? Shape.StrokeProperty : Shape.FillProperty,
                new System.Windows.Data.Binding("Foreground") { Source = b });
            if (stroke)
            {
                p.StrokeThickness = 1.6;
                p.StrokeStartLineCap = p.StrokeEndLineCap = PenLineCap.Round;
                p.StrokeLineJoin = PenLineJoin.Round;
            }
            b.Content = p;
            path = p;
            return b;
        }

        static ControlTemplate round;
        static ControlTemplate RoundTemplate()
        {
            if (round != null) return round;
            round = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(
                "<ControlTemplate TargetType='Button' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>" +
                "<Grid><Ellipse x:Name='Ring' Fill='{TemplateBinding Background}' Stroke='{TemplateBinding BorderBrush}' StrokeThickness='1.2' Opacity='0.9' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'/>" +
                "<Ellipse x:Name='Hover' Fill='{TemplateBinding BorderBrush}' Opacity='0' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'/>" +
                "<ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Grid>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Hover' Property='Opacity' Value='0.18'/></Trigger>" +
                "<Trigger Property='IsPressed' Value='True'><Setter TargetName='Hover' Property='Opacity' Value='0.32'/></Trigger>" +
                "</ControlTemplate.Triggers></ControlTemplate>");
            return round;
        }
    }
}
