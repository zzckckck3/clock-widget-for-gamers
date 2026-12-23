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
        readonly Border hitLayer, photoLayer, tintLayer, edgeLayer;
        readonly DockPanel body;
        readonly OutlinedText ampmText = new OutlinedText(), timeText = new OutlinedText(), dateText = new OutlinedText(),
            dayText = new OutlinedText(), alarmText = new OutlinedText();
        readonly StackPanel datePanel;
        readonly StackPanel clockPanel;
        readonly FrameworkElement amPmHost, timeHost, alarmHost;
        readonly UIElement shortcutGrid, systemGrid;
        readonly TranslateTransform clockOffset = new TranslateTransform();
        readonly Thumb edgeRight, edgeBottom;
        readonly SystemView system;
        readonly FrameworkElement watchPanel;
        readonly StopwatchView stopwatch;
        readonly StopwatchWindow watchWindow;
        readonly Thumb grip;
        readonly DispatcherTimer timer = new DispatcherTimer();
        readonly Forms.NotifyIcon tray;
        readonly AlarmManager alarms;
        readonly StyleEditor style;
        readonly ShortcutManager shortcuts;
        readonly PresetManager presets;
        readonly AnalogClock analog;
        readonly CalendarView calendar;
        readonly DDayView ddayView;
        readonly ChecklistView checklist;
        readonly WeatherView weather;
        readonly MediaView media;
        readonly StackPanel infoPanel = new StackPanel();
        readonly Grid gridLayer = new Grid();       // 자동 배치 격자
        readonly ListEditors lists;
        readonly Hotkeys hotkeys = new Hotkeys();
        readonly Updater updater = new Updater();
        readonly FeatureHooks hooks = new FeatureHooks();

        bool dragging, movingClock, resizing, exiting;
        double offX, offY;
        int lastMinute = -1, presetIndex = -1;
        bool autoHidden, autoTop, updateShown;
        IntPtr lastFullWindow, keepShownOver;   // 마지막으로 위젯을 덮은 전체 화면 창, 사용자가 그 위에 직접 꺼낸 창
        DateTime nextFullCheck = DateTime.MinValue;

        public ClockController(Application app)
        {
            this.app = app;
            cfg = Settings.Load();
            L.English = cfg.Language == "en";
            AutoStart.Refresh();

            window = Program.LoadWindow("Clock.xaml");
            root = Find<FrameworkElement>("Root");
            backLayer = Find<Grid>("BackLayer");
            photoLayer = Find<Border>("PhotoLayer");
            tintLayer = Find<Border>("TintLayer");
            hitLayer = Find<Border>("HitLayer");
            edgeLayer = Find<Border>("EdgeLayer");
            body = Find<DockPanel>("Body");
            Find<Grid>("AmPmHost").Children.Add(ampmText);
            Find<Grid>("TimeHost").Children.Add(timeText);
            clockPanel = Find<StackPanel>("ClockPanel");
            clockPanel.RenderTransform = clockOffset;
            edgeRight = Find<Thumb>("EdgeRight");
            edgeBottom = Find<Thumb>("EdgeBottom");
            datePanel = Find<StackPanel>("DatePanel");
            Find<Grid>("AlarmHost").Children.Add(alarmText);
            watchPanel = Find<FrameworkElement>("WatchPanel");
            stopwatch = new StopwatchView(cfg, (StackPanel)watchPanel, UpdateTimerSpeed);
            // 스톱워치는 시계와 따로 뜨는 작은 창에 둠(구간 기록이 늘어나도 위젯 모양이 그대로)
            ((Panel)watchPanel.Parent).Children.Remove(watchPanel);
            watchPanel.Margin = new Thickness(0);
            watchWindow = new StopwatchWindow(cfg, window, watchPanel, delegate
            {
                cfg.ShowStopwatch = false; cfg.Dirty = true; UpdateWatchVisible(); style.Sync();
            });
            window.IsVisibleChanged += delegate { UpdateWatchVisible(); };
            grip = Find<Thumb>("Grip");
            amPmHost = Find<FrameworkElement>("AmPmHost");
            timeHost = Find<FrameworkElement>("TimeHost");
            alarmHost = Find<FrameworkElement>("AlarmHost");
            shortcutGrid = Find<UIElement>("ShortcutGrid");
            systemGrid = Find<UIElement>("SystemGrid");

            lists = new ListEditors(cfg, delegate { RenderInfo(); });
            analog = new AnalogClock(cfg);
            analog.HorizontalAlignment = HorizontalAlignment.Center;
            calendar = new CalendarView(cfg);
            ddayView = new DDayView(cfg, delegate { lists.ShowDDays(); });
            checklist = new ChecklistView(cfg, delegate { lists.ShowChecklist(); });
            checklist.Changed += delegate { lists.FillChecklist(); };
            weather = new WeatherView(cfg, delegate { style.OpenFeatures(); });
            media = new MediaView(cfg);
            // 달력, D-day 같은 칸을 모아 두는 자리(자동 배치)
            body.Children.Insert(body.Children.IndexOf(clockPanel), infoPanel);
            infoPanel.Visibility = Visibility.Collapsed;
            // 자동 배치 격자가 몸통을 채움. 시계도 격자의 한 영역
            body.Children.Remove(clockPanel);
            body.Children.Add(gridLayer);

            System.ComponentModel.DependencyPropertyDescriptor vis =
                System.ComponentModel.DependencyPropertyDescriptor.FromProperty(UIElement.VisibilityProperty, typeof(UIElement));
            foreach (string key in GridSpec.Keys) vis.AddValueChanged(BlockOf(key), delegate { SyncGridHosts(); });

            scale = new ScaleTransform(cfg.Scale, cfg.Scale);
            root.LayoutTransform = scale;
            window.Topmost = cfg.Topmost;
            window.Left = cfg.Left;
            window.Top = cfg.Top;

            alarms = new AlarmManager(cfg);
            alarms.Changed += UpdateAlarmText;
            shortcuts = new ShortcutManager(cfg, window);
            system = new SystemView(cfg, window);
            hooks.Layout = UpdateMode;
            hooks.EditDDays = lists.ShowDDays;
            hooks.EditChecklist = lists.ShowChecklist;
            hooks.EditShortcuts = delegate { shortcuts.ShowEditor(); };
            hooks.EditAlarms = delegate { alarms.ShowEditor(); };
            hooks.ManagePresets = delegate { presets.ShowEditor(); };
            hooks.SavePreset = delegate { presets.SaveNew(); };
            hooks.ApplyHotkeys = ApplyHotkeys;
            hooks.CheckUpdate = delegate(Action<string> report) { updater.Check(window.Dispatcher, delegate(string f) { OnUpdate(f, false); report(f); }); };
            hooks.WeatherChanged = delegate { weather.Refresh(); };
            style = new StyleEditor(cfg, UpdateColors, UpdatePhoto, UpdateMode, BuildToggles(), system, SetLanguage, hooks);
            presets = new PresetManager(cfg, CaptureState, ApplyPreset);

            tray = new Forms.NotifyIcon();
            using (Stream s = Program.Resource("app.ico"))
                tray.Icon = new System.Drawing.Icon(s, Forms.SystemInformation.SmallIconSize);
            tray.Text = L.T("게이머용 시계 위젯");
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
            tray.BalloonTipClicked += delegate { OpenUpdatePage(); };

            HookWindow();

            UpdatePhoto();
            UpdateMode();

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
            MenuEntry preset = Item(L.T("프리셋"), null);
            preset.Children = new List<MenuEntry>();
            foreach (Preset p in cfg.Presets)
            {
                Preset item = p;
                preset.Children.Add(Item(p.Name.Trim() != "" ? p.Name : "-", delegate { presets.Apply(item); }));
            }
            if (cfg.Presets.Count > 0) preset.Children.Add(null);
            preset.Children.Add(Item(L.T("현재 상태를 새 프리셋으로 저장"), presets.SaveNew));
            preset.Children.Add(Item(L.T("프리셋 관리..."), presets.ShowEditor));

            MenuEntry blocks = Item(L.T("표시할 칸"), null);
            blocks.Children = new List<MenuEntry>();
            blocks.Children.Add(Check(L.T("스톱워치"), cfg.ShowStopwatch, delegate { cfg.ShowStopwatch = !cfg.ShowStopwatch; }));
            blocks.Children.Add(Check(L.T("바로가기 칸"), cfg.ShowShortcuts, delegate { cfg.ShowShortcuts = !cfg.ShowShortcuts; }));
            blocks.Children.Add(Check(L.T("시스템 사용량"), cfg.ShowSystem, delegate { cfg.ShowSystem = !cfg.ShowSystem; }));
            blocks.Children.Add(null);
            blocks.Children.Add(Check(L.T("아날로그 시계"), cfg.ShowAnalog, delegate { cfg.ShowAnalog = !cfg.ShowAnalog; }));
            blocks.Children.Add(Check(L.T("달력"), cfg.ShowCalendar, delegate { cfg.ShowCalendar = !cfg.ShowCalendar; }));
            blocks.Children.Add(Check(L.T("D-day"), cfg.ShowDDay, delegate { cfg.ShowDDay = !cfg.ShowDDay; }));
            blocks.Children.Add(Check(L.T("체크리스트"), cfg.ShowChecklist, delegate { cfg.ShowChecklist = !cfg.ShowChecklist; }));
            blocks.Children.Add(Check(L.T("날씨"), cfg.ShowWeather, delegate { cfg.ShowWeather = !cfg.ShowWeather; }));
            blocks.Children.Add(Check(L.T("재생 중인 곡"), cfg.ShowMedia, delegate { cfg.ShowMedia = !cfg.ShowMedia; }));

            // 우클릭 메뉴는 자주 쓰는 것만. 나머지는 모두 설정 창에 있음
            List<MenuEntry> list = new List<MenuEntry>();
            list.Add(Item(window.IsVisible ? L.T("시계 숨기기") : L.T("시계 보이기"), ToggleClock));
            if (updater.NewVersion != "") list.Add(Item(string.Format(L.T("새 버전 {0} 받기..."), updater.NewVersion), OpenUpdatePage));
            list.Add(null);
            list.Add(Item(L.T("설정..."), style.Show));
            list.Add(blocks);
            list.Add(preset);
            list.Add(null);
            list.Add(Check(L.T("위치 잠금"), cfg.Locked, delegate { cfg.Locked = !cfg.Locked; }));
            list.Add(Check(L.T("항상 위에 표시"), cfg.Topmost, delegate { cfg.Topmost = !cfg.Topmost; }));
            list.Add(null);
            list.Add(Item(L.T("종료"), Exit));
            return list;
        }

        List<Toggle> BuildToggles()
        {
            List<Toggle> t = new List<Toggle>();
            t.Add(new Toggle("시계", "시간", delegate { return cfg.ShowTime; }, delegate(bool v) { cfg.ShowTime = v; }));
            t.Add(new Toggle("시계", "초", delegate { return cfg.Seconds; }, delegate(bool v) { cfg.Seconds = v; }));
            t.Add(new Toggle("시계", "오전/오후 (12시간제)", delegate { return cfg.ShowAmPm; }, delegate(bool v) { cfg.ShowAmPm = v; }));
            t.Add(new Toggle("시계", "날짜", delegate { return cfg.ShowDate; }, delegate(bool v) { cfg.ShowDate = v; }));
            t.Add(new Toggle("시계", "연도", delegate { return cfg.ShowYear; }, delegate(bool v) { cfg.ShowYear = v; }));
            t.Add(new Toggle("시계", "요일", delegate { return cfg.ShowWeekday; }, delegate(bool v) { cfg.ShowWeekday = v; }));
            t.Add(new Toggle("시계", "다음 알람", delegate { return cfg.ShowAlarm; }, delegate(bool v) { cfg.ShowAlarm = v; }));
            t.Add(new Toggle("기능 칸", "스톱워치", delegate { return cfg.ShowStopwatch; }, delegate(bool v) { cfg.ShowStopwatch = v; }));
            t.Add(new Toggle("기능 칸", "시스템 사용량", delegate { return cfg.ShowSystem; }, delegate(bool v) { cfg.ShowSystem = v; }));
            t.Add(new Toggle("기능 칸", "바로가기 칸", delegate { return cfg.ShowShortcuts; }, delegate(bool v) { cfg.ShowShortcuts = v; }));
            t.Add(new Toggle("기능 칸", "바로가기 이름", delegate { return cfg.ShortcutNames; }, delegate(bool v) { cfg.ShortcutNames = v; }));
            t.Add(new Toggle("기능 칸", "바로가기 + 칸", delegate { return cfg.ShortcutAdd; }, delegate(bool v) { cfg.ShortcutAdd = v; }));
            t.Add(new Toggle("기능 칸", "아날로그 시계", delegate { return cfg.ShowAnalog; }, delegate(bool v) { cfg.ShowAnalog = v; }));
            t.Add(new Toggle("기능 칸", "달력", delegate { return cfg.ShowCalendar; }, delegate(bool v) { cfg.ShowCalendar = v; }));
            t.Add(new Toggle("기능 칸", "D-day", delegate { return cfg.ShowDDay; }, delegate(bool v) { cfg.ShowDDay = v; }));
            t.Add(new Toggle("기능 칸", "체크리스트", delegate { return cfg.ShowChecklist; }, delegate(bool v) { cfg.ShowChecklist = v; }));
            t.Add(new Toggle("기능 칸", "날씨", delegate { return cfg.ShowWeather; }, delegate(bool v) { cfg.ShowWeather = v; }));
            t.Add(new Toggle("기능 칸", "재생 중인 곡", delegate { return cfg.ShowMedia; }, delegate(bool v) { cfg.ShowMedia = v; }));
            t.Add(new Toggle("모양", "바탕", delegate { return cfg.ShowBack; }, delegate(bool v) { cfg.ShowBack = v; }));
            t.Add(new Toggle("모양", "바탕 사진", delegate { return cfg.ShowPhoto; }, delegate(bool v) { cfg.ShowPhoto = v; }));
            t.Add(new Toggle("모양", "위젯 테두리", delegate { return cfg.ShowBorder; }, delegate(bool v) { cfg.ShowBorder = v; }));
            t.Add(new Toggle("모양", "글자 테두리", delegate { return cfg.ShowOutline; }, delegate(bool v) { cfg.ShowOutline = v; }));
            t.Add(new Toggle("동작", "가장자리에 붙기", delegate { return cfg.Snap; }, SetSnap));
            t.Add(new Toggle("동작", "위치 잠금", delegate { return cfg.Locked; }, delegate(bool v) { cfg.Locked = v; }));
            t.Add(new Toggle("동작", "항상 위에 표시", delegate { return cfg.Topmost; }, delegate(bool v) { cfg.Topmost = v; }));
            t.Add(new Toggle("동작", "휠로 크기 조절", delegate { return cfg.WheelZoom; }, delegate(bool v) { cfg.WheelZoom = v; }));
            t.Add(new Toggle("동작", "끌어서 크기 조절", delegate { return cfg.ResizeHandle; }, delegate(bool v) { cfg.ResizeHandle = v; }));
            t.Add(new Toggle("동작", "세로 모드", delegate { return cfg.Vertical; }, delegate(bool v) { cfg.Vertical = v; }));
            t.Add(new Toggle("동작", "24시간제", delegate { return cfg.Use24; }, delegate(bool v) { cfg.Use24 = v; }));
            t.Add(new Toggle("동작", "시작 시 자동 실행", delegate { return AutoStart.Enabled; }, delegate(bool v) { AutoStart.Enabled = v; }));
            t.Add(new Toggle("시스템", "CPU 사용량", delegate { return cfg.SysCpu; }, delegate(bool v) { cfg.SysCpu = v; }));
            t.Add(new Toggle("시스템", "CPU 전력", delegate { return cfg.SysCpuPower; }, delegate(bool v) { cfg.SysCpuPower = v; }));
            t.Add(new Toggle("시스템", "RAM 사용량", delegate { return cfg.SysRam; }, delegate(bool v) { cfg.SysRam = v; }));
            t.Add(new Toggle("시스템", "GPU 사용량", delegate { return cfg.SysGpu; }, delegate(bool v) { cfg.SysGpu = v; }));
            t.Add(new Toggle("시스템", "GPU 온도", delegate { return cfg.SysGpuTemp; }, delegate(bool v) { cfg.SysGpuTemp = v; }));
            t.Add(new Toggle("시스템", "GPU 전력", delegate { return cfg.SysGpuPower; }, delegate(bool v) { cfg.SysGpuPower = v; }));
            t.Add(new Toggle("시스템", "PC 온도", delegate { return cfg.SysPcTemp; }, delegate(bool v) { cfg.SysPcTemp = v; }));
            t.Add(new Toggle("시스템", "VRAM 사용량", delegate { return cfg.SysVram; }, delegate(bool v) { cfg.SysVram = v; }));
            t.Add(new Toggle("시스템", "네트워크 속도", delegate { return cfg.SysNet; }, delegate(bool v) { cfg.SysNet = v; }));
            t.Add(new Toggle("시스템", "막대 표시", delegate { return cfg.SysBars; }, delegate(bool v) { cfg.SysBars = v; }));
            return t;
        }

        void SetLanguage(string language)
        {
            cfg.Language = language;
            L.English = language == "en";
            window.Title = L.T("게이머용 시계 위젯");
            UpdateMode();
            style.Reload();
            shortcuts.ReloadEditor();
            alarms.ReloadEditor();
            presets.ReloadEditor();
            lists.ReloadEditors();
            cfg.Dirty = true;
        }

        // ---------- 배치 ----------
        // 시계 칸을 다시 채우고 격자에 블록을 놓음
        void ApplyLayout()
        {
            clockPanel.Children.Clear();
            foreach (UIElement e in new UIElement[] { analog, amPmHost, timeHost, alarmHost }) clockPanel.Children.Add(e);
            ApplyGrid();
        }

        FrameworkElement BlockOf(string key)
        {
            switch (key)
            {
                case "Clock": return clockPanel;
                case "System": return (FrameworkElement)systemGrid;
                case "Shortcuts": return (FrameworkElement)shortcutGrid;
                case "Calendar": return calendar.Root;
                case "DDay": return ddayView.Root;
                case "Checklist": return checklist.Root;
                case "Weather": return weather.Root;
                case "Media": return media.Root;
            }
            return null;
        }

        // 격자를 설정대로 다시 만듦. 켜져 있는데 자리가 없는 블록은 빈 칸에 넣고 저장
        HashSet<string> gridShown;     // 지난번 배치 때 켜져 있던 블록

        void ApplyGrid()
        {
            GridSpec spec = GridSpec.Parse(cfg.GridAreas);
            bool fresh = spec == null;
            if (fresh) spec = GridSpec.FromDocks(cfg);
            // 빈 칸에 저절로 넣는 건 새로 켠 블록뿐. 사용자가 비운 블록은 다시 놓을 때까지 그대로 둠
            HashSet<string> nowShown = new HashSet<string>();
            foreach (string k in GridSpec.Keys) if (GridSpec.Shown(cfg, k)) nowShown.Add(k);
            HashSet<string> before = gridShown;
            spec.PlaceMissing(delegate(string k) { return nowShown.Contains(k) && (fresh || (before != null && !before.Contains(k))); }, cfg.Vertical);
            gridShown = nowShown;
            string text = spec.ToString();
            if (text != cfg.GridAreas) { cfg.GridAreas = text; cfg.Dirty = true; }

            double gap = Math.Max(0, cfg.GridGap);
            gridLayer.Margin = new Thickness(-gap / 2);     // 바깥쪽에는 간격을 두지 않음
            foreach (UIElement host in gridLayer.Children) ((Grid)host).Children.Clear();
            gridLayer.Children.Clear();
            gridLayer.RowDefinitions.Clear();
            gridLayer.ColumnDefinitions.Clear();
            for (int r = 0; r < spec.Rows; r++) gridLayer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int c = 0; c < spec.Cols; c++) gridLayer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            foreach (string key in GridSpec.Keys)
            {
                FrameworkElement e = BlockOf(key);
                Panel parent = e.Parent as Panel;
                if (parent != null) parent.Children.Remove(e);
                GridArea a = spec.Find(key);
                if (a == null) continue;            // 자리가 없으면(꺼진 블록) 화면에서 뺌
                Grid host = new Grid();
                host.Margin = new Thickness(gap / 2);
                // 테두리·배경은 블록에 꼭 맞게(안쪽 여백 그대로) 감쌈. 영역 너비를 채우는 곡 칸만 영역 전체를 감쌈
                bool fills = key == "Media";
                host.VerticalAlignment = a.Box && fills ? VerticalAlignment.Stretch : VerticalAlignment.Center;
                host.HorizontalAlignment = fills ? HorizontalAlignment.Stretch
                    : (HorizontalAlignment)Enum.Parse(typeof(HorizontalAlignment), a.Align);
                Grid.SetRow(host, a.Row); Grid.SetColumn(host, a.Col);
                Grid.SetRowSpan(host, a.RowSpan); Grid.SetColumnSpan(host, a.ColSpan);
                e.HorizontalAlignment = (HorizontalAlignment)Enum.Parse(typeof(HorizontalAlignment), a.Align);
                if (key == "Media") { media.Align = a.Align; e.HorizontalAlignment = HorizontalAlignment.Stretch; }   // 곡 칸은 영역 너비를 채움
                e.VerticalAlignment = VerticalAlignment.Center;
                e.Margin = new Thickness(0);
                Panel holder = host;
                if (a.Box)
                {
                    // 상자를 블록 뒤에 깔고, 블록은 테두리+안쪽 여백만큼 안으로 들임
                    Border box = new Border();
                    box.Tag = BoxTag;
                    box.IsHitTestVisible = false;
                    box.Background = AlphaBrush(a.BoxColor, a.BoxOpacity);
                    box.BorderBrush = AlphaBrush(a.BorderColor, a.BorderOpacity);
                    box.BorderThickness = new Thickness(a.BorderWidth);
                    box.CornerRadius = new CornerRadius(a.Radius);
                    host.Children.Add(box);
                    // 블록은 다시 그릴 때 자기 Margin을 바꾸므로, 여백은 블록을 담는 칸에 둠
                    Grid pad = new Grid();
                    pad.Tag = PadTag;
                    pad.Margin = new Thickness(a.BorderWidth + a.Padding, a.BorderWidth + a.PaddingY, a.BorderWidth + a.Padding, a.BorderWidth + a.PaddingY);
                    host.Children.Add(pad);
                    holder = pad;
                }
                holder.Children.Add(e);
                gridLayer.Children.Add(host);
            }
            SyncGridHosts();
        }

        const string BoxTag = "GridBox", PadTag = "GridPad";

        static Brush AlphaBrush(string hex, int opacity)
        {
            Color c = (Color)ColorConverter.ConvertFromString(hex);
            c.A = (byte)Math.Round(Math.Max(0, Math.Min(100, opacity)) * 2.55);
            SolidColorBrush b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        // 블록이 숨으면 그 칸의 간격도 없앰
        void SyncGridHosts()
        {
            foreach (UIElement h in gridLayer.Children)
            {
                Grid host = (Grid)h;
                bool any = false;
                foreach (UIElement e in host.Children)
                {
                    object tag = ((FrameworkElement)e).Tag;
                    if (BoxTag.Equals(tag)) continue;       // 상자만 남으면 숨김
                    if (PadTag.Equals(tag)) { foreach (UIElement b in ((Panel)e).Children) if (b.Visibility == Visibility.Visible) any = true; }
                    else if (e.Visibility == Visibility.Visible) any = true;
                }
                host.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        UIElement[] InfoRoots { get { return new UIElement[] { calendar.Root, ddayView.Root, checklist.Root, weather.Root, media.Root }; } }

        // 달력, D-day, 체크리스트, 날씨, 곡 칸을 다시 그림
        void RenderInfo()
        {
            calendar.Render();
            ddayView.Render();
            checklist.Render();
            weather.Render();
            media.Render();
            foreach (UIElement e in InfoRoots) ((FrameworkElement)e).VerticalAlignment = VerticalAlignment.Center;
            SyncGridHosts();
        }

        // ---------- 프리셋 ----------
        Dictionary<string, object> CaptureState()
        {
            cfg.Left = window.Left;
            cfg.Top = window.Top;
            return cfg.Snapshot();
        }

        void ApplyPreset(Preset p)
        {
            Dictionary<string, object> before = CaptureState();
            cfg.ApplySnapshot(p.Data);
            window.Left = cfg.Left;
            window.Top = cfg.Top;
            UpdatePhoto();
            UpdateMode();
            style.Sync();
            watchWindow.Replace();  // 떠 있는 스톱워치 창도 프리셋의 자리로 옮김
            weather.Refresh();      // 프리셋마다 날씨 지역이 다를 수 있음
            cfg.DeleteUnusedFiles(before);     // 어느 프리셋에도 저장하지 않은 사진 등은 정리
            cfg.Dirty = true;
        }

        void SetSnap(bool value)
        {
            cfg.Snap = value;
            if (!value) { cfg.AnchorX = ""; cfg.AnchorY = ""; }
        }

        void Execute(MenuEntry m)
        {
            // 메뉴가 닫힌 뒤에 실행
            window.Dispatcher.BeginInvoke(new Action(delegate { m.Run(); if (m.Checkable) { UpdateMode(); style.Sync(); } cfg.Dirty = true; }));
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
                // &는 단축키 표시로 쓰이므로 그대로 보이게 바꿈
                Forms.ToolStripMenuItem t = new Forms.ToolStripMenuItem(entry.Text.Replace("&", "&&"));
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
                t.Header = entry.Text.Replace("_", "__");   // _는 단축키 표시로 쓰임
                t.IsChecked = entry.Checked;
                if (entry.Children != null) AddWindowItems(t, entry.Children);
                else t.Click += delegate { Execute(entry); };
                target.Items.Add(t);
            }
        }

        // ---------- 창 보이기 / 숨기기 / 종료 ----------
        public void ShowClock()
        {
            autoHidden = false;
            // 전체 화면 프로그램 위에서 직접 꺼냈으면, 앞쪽 창이 바뀔 때까지 다시 숨기지 않음
            keepShownOver = lastFullWindow;
            if (!window.IsVisible) window.Show();
            RestoreAnchor();
            // 다른 창 뒤에 있으면 앞으로 꺼냄
            window.Topmost = true;
            window.Topmost = cfg.Topmost;
        }

        void ToggleClock()
        {
            autoHidden = false;
            if (window.IsVisible) { keepShownOver = IntPtr.Zero; window.Hide(); } else ShowClock();
        }

        // ---------- 단축키 / 전체 화면 / 새 버전 ----------
        List<string> ApplyHotkeys()
        {
            List<KeyValuePair<string, Action>> keys = new List<KeyValuePair<string, Action>>();
            keys.Add(new KeyValuePair<string, Action>(cfg.HotkeyToggle, ToggleClock));
            keys.Add(new KeyValuePair<string, Action>(cfg.HotkeySettings, style.Show));
            keys.Add(new KeyValuePair<string, Action>(cfg.HotkeyStopwatch, delegate
            {
                if (!cfg.ShowStopwatch) { cfg.ShowStopwatch = true; cfg.Dirty = true; UpdateMode(); style.Sync(); }
                stopwatch.Toggle();
            }));
            keys.Add(new KeyValuePair<string, Action>(cfg.HotkeyPreset, delegate
            {
                if (cfg.Presets.Count == 0) return;
                presetIndex = (presetIndex + 1) % cfg.Presets.Count;
                presets.Apply(cfg.Presets[presetIndex]);
            }));
            return hotkeys.Register(keys);
        }

        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);

        // 전체 화면 프로그램이 위젯과 같은 모니터를 채우면 숨기거나 맨 위로 올림
        void CheckFullscreen()
        {
            IntPtr own = new WindowInteropHelper(window).Handle;
            if (own == IntPtr.Zero) return;
            IntPtr fg = Fullscreen.Foreground;
            IntPtr cover = cfg.FullscreenMode != "None" ? Fullscreen.Covering(own) : IntPtr.Zero;
            // 작업 표시줄(트레이를 누를 때)이나 위젯 자신, 스톱워치 창이 잠깐 앞에 온 것은 앞쪽 창이 바뀐 것으로 보지 않음
            bool passing = fg == IntPtr.Zero || fg == own || fg == watchWindow.Handle || Fullscreen.IsTaskbar(fg);
            if (!passing)
            {
                lastFullWindow = cover;
                if (keepShownOver != IntPtr.Zero && fg != keepShownOver) keepShownOver = IntPtr.Zero;
            }
            bool full = cover != IntPtr.Zero;
            bool hide = full && cfg.FullscreenMode == "Hide" && cover != keepShownOver;
            if (hide && window.IsVisible) { autoHidden = true; window.Hide(); }
            else if (autoHidden && !hide) { autoHidden = false; window.Show(); RestoreAnchor(); }
            bool top = full && cfg.FullscreenMode == "Top" && window.IsVisible;
            // 맨 위 창들 사이에서도 앞으로 오게 다시 올림(창을 활성화하지는 않음)
            if (top) SetWindowPos(own, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
            else if (autoTop) { window.Topmost = !cfg.Topmost; window.Topmost = cfg.Topmost; }
            autoTop = top;
        }

        void OnUpdate(string found, bool automatic)
        {
            if (string.IsNullOrEmpty(found) || (automatic && updateShown)) return;
            updateShown = true;
            if (automatic)
                tray.ShowBalloonTip(8000, L.T("게이머용 시계 위젯 새 버전"),
                    string.Format(L.T("{0} 버전이 나왔습니다. 눌러서 받는 페이지를 엽니다."), found), Forms.ToolTipIcon.Info);
        }

        void OpenUpdatePage()
        {
            try { Process.Start(Updater.Page); } catch (Exception) { }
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
            watchWindow.Close();
            alarms.StopSound();
            tray.Visible = false;
            tray.Dispose();
        }

        // ---------- 색 / 투명도 / 사진 ----------
        void UpdateColors()
        {
            Brush fg = Program.MakeBrush(cfg.TextColor);
            grip.Foreground = fg;
            UpdateTexts();
            bool photo = cfg.Photo != "" && cfg.ShowPhoto;
            photoLayer.Visibility = photo ? Visibility.Visible : Visibility.Hidden;
            tintLayer.Background = Program.MakeBrush(cfg.BackColor);
            tintLayer.Opacity = photo ? cfg.PhotoTint / 100 : 1;
            backLayer.Opacity = cfg.ShowBack ? 1 - cfg.Transparency / 100 : 0;
            system.Render(window.IsVisible);
            shortcuts.UpdateColor();
            UpdateBorder();
        }

        // 글자 종류별 글꼴, 크기, 색, 테두리, 위치
        void UpdateTexts()
        {
            bool v = cfg.Vertical;
            timeText.Apply(cfg, "Time", 1, v);
            ampmText.Apply(cfg, "Time", 0.32, false);
            dateText.Apply(cfg, "Date", 1, false);
            dayText.Apply(cfg, "Day", 1, false);
            alarmText.Apply(cfg, "Alarm", 1, false);
            stopwatch.Apply();
            stopwatch.AlignCents();
            alarmText.Opacity = cfg.Styles["Alarm"].Color == "" ? 0.85 : 1;
            Shift(timeText, "Time"); Shift(ampmText, "Time"); Shift(dateText, "Date"); Shift(dayText, "Day");
            Shift(alarmText, "Alarm"); Shift(analog, "Analog");
            analog.Margin = new Thickness(0, 0, 0, 8);
            analog.Refresh();
            RenderInfo();
        }

        void Shift(FrameworkElement e, string kind)
        {
            TextStyle s = cfg.Styles[kind];
            e.RenderTransform = new TranslateTransform(s.OffsetX, s.OffsetY);
        }

        // 날짜와 요일을 놓는 순서와 방향
        void ArrangeDate()
        {
            string place = cfg.DayPlace;
            bool before = place == "Left" || place == "Above";
            bool stacked = cfg.Vertical || place == "Above" || place == "Below";
            datePanel.Orientation = stacked ? Orientation.Vertical : Orientation.Horizontal;
            datePanel.Children.Clear();
            datePanel.Children.Add(before ? dayText : dateText);
            datePanel.Children.Add(before ? dateText : dayText);
            foreach (OutlinedText t in datePanel.Children)
            {
                t.HorizontalAlignment = HorizontalAlignment.Center;
                t.VerticalAlignment = VerticalAlignment.Center;
                t.Margin = new Thickness(0);
            }
            if (!stacked)
            {
                double gap = Math.Max(3, Math.Min(cfg.Styles["Date"].Size, cfg.Styles["Day"].Size) * 0.35);
                (before ? dayText : dateText).Margin = new Thickness(0, 0, cfg.ShowDate && cfg.ShowWeekday ? gap : 0, 0);
            }
            clockPanel.Children.Remove(datePanel);
            int at = clockPanel.Children.IndexOf(amPmHost);
            clockPanel.Children.Insert(cfg.DatePlace == "Above" ? at : at + 2, datePanel);
        }

        void UpdateBorder()
        {
            double r = cfg.CornerRadius, t = cfg.ShowBorder ? cfg.BorderWidth : 0;
            hitLayer.CornerRadius = photoLayer.CornerRadius = tintLayer.CornerRadius = Corners(r);
            // WPF는 테두리 두께의 절반만큼 바깥쪽을 더 둥글게 그리므로 바탕과 맞춤
            edgeLayer.CornerRadius = Corners(Math.Max(0, r - t / 2));
            edgeLayer.BorderThickness = new Thickness(t);
            edgeLayer.BorderBrush = Program.MakeBrush(cfg.BorderColor);
            edgeLayer.Opacity = 1 - cfg.BorderTransparency / 100;
            body.Margin = cfg.Vertical ? new Thickness(18 + t, 12 + t, 18 + t, 16 + t) : new Thickness(28 + t, 14 + t, 28 + t, 18 + t);
            watchWindow.Style();
        }

        CornerRadius Corners(double r)
        {
            return new CornerRadius((cfg.Corners & 1) != 0 ? r : 0, (cfg.Corners & 2) != 0 ? r : 0,
                                    (cfg.Corners & 4) != 0 ? r : 0, (cfg.Corners & 8) != 0 ? r : 0);
        }

        // 가로 / 세로 모드 전환
        void UpdateMode()
        {
            bool v = cfg.Vertical;
            ApplyLayout();
            ArrangeDate();
            // 위젯이 내용보다 클 때 격자 전체를 어디에 둘지
            gridLayer.HorizontalAlignment = (HorizontalAlignment)Enum.Parse(typeof(HorizontalAlignment), cfg.AlignX);
            gridLayer.VerticalAlignment = (VerticalAlignment)Enum.Parse(typeof(VerticalAlignment), cfg.AlignY);
            clockOffset.X = cfg.OffsetX;
            clockOffset.Y = cfg.OffsetY;
            root.MinWidth = cfg.MinWidth;
            root.MinHeight = cfg.MinHeight;
            scale.ScaleX = scale.ScaleY = cfg.Scale;
            window.Topmost = cfg.Topmost;
            grip.Visibility = edgeRight.Visibility = edgeBottom.Visibility =
                cfg.ResizeHandle && !cfg.Locked ? Visibility.Visible : Visibility.Collapsed;
            UpdateWatchVisible();
            UpdateColors();
            UpdateClock();
            UpdateAlarmText();
            shortcuts.Render();
            shortcuts.RefreshEditor();
            alarms.RefreshEditor();
            RestoreAnchor();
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
            if (!cfg.Snap) { window.Left = x; window.Top = y; return; }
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
            // 붙기를 끄면 화면 밖으로 일부 내보낼 수 있되, 다시 잡을 수 있게 조금은 남김
            double outX = cfg.Snap ? 0 : Math.Max(0, w - 40), outY = cfg.Snap ? 0 : Math.Max(0, h - 40);
            x = Math.Max(a.Left - outX, Math.Min(x, a.Right - w + outX));
            y = Math.Max(a.Top - outY, Math.Min(y, a.Bottom - h + outY));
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
            if (!resizing) style.Sync();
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
                hotkeys.TimeChanged = delegate { window.Dispatcher.BeginInvoke(new Action(OnTimeChanged)); };
                hotkeys.Attach(window);
                ApplyHotkeys();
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
                movingClock = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
                if (movingClock)
                {
                    offX = c.X - cfg.OffsetX * cfg.Scale;
                    offY = c.Y - cfg.OffsetY * cfg.Scale;
                    dragging = window.CaptureMouse();
                    return;
                }
                if (cfg.Locked) return;
                offX = c.X - window.Left;
                offY = c.Y - window.Top;
                dragging = window.CaptureMouse();
            };
            window.MouseMove += delegate
            {
                if (!dragging) return;
                Point c = CursorPoint;
                if (movingClock)
                {
                    clockOffset.X = cfg.OffsetX = Math.Round(Math.Max(-300, Math.Min(300, (c.X - offX) / cfg.Scale)));
                    clockOffset.Y = cfg.OffsetY = Math.Round(Math.Max(-300, Math.Min(300, (c.Y - offY) / cfg.Scale)));
                    return;
                }
                MoveWithSnap(c.X - offX, c.Y - offY, WorkArea(c));
            };
            window.MouseLeftButtonUp += delegate { if (dragging) window.ReleaseMouseCapture(); };
            window.LostMouseCapture += delegate { if (dragging) { dragging = false; cfg.Dirty = true; style.Sync(); } };
            window.MouseWheel += delegate(object s, MouseWheelEventArgs e) { if (cfg.WheelZoom && !cfg.Locked) SetScale(cfg.Scale + (e.Delta > 0 ? 0.05 : -0.05)); };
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
            grip.DragCompleted += delegate { EndResize(); };

            // 오른쪽, 아래쪽 가장자리를 끌어 좌우, 상하 크기만 조절
            edgeRight.DragStarted += delegate { offX = window.Left + window.ActualWidth - CursorPoint.X; resizing = true; };
            edgeRight.DragDelta += delegate
            {
                root.MinWidth = cfg.MinWidth = Math.Round(Math.Max(0, Math.Min(1200, (CursorPoint.X + offX - window.Left) / cfg.Scale)));
            };
            edgeRight.DragCompleted += delegate { EndResize(); };
            edgeBottom.DragStarted += delegate { offY = window.Top + window.ActualHeight - CursorPoint.Y; resizing = true; };
            edgeBottom.DragDelta += delegate
            {
                root.MinHeight = cfg.MinHeight = Math.Round(Math.Max(0, Math.Min(900, (CursorPoint.Y + offY - window.Top) / cfg.Scale)));
            };
            edgeBottom.DragCompleted += delegate { EndResize(); };

            ContextMenu menu = new ContextMenu();
            menu.Items.Add(new Separator());
            root.ContextMenu = menu;
            root.ContextMenuOpening += delegate { menu.Items.Clear(); AddWindowItems(menu, BuildMenu()); };
        }

        void EndResize()
        {
            resizing = false;
            grip.Opacity = 0;
            RestoreAnchor();
            cfg.Dirty = true;
            style.Sync();
        }

        // ---------- 스톱워치 ----------
        void UpdateWatchVisible()
        {
            watchPanel.Visibility = Visibility.Visible;
            watchWindow.Style();
            watchWindow.Sync(window.IsVisible);
            UpdateTimerSpeed();
        }

        void UpdateTimerSpeed()
        {
            timer.Interval = TimeSpan.FromMilliseconds(stopwatch != null && stopwatch.Running && cfg.ShowStopwatch ? 40 : 200);
        }

        // ---------- 갱신 ----------
        void UpdateClock()
        {
            DateTime now = DateTime.Now;
            bool v = cfg.Vertical, ampm = cfg.ShowAmPm && !cfg.Use24;
            string gap = v ? "\n" : ":";
            string time = now.ToString(cfg.Use24 ? "HH" : "%h", CultureInfo.InvariantCulture)
                + gap + now.ToString("mm", CultureInfo.InvariantCulture)
                + (cfg.Seconds ? gap + now.ToString("ss", CultureInfo.InvariantCulture) : "");
            timeText.Text = ampm && !v ? Settings.WithAmPm(now, time) : time;
            timeText.Visibility = cfg.ShowTime ? Visibility.Visible : Visibility.Collapsed;
            analog.Visibility = cfg.ShowAnalog ? Visibility.Visible : Visibility.Collapsed;
            analog.SetTime(now);
            ampmText.Text = Settings.AmPm(now);
            ampmText.Visibility = cfg.ShowTime && v && ampm ? Visibility.Visible : Visibility.Collapsed;

            dateText.Text = DateString(now);
            dateText.Visibility = cfg.ShowDate ? Visibility.Visible : Visibility.Collapsed;
            dayText.Text = DayString(now);
            dayText.Visibility = cfg.ShowWeekday ? Visibility.Visible : Visibility.Collapsed;
        }

        string DateString(DateTime t)
        {
            bool y = cfg.ShowYear;
            string format;
            switch (cfg.DateFormat)
            {
                case "Dot": format = y ? "yyyy'.'MM'.'dd" : "MM'.'dd"; break;
                case "Dash": format = y ? "yyyy'-'MM'-'dd" : "MM'-'dd"; break;
                case "Slash": format = y ? "yyyy'/'MM'/'dd" : "MM'/'dd"; break;
                case "English": format = y ? "MMM d', 'yyyy" : "MMM d"; break;
                default:
                    if (L.English)
                        return t.ToString("MMMM d", CultureInfo.InvariantCulture) + (y ? (cfg.Vertical ? "\n" : ", ") + t.Year : "");
                    return (y ? t.Year + "년" + (cfg.Vertical ? "\n" : " ") : "") + t.Month + "월 " + t.Day + "일";
            }
            return t.ToString(format, CultureInfo.InvariantCulture);
        }

        string DayString(DateTime t)
        {
            string name = L.Day((int)t.DayOfWeek, false);
            switch (cfg.DayFormat)
            {
                case "Short": return name;
                case "Paren": return "(" + name + ")";
                case "English": return t.ToString("ddd", CultureInfo.InvariantCulture);
                case "EnglishFull": return t.ToString("dddd", CultureInfo.InvariantCulture);
                default: return L.Day((int)t.DayOfWeek, true);
            }
        }

        void UpdateAlarmText()
        {
            string next = alarms.NextText();
            alarmText.Text = cfg.Vertical ? next.Replace("  ", "\n") : next;
            alarmText.Visibility = next != "" && cfg.ShowAlarm ? Visibility.Visible : Visibility.Collapsed;
            tray.Text = next != "" ? L.T("게이머용 시계 위젯") + "\n" + next : L.T("게이머용 시계 위젯");
        }

        // 윈도우 시각이나 시간대가 바뀌면 .NET이 기억해 둔 시간대를 버리고 시각에 딸린 표시를 모두 다시 계산
        public void OnTimeChanged()
        {
            TimeZoneInfo.ClearCachedData();
            CultureInfo.CurrentCulture.ClearCachedData();
            DateTime now = DateTime.Now;
            lastMinute = now.Minute;
            nextFullCheck = DateTime.MinValue;      // 시각이 뒤로 가도 전체 화면 확인이 멈추지 않게
            if (updater.NextCheck > now.AddHours(12)) updater.NextCheck = now.AddHours(12);
            UpdateClock();
            calendar.Tick(now);
            ddayView.Tick(now);
            checklist.Tick(now);
            alarms.TimeChanged();
            UpdateAlarmText();
            SyncGridHosts();
        }

        void OnTick()
        {
            DateTime now = DateTime.Now;
            UpdateClock();
            if (cfg.ShowStopwatch) stopwatch.Update();
            alarms.Check(now);
            if (now.Minute != lastMinute) { lastMinute = now.Minute; UpdateAlarmText(); RestoreAnchor(); calendar.Tick(now); ddayView.Tick(now); checklist.Tick(now); }
            bool visible = window.IsVisible;
            weather.Tick(now, visible);
            media.Active = visible && cfg.ShowMedia;
            if (now >= nextFullCheck) { nextFullCheck = now.AddSeconds(1); CheckFullscreen(); }
            if (cfg.CheckUpdates && now >= updater.NextCheck) updater.Check(window.Dispatcher, delegate(string f) { OnUpdate(f, true); });
            if (cfg.Dirty && !dragging && !resizing) Save();
        }
    }
}
