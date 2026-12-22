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

        public MediaView(Settings cfg) { this.cfg = cfg; }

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

        // 정해진 폭의 칸. 글자가 더 길면 2초 멈췄다가 끝까지 흘러가고 처음으로 이어짐
        FrameworkElement Scroll(string text, double scale, double width, double opacity)
        {
            OutlinedText a = Blocks.Text(cfg, "Media", text, scale);
            a.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = a.DesiredSize.Width, h = a.DesiredSize.Height;
            Canvas box = new Canvas();
            box.Width = Math.Max(20, width);
            box.Height = h;
            box.ClipToBounds = true;
            box.Opacity = opacity;
            box.HorizontalAlignment = HorizontalAlignment.Left;
            if (w <= box.Width) { box.Children.Add(a); return box; }
            double gap = Math.Max(24, h * 2);
            OutlinedText b = Blocks.Text(cfg, "Media", text, scale);
            a.Margin = new Thickness(0, 0, gap, 0);
            StackPanel row = new StackPanel();
            row.Orientation = Orientation.Horizontal;
            row.Children.Add(a);
            row.Children.Add(b);
            TranslateTransform move = new TranslateTransform();
            row.RenderTransform = move;
            box.Children.Add(row);
            // 오른쪽 끝을 흐리게 해서 잘린 글자가 이어진다는 걸 보여 줌
            LinearGradientBrush fade = new LinearGradientBrush();
            fade.StartPoint = new Point(0, 0);
            fade.EndPoint = new Point(1, 0);
            fade.GradientStops.Add(new GradientStop(Colors.Black, 0));
            fade.GradientStops.Add(new GradientStop(Colors.Black, 0.9));
            fade.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
            box.OpacityMask = fade;
            double distance = w + gap, speed = Math.Max(25, h * 2.2);
            DoubleAnimationUsingKeyFrames anim = new DoubleAnimationUsingKeyFrames();
            anim.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            anim.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2))));
            anim.KeyFrames.Add(new LinearDoubleKeyFrame(-distance, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2 + distance / speed))));
            anim.RepeatBehavior = RepeatBehavior.Forever;
            Timeline.SetDesiredFrameRate(anim, 30);   // 게임 중 부담을 줄임
            move.BeginAnimation(TranslateTransform.XProperty, anim);
            return box;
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
            Root.Children.Clear();
            Root.Visibility = cfg.ShowMedia && !unsupported ? Visibility.Visible : Visibility.Collapsed;
            if (!cfg.ShowMedia || unsupported) return;
            TextStyle style = cfg.Styles["Media"];
            Root.RenderTransform = new TranslateTransform(style.OffsetX, style.OffsetY);
            if (last == null)
            {
                OutlinedText none = Blocks.Text(cfg, "Media", "♪ " + L.T("재생 중인 곡 없음"), 0.9);
                none.Opacity = 0.6;
                none.HorizontalAlignment = HorizontalAlignment.Left;
                Root.Children.Add(none);
                return;
            }
            // 칸 너비는 곡이 바뀌어도 그대로. 넘치는 글자는 옆으로 흘러감
            double width = style.Size * Math.Max(6, cfg.MediaWidth);
            OutlinedText note = Blocks.Text(cfg, "Media", "♪ ", 1.1);
            note.VerticalAlignment = VerticalAlignment.Center;
            note.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double indent = note.DesiredSize.Width;
            DockPanel titleRow = new DockPanel();
            titleRow.HorizontalAlignment = HorizontalAlignment.Left;
            DockPanel.SetDock(note, Dock.Left);
            titleRow.Children.Add(note);
            titleRow.Children.Add(Scroll(Cut(last.Title), 1.1, width - indent, 1));
            Root.Children.Add(titleRow);
            if (last.Artist != "")
            {
                FrameworkElement artist = Scroll(Cut(last.Artist), 0.9, width - indent, 0.75);
                artist.HorizontalAlignment = HorizontalAlignment.Left;
                artist.Margin = new Thickness(indent, 0, 0, 0);
                Root.Children.Add(artist);
            }
            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.Margin = new Thickness(style.Size * 0.6, style.Size * 0.25, 0, 0);
            buttons.Children.Add(Blocks.Clickable(Blocks.Text(cfg, "Media", "⏮", 1.2), delegate { Send("prev"); }, style.Size * 0.5));
            buttons.Children.Add(Blocks.Clickable(Blocks.Text(cfg, "Media", last.Playing ? "⏸" : "▶", 1.2), delegate { Send("play"); }, style.Size * 0.5));
            buttons.Children.Add(Blocks.Clickable(Blocks.Text(cfg, "Media", "⏭", 1.2), delegate { Send("next"); }, style.Size * 0.5));
            Root.Children.Add(buttons);
        }
    }
}
