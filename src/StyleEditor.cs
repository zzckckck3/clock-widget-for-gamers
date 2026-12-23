using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ClockWidget
{
    public class FontItem
    {
        readonly string name, note;
        readonly FontFamily family;
        public FontItem(string name, FontFamily family) : this(name, family, "") { }
        public FontItem(string name, FontFamily family, string note) { this.name = name; this.family = family; this.note = note; }
        public string Name { get { return name; } }
        public FontFamily Family { get { return family; } }
        public string Note { get { return note; } }    // 목록에서 이름 옆에 흐리게 보이는 설명
        public override string ToString() { return name; }
    }

    // 설정 창
    class StyleEditor
    {
        // 이름, 바탕색, 어울리는 글자색
        static readonly string[][] Pastels =
        {
            new string[] { "벚꽃", "#FFD6E0", "#7A3B4E" }, new string[] { "살구", "#FFDFC8", "#7A4A2B" },
            new string[] { "레몬", "#FFF4BD", "#665514" }, new string[] { "연두", "#DDF2C4", "#3F5E24" },
            new string[] { "민트", "#C9F2E0", "#1F5C49" }, new string[] { "바다", "#BFE6E6", "#1D565A" },
            new string[] { "하늘", "#CBE7FB", "#25506F" }, new string[] { "라벤더", "#DDD3F7", "#4B3B7A" },
            new string[] { "라일락", "#F0D3F2", "#6B3870" }, new string[] { "크림", "#FFF8E7", "#5C4B36" },
            new string[] { "안개", "#DCE3EC", "#3A4657" }, new string[] { "모카", "#E9DACB", "#5A4030" }
        };

        const string FlatButton =
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>" +
            "<Border CornerRadius='6' Background='{TemplateBinding Background}' BorderBrush='#C5C9D3' BorderThickness='1'>" +
            "<ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border></ControlTemplate>";

        readonly Settings cfg;
        readonly Action colorsChanged, photoChanged, layoutChanged;
        readonly List<Toggle> toggles;
        readonly SystemView system;
        readonly Action<string> setLanguage;
        readonly FeatureTab features;
        readonly GridEditor grid;
        readonly List<KeyValuePair<CheckBox, Toggle>> checks = new List<KeyValuePair<CheckBox, Toggle>>();
        Window win;
        string editing = "Back";    // 색상 탭에서 고치는 색. "글자:Date", "테두리:Date" 꼴도 있음
        string kind = "Time";       // 글자 탭에서 고치는 글자
        bool syncing;

        public StyleEditor(Settings cfg, Action colorsChanged, Action photoChanged, Action layoutChanged, List<Toggle> toggles, SystemView system,
                           Action<string> setLanguage, FeatureHooks hooks)
        {
            hooks.OpenText = OpenText;
            hooks.OpenColor = OpenColor;
            features = new FeatureTab(cfg, hooks);
            grid = new GridEditor(cfg, hooks);
            this.cfg = cfg;
            this.colorsChanged = colorsChanged;
            this.photoChanged = photoChanged;
            this.layoutChanged = layoutChanged;
            this.toggles = toggles;
            this.setLanguage = setLanguage;
            this.system = system;
            system.Updated += delegate { if (win != null) SyncNote(); };
        }

        T Find<T>(string name) where T : class { return win.FindName(name) as T; }

        string Target
        {
            get
            {
                string k = KindOf("글자:");
                if (k != null) return OutlinedText.ColorOf(cfg, k);
                k = KindOf("테두리:");
                if (k != null) return cfg.Styles[k].OutlineColor;
                if (editing == "Text") return cfg.TextColor;
                if (editing == "Border") return cfg.BorderColor;
                if (editing == "Bar") return cfg.BarColor != "" ? cfg.BarColor : OutlinedText.ColorOf(cfg, "System");
                if (editing == "Accent") return cfg.AnalogAccent;
                if (editing == "CheckDone") return cfg.ChecklistDoneColor;
                if (editing == "CheckTodo") return cfg.ChecklistTodoColor != "" ? cfg.ChecklistTodoColor : OutlinedText.ColorOf(cfg, "Checklist");
                return cfg.BackColor;
            }
            set
            {
                string text = KindOf("글자:"), outline = KindOf("테두리:");
                if (text != null) cfg.Styles[text].Color = value;
                else if (outline != null)
                {
                    TextStyle s = cfg.Styles[outline];
                    s.OutlineColor = value;
                    cfg.ShowOutline = true;
                    if (s.OutlineWidth == 0) s.OutlineWidth = Math.Max(1, Math.Round(s.Size / 28)); // 색을 골랐는데 안 보이는 일이 없게 함
                }
                else if (editing == "Text") cfg.TextColor = value;
                else if (editing == "Bar") { cfg.BarColor = value; cfg.SysBars = true; }
                else if (editing == "Accent") cfg.AnalogAccent = value;
                else if (editing == "CheckDone") cfg.ChecklistDoneColor = value;
                else if (editing == "CheckTodo") cfg.ChecklistTodoColor = value;
                else if (editing == "Border")
                {
                    cfg.BorderColor = value;
                    cfg.ShowBorder = true;
                    if (cfg.BorderWidth == 0) cfg.BorderWidth = 2;
                }
                else cfg.BackColor = value;
            }
        }

        string KindOf(string prefix) { return editing.StartsWith(prefix) ? editing.Substring(prefix.Length) : null; }

        TextStyle Style { get { return cfg.Styles[kind]; } }

        void Apply(Action notify)
        {
            cfg.Dirty = true;
            notify();
            Sync();
        }

        void SetTarget(string hex) { Target = hex.ToUpperInvariant(); Apply(colorsChanged); }

        // 설정 값을 화면에 반영
        public void Sync()
        {
            if (win == null) return;
            syncing = true;
            try
            {
                Color c = (Color)ColorConverter.ConvertFromString(Target);
                SetChannel("R", c.R); SetChannel("G", c.G); SetChannel("B", c.B);
                Find<TextBox>("Hex").Text = Target;
                Find<Border>("Preview").Background = Program.MakeBrush(Target);
                foreach (KeyValuePair<CheckBox, Toggle> c2 in checks) c2.Key.IsChecked = c2.Value.Get();
                SelectTag("ColorTarget", editing);
                SelectTag("Kind", kind);
                SelectTag("Weight", Style.Weight);
                SelectTag("DateFormat", cfg.DateFormat);
                SelectTag("DayFormat", !L.English ? cfg.DayFormat :
                    cfg.DayFormat == "English" ? "Short" : cfg.DayFormat == "EnglishFull" ? "Full" : cfg.DayFormat);
                SelectTag("Language", cfg.Language);
                SelectTag("DayPlace", cfg.DayPlace);
                SelectTag("DatePlace", cfg.DatePlace);
                Find<ComboBox>("Font").SelectedItem = null;
                foreach (FontItem f in Find<ComboBox>("Font").Items)
                    if (f.Family.Source == Style.Font) { Find<ComboBox>("Font").SelectedItem = f; break; }
                Find<Button>("FontRemove").IsEnabled = FontFiles.IsCustom(Style.Font);
                SetSlider("ClockSize", Style.Size, "");
                SetSlider("Outline", Style.OutlineWidth, "");
                SetSlider("ShiftX", Style.OffsetX, "");
                SetSlider("ShiftY", Style.OffsetY, "");
                Find<Border>("ColorPreview").Background = Program.MakeBrush(OutlinedText.ColorOf(cfg, kind));
                Find<CheckBox>("ColorFollow").IsChecked = Style.Color == "";
                Find<CheckBox>("BarFollow").IsChecked = cfg.BarColor == "";
                Find<Border>("OutlinePreview").Background = Program.MakeBrush(Style.OutlineColor);
                Visibility full = kind == "Shortcut" ? Visibility.Collapsed : Visibility.Visible;
                Find<UIElement>("OutlineRows").Visibility = full;
                Find<UIElement>("ShiftRows").Visibility = full;
                SetSlider("MinWidth", cfg.MinWidth, "");
                SetSlider("MinHeight", cfg.MinHeight, "");
                if (cfg.MinWidth == 0) ShowValue("MinWidth", L.T("자동"));
                if (cfg.MinHeight == 0) ShowValue("MinHeight", L.T("자동"));
                SetSlider("Scale", Math.Round(cfg.Scale * 100), "%");
                SetSlider("OffsetX", cfg.OffsetX, "");
                SetSlider("OffsetY", cfg.OffsetY, "");
                foreach (ToggleButton b in Find<Panel>("Align").Children) b.IsChecked = (string)b.Tag == cfg.AlignX + "," + cfg.AlignY;
                SetSlider("SystemColumns", cfg.SystemColumns, L.T("개"));
                SetSlider("SystemGapX", cfg.SystemGapX, "");
                SetSlider("SystemGapY", cfg.SystemGapY, "");
                FillSystemOrder(null);
                Find<CheckBox>("ShowSystem").IsChecked = cfg.ShowSystem;
                SyncNote();
                SetSlider("Trans", cfg.Transparency, "%");
                SetSlider("Tint", cfg.PhotoTint, "%");
                SetSlider("Radius", cfg.CornerRadius, "");
                SetSlider("Edge", cfg.BorderWidth, "");
                SetSlider("EdgeTrans", cfg.BorderTransparency, "%");
                foreach (int bit in CornerBits) Find<CheckBox>("Corner" + bit).IsChecked = (cfg.Corners & bit) != 0;
                Find<Border>("EdgePreview").Background = Program.MakeBrush(cfg.BorderColor);
                Find<UIElement>("TintRow").IsEnabled = cfg.Photo != "";
                Find<Button>("PhotoClear").IsEnabled = cfg.Photo != "";
                features.Sync();
                grid.Sync();
            }
            finally { syncing = false; }
        }

        static readonly int[] CornerBits = { 1, 2, 4, 8 };

        // 시스템 사용량 항목 순서 목록. keep이 있으면 그 항목을 골라 둠
        void FillSystemOrder(string keep)
        {
            ListBox list = Find<ListBox>("SystemOrderList");
            if (keep == null && list.SelectedItem is ListBoxItem) keep = (string)((ListBoxItem)list.SelectedItem).Tag;
            list.Items.Clear();
            foreach (string k in SystemView.Order(cfg))
            {
                ListBoxItem i = new ListBoxItem();
                i.Tag = k;
                i.Content = L.T(SystemView.Names[Array.IndexOf(SystemView.Keys, k)]);
                i.Padding = new Thickness(6, 3, 6, 3);
                list.Items.Add(i);
                if (k == keep) i.IsSelected = true;
            }
        }

        void MoveSystem(int step)
        {
            ListBox list = Find<ListBox>("SystemOrderList");
            ListBoxItem sel = list.SelectedItem as ListBoxItem;
            if (sel == null) return;
            List<string> order = SystemView.Order(cfg);
            string key = (string)sel.Tag;
            int at = order.IndexOf(key), to = at + step;
            if (to < 0 || to >= order.Count) return;
            order.RemoveAt(at);
            order.Insert(to, key);
            cfg.SystemOrder = string.Join(",", order.ToArray());
            FillSystemOrder(key);
            list.ScrollIntoView(list.SelectedItem);
            Apply(layoutChanged);
        }

        void SetSlider(string name, double value, string unit)
        {
            Find<Slider>(name).Value = value;
            ShowValue(name, value.ToString("0.#") + unit);
        }

        void ShowValue(string name, string text) { NumberBox.Show(Find<TextBox>(name + "V"), text); }

        void HookValueBoxes()
        {
            foreach (string name in new string[] { "ClockSize", "Outline", "ShiftX", "ShiftY", "MinWidth", "MinHeight", "Scale", "OffsetX", "OffsetY",
                                                   "Trans", "Tint", "Radius", "Edge", "EdgeTrans", "SystemColumns", "SystemGapX", "SystemGapY" })
                NumberBox.Hook(Find<TextBox>(name + "V"), Find<Slider>(name), name.StartsWith("Min") ? L.T("자동") : null,
                               delegate { if (win != null) Sync(); });
        }

        void SelectTag(string name, string tag)
        {
            foreach (ComboBoxItem i in Find<ComboBox>(name).Items) if ((string)i.Tag == tag) i.IsSelected = true;
        }

        void HookTag(string name, Action<string> set)
        {
            ComboBox c = Find<ComboBox>(name);
            c.SelectionChanged += delegate
            {
                if (syncing || c.SelectedItem == null) return;
                set((string)((ComboBoxItem)c.SelectedItem).Tag);
                Apply(layoutChanged);
            };
        }

        void SyncNote()
        {
            string missing = system.Unavailable;
            Find<TextBlock>("SystemNote").Text = missing == ""
                ? L.T("읽을 수 없는 항목은 자동으로 숨깁니다.")
                : L.T("이 PC에서 읽을 수 없어 숨긴 항목: ") + missing;
        }

        // ---------- 켜기/끄기 ----------
        CheckBox AddCheck(Panel panel, Toggle t)
        {
            CheckBox c = new CheckBox();
            c.Content = L.T(t.Text);
            c.Margin = new Thickness(0, 4, 6, 4);
            c.Click += delegate { t.Set(c.IsChecked == true); Apply(layoutChanged); };
            panel.Children.Add(c);
            checks.Add(new KeyValuePair<CheckBox, Toggle>(c, t));
            return c;
        }

        void BuildToggles()
        {
            checks.Clear();
            List<string> groups = new List<string>();
            foreach (Toggle t in toggles) if (!groups.Contains(t.Group)) groups.Add(t.Group);
            foreach (string item in groups)
            {
                string group = item;
                if (group == "시스템")
                {
                    foreach (Toggle t in toggles) if (t.Group == group) AddCheck(Find<Panel>("SystemToggles"), t);
                    continue;
                }
                DockPanel head = new DockPanel();
                head.Margin = new Thickness(0, 6, 0, 2);
                if (group != "동작")
                {
                    AddAll(head, L.T("모두 끄기"), group, false);
                    AddAll(head, L.T("모두 켜기"), group, true);
                }
                TextBlock title = new TextBlock();
                title.Text = L.T(group);
                title.FontWeight = FontWeights.SemiBold;
                title.VerticalAlignment = VerticalAlignment.Center;
                head.Children.Add(title);
                UniformGrid grid = new UniformGrid();
                grid.Columns = 3;
                grid.Margin = new Thickness(0, 0, 0, 8);
                foreach (Toggle t in toggles) if (t.Group == group) AddCheck(grid, t);
                Find<Panel>("Toggles").Children.Add(head);
                Find<Panel>("Toggles").Children.Add(grid);
            }
        }

        void AddAll(DockPanel head, string text, string group, bool value)
        {
            Button b = new Button();
            b.Content = text;
            b.FontSize = 12;
            b.Padding = new Thickness(8, 2, 8, 2);
            b.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(b, Dock.Right);
            b.Click += delegate
            {
                foreach (Toggle t in toggles) if (t.Group == group) t.Set(value);
                Apply(layoutChanged);
            };
            head.Children.Add(b);
        }

        void BuildAlign()
        {
            string[] xs = { "Left", "Center", "Right" }, ys = { "Top", "Center", "Bottom" };
            string[] marks = { "↖", "↑", "↗", "←", "●", "→", "↙", "↓", "↘" };
            for (int i = 0; i < 9; i++)
            {
                string x = xs[i % 3], y = ys[i / 3];
                ToggleButton b = new ToggleButton();
                b.Content = marks[i];
                b.Tag = x + "," + y;
                b.Margin = new Thickness(1);
                b.Click += delegate { cfg.AlignX = x; cfg.AlignY = y; cfg.OffsetX = cfg.OffsetY = 0; Apply(layoutChanged); };
                Find<Panel>("Align").Children.Add(b);
            }
        }

        void BuildFonts()
        {
            FillFonts();
            ComboBox c = Find<ComboBox>("Font");
            c.SelectionChanged += delegate
            {
                FontItem f = c.SelectedItem as FontItem;
                if (syncing || f == null) return;
                Style.Font = f.Family.Source;
                Apply(layoutChanged);
            };
            Find<Button>("FontAdd").Click += delegate { AddFonts(); };
            Find<Button>("FontAdd").ToolTip = L.T("설치하지 않고 이 위젯에서만 씁니다");
            Find<Button>("FontRemove").Click += delegate { RemoveFont(); };

            TextBox search = Find<TextBox>("FontSearch");
            search.TextChanged += delegate
            {
                Find<UIElement>("FontSearchHint").Visibility = search.Text == "" ? Visibility.Visible : Visibility.Collapsed;
                FilterFonts();
                if (search.IsKeyboardFocused && search.Text != "") c.IsDropDownOpen = true;
            };
            // 검색칸에서 아래 화살표나 Enter로 목록으로 넘어감
            search.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key != Key.Down && e.Key != Key.Return) return;
                e.Handled = true;
                c.IsDropDownOpen = true;
                if (c.SelectedItem == null && c.Items.Count > 0) c.SelectedIndex = 0;
                c.Focus();
            };
        }

        // 추가한 글꼴을 맨 위에, 그 아래 설치된 글꼴
        void FillFonts()
        {
            List<FontItem> items = new List<FontItem>();
            XmlLanguage korean = XmlLanguage.GetLanguage("ko-kr");
            foreach (FontFamily f in Fonts.SystemFontFamilies)
            {
                string name;
                if (!f.FamilyNames.TryGetValue(korean, out name)) name = f.Source;
                items.Add(new FontItem(name, f));
            }
            items.Sort(delegate(FontItem a, FontItem b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCulture); });
            items.InsertRange(0, FontFiles.List());
            Find<ComboBox>("Font").ItemsSource = items;
            FilterFonts();
        }

        // 한국어 이름과 영어 이름 어느 쪽으로 찾아도 됨. 띄어쓰기와 대소문자는 무시
        void FilterFonts()
        {
            string query = Squash(Find<TextBox>("FontSearch").Text);
            System.ComponentModel.ICollectionView view = System.Windows.Data.CollectionViewSource.GetDefaultView(Find<ComboBox>("Font").ItemsSource);
            if (view == null) return;
            view.Filter = query == "" ? null : new Predicate<object>(delegate(object o)
            {
                FontItem f = (FontItem)o;
                string english = f.Family.Source.Substring(f.Family.Source.LastIndexOf('#') + 1);
                return Squash(f.Name).Contains(query) || Squash(english).Contains(query);
            });
        }

        static string Squash(string text) { return text.Replace(" ", "").ToLowerInvariant(); }

        void AddFonts()
        {
            Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog();
            dlg.Title = L.T("추가할 글꼴 파일 선택");
            dlg.Filter = L.T("글꼴|*.ttf;*.otf;*.ttc|모든 파일|*.*");
            dlg.Multiselect = true;
            if (dlg.ShowDialog(win) != true) return;
            string first = null;
            List<string> failed = new List<string>();
            foreach (string path in dlg.FileNames)
            {
                try
                {
                    string added = FontFiles.Add(path);
                    if (first == null) first = added;
                }
                catch (Exception) { failed.Add(Path.GetFileName(path)); }
            }
            if (failed.Count > 0)
                Program.ShowMessage(L.T("글꼴로 열 수 없는 파일입니다. TTF, OTF 글꼴 파일을 선택해 주세요.") + "\n\n" + string.Join("\n", failed.ToArray()));
            if (first == null) return;
            FillFonts();
            Style.Font = first;     // 지금 고치는 글자에 바로 적용
            Apply(layoutChanged);
        }

        void RemoveFont()
        {
            string source = Style.Font;
            if (!FontFiles.IsCustom(source)) return;
            FontItem item = Find<ComboBox>("Font").SelectedItem as FontItem;
            string name = item != null ? item.Name : source;
            string ask = string.Format(L.T("'{0}' 글꼴을 위젯에서 제거할까요?\n이 글꼴을 쓰던 글자는 기본 글꼴로 바뀝니다."), name);
            // 프리셋이 이 글꼴을 쓰면 알림. 지우면 그 프리셋을 불러올 때 기본 글꼴로 보임
            List<string> presets = cfg.PresetsUsingFont(FontFiles.LocationOf(source));
            if (presets.Count > 0)
                ask += "\n\n" + string.Format(L.T("이 글꼴을 쓰는 프리셋이 있습니다: {0}\n지우면 이 프리셋을 불러올 때 기본 글꼴로 보입니다."), string.Join(", ", presets.ToArray()));
            if (MessageBox.Show(win, ask, L.T("게이머용 시계 위젯"), MessageBoxButton.YesNo,
                presets.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            if (!FontFiles.Remove(source))
            {
                Program.ShowMessage(L.T("글꼴 파일을 지우지 못했습니다. 위젯을 다시 시작한 뒤 해 보세요."));
                return;
            }
            // 같은 파일(폴더)을 쓰던 글자는 모두 기본 글꼴로
            string location = FontFiles.LocationOf(source);
            foreach (TextStyle s in cfg.Styles.Values)
                if (FontFiles.LocationOf(s.Font) == location) s.Font = "Segoe UI";
            FillFonts();
            Apply(layoutChanged);
        }

        void OpenTab(string header)
        {
            foreach (TabItem t in Find<TabControl>("Tabs").Items) if ((string)t.Header == L.T(header)) t.IsSelected = true;
        }

        public void OpenColor(string target) { Show(); editing = target; OpenTab("색상"); Sync(); }
        public void OpenText(string newKind) { Show(); kind = newKind; OpenTab("글자"); Sync(); }
        public void OpenFeatures() { Show(); OpenTab("기능"); }
        public void ShowTab(string header) { Show(); OpenTab(header); }

        static void AddChoice(ComboBox c, string text, string tag)
        {
            ComboBoxItem i = new ComboBoxItem();
            i.Content = text;
            i.Tag = tag;
            c.Items.Add(i);
        }

        void BuildTargets()
        {
            ComboBox target = Find<ComboBox>("ColorTarget"), kinds = Find<ComboBox>("Kind");
            AddChoice(target, L.T("바탕"), "Back");
            AddChoice(target, L.T("기본 글자 (모든 글자)"), "Text");
            foreach (string[] k in Settings.TextKinds)
            {
                AddChoice(kinds, L.T(k[1]), k[0]);
                AddChoice(target, L.T(k[1]) + L.T(" 글자"), "글자:" + k[0]);
            }
            AddChoice(target, L.T("시스템 사용량 막대"), "Bar");
            AddChoice(target, L.T("아날로그 시계 초침"), "Accent");
            AddChoice(target, L.T("완료한 할 일 버튼"), "CheckDone");
            AddChoice(target, L.T("남은 할 일 버튼"), "CheckTodo");
            AddChoice(target, L.T("위젯 테두리"), "Border");
            foreach (string[] k in Settings.TextKinds) if (k[0] != "Shortcut") AddChoice(target, L.T(k[1]) + L.T(" 글자 테두리"), "테두리:" + k[0]);
            // 고르는 대상만 바뀌고 설정은 그대로
            target.SelectionChanged += delegate { if (!syncing) { editing = (string)((ComboBoxItem)target.SelectedItem).Tag; Sync(); } };
            kinds.SelectionChanged += delegate { if (!syncing) { kind = (string)((ComboBoxItem)kinds.SelectedItem).Tag; Sync(); } };
        }

        void HookLayout(string name, double step, Action<double> set) { HookSlider(name, step, set, layoutChanged); }
        void HookSlider(string name, double step, Action<double> set) { HookSlider(name, step, set, colorsChanged); }

        void HookSlider(string name, double step, Action<double> set, Action changed)
        {
            Slider s = Find<Slider>(name);
            s.ValueChanged += delegate { if (!syncing) { set(Math.Round(s.Value / step) * step); Apply(changed); } };
        }

        void SetChannel(string name, byte value)
        {
            Find<Slider>("S" + name).Value = value;
            Find<TextBox>("V" + name).Text = value.ToString();
        }

        int Channel(string name) { return (int)Math.Round(Find<Slider>("S" + name).Value); }

        public void Show()
        {
            if (win != null) { win.Activate(); return; }
            win = Program.LoadWindow("Style.xaml");
            editing = "Back";

            BuildToggles();
            BuildAlign();
            BuildFonts();
            BuildTargets();
            HookValueBoxes();
            features.Build(Find<Panel>("Features"));
            grid.Build(Find<Panel>("GridTab"));
            // 영어 화면에서는 영어 요일 항목이 겹치므로 뺌
            if (L.English) for (int i = 0; i < 2; i++) Find<ComboBox>("DayFormat").Items.RemoveAt(3);
            ComboBox language = Find<ComboBox>("Language");
            language.SelectionChanged += delegate
            {
                if (syncing || language.SelectedItem == null) return;
                string tag = (string)((ComboBoxItem)language.SelectedItem).Tag;
                // 목록이 닫힌 뒤에 창을 다시 만듦
                if (tag != cfg.Language) win.Dispatcher.BeginInvoke(new Action(delegate { setLanguage(tag); }));
            };
            foreach (Toggle t in toggles) if (t.Text == "날짜" || t.Text == "연도" || t.Text == "요일") AddCheck(Find<Panel>("DateToggles"), t);
            HookTag("Weight", delegate(string v) { Style.Weight = v; });
            HookTag("DateFormat", delegate(string v) { cfg.DateFormat = v; });
            HookTag("DayFormat", delegate(string v) { cfg.DayFormat = v; });
            HookTag("DayPlace", delegate(string v) { cfg.DayPlace = v; });
            HookTag("DatePlace", delegate(string v) { cfg.DatePlace = v; });
            CheckBox showSystem = Find<CheckBox>("ShowSystem"), follow = Find<CheckBox>("ColorFollow"), barFollow = Find<CheckBox>("BarFollow");
            follow.Click += delegate { Style.Color = follow.IsChecked == true ? "" : cfg.TextColor; Apply(layoutChanged); };
            barFollow.Click += delegate { cfg.BarColor = barFollow.IsChecked == true ? "" : OutlinedText.ColorOf(cfg, "System"); Apply(layoutChanged); };
            Find<Button>("ColorPick").Click += delegate { OpenColor("글자:" + kind); };
            Find<Button>("BarPick").Click += delegate { OpenColor("Bar"); };
            Find<Button>("EditDate").Click += delegate { OpenText("Date"); };
            Find<Button>("EditDay").Click += delegate { OpenText("Day"); };
            Find<Button>("EditSystem").Click += delegate { OpenText("System"); };
            Find<Button>("ApplyAll").Click += delegate
            {
                TextStyle from = Style;
                foreach (TextStyle to in cfg.Styles.Values) { to.Font = from.Font; to.Weight = from.Weight; to.Color = from.Color; }
                Apply(layoutChanged);
            };
            showSystem.Click += delegate { cfg.ShowSystem = showSystem.IsChecked == true; Apply(layoutChanged); };
            HookLayout("ClockSize", 1, delegate(double v) { Style.Size = v; });
            HookLayout("Outline", 0.5, delegate(double v) { Style.OutlineWidth = v; cfg.ShowOutline = true; });
            HookLayout("ShiftX", 1, delegate(double v) { Style.OffsetX = v; });
            HookLayout("ShiftY", 1, delegate(double v) { Style.OffsetY = v; });
            HookLayout("MinWidth", 5, delegate(double v) { cfg.MinWidth = v; });
            HookLayout("MinHeight", 5, delegate(double v) { cfg.MinHeight = v; });
            HookLayout("Scale", 5, delegate(double v) { cfg.Scale = v / 100; });
            HookLayout("OffsetX", 1, delegate(double v) { cfg.OffsetX = v; });
            HookLayout("OffsetY", 1, delegate(double v) { cfg.OffsetY = v; });
            HookLayout("SystemColumns", 1, delegate(double v) { cfg.SystemColumns = (int)v; });
            HookLayout("SystemGapX", 1, delegate(double v) { cfg.SystemGapX = v; });
            HookLayout("SystemGapY", 1, delegate(double v) { cfg.SystemGapY = v; });
            Find<Button>("SystemUp").Click += delegate { MoveSystem(-1); };
            Find<Button>("SystemDown").Click += delegate { MoveSystem(1); };
            Find<Button>("SystemOrderReset").Click += delegate { cfg.SystemOrder = ""; FillSystemOrder(null); Apply(layoutChanged); };
            Find<Button>("OutlinePick").Click += delegate { OpenColor("테두리:" + kind); };

            ControlTemplate flat = (ControlTemplate)XamlReader.Parse(FlatButton);
            foreach (string[] item in Pastels)
            {
                string[] p = item;
                Button b = new Button();
                b.Template = flat; b.Content = L.T(p[0]); b.Height = 36; b.Margin = new Thickness(3); b.Cursor = Cursors.Hand;
                b.Background = Program.MakeBrush(p[1]);
                b.Foreground = Program.MakeBrush(p[2]);
                b.Click += delegate { SetAll(p[1], p[2]); };
                Find<Panel>("Combos").Children.Add(b);
                AddSwatch(flat, p[1]);
            }
            foreach (string hex in new string[] { "#FFFFFF", "#3A3F4B", "#000000" }) AddSwatch(flat, hex);

            foreach (string item in new string[] { "R", "G", "B" })
            {
                string name = item;
                TextBox box = Find<TextBox>("V" + name);
                Find<Slider>("S" + name).ValueChanged += delegate
                {
                    if (!syncing) SetTarget(string.Format("#{0:X2}{1:X2}{2:X2}", Channel("R"), Channel("G"), Channel("B")));
                };
                box.LostKeyboardFocus += delegate
                {
                    if (win == null) return;
                    int n;
                    if (int.TryParse(box.Text, out n)) Find<Slider>("S" + name).Value = Math.Min(255, Math.Max(0, n));
                    Sync();
                };
            }
            TextBox hexBox = Find<TextBox>("Hex");
            hexBox.LostKeyboardFocus += delegate
            {
                if (win == null) return;
                string t = "#" + hexBox.Text.Trim().TrimStart('#');
                if (Regex.IsMatch(t, "^#[0-9A-Fa-f]{6}$")) SetTarget(t); else Sync();
            };
            // Enter 키로 숫자와 색상 코드 적용
            win.PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Return && e.OriginalSource is TextBox) Keyboard.ClearFocus(); };

            HookSlider("Trans", 1, delegate(double v) { cfg.Transparency = v; cfg.ShowBack = true; });
            HookSlider("Tint", 1, delegate(double v) { cfg.PhotoTint = v; });
            HookSlider("Radius", 1, delegate(double v) { cfg.CornerRadius = v; });
            HookSlider("Edge", 0.5, delegate(double v) { cfg.BorderWidth = v; cfg.ShowBorder = true; });
            HookSlider("EdgeTrans", 1, delegate(double v) { cfg.BorderTransparency = v; });
            foreach (int item in CornerBits)
            {
                int bit = item;
                Find<CheckBox>("Corner" + bit).Click += delegate { cfg.Corners ^= bit; Apply(colorsChanged); };
            }
            Find<Button>("EdgePick").Click += delegate { OpenColor("Border"); };
            Find<Button>("PhotoPick").Click += delegate { PickPhoto(); };
            Find<Button>("PhotoClear").Click += delegate
            {
                string old = cfg.Photo;
                cfg.Photo = "";
                cfg.DeleteIfUnused(old);
                Apply(photoChanged);
            };

            win.Closed += delegate { win = null; };
            Sync();
            win.Show();
            win.Activate();
        }

        // 언어를 바꿨을 때 같은 자리, 같은 탭으로 창을 다시 만듦
        public void Reload()
        {
            if (win == null) return;
            double x = win.Left, y = win.Top;
            int tab = Find<TabControl>("Tabs").SelectedIndex;
            win.Close();
            Show();
            win.Left = x;
            win.Top = y;
            Find<TabControl>("Tabs").SelectedIndex = tab;
        }

        void SetAll(string back, string text)
        {
            cfg.BackColor = back;
            cfg.TextColor = text;
            cfg.BarColor = "";
            foreach (TextStyle s in cfg.Styles.Values) s.Color = "";
            Apply(colorsChanged);
        }

        void AddSwatch(ControlTemplate flat, string hex)
        {
            Button b = new Button();
            b.Template = flat; b.Height = 22; b.Margin = new Thickness(2); b.Cursor = Cursors.Hand; b.ToolTip = hex;
            b.Background = Program.MakeBrush(hex);
            b.Click += delegate { SetTarget(hex); };
            Find<Panel>("Swatches").Children.Add(b);
        }

        void PickPhoto()
        {
            Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog();
            dlg.Title = L.T("바탕에 넣을 사진 선택");
            dlg.Filter = L.T("사진|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.heic|모든 파일|*.*");
            if (dlg.ShowDialog(win) != true) return;
            try { ReadPhoto(dlg.FileName); }
            catch (Exception)
            {
                Program.ShowMessage(L.T("이 파일은 사진으로 열 수 없습니다. JPG, PNG, BMP 사진을 선택해 주세요."));
                return;
            }
            // 원본을 옮기거나 지워도 유지되도록 복사해 둠. 프리셋이 예전 사진을 쓸 수 있으므로 사진마다 이름을 따로 둠
            Directory.CreateDirectory(Settings.Folder);
            string name = "background-" + Guid.NewGuid().ToString("N").Substring(0, 8) + Path.GetExtension(dlg.FileName).ToLowerInvariant();
            File.WriteAllBytes(Path.Combine(Settings.Folder, name), File.ReadAllBytes(dlg.FileName));
            string old = cfg.Photo;
            cfg.Photo = name;
            cfg.DeleteIfUnused(old);
            cfg.ShowPhoto = cfg.ShowBack = true;
            Apply(photoChanged);
        }

        public static BitmapSource ReadPhoto(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            double angle = 0;
            try
            {
                // 휴대폰 사진의 회전 정보
                BitmapFrame frame = BitmapFrame.Create(new MemoryStream(bytes), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                BitmapMetadata meta = frame.Metadata as BitmapMetadata;
                object o = meta == null ? null : meta.GetQuery("/app1/ifd/{ushort=274}");
                int v = o == null ? 1 : Convert.ToInt32(o);
                angle = v == 3 ? 180 : v == 6 ? 90 : v == 8 ? 270 : 0;
            }
            catch (Exception) { }

            BitmapImage img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.StreamSource = new MemoryStream(bytes);
            img.DecodePixelWidth = 1400;
            img.EndInit();
            if (angle == 0) return img;
            return new TransformedBitmap(img, new RotateTransform(angle));
        }
    }
}
