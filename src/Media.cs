using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Windows.Foundation;
using Windows.Media.Control;

namespace ClockWidget
{
    class MediaInfo
    {
        public string Title = "", Artist = "";
        public bool Playing;
    }

    // 윈도우의 미디어 제어(음량 버튼을 누르면 뜨는 그 정보)에서 지금 재생 중인 곡을 읽음.
    // 윈도우 10 1809 이전에는 이 형식이 없으므로, 부르는 쪽에서 예외를 잡아 칸을 숨김
    class MediaSessionReader
    {
        GlobalSystemMediaTransportControlsSessionManager manager;

        static T Wait<T>(IAsyncOperation<T> op)
        {
            DateTime limit = DateTime.UtcNow.AddSeconds(3);
            while (op.Status == AsyncStatus.Started && DateTime.UtcNow < limit) Thread.Sleep(15);
            if (op.Status != AsyncStatus.Completed) { op.Cancel(); throw new TimeoutException(); }
            return op.GetResults();
        }

        GlobalSystemMediaTransportControlsSession Current()
        {
            if (manager == null) manager = Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
            return manager.GetCurrentSession();
        }

        public MediaInfo Read()
        {
            GlobalSystemMediaTransportControlsSession s = Current();
            if (s == null) return null;
            GlobalSystemMediaTransportControlsSessionMediaProperties p = Wait(s.TryGetMediaPropertiesAsync());
            MediaInfo m = new MediaInfo();
            m.Title = p.Title ?? "";
            m.Artist = p.Artist ?? "";
            m.Playing = s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            return m.Title == "" && m.Artist == "" ? null : m;
        }

        public void Command(string what)
        {
            GlobalSystemMediaTransportControlsSession s = Current();
            if (s == null) return;
            if (what == "prev") Wait(s.TrySkipPreviousAsync());
            else if (what == "next") Wait(s.TrySkipNextAsync());
            else Wait(s.TryTogglePlayPauseAsync());
        }
    }

    // 위젯 안의 재생 중인 곡 칸
    class MediaView
    {
        const int IntervalMs = 1500, MaxTitle = 200;

        readonly Settings cfg;
        public readonly StackPanel Root = new StackPanel();
        readonly ManualResetEvent active = new ManualResetEvent(false);
        readonly object gate = new object();
        Thread thread;
        MediaSessionReader reader;
        MediaInfo last;
        string shown = null;
        bool unsupported;

        public MediaView(Settings cfg) { this.cfg = cfg; Root.HorizontalAlignment = HorizontalAlignment.Stretch; }

        string align = "Left";
        // 배치 영역의 정렬. 블록은 영역 너비를 채우고, 글자가 칸에 들어가면 이 정렬로 놓임
        public string Align
        {
            get { return align; }
            set { if (value == align) return; align = value; Show(true); }
        }

        public bool Active
        {
            set
            {
                if (!value || unsupported) { active.Reset(); return; }
                if (thread == null)
                {
                    Dispatcher d = Root.Dispatcher;
                    thread = new Thread(delegate() { Loop(d); });
                    thread.IsBackground = true;
                    thread.Priority = ThreadPriority.BelowNormal;
                    thread.Start();
                }
                active.Set();
            }
        }

        void Loop(Dispatcher d)
        {
            while (true)
            {
                active.WaitOne();
                MediaInfo m = null;
                try
                {
                    lock (gate)
                    {
                        if (reader == null) reader = new MediaSessionReader();
                        m = reader.Read();
                    }
                }
                catch (Exception ex)
                {
                    // 형식을 찾지 못하면 이 윈도우에서는 쓸 수 없음. 그 밖의 오류는 다음에 새로 연결
                    if (ex is TypeLoadException || ex is System.IO.FileNotFoundException || ex is MissingMethodException) unsupported = true;
                    else lock (gate) reader = null;
                }
                MediaInfo result = m;
                d.BeginInvoke(new Action(delegate { last = result; Show(false); }));
                if (unsupported) return;
                Thread.Sleep(IntervalMs);
            }
        }

