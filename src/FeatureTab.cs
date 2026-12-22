using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ClockWidget
{
    // 설정 창의 '기능' 탭이 위젯에 부탁하는 일
    class FeatureHooks
    {
        public Action Layout;                       // 전체 다시 그리기
        public Action<string> OpenText, OpenColor;  // 설정 창의 글자 탭, 색상 탭 열기
        public Action EditDDays, EditChecklist, EditShortcuts, EditAlarms, ManagePresets, SavePreset;
        public Func<List<string>> ApplyHotkeys;     // 다시 등록하고 실패한 단축키를 돌려줌
        public Action<Action<string>> CheckUpdate;
        public Action WeatherChanged;
    }

    // 설정 창의 '기능' 탭: 아날로그 시계, 달력, 날씨, 단축키, 전체 화면, 업데이트
    class FeatureTab
    {
        static readonly string[][] HotkeyRows =
        {
            new string[] { "HotkeyToggle", "시계 보이기/숨기기" }, new string[] { "HotkeySettings", "설정 열기" },
            new string[] { "HotkeyStopwatch", "스톱워치 시작/정지" }, new string[] { "HotkeyPreset", "다음 프리셋" }
        };

        readonly Settings cfg;
        readonly FeatureHooks hooks;
        readonly List<Action> syncs = new List<Action>();
        bool syncing;
        TextBlock hotkeyNote, updateNote, placeNote;

        public FeatureTab(Settings cfg, FeatureHooks hooks)
        {
            this.cfg = cfg;
            this.hooks = hooks;
        }

        public void Sync()
        {
            syncing = true;
            try { foreach (Action a in syncs) a(); }
            finally { syncing = false; }
        }

        void Changed(bool layout)
        {
            cfg.Dirty = true;
            if (layout) hooks.Layout();
        }

        // ---------- 만들기 도구 ----------
        static TextBlock Head(string text)
        {
            TextBlock t = new TextBlock();
            t.Text = L.T(text);
            t.FontWeight = FontWeights.SemiBold;
            t.Margin = new Thickness(0, 0, 0, 6);
            return t;
        }

        static TextBlock Note(string text)
        {
            TextBlock t = new TextBlock();
            t.Text = L.T(text);
            t.FontSize = 12;
            t.Foreground = Program.MakeBrush("#6B7280");
            t.TextWrapping = TextWrapping.Wrap;
            t.Margin = new Thickness(0, 4, 0, 2);
            return t;
        }

        static Border Line()
        {
            Border b = new Border();
            b.Height = 1;
            b.Background = Program.MakeBrush("#DDDFE5");
            b.Margin = new Thickness(0, 14, 0, 14);
            return b;
        }

        static DockPanel Row(string label, UIElement control)
        {
            DockPanel d = new DockPanel();
            d.Margin = new Thickness(0, 5, 0, 5);
            TextBlock t = new TextBlock();
            t.Text = L.T(label);
            t.Width = 150;
            t.VerticalAlignment = VerticalAlignment.Center;
            d.Children.Add(t);
            d.Children.Add(control);
            return d;
        }

        static Button Btn(string text, Action run)
        {
            Button b = new Button();
            b.Content = L.T(text);
            b.Padding = new Thickness(14, 5, 14, 5);
            b.Margin = new Thickness(0, 0, 8, 0);
            if (run != null) b.Click += delegate { run(); };
            return b;
        }

        static StackPanel Across(params UIElement[] items)
        {
            StackPanel s = new StackPanel();
            s.Orientation = Orientation.Horizontal;
            s.Margin = new Thickness(0, 4, 0, 4);
            foreach (UIElement e in items) s.Children.Add(e);
            return s;
        }

        // 고르면 set을 부르고, Sync 때 get으로 맞춤
        ComboBox Choice(string[][] items, Func<string> get, Action<string> set, double width)
        {
            ComboBox c = new ComboBox();
            c.Width = width;
            c.HorizontalAlignment = HorizontalAlignment.Left;
            foreach (string[] i in items)
            {
                ComboBoxItem item = new ComboBoxItem();
                item.Content = L.T(i[1]);
                item.Tag = i[0];
                c.Items.Add(item);
            }
            c.SelectionChanged += delegate
            {
                if (syncing || c.SelectedItem == null) return;
                set((string)((ComboBoxItem)c.SelectedItem).Tag);
                Changed(true);
            };
            syncs.Add(delegate { foreach (ComboBoxItem i in c.Items) if ((string)i.Tag == get()) c.SelectedItem = i; });
            return c;
        }

        CheckBox Check(string text, Func<bool> get, Action<bool> set)
        {
            CheckBox c = new CheckBox();
            c.Content = L.T(text);
            c.Margin = new Thickness(0, 4, 18, 4);
            c.VerticalAlignment = VerticalAlignment.Center;
            c.Click += delegate { set(c.IsChecked == true); Changed(true); };
            syncs.Add(delegate { c.IsChecked = get(); });
            return c;
        }

        // ---------- 탭 내용 ----------
        public void Build(Panel host)
        {
            syncs.Clear();
            failedKeys = null;
            StackPanel p = new StackPanel();
            p.Margin = new Thickness(14, 14, 14, 16);
            ScrollViewer scroll = new ScrollViewer();
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroll.MaxHeight = 560;
            scroll.Content = p;
            host.Children.Add(scroll);

            // 우클릭 메뉴에서 빠진 편집 창도 모두 여기서 열 수 있게 함
            p.Children.Add(Head("편집"));
            p.Children.Add(Across(Btn("바로가기 편집...", hooks.EditShortcuts), Btn("알람...", hooks.EditAlarms),
                                  Btn("D-day...", hooks.EditDDays), Btn("체크리스트...", hooks.EditChecklist)));
            p.Children.Add(Across(Btn("프리셋 관리...", hooks.ManagePresets), Btn("현재 상태를 새 프리셋으로 저장", hooks.SavePreset)));
            p.Children.Add(Line());
            p.Children.Add(Head("아날로그 시계"));
            string[][] faces = new string[AnalogClock.Faces.Length][];
            for (int i = 0; i < faces.Length; i++) faces[i] = AnalogClock.Faces[i];
            p.Children.Add(Row("모양", Choice(faces, delegate { return cfg.AnalogFace; }, delegate(string v) { cfg.AnalogFace = v; cfg.ShowAnalog = true; }, 160)));
            p.Children.Add(Across(Btn("글꼴·크기·색...", delegate { hooks.OpenText("Analog"); }), Btn("초침 색...", delegate { hooks.OpenColor("Accent"); })));
            p.Children.Add(Note("크기는 글자 탭의 '글자 크기'가 시계 지름이 됩니다. 켜고 끄기는 켜기/끄기 탭의 '아날로그 시계'와 '시간'에서 합니다."));

            p.Children.Add(Line());
            p.Children.Add(Head("달력 · D-day · 체크리스트 · 날씨 · 재생 중인 곡"));
            p.Children.Add(Row("주 시작 요일", Choice(new string[][] { new string[] { "Sun", "일요일" }, new string[] { "Mon", "월요일" } },
                delegate { return cfg.WeekStart; }, delegate(string v) { cfg.WeekStart = v; }, 110)));
            p.Children.Add(Across(
                Check("달력에 공휴일 표시", delegate { return cfg.CalendarHolidays; }, delegate(bool v) { cfg.CalendarHolidays = v; }),
                Check("완료한 할 일 숨기기", delegate { return cfg.ChecklistHideDone; }, delegate(bool v) { cfg.ChecklistHideDone = v; })));
            p.Children.Add(Row("할 일 한 줄 개수", Choice(new string[][] {
                new string[] { "1", "1개" }, new string[] { "2", "2개" }, new string[] { "3", "3개" }, new string[] { "4", "4개" }, new string[] { "5", "5개" }, new string[] { "6", "6개" } },
                delegate { return cfg.ChecklistColumns.ToString(); }, delegate(string v) { cfg.ChecklistColumns = int.Parse(v); }, 110)));
            p.Children.Add(Row("할 일 버튼 색", Across(Btn("완료한 할 일...", delegate { hooks.OpenColor("CheckDone"); }),
                                                    Btn("남은 할 일...", delegate { hooks.OpenColor("CheckTodo"); }))));
            p.Children.Add(Row("할 일 채우는 순서", Choice(new string[][] { new string[] { "Row", "가로로 먼저" }, new string[] { "Column", "세로로 먼저" } },
                delegate { return cfg.ChecklistFill; }, delegate(string v) { cfg.ChecklistFill = v; }, 110)));
            p.Children.Add(Row("곡 제목 칸 너비", Choice(new string[][] {
                new string[] { "10", "좁게" }, new string[] { "14", "보통 너비" }, new string[] { "20", "넓게" }, new string[] { "28", "아주 넓게" } },
                delegate { return cfg.MediaWidth.ToString(); }, delegate(string v) { cfg.MediaWidth = int.Parse(v); }, 110)));
            StackPanel kinds = Across();
            foreach (string[] k in new string[][] {
                new string[] { "Calendar", "달력" }, new string[] { "DDay", "D-day" }, new string[] { "Checklist", "체크리스트" },
                new string[] { "Weather", "날씨" }, new string[] { "Media", "곡" } })
            {
                string kind = k[0];
                Button b = Btn(k[1], delegate { hooks.OpenText(kind); });
                b.Padding = new Thickness(10, 3, 10, 3);
                b.Margin = new Thickness(0, 0, 6, 0);
                kinds.Children.Add(b);
            }
            p.Children.Add(Row("글꼴·크기·색", kinds));
            p.Children.Add(Note("곡 제목 칸은 배치 영역의 너비를 채우고, 이 너비보다 좁아지지 않습니다. 곡이 바뀌어도 너비는 그대로이고, 칸보다 긴 제목만 옆으로 흘러갑니다."));
            p.Children.Add(Note("공휴일은 대체공휴일까지 계산합니다. 선거일, 임시공휴일은 들어 있지 않습니다."));

            p.Children.Add(Line());
            p.Children.Add(Head("날씨"));
            BuildWeather(p);

            p.Children.Add(Line());
            p.Children.Add(Head("단축키"));
            foreach (string[] row in HotkeyRows) p.Children.Add(Row(row[1], HotkeyBox(row[0])));
            hotkeyNote = Note("");
            p.Children.Add(hotkeyNote);
            syncs.Add(delegate { ShowHotkeyNote(false); });

            p.Children.Add(Line());
            p.Children.Add(Head("전체 화면 프로그램"));
            p.Children.Add(Row("켜져 있을 때", Choice(new string[][] {
                new string[] { "None", "그대로 두기" }, new string[] { "Hide", "위젯 숨기기" }, new string[] { "Top", "위젯을 맨 위에 띄우기" } },
                delegate { return cfg.FullscreenMode; }, delegate(string v) { cfg.FullscreenMode = v; }, 200)));
            p.Children.Add(Note("게임이나 동영상이 위젯과 같은 모니터를 꽉 채우면 동작합니다. 독점 전체 화면 게임 위에는 띄울 수 없습니다(창 모드 전체 화면은 됩니다)."));

            p.Children.Add(Line());
            p.Children.Add(Head("업데이트"));
            updateNote = Note("");
            p.Children.Add(Across(
                Check("새 버전이 나오면 알림", delegate { return cfg.CheckUpdates; }, delegate(bool v) { cfg.CheckUpdates = v; }),
                Btn("지금 확인", delegate
                {
                    updateNote.Text = L.T("확인하는 중…");
                    hooks.CheckUpdate(delegate(string found)
                    {
                        updateNote.Text = found == null ? L.T("확인하지 못했습니다. 인터넷 연결을 확인해 주세요.")
                            : found == "" ? L.T("최신 버전입니다.") : string.Format(L.T("새 버전 {0}이 있습니다. 우클릭 메뉴에서 받을 수 있습니다."), found);
                    });
                })));
            p.Children.Add(updateNote);
            syncs.Add(delegate { if (updateNote.Text == "") updateNote.Text = L.T("지금 버전: ") + Updater.Short(Updater.Current); });
        }

        // ---------- 날씨 지역 ----------
        void BuildWeather(Panel p)
        {
            TextBox search = new TextBox();
            search.VerticalContentAlignment = VerticalAlignment.Center;
            search.Width = 220;
            ComboBox results = new ComboBox();
            results.Width = 380;
            results.HorizontalAlignment = HorizontalAlignment.Left;
            results.Visibility = Visibility.Collapsed;
            Button find = Btn("찾기", null);
            find.Margin = new Thickness(8, 0, 0, 0);
            placeNote = Note("");
            Action run = delegate
            {
                string q = search.Text.Trim();
                if (q == "") return;
                placeNote.Text = L.T("찾는 중…");
                find.IsEnabled = false;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    List<Place> found = null;
                    try { found = WeatherService.Search(q); }
                    catch (Exception) { }
                    p.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        find.IsEnabled = true;
                        results.Items.Clear();
                        if (found == null) { placeNote.Text = L.T("찾지 못했습니다. 인터넷 연결을 확인해 주세요."); return; }
                        if (found.Count == 0) { placeNote.Text = L.T("결과가 없습니다. 영어 이름으로 적어 보세요 (예: Seoul, Busan)."); return; }
                        foreach (Place x in found) results.Items.Add(x);
                        results.Visibility = Visibility.Visible;
                        results.IsDropDownOpen = true;
                        placeNote.Text = L.T("목록에서 지역을 고르세요.");
                    }));
                });
            };
            find.Click += delegate { run(); };
            search.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Return) { e.Handled = true; run(); } };
            results.SelectionChanged += delegate
            {
                Place x = results.SelectedItem as Place;
                if (syncing || x == null) return;
                cfg.WeatherPlace = x.Name;
                cfg.WeatherLat = x.Lat;
                cfg.WeatherLon = x.Lon;
                cfg.ShowWeather = true;
                ShowPlace();
                Changed(true);
                hooks.WeatherChanged();
            };
            StackPanel line = Across(search, find);
            p.Children.Add(Row("지역 찾기", line));
            p.Children.Add(Row("", results));
            p.Children.Add(placeNote);
            p.Children.Add(Note("날씨 정보는 Open-Meteo(무료, 가입 없음)에서 20분마다 받아 옵니다. 보내는 정보는 고른 지역의 위도·경도뿐입니다."));
            syncs.Add(delegate { if (placeNote.Text == "" || placeNote.Text.StartsWith(L.T("지금 지역: "))) ShowPlace(); });
        }

        void ShowPlace()
        {
            placeNote.Text = cfg.WeatherPlace == "" ? L.T("지역을 정하지 않았습니다.") : L.T("지금 지역: ") + cfg.WeatherPlace;
        }

        // ---------- 단축키 입력 칸 ----------
        UIElement HotkeyBox(string field)
        {
            System.Reflection.FieldInfo f = typeof(Settings).GetField(field);
            TextBox box = new TextBox();
            box.IsReadOnly = true;
            box.IsReadOnlyCaretVisible = false;
            box.Width = 200;
            box.VerticalContentAlignment = VerticalAlignment.Center;
            box.ToolTip = L.T("칸을 누른 뒤 단축키를 누르세요");
            box.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                Key key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key == Key.Tab) return;
                e.Handled = true;
                string text;
                if ((key == Key.Back || key == Key.Delete || key == Key.Escape) && Keyboard.Modifiers == ModifierKeys.None) text = "";
                else text = Hotkeys.FromKeys(Keyboard.Modifiers, key);
                if (text == null) return;   // 아직 조합 키만 누른 상태
                f.SetValue(cfg, text);
                box.Text = Hotkeys.Display(text);
                cfg.Dirty = true;
                ShowHotkeyNote(true);
            };
            box.GotKeyboardFocus += delegate { box.Background = Program.MakeBrush("#FFF6D6"); };
            box.LostKeyboardFocus += delegate { box.Background = Brushes.White; };
            Button clear = new Button();
            clear.Content = "✕";
            clear.Width = 30;
            clear.Margin = new Thickness(6, 0, 0, 0);
            clear.ToolTip = L.T("지우기");
            clear.Click += delegate { f.SetValue(cfg, ""); box.Text = ""; cfg.Dirty = true; ShowHotkeyNote(true); };
            syncs.Add(delegate { box.Text = Hotkeys.Display((string)f.GetValue(cfg)); });
            return Across(box, clear);
        }

        List<string> failedKeys;

        // apply가 true면 다시 등록함. Sync 때는 지난 결과만 보여 줌
        void ShowHotkeyNote(bool apply)
        {
            if (apply || failedKeys == null) failedKeys = hooks.ApplyHotkeys();
            List<string> failed = failedKeys;
            if (failed.Count == 0)
            {
                hotkeyNote.Text = L.T("칸을 누르고 원하는 키를 함께 누르세요(예: Ctrl + Alt + C). Backspace로 지웁니다.");
                hotkeyNote.Foreground = Program.MakeBrush("#6B7280");
                return;
            }
            List<string> names = new List<string>();
            foreach (string k in failed) names.Add(Hotkeys.Display(k));
            hotkeyNote.Text = L.T("다른 프로그램이 이미 쓰고 있어 등록하지 못했습니다: ") + string.Join(", ", names.ToArray());
            hotkeyNote.Foreground = Program.MakeBrush("#C0392B");
        }
    }
}
