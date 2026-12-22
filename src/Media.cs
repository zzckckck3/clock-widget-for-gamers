using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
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
        const int IntervalMs = 1500, MaxTitle = 32;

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
            OutlinedText title = Blocks.Text(cfg, "Media", "♪ " + Cut(last.Title), 1.1);
            title.HorizontalAlignment = HorizontalAlignment.Left;
            Root.Children.Add(title);
            if (last.Artist != "")
            {
                OutlinedText artist = Blocks.Text(cfg, "Media", Cut(last.Artist), 0.9);
                artist.Opacity = 0.75;
                artist.HorizontalAlignment = HorizontalAlignment.Left;
                artist.Margin = new Thickness(style.Size * 1.1, 0, 0, 0);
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
