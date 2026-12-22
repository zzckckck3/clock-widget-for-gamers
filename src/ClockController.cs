using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace ClockWidget
{
    // 시계 창, 트레이 아이콘, 메뉴를 관리
    class ClockController : IDisposable
    {
        const double SnapDistance = 24;     // 가장자리에 붙는 거리

        readonly Application app;
        readonly Settings cfg;
        readonly Window window;
        readonly ScaleTransform scale;
        readonly FrameworkElement root;
        readonly Grid backLayer;
        readonly Border photoLayer, tintLayer;
        readonly TextBlock timeText, dateText, alarmText, watchText, lapText;
        readonly FrameworkElement watchPanel;
        readonly Button watchStart, watchLap, watchReset;
        readonly Thumb grip;
        readonly DispatcherTimer timer = new DispatcherTimer();
        readonly Forms.NotifyIcon tray;
        readonly AlarmManager alarms;
        readonly StyleEditor style;
        readonly Stopwatch watch = new Stopwatch();
        readonly List<TimeSpan> laps = new List<TimeSpan>();
        readonly CultureInfo korean = CultureInfo.GetCultureInfo("ko-KR");

        bool dragging, resizing, exiting;
        double offX, offY;
        int lastMinute = -1;

        public ClockController(Application app)
        {
            this.app = app;
            cfg = Settings.Load();
            AutoStart.Refresh();

            window = Program.LoadWindow("Clock.xaml");
            root = Find<FrameworkElement>("Root");
            backLayer = Find<Grid>("BackLayer");
            photoLayer = Find<Border>("PhotoLayer");
            tintLayer = Find<Border>("TintLayer");
            timeText = Find<TextBlock>("TimeText");
            dateText = Find<TextBlock>("DateText");
            alarmText = Find<TextBlock>("AlarmText");
            watchPanel = Find<FrameworkElement>("WatchPanel");
            watchText = Find<TextBlock>("WatchText");
            watchStart = Find<Button>("WatchStart");
            watchLap = Find<Button>("WatchLap");
            watchReset = Find<Button>("WatchReset");
            lapText = Find<TextBlock>("LapText");
            grip = Find<Thumb>("Grip");

            scale = new ScaleTransform(cfg.Scale, cfg.Scale);
            root.LayoutTransform = scale;
            window.Topmost = cfg.Topmost;
            window.Left = cfg.Left;
            window.Top = cfg.Top;

            alarms = new AlarmManager(cfg);
            alarms.Changed += UpdateAlarmText;
            style = new StyleEditor(cfg, UpdateColors, UpdatePhoto);

            tray = new Forms.NotifyIcon();
            using (Stream s = Program.Resource("app.ico"))
                tray.Icon = new System.Drawing.Icon(s, Forms.SystemInformation.SmallIconSize);
            tray.Text = "시계 위젯";
            DateTime lastClick = DateTime.MinValue;
            tray.MouseUp += delegate(object s, Forms.MouseEventArgs e)
            {
                // 더블클릭해도 한 번만 전환되게 함
                if (e.Button != Forms.MouseButtons.Left ||
                    (DateTime.UtcNow - lastClick).TotalMilliseconds < Forms.SystemInformation.DoubleClickTime) return;
                lastClick = DateTime.UtcNow;
                ToggleClock();
            };
            tray.ContextMenuStrip = new Forms.ContextMenuStrip();
            tray.ContextMenuStrip.Font = new System.Drawing.Font("Malgun Gothic", 9f);
            FillTrayMenu();
            tray.ContextMenuStrip.Opening += delegate { FillTrayMenu(); };

            HookWindow();
            HookStopwatch();

            UpdatePhoto();
            UpdateClock();
            UpdateWatch();
            UpdateWatchVisible();
            UpdateAlarmText();

            timer.Tick += delegate { OnTick(); };
            timer.Start();
            app.SessionEnding += delegate { exiting = true; Save(); };
            tray.Visible = true;
            window.Show();
        }

        T Find<T>(string name) where T : class { return window.FindName(name) as T; }

        // ---------- 메뉴 ----------
        class MenuEntry
        {
            public string Text;
            public Action Run;
            public bool Checkable, Checked;
            public List<MenuEntry> Children;
        }

        static MenuEntry Item(string text, Action run)
        {
            MenuEntry m = new MenuEntry(); m.Text = text; m.Run = run; return m;
        }
        static MenuEntry Check(string text, bool value, Action run)
        {
            MenuEntry m = Item(text, run); m.Checkable = true; m.Checked = value; return m;
        }

        // null은 구분선. 시계 우클릭과 트레이 우클릭이 같은 메뉴를 씀
        List<MenuEntry> BuildMenu()
        {
            MenuEntry size = Item("크기", null);
            size.Children = new List<MenuEntry>();
            foreach (int p in new int[] { 50, 75, 100, 125, 150, 200, 300 })
            {
                double value = p / 100.0;
                size.Children.Add(Item(p + "%", delegate { SetScale(value); }));
            }
            List<MenuEntry> list = new List<MenuEntry>();
            list.Add(Item(window.IsVisible ? "시계 숨기기" : "시계 보이기", ToggleClock));
            list.Add(null);
            list.Add(Item("색상·배경 설정...", style.Show));
            list.Add(Item("알람...", alarms.ShowEditor));
            list.Add(Check("스톱워치", cfg.ShowStopwatch, delegate { cfg.ShowStopwatch = !cfg.ShowStopwatch; UpdateWatchVisible(); }));
            list.Add(size);
            list.Add(null);
            list.Add(Check("항상 위에 표시", cfg.Topmost, delegate { cfg.Topmost = !cfg.Topmost; window.Topmost = cfg.Topmost; }));
            list.Add(Check("24시간제", cfg.Use24, delegate { cfg.Use24 = !cfg.Use24; UpdateClock(); UpdateAlarmText(); alarms.RefreshEditor(); }));
            list.Add(Check("초 표시", cfg.Seconds, delegate { cfg.Seconds = !cfg.Seconds; UpdateClock(); }));
            list.Add(Check("윈도우 시작 시 자동 실행", AutoStart.Enabled, delegate { AutoStart.Enabled = !AutoStart.Enabled; }));
            list.Add(null);
            list.Add(Item("종료", Exit));
            return list;
        }

        void Execute(MenuEntry m)
        {
            // 메뉴가 닫힌 뒤에 실행
            window.Dispatcher.BeginInvoke(new Action(delegate { m.Run(); cfg.Dirty = true; }));
        }

        void FillTrayMenu()
        {
            Forms.ToolStripItemCollection items = tray.ContextMenuStrip.Items;
            items.Clear();
            AddTrayItems(items, BuildMenu());
        }

        void AddTrayItems(Forms.ToolStripItemCollection target, List<MenuEntry> entries)
        {
            foreach (MenuEntry e in entries)
            {
                if (e == null) { target.Add(new Forms.ToolStripSeparator()); continue; }
                MenuEntry entry = e;
                Forms.ToolStripMenuItem t = new Forms.ToolStripMenuItem(entry.Text);
                t.Checked = entry.Checked;
                if (entry.Children != null) AddTrayItems(t.DropDownItems, entry.Children);
                else t.Click += delegate { Execute(entry); };
                target.Add(t);
            }
        }

        void AddWindowItems(ItemsControl target, List<MenuEntry> entries)
        {
            foreach (MenuEntry e in entries)
            {
                if (e == null) { target.Items.Add(new Separator()); continue; }
                MenuEntry entry = e;
                MenuItem t = new MenuItem();
                t.Header = entry.Text;
                t.IsChecked = entry.Checked;
                if (entry.Children != null) AddWindowItems(t, entry.Children);
                else t.Click += delegate { Execute(entry); };
                target.Items.Add(t);
            }
        }

        // ---------- 창 보이기 / 숨기기 / 종료 ----------
        public void ShowClock()
        {
            if (!window.IsVisible) window.Show();
            RestoreAnchor();
            // 다른 창 뒤에 있으면 앞으로 꺼냄
            window.Topmost = true;
            window.Topmost = cfg.Topmost;
        }

        void ToggleClock()
        {
            if (window.IsVisible) window.Hide(); else ShowClock();
        }

        void Exit()
        {
            exiting = true;
            Save();
            app.Shutdown();
        }

        void Save()
        {
            cfg.Left = window.Left;
            cfg.Top = window.Top;
            cfg.Save();
        }

        public void Dispose()
        {
            timer.Stop();
            alarms.StopSound();
            tray.Visible = false;
            tray.Dispose();
        }

        // ---------- 색 / 투명도 / 사진 ----------
        void UpdateColors()
        {
            Brush fg = Program.MakeBrush(cfg.TextColor);
            foreach (TextBlock t in new TextBlock[] { timeText, dateText, alarmText, watchText, lapText }) t.Foreground = fg;
            foreach (Control c in new Control[] { watchStart, watchLap, watchReset, grip }) c.Foreground = fg;
            tintLayer.Background = Program.MakeBrush(cfg.BackColor);
            tintLayer.Opacity = cfg.Photo != "" ? cfg.PhotoTint / 100 : 1;
            backLayer.Opacity = 1 - cfg.Transparency / 100;
        }

        void UpdatePhoto()
        {
            photoLayer.Background = null;
            if (cfg.Photo != "")
            {
                try
                {
                    ImageBrush b = new ImageBrush(StyleEditor.ReadPhoto(Path.Combine(Settings.Folder, cfg.Photo)));
                    b.Stretch = Stretch.UniformToFill;
                    photoLayer.Background = b;
                }
                catch (Exception) { cfg.Photo = ""; }
            }
            UpdateColors();
        }

        // ---------- 이동 / 가장자리 붙이기 / 크기 ----------
        double Dpi
        {
            get
            {
                PresentationSource s = PresentationSource.FromVisual(window);
                return s == null || s.CompositionTarget == null ? 1 : s.CompositionTarget.TransformToDevice.M11;
            }
        }

        Point CursorPoint
        {
            get
            {
                System.Drawing.Point p = Forms.Cursor.Position;
                double d = Dpi;
                return new Point(p.X / d, p.Y / d);
            }
        }

        Rect WorkArea(Point p)
        {
            double d = Dpi;
            System.Drawing.Rectangle r =
                Forms.Screen.FromPoint(new System.Drawing.Point((int)(p.X * d), (int)(p.Y * d))).WorkingArea;
            return new Rect(r.Left / d, r.Top / d, r.Width / d, r.Height / d);
        }

        void MoveWithSnap(double x, double y, Rect area)
        {
            double w = window.ActualWidth, h = window.ActualHeight;
            cfg.AnchorX = ""; cfg.AnchorY = "";
            if (x <= area.Left + SnapDistance) { x = area.Left; cfg.AnchorX = "L"; }
            else if (x + w >= area.Right - SnapDistance) { x = area.Right - w; cfg.AnchorX = "R"; }
            if (y <= area.Top + SnapDistance) { y = area.Top; cfg.AnchorY = "T"; }
            else if (y + h >= area.Bottom - SnapDistance) { y = area.Bottom - h; cfg.AnchorY = "B"; }
            window.Left = x;
            window.Top = y;
        }

        // 붙어 있던 가장자리를 유지하고, 화면 밖으로 나가지 않게 함
        void RestoreAnchor()
        {
            if (dragging || resizing || !window.IsVisible) return;
            double w = window.ActualWidth, h = window.ActualHeight, x = window.Left, y = window.Top;
            Rect a = WorkArea(new Point(x + w / 2, y + h / 2));
            if (cfg.AnchorX == "L") x = a.Left; else if (cfg.AnchorX == "R") x = a.Right - w;
            if (cfg.AnchorY == "T") y = a.Top; else if (cfg.AnchorY == "B") y = a.Bottom - h;
            x = Math.Max(a.Left, Math.Min(x, a.Right - w));
            y = Math.Max(a.Top, Math.Min(y, a.Bottom - h));
            if (x != window.Left) window.Left = x;
            if (y != window.Top) window.Top = y;
        }

        void SetScale(double value)
        {
            value = Math.Min(4, Math.Max(0.4, value));
            scale.ScaleX = value;
            scale.ScaleY = value;
            cfg.Scale = value;
            cfg.Dirty = true;
        }

        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hWnd, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hWnd, int index, int value);
        const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80;

        void HookWindow()
        {
            window.SourceInitialized += delegate
            {
                // 작업 표시줄과 Alt+Tab 목록에 나오지 않게 함
                IntPtr h = new WindowInteropHelper(window).Handle;
                SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | WS_EX_TOOLWINDOW);
            };
            window.Loaded += delegate { RestoreAnchor(); };
            window.SizeChanged += delegate { RestoreAnchor(); };
            window.Closing += delegate(object s, System.ComponentModel.CancelEventArgs e)
            {
                if (!exiting) { e.Cancel = true; window.Dispatcher.BeginInvoke(new Action(window.Hide)); }
            };

            window.MouseLeftButtonDown += delegate
            {
                Point c = CursorPoint;
                offX = c.X - window.Left;
                offY = c.Y - window.Top;
                dragging = window.CaptureMouse();
            };
            window.MouseMove += delegate
            {
                if (!dragging) return;
                Point c = CursorPoint;
                MoveWithSnap(c.X - offX, c.Y - offY, WorkArea(c));
            };
            window.MouseLeftButtonUp += delegate { if (dragging) window.ReleaseMouseCapture(); };
            window.LostMouseCapture += delegate { if (dragging) { dragging = false; cfg.Dirty = true; } };
            window.MouseWheel += delegate(object s, MouseWheelEventArgs e) { SetScale(cfg.Scale + (e.Delta > 0 ? 0.05 : -0.05)); };
            window.MouseEnter += delegate { grip.Opacity = 0.8; };
            window.MouseLeave += delegate { if (!resizing) grip.Opacity = 0; };

            grip.DragStarted += delegate
            {
                Point c = CursorPoint;
                offX = window.Left + window.ActualWidth - c.X;
                offY = window.Top + window.ActualHeight - c.Y;
                resizing = true;
            };
            grip.DragDelta += delegate
            {
                Point c = CursorPoint;
                double w = window.ActualWidth / scale.ScaleX, h = window.ActualHeight / scale.ScaleY;
                SetScale(Math.Max((c.X + offX - window.Left) / w, (c.Y + offY - window.Top) / h));
            };
            grip.DragCompleted += delegate { resizing = false; grip.Opacity = 0; RestoreAnchor(); cfg.Dirty = true; };

            ContextMenu menu = new ContextMenu();
            menu.Items.Add(new Separator());
            root.ContextMenu = menu;
            root.ContextMenuOpening += delegate { menu.Items.Clear(); AddWindowItems(menu, BuildMenu()); };
        }

        // ---------- 스톱워치 ----------
        static string FormatSpan(TimeSpan t)
        {
            string s = string.Format("{0:00}:{1:00}.{2:00}", t.Minutes, t.Seconds, t.Milliseconds / 10);
            return t.TotalHours >= 1 ? (int)t.TotalHours + ":" + s : s;
        }

        void HookStopwatch()
        {
            watchStart.Click += delegate
            {
                if (watch.IsRunning) watch.Stop(); else watch.Start();
                UpdateTimerSpeed(); UpdateWatch();
            };
            watchLap.Click += delegate { if (watch.IsRunning) { laps.Add(watch.Elapsed); UpdateLaps(); } };
            watchReset.Click += delegate { watch.Reset(); laps.Clear(); UpdateTimerSpeed(); UpdateWatch(); UpdateLaps(); };
        }

        void UpdateWatch()
        {
            watchText.Text = FormatSpan(watch.Elapsed);
            watchStart.Content = watch.IsRunning ? "정지" : watch.ElapsedTicks > 0 ? "계속" : "시작";
        }

        void UpdateLaps()
        {
            List<string> lines = new List<string>();
            for (int i = laps.Count - 1; i >= 0 && lines.Count < 5; i--)
            {
                TimeSpan prev = i > 0 ? laps[i - 1] : TimeSpan.Zero;
                lines.Add((i + 1) + ".  +" + FormatSpan(laps[i] - prev) + "   " + FormatSpan(laps[i]));
            }
            lapText.Text = string.Join("\n", lines.ToArray());
            lapText.Visibility = lines.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void UpdateWatchVisible()
        {
            watchPanel.Visibility = cfg.ShowStopwatch ? Visibility.Visible : Visibility.Collapsed;
            UpdateTimerSpeed();
        }

        void UpdateTimerSpeed()
        {
            timer.Interval = TimeSpan.FromMilliseconds(watch.IsRunning && cfg.ShowStopwatch ? 40 : 200);
        }

        // ---------- 갱신 ----------
        void UpdateClock()
        {
            DateTime now = DateTime.Now;
            timeText.Text = cfg.FormatTime(now, cfg.Seconds);
            dateText.Text = now.ToString("yyyy년 M월 d일 ", korean) + Settings.DayNames[(int)now.DayOfWeek] + "요일";
        }

        void UpdateAlarmText()
        {
            string next = alarms.NextText();
            alarmText.Text = next;
            alarmText.Visibility = next != "" ? Visibility.Visible : Visibility.Collapsed;
            tray.Text = next != "" ? "시계 위젯\n" + next : "시계 위젯";
        }

        void OnTick()
        {
            DateTime now = DateTime.Now;
            UpdateClock();
            if (cfg.ShowStopwatch) UpdateWatch();
            alarms.Check(now);
            if (now.Minute != lastMinute) { lastMinute = now.Minute; UpdateAlarmText(); RestoreAnchor(); }
            if (cfg.Dirty && !dragging && !resizing) Save();
        }
    }
}