        void Send(string what)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { lock (gate) { if (reader != null) reader.Command(what); } }
                catch (Exception) { }
                active.Set();
            });
            // 재생/일시 정지는 결과를 기다리지 않고 먼저 바꿔 보여 줌
            if (what == "play" && last != null) { last.Playing = !last.Playing; Show(true); }
        }

        public void Render() { Show(true); }

        Marquee Scroll(string text, double scale, double minWidth, double opacity, double indent, bool moving)
        {
            return new Marquee(Blocks.Text(cfg, "Media", text, scale), Blocks.Text(cfg, "Media", text, scale), minWidth, opacity, Align, indent, moving);
        }

        static string Cut(string s)
        {
            return s.Length > MaxTitle ? s.Substring(0, MaxTitle - 1) + "…" : s;
        }

        // 내용이 그대로면 다시 만들지 않음(1.5초마다 불림)
        void Show(bool force)
        {
            string key = !cfg.ShowMedia ? "-" : unsupported ? "x" : last == null ? "" : last.Title + "\n" + last.Artist + "\n" + last.Playing;
            if (!force && key == shown) return;
            shown = key;
            // 지난 글자 칸의 움직임을 멈추고 비움(떼어 낸 칸이 계속 그려지지 않게)
            foreach (UIElement e in Root.Children) { Marquee m = e as Marquee; if (m != null) m.Stop(); }
            Root.Children.Clear();
            Root.Visibility = cfg.ShowMedia && !unsupported ? Visibility.Visible : Visibility.Collapsed;
            if (!cfg.ShowMedia || unsupported) return;
            TextStyle style = cfg.Styles["Media"];
            Root.RenderTransform = new TranslateTransform(style.OffsetX, style.OffsetY);
            if (last == null)
            {
                OutlinedText none = Blocks.Text(cfg, "Media", "♪ " + L.T("재생 중인 곡 없음"), 0.9);
                none.Opacity = 0.6;
                none.HorizontalAlignment = Align == "Right" ? HorizontalAlignment.Right : Align == "Center" ? HorizontalAlignment.Center : HorizontalAlignment.Left;
                Root.Children.Add(none);
                return;
            }
            // 칸은 영역 너비를 채우고(최소 너비는 설정값), 곡이 바뀌어도 너비가 그대로. 넘치는 글자만 옆으로 흘러감
            double width = style.Size * Math.Max(6, cfg.MediaWidth);
            OutlinedText note = Blocks.Text(cfg, "Media", "♪ ", 1.1);
            note.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double indent = Align == "Left" ? note.DesiredSize.Width : 0;
            // 일시 정지 중에는 흘러가지 않고 처음 부분만 보여 줌
            Root.Children.Add(Scroll("♪ " + Cut(last.Title), 1.1, width, 1, 0, last.Playing));
            if (last.Artist != "") Root.Children.Add(Scroll(Cut(last.Artist), 0.9, width, 0.75, indent, last.Playing));
            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.Margin = new Thickness(Align == "Left" ? style.Size * 0.6 : 0, style.Size * 0.25, 0, 0);
            buttons.HorizontalAlignment = Align == "Right" ? HorizontalAlignment.Right : Align == "Center" ? HorizontalAlignment.Center : HorizontalAlignment.Left;
            buttons.Children.Add(Blocks.Clickable(Blocks.Text(cfg, "Media", "⏮", 1.2), delegate { Send("prev"); }, style.Size * 0.5));
            buttons.Children.Add(Blocks.Clickable(Blocks.Text(cfg, "Media", last.Playing ? "⏸" : "▶", 1.2), delegate { Send("play"); }, style.Size * 0.5));
            buttons.Children.Add(Blocks.Clickable(Blocks.Text(cfg, "Media", "⏭", 1.2), delegate { Send("next"); }, style.Size * 0.5));
            Root.Children.Add(buttons);
        }
    }

    // 받은 너비를 채우는 한 줄 글자 칸. 글자가 들어가면 정렬대로 놓고, 넘치면 2초 멈췄다가 흘러가고 처음으로 이어짐.
    // 화면에 보이지 않거나(위젯·칸이 숨음) 멈춤(일시 정지)이면 움직이지 않음
    class Marquee : Canvas
    {
        readonly FrameworkElement first, second;
        readonly StackPanel row = new StackPanel();
        readonly TranslateTransform move = new TranslateTransform();
        readonly double textWidth, gap, speed, indent;
        readonly string align;
        readonly bool moving;
        double laidOut = -1;
        bool stopped;

        public Marquee(FrameworkElement a, FrameworkElement b, double minWidth, double opacity, string align, double indent, bool moving)
        {
            first = a; second = b;
            this.align = align; this.indent = indent; this.moving = moving;
            a.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            textWidth = a.DesiredSize.Width;
            double h = a.DesiredSize.Height;
            gap = Math.Max(24, h * 2);
            speed = Math.Max(25, h * 2.2);
            Height = h;
            MinWidth = Math.Max(20, minWidth);
            HorizontalAlignment = HorizontalAlignment.Stretch;
            ClipToBounds = true;
            Opacity = opacity;
            row.Orientation = Orientation.Horizontal;
            row.Children.Add(a);
            row.Children.Add(b);
            row.RenderTransform = move;
            Children.Add(row);
            IsVisibleChanged += delegate { if (laidOut >= 0) Layout(laidOut); };
        }

        // 흘러가는 중인지(시험용)
        public bool Animating { get { return move.HasAnimatedProperties; } }

        // 더는 쓰지 않는 칸. 움직임을 멈추고 다시 시작하지 않음
        public void Stop()
        {
            stopped = true;
            Halt();
        }

        void Halt()
        {
            move.BeginAnimation(TranslateTransform.XProperty, null);
            move.X = 0;
        }

        protected override Size ArrangeOverride(Size size)
        {
            Size result = base.ArrangeOverride(size);
            if (Math.Abs(size.Width - laidOut) > 0.5) { laidOut = size.Width; Layout(size.Width); }
            return result;
        }

        void Layout(double width)
        {
            double room = width - indent;
            if (textWidth <= room)
            {
                Halt();
                second.Visibility = Visibility.Collapsed;
                first.Margin = new Thickness(0);
                OpacityMask = null;
                double left = align == "Center" ? (width - textWidth) / 2 : align == "Right" ? width - textWidth : indent;
                SetLeft(row, left);
                return;
            }
            SetLeft(row, indent);
            second.Visibility = Visibility.Visible;
            first.Margin = new Thickness(0, 0, gap, 0);
            // 오른쪽 끝을 흐리게 해서 잘린 글자가 이어진다는 걸 보여 줌
            LinearGradientBrush fade = new LinearGradientBrush();
            fade.StartPoint = new Point(0, 0);
            fade.EndPoint = new Point(1, 0);
            fade.GradientStops.Add(new GradientStop(Colors.Black, 0));
            fade.GradientStops.Add(new GradientStop(Colors.Black, 0.9));
            fade.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
            OpacityMask = fade;
            if (stopped || !moving || !IsVisible) { Halt(); return; }
            if (move.HasAnimatedProperties) return;     // 이미 흘러가는 중이면 처음부터 다시 하지 않음
            double distance = textWidth + gap;
            DoubleAnimationUsingKeyFrames anim = new DoubleAnimationUsingKeyFrames();
            anim.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            anim.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2))));
            anim.KeyFrames.Add(new LinearDoubleKeyFrame(-distance, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2 + distance / speed))));
            anim.RepeatBehavior = RepeatBehavior.Forever;
            Timeline.SetDesiredFrameRate(anim, 30);   // 게임 중 부담을 줄임
            move.BeginAnimation(TranslateTransform.XProperty, anim);
        }
    }
}
