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
        readonly StackPanel watchButtons;
        readonly OutlinedText ampmText = new OutlinedText(), timeText = new OutlinedText(), dateText = new OutlinedText(),
            dayText = new OutlinedText(), alarmText = new OutlinedText(), watchText = new OutlinedText(), lapText = new OutlinedText();
        readonly StackPanel datePanel;
        readonly StackPanel clockPanel;
        readonly FrameworkElement amPmHost, timeHost, alarmHost;
        readonly UIElement shortcutGrid, systemGrid;
        readonly FreePanel freeLayer = new FreePanel();
        readonly FreeLayout free;
        readonly TranslateTransform clockOffset = new TranslateTransform();
        readonly Thumb edgeRight, edgeBottom;
        readonly SystemView system;
        readonly FrameworkElement watchPanel;
        readonly Button watchStart, watchLap, watchReset;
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
        readonly ListEditors lists;
        readonly Hotkeys hotkeys = new Hotkeys();
        readonly Updater updater = new Updater();
        readonly FeatureHooks hooks = new FeatureHooks();
        readonly LayoutPanel layoutPanel;
        readonly Stopwatch watch = new Stopwatch();
        readonly List<TimeSpan> laps = new List<TimeSpan>();

        bool dragging, movingClock, resizing, exiting;
        double offX, offY;
        int lastMinute = -1, presetIndex = -1;
        bool autoHidden, autoTop, updateShown;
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
            watchButtons = Find<StackPanel>("WatchButtons");
            Find<Grid>("AmPmHost").Children.Add(ampmText);
            Find<Grid>("TimeHost").Children.Add(timeText);
            clockPanel = Find<StackPanel>("ClockPanel");
            clockPanel.RenderTransform = clockOffset;
            edgeRight = Find<Thumb>("EdgeRight");
            edgeBottom = Find<Thumb>("EdgeBottom");
            datePanel = Find<StackPanel>("DatePanel");
            Find<Grid>("AlarmHost").Children.Add(alarmText);
            Find<Grid>("WatchHost").Children.Add(watchText);
            Find<Grid>("LapHost").Children.Add(lapText);
            watchPanel = Find<FrameworkElement>("WatchPanel");
            watchStart = Find<Button>("WatchStart");
            watchLap = Find<Button>("WatchLap");
            watchReset = Find<Button>("WatchReset");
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

            // 자유 배치용 판. 자동 배치에서는 숨겨 둠
            freeLayer.Visibility = Visibility.Collapsed;
            body.Children.Insert(body.Children.IndexOf(clockPanel), freeLayer);
            free = new FreeLayout(cfg, freeLayer, delegate { return CursorPoint; });
            free.Add("Time", amPmHost, timeHost);
            free.Add("Date", dateText);
            free.Add("Day", dayText);
            free.Add("Alarm", alarmHost);
            free.Add("Watch", watchPanel);
            free.Add("System", (FrameworkElement)systemGrid);
            free.Add("Shortcuts", (FrameworkElement)shortcutGrid);
            free.Add("Analog", analog);
            free.Add("Calendar", calendar.Root);
            free.Add("DDay", ddayView.Root);
            free.Add("Checklist", checklist.Root);
            free.Add("Weather", weather.Root);
            free.Add("Media", media.Root);
            free.Moved += delegate { RestoreAnchor(); };
            // 빈 곳을 없애느라 블록이 당겨진 만큼 창을 옮겨 화면에서는 제자리에 있게 함
            free.Shifted += delegate(Vector v)
            {
                if (cfg.AnchorX == "") window.Left += v.X * cfg.Scale;
                if (cfg.AnchorY == "") window.Top += v.Y * cfg.Scale;
            };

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
            hooks.ApplyHotkeys = ApplyHotkeys;
            hooks.CheckUpdate = delegate(Action<string> report) { updater.Check(window.Dispatcher, delegate(string f) { OnUpdate(f, false); report(f); }); };
            hooks.WeatherChanged = delegate { weather.Refresh(); };
            style = new StyleEditor(cfg, UpdateColors, UpdatePhoto, UpdateMode, BuildToggles(), system, SetLanguage, hooks);
            presets = new PresetManager(cfg, CaptureState, ApplyPreset);
            layoutPanel = new LayoutPanel(cfg, free.IsShown, delegate { UpdateMode(); style.Sync(); }, EndLayoutEdit);

            tray = new Forms.NotifyIcon();
            using (Stream s = Program.Resource("app.ico"))
                tray.Icon = new System.Drawing.Icon(s, Forms.SystemInformation.SmallIconSize);
            tray.Text = L.T("시계 위젯");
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
            HookStopwatch();

            UpdatePhoto();
            UpdateWatch();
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
            MenuEntry size = Item(L.T("크기"), null);
            size.Children = new List<MenuEntry>();
            foreach (int p in new int[] { 50, 75, 100, 125, 150, 200, 300 })
            {
                double value = p / 100.0;
                size.Children.Add(Item(p + "%", delegate { SetScale(value); }));
            }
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
            blocks.Children.Add(Check(L.T("달력"), cfg.ShowCalendar, delegate { cfg.ShowCalendar = !cfg.ShowCalendar; }));
            blocks.Children.Add(Check(L.T("D-day"), cfg.ShowDDay, delegate { cfg.ShowDDay = !cfg.ShowDDay; }));
            blocks.Children.Add(Check(L.T("체크리스트"), cfg.ShowChecklist, delegate { cfg.ShowChecklist = !cfg.ShowChecklist; }));
            blocks.Children.Add(Check(L.T("날씨"), cfg.ShowWeather, delegate { cfg.ShowWeather = !cfg.ShowWeather; }));
            blocks.Children.Add(Check(L.T("재생 중인 곡"), cfg.ShowMedia, delegate { cfg.ShowMedia = !cfg.ShowMedia; }));

            List<MenuEntry> list = new List<MenuEntry>();
            list.Add(Item(window.IsVisible ? L.T("시계 숨기기") : L.T("시계 보이기"), ToggleClock));
            if (updater.NewVersion != "") list.Add(Item(string.Format(L.T("새 버전 {0} 받기..."), updater.NewVersion), OpenUpdatePage));
            list.Add(null);
            list.Add(Item(L.T("설정..."), style.Show));
            list.Add(Item(L.English ? "한국어로 전환" : "Switch to English", delegate { SetLanguage(L.English ? "ko" : "en"); }));
            list.Add(Item(L.T("바로가기 편집..."), shortcuts.ShowEditor));
            list.Add(Item(L.T("알람..."), alarms.ShowEditor));
            list.Add(Item(L.T("D-day..."), lists.ShowDDays));
            list.Add(Item(L.T("체크리스트..."), lists.ShowChecklist));
            list.Add(preset);
            list.Add(null);
            list.Add(Check(L.T("아날로그 시계"), cfg.ShowAnalog, ToggleAnalog));
            list.Add(blocks);
            list.Add(Check(L.T("세로 모드"), cfg.Vertical, delegate { cfg.Vertical = !cfg.Vertical; }));
            list.Add(Check(L.T("배치 편집"), free.Editing, ToggleLayoutEdit));
            if (cfg.Freeform) list.Add(Item(L.T("자동 배치로 되돌리기"), ResetLayout));
            list.Add(size);
            list.Add(null);
            list.Add(Check(L.T("가장자리에 붙기"), cfg.Snap, delegate { SetSnap(!cfg.Snap); }));
            list.Add(Check(L.T("위치 잠금"), cfg.Locked, delegate { cfg.Locked = !cfg.Locked; }));
            list.Add(Check(L.T("항상 위에 표시"), cfg.Topmost, delegate { cfg.Topmost = !cfg.Topmost; }));
            list.Add(Check(L.T("윈도우 시작 시 자동 실행"), AutoStart.Enabled, delegate { AutoStart.Enabled = !AutoStart.Enabled; }));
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
            t.Add(new Toggle("시스템", "RAM 사용량", delegate { return cfg.SysRam; }, delegate(bool v) { cfg.SysRam = v; }));
            t.Add(new Toggle("시스템", "GPU 사용량", delegate { return cfg.SysGpu; }, delegate(bool v) { cfg.SysGpu = v; }));
            t.Add(new Toggle("시스템", "GPU 온도", delegate { return cfg.SysGpuTemp; }, delegate(bool v) { cfg.SysGpuTemp = v; }));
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
            window.Title = L.T("시계 위젯");
            UpdateMode();
            UpdateWatch();
            style.Reload();
            shortcuts.ReloadEditor();
            alarms.ReloadEditor();
            presets.ReloadEditor();
            cfg.Dirty = true;
        }

        // ---------- 자유 배치 ----------
        // 처음 켜면 지금 보이는 배치를 그대로 출발점으로 삼음
        void ToggleLayoutEdit()
        {
            if (!cfg.Freeform)
            {
                free.Capture(body);
                cfg.Freeform = true;
            }
            free.SetEditing(!free.Editing, Program.MakeBrush(cfg.TextColor));
            if (free.Editing) layoutPanel.Open(window); else layoutPanel.Close();
        }

        void EndLayoutEdit()
        {
            if (free.Editing) free.SetEditing(false, null);
            layoutPanel.Close();
            cfg.Dirty = true;
        }

        void ResetLayout()
        {
            free.SetEditing(false, null);
            layoutPanel.Close();
            cfg.Freeform = false;
            cfg.Layout = "";
            UpdateMode();
            style.Sync();
        }

        // 블록을 자유 배치 판에 넣거나, 원래 자리(시계 칸, 위젯 가장자리)로 돌려놓음
        void ApplyLayout()
        {
            if (cfg.Freeform)
            {
                free.Attach(Program.MakeBrush(cfg.TextColor));
                freeLayer.Visibility = Visibility.Visible;
                clockPanel.Visibility = Visibility.Collapsed;
                return;
            }
            free.Release();
            freeLayer.Visibility = Visibility.Collapsed;
            clockPanel.Visibility = Visibility.Visible;
            clockPanel.Children.Clear();
            foreach (UIElement e in new UIElement[] { analog, amPmHost, timeHost, alarmHost, watchPanel }) clockPanel.Children.Add(e);
            if (VisualTreeHelper.GetParent(shortcutGrid) == null) body.Children.Insert(0, shortcutGrid);
            if (VisualTreeHelper.GetParent(systemGrid) == null) body.Children.Insert(1, systemGrid);
            infoPanel.Children.Clear();
            foreach (UIElement e in InfoRoots) infoPanel.Children.Add(e);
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
            Dock dock;
            if (!Enum.TryParse(cfg.InfoDock, out dock)) dock = Dock.Right;
            DockPanel.SetDock(infoPanel, dock);
            bool side = dock == Dock.Left || dock == Dock.Right;
            infoPanel.Orientation = side ? Orientation.Vertical : Orientation.Horizontal;
            double gap = 18;
            infoPanel.Margin = new Thickness(dock == Dock.Right ? gap : 0, dock == Dock.Bottom ? gap : 0, dock == Dock.Left ? gap : 0, dock == Dock.Top ? gap : 0);
            infoPanel.VerticalAlignment = side ? VerticalAlignment.Center : VerticalAlignment.Top;
            infoPanel.HorizontalAlignment = side ? HorizontalAlignment.Left : HorizontalAlignment.Center;
            bool any = false;
            foreach (UIElement e in InfoRoots)
            {
                FrameworkElement f = (FrameworkElement)e;
                f.Margin = cfg.Freeform ? new Thickness(0) : side ? new Thickness(0, 0, 0, 14) : new Thickness(0, 0, 22, 0);
                f.VerticalAlignment = VerticalAlignment.Top;
                if (f.Visibility == Visibility.Visible) any = true;
            }
            infoPanel.Visibility = any && !cfg.Freeform ? Visibility.Visible : Visibility.Collapsed;
        }

        // 디지털 시계와 아날로그 시계를 바꿈
        void ToggleAnalog()
        {
            if (cfg.ShowAnalog) { cfg.ShowAnalog = false; cfg.ShowTime = true; }
            else { cfg.ShowAnalog = true; cfg.ShowTime = false; }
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
            if (!window.IsVisible) window.Show();
            RestoreAnchor();
            // 다른 창 뒤에 있으면 앞으로 꺼냄
            window.Topmost = true;
            window.Topmost = cfg.Topmost;
        }

        void ToggleClock()
        {
            autoHidden = false;
            if (window.IsVisible) window.Hide(); else ShowClock();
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
                ToggleWatch();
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
            bool full = cfg.FullscreenMode != "None" && Fullscreen.Covers(own);
            if (full && cfg.FullscreenMode == "Hide" && window.IsVisible) { autoHidden = true; window.Hide(); }
            else if (autoHidden && (!full || cfg.FullscreenMode != "Hide")) { autoHidden = false; window.Show(); RestoreAnchor(); }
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
                tray.ShowBalloonTip(8000, L.T("시계 위젯 새 버전"),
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
            watchText.Apply(cfg, "Watch", v ? 0.7 : 1, false);
            lapText.Apply(cfg, "Watch", 0.38, false);
            alarmText.Opacity = cfg.Styles["Alarm"].Color == "" ? 0.85 : 1;
            Brush watchBrush = Program.MakeBrush(OutlinedText.ColorOf(cfg, "Watch"));
            foreach (Button b in watchButtons.Children)
            {
                b.Foreground = watchBrush;
                b.FontSize = Math.Max(9, cfg.Styles["Watch"].Size * 0.38);
            }
            Shift(timeText, "Time"); Shift(ampmText, "Time"); Shift(dateText, "Date"); Shift(dayText, "Day");
            Shift(alarmText, "Alarm"); Shift(watchPanel, "Watch"); Shift(analog, "Analog");
            analog.Margin = cfg.Freeform ? new Thickness(0) : new Thickness(0, 0, 0, 8);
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
            if (cfg.Freeform)
            {
                // 날짜와 요일은 각자 블록이 됨
                dateText.Margin = dayText.Margin = new Thickness(0);
                return;
            }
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
            watchLap.Content = L.T("구간");
            watchReset.Content = L.T("초기화");
            clockPanel.HorizontalAlignment = (HorizontalAlignment)Enum.Parse(typeof(HorizontalAlignment), cfg.AlignX);
            clockPanel.VerticalAlignment = (VerticalAlignment)Enum.Parse(typeof(VerticalAlignment), cfg.AlignY);
            clockOffset.X = cfg.OffsetX;
            clockOffset.Y = cfg.OffsetY;
            root.MinWidth = cfg.MinWidth;
            root.MinHeight = cfg.MinHeight;
            scale.ScaleX = scale.ScaleY = cfg.Scale;
            window.Topmost = cfg.Topmost;
            grip.Visibility = edgeRight.Visibility = edgeBottom.Visibility =
                cfg.ResizeHandle && !cfg.Locked ? Visibility.Visible : Visibility.Collapsed;
            UpdateWatchVisible();
            watchButtons.Orientation = v ? Orientation.Vertical : Orientation.Horizontal;
            foreach (Button b in watchButtons.Children) b.Margin = v ? new Thickness(0, 3, 0, 3) : new Thickness(4, 0, 4, 0);
            UpdateColors();
            UpdateClock();
            UpdateAlarmText();
            UpdateLaps();
            shortcuts.Render();
            shortcuts.RefreshEditor();
            alarms.RefreshEditor();
            layoutPanel.Refresh();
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
            if (dragging || resizing || free.Moving || !window.IsVisible) return;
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
        static string FormatSpan(TimeSpan t)
        {
            string s = string.Format("{0:00}:{1:00}.{2:00}", t.Minutes, t.Seconds, t.Milliseconds / 10);
            return t.TotalHours >= 1 ? (int)t.TotalHours + ":" + s : s;
        }

        void HookStopwatch()
        {
            watchStart.Click += delegate { ToggleWatch(); };
            watchLap.Click += delegate { if (watch.IsRunning) { laps.Add(watch.Elapsed); UpdateLaps(); } };
            watchReset.Click += delegate { watch.Reset(); laps.Clear(); UpdateTimerSpeed(); UpdateWatch(); UpdateLaps(); };
        }

        void ToggleWatch()
        {
            if (watch.IsRunning) watch.Stop(); else watch.Start();
            UpdateTimerSpeed();
            UpdateWatch();
        }

        void UpdateWatch()
        {
            watchText.Text = FormatSpan(watch.Elapsed);
            watchStart.Content = watch.IsRunning ? L.T("정지") : watch.ElapsedTicks > 0 ? L.T("계속") : L.T("시작");
        }

        void UpdateLaps()
        {
            List<string> lines = new List<string>();
            for (int i = laps.Count - 1; i >= 0 && lines.Count < 5; i--)
            {
                TimeSpan prev = i > 0 ? laps[i - 1] : TimeSpan.Zero;
                lines.Add((i + 1) + ".  +" + FormatSpan(laps[i] - prev) + (cfg.Vertical ? "" : "   " + FormatSpan(laps[i])));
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
            tray.Text = next != "" ? L.T("시계 위젯") + "\n" + next : L.T("시계 위젯");
        }

        void OnTick()
        {
            DateTime now = DateTime.Now;
            UpdateClock();
            if (cfg.ShowStopwatch) UpdateWatch();
            alarms.Check(now);
            if (now.Minute != lastMinute) { lastMinute = now.Minute; UpdateAlarmText(); RestoreAnchor(); calendar.Tick(now); ddayView.Tick(now); }
            bool visible = window.IsVisible;
            weather.Tick(now, visible);
            media.Active = visible && cfg.ShowMedia;
            if (now >= nextFullCheck) { nextFullCheck = now.AddSeconds(1); CheckFullscreen(); }
            if (cfg.CheckUpdates && now >= updater.NextCheck) updater.Check(window.Dispatcher, delegate(string f) { OnUpdate(f, true); });
            if (cfg.Dirty && !dragging && !resizing && !free.Moving) Save();
        }
    }
}
