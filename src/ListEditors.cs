using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ClockWidget
{
    // D-day, 체크리스트 편집 창. 고치는 즉시 위젯에 반영됨
    class ListEditors
    {
        readonly Settings cfg;
        readonly Action changed;
        Window ddays, checks;
        StackPanel ddayRows, checkRows;

        public ListEditors(Settings cfg, Action changed)
        {
            this.cfg = cfg;
            this.changed = changed;
        }

        void Changed()
        {
            cfg.Dirty = true;
            changed();
        }

        static Window MakeWindow(string title, double width, out StackPanel rows, out DockPanel bottom, string note)
        {
            Window w = new Window();
            w.Title = L.T(title);
            w.Width = width;
            w.Height = 480;
            w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            w.FontFamily = new FontFamily("Segoe UI, Malgun Gothic");
            w.FontSize = 14;
            w.Background = Program.MakeBrush("#FAFAFC");
            DockPanel root = new DockPanel();
            root.Margin = new Thickness(20, 16, 20, 16);
            bottom = new DockPanel();
            bottom.Margin = new Thickness(0, 12, 0, 0);
            DockPanel.SetDock(bottom, Dock.Bottom);
            root.Children.Add(bottom);
            if (note != null)
            {
                TextBlock n = new TextBlock();
                n.Text = L.T(note);
                n.FontSize = 12;
                n.Foreground = Program.MakeBrush("#6B7280");
                n.TextWrapping = TextWrapping.Wrap;
                n.Margin = new Thickness(0, 0, 0, 10);
                DockPanel.SetDock(n, Dock.Top);
                root.Children.Add(n);
            }
            rows = new StackPanel();
            ScrollViewer scroll = new ScrollViewer();
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroll.Content = rows;
            root.Children.Add(scroll);
            w.Content = root;
            return w;
        }

        static Button SmallButton(string text, string tip, Action run)
        {
            Button b = new Button();
            b.Content = text;
            b.Width = 30;
            b.Margin = new Thickness(4, 0, 0, 0);
            b.Focusable = false;
            if (tip != null) b.ToolTip = L.T(tip);
            b.Click += delegate { run(); };
            return b;
        }

        static void Swap<T>(List<T> list, int i, int j)
        {
            if (i < 0 || j < 0 || i >= list.Count || j >= list.Count) return;
            T t = list[i]; list[i] = list[j]; list[j] = t;
        }

        // 언어를 바꿨을 때 열려 있는 창을 같은 자리에 다시 만듦
        public void ReloadEditors()
        {
            if (ddays != null)
            {
                double x = ddays.Left, y = ddays.Top, w = ddays.Width, h = ddays.Height;
                ddays.Close();
                ShowDDays();
                ddays.Left = x; ddays.Top = y; ddays.Width = w; ddays.Height = h;
            }
            if (checks != null)
            {
                double x = checks.Left, y = checks.Top, w = checks.Width, h = checks.Height;
                checks.Close();
                ShowChecklist();
                checks.Left = x; checks.Top = y; checks.Width = w; checks.Height = h;
            }
        }

        // ---------- D-day ----------
        public void ShowDDays()
        {
            if (ddays != null) { ddays.Activate(); return; }
            DockPanel bottom;
            ddays = MakeWindow("D-day", 600, out ddayRows, out bottom, "이름과 날짜를 정하면 위젯에 D-12, D-Day, D+3처럼 나옵니다. '매년'을 켜면 생일처럼 해마다 다시 셉니다.");
            Button add = new Button();
            add.Content = L.T("+ D-day 추가");
            add.Padding = new Thickness(14, 5, 14, 5);
            add.HorizontalAlignment = HorizontalAlignment.Left;
            add.Click += delegate
            {
                DDay x = new DDay();
                x.Date = DateTime.Today.AddDays(30);
                cfg.DDays.Add(x);
                cfg.ShowDDay = true;
                Changed();
                FillDDays();
            };
            bottom.Children.Add(add);
            ddays.Closed += delegate { ddays = null; };
            FillDDays();
            ddays.Show();
            ddays.Activate();
        }

        void FillDDays()
        {
            if (ddays == null) return;
            ddayRows.Children.Clear();
            for (int n = 0; n < cfg.DDays.Count; n++)
            {
                DDay x = cfg.DDays[n];
                int index = n;
                DockPanel row = new DockPanel();
                row.Margin = new Thickness(0, 3, 0, 3);
                StackPanel right = new StackPanel();
                right.Orientation = Orientation.Horizontal;
                DockPanel.SetDock(right, Dock.Right);
                DatePicker date = new DatePicker();
                date.SelectedDate = x.Date;
                date.Width = 130;
                date.SelectedDateChanged += delegate { if (date.SelectedDate.HasValue) { x.Date = date.SelectedDate.Value.Date; Changed(); } };
                CheckBox yearly = new CheckBox();
                yearly.Content = L.T("매년");
                yearly.IsChecked = x.Yearly;
                yearly.VerticalAlignment = VerticalAlignment.Center;
                yearly.Margin = new Thickness(10, 0, 4, 0);
                yearly.Click += delegate { x.Yearly = yearly.IsChecked == true; Changed(); };
                right.Children.Add(date);
                right.Children.Add(yearly);
                right.Children.Add(SmallButton("▲", "위로", delegate { Swap(cfg.DDays, index, index - 1); Changed(); FillDDays(); }));
                right.Children.Add(SmallButton("▼", "아래로", delegate { Swap(cfg.DDays, index, index + 1); Changed(); FillDDays(); }));
                right.Children.Add(SmallButton("✕", "삭제", delegate { cfg.DDays.Remove(x); Changed(); FillDDays(); }));
                TextBox name = new TextBox();
                name.Text = x.Name;
                name.VerticalContentAlignment = VerticalAlignment.Center;
                name.Margin = new Thickness(0, 0, 8, 0);
                name.TextChanged += delegate { x.Name = name.Text; Changed(); };
                row.Children.Add(right);
                row.Children.Add(name);
                ddayRows.Children.Add(row);
                if (x.Name == "" && n == cfg.DDays.Count - 1) name.Loaded += delegate { name.Focus(); };
            }
            if (cfg.DDays.Count == 0) ddayRows.Children.Add(Empty("등록된 D-day가 없습니다."));
        }

        static TextBlock Empty(string text)
        {
            TextBlock t = new TextBlock();
            t.Text = L.T(text);
            t.Foreground = Program.MakeBrush("#6B7280");
            return t;
        }

        // ---------- 체크리스트 ----------
        public void ShowChecklist()
        {
            if (checks != null) { checks.Activate(); return; }
            DockPanel bottom;
            checks = MakeWindow("체크리스트", 640, out checkRows, out bottom, "위젯에서 항목을 누르면 완료로 표시됩니다. 완료한 항목은 매일 정한 초기화 시각이 지나면 다시 할 일로 돌아옵니다.");
            Button clear = new Button();
            clear.Content = L.T("완료한 항목 지우기");
            clear.Padding = new Thickness(12, 5, 12, 5);
            clear.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(clear, Dock.Right);
            clear.Click += delegate { cfg.Checklist.RemoveAll(delegate(CheckItem c) { return c.Done; }); Changed(); FillChecklist(); };
            Button add = new Button();
            add.Content = L.T("추가");
            add.Padding = new Thickness(14, 5, 14, 5);
            add.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(add, Dock.Right);
            // 새 항목의 초기화 시각. 기본은 하루가 시작하는 0시
            string newReset = "00:00";
            ComboBox reset = ResetBox(newReset, delegate(string v) { newReset = v; });
            reset.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(reset, Dock.Right);
            TextBlock resetLabel = new TextBlock();
            resetLabel.Text = L.T("초기화");
            resetLabel.Foreground = Program.MakeBrush("#6B7280");
            resetLabel.VerticalAlignment = VerticalAlignment.Center;
            resetLabel.Margin = new Thickness(10, 0, 0, 0);
            DockPanel.SetDock(resetLabel, Dock.Right);
            TextBox input = new TextBox();
            input.VerticalContentAlignment = VerticalAlignment.Center;
            Action addItem = delegate
            {
                if (input.Text.Trim() == "") return;
                CommitReset(reset);
                CheckItem c = new CheckItem();
                c.Text = input.Text.Trim();
                c.Reset = newReset;
                cfg.Checklist.Add(c);
                cfg.ShowChecklist = true;
                input.Text = "";
                Changed();
                FillChecklist();
                input.Focus();
            };
            add.Click += delegate { addItem(); };
            input.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Return) { e.Handled = true; addItem(); } };
            bottom.Children.Add(clear);
            bottom.Children.Add(add);
            bottom.Children.Add(reset);
            bottom.Children.Add(resetLabel);
            bottom.Children.Add(input);
            checks.Closed += delegate { checks = null; };
            FillChecklist();
            checks.Show();
            checks.Activate();
            input.Focus();
        }

        static readonly string[] ResetChoices = { "00:00", "04:00", "05:00", "06:00", "09:00" };

        // 초기화 시각 칸. 목록에서 고르거나 "6:30"처럼 직접 적음. set에는 "HH:mm" 또는 ""(초기화 안 함)이 감
        static ComboBox ResetBox(string value, Action<string> set)
        {
            ComboBox box = new ComboBox();
            box.IsEditable = true;
            box.Width = 120;
            box.VerticalContentAlignment = VerticalAlignment.Center;
            box.ToolTip = L.T("완료한 항목이 매일 이 시각에 다시 할 일로 돌아옵니다. 직접 적을 수도 있습니다.");
            box.Items.Add(L.T("초기화 안 함"));
            foreach (string s in ResetChoices) box.Items.Add(s);
            box.Text = value == "" ? L.T("초기화 안 함") : value;
            ResetState state = new ResetState();
            state.Value = value;
            state.Set = set;
            box.Tag = state;
            box.SelectionChanged += delegate
            {
                string picked = box.SelectedItem as string;
                if (picked == null) return;
                state.Value = picked == L.T("초기화 안 함") ? "" : picked;
                set(state.Value);
            };
            box.LostKeyboardFocus += delegate { CommitReset(box); };
            box.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Return) { e.Handled = true; CommitReset(box); } };
            return box;
        }

        class ResetState
        {
            public string Value;
            public Action<string> Set;
        }

        // 적은 글자를 시각으로 읽어 반영. 알아볼 수 없으면 마지막 값으로 되돌림
        static void CommitReset(ComboBox box)
        {
            ResetState state = box.Tag as ResetState;
            if (state == null) return;
            string none = L.T("초기화 안 함");
            string text = box.Text.Trim();
            string v = text == none || text == "-" ? "" : CheckItem.NormalizeReset(text);
            if (v == null) v = state.Value;
            state.Value = v;
            state.Set(v);
            string shown = v == "" ? none : v;
            if (box.Text != shown) box.Text = shown;
        }

        // 위젯에서 완료 표시를 바꿨을 때도 부름
        public void FillChecklist()
        {
            if (checks == null) return;
            checkRows.Children.Clear();
            for (int n = 0; n < cfg.Checklist.Count; n++)
            {
                CheckItem x = cfg.Checklist[n];
                int index = n;
                DockPanel row = new DockPanel();
                row.Margin = new Thickness(0, 3, 0, 3);
                // 라디오 버튼 모양이지만 항목마다 따로 켜고 끔
                RadioButton done = new RadioButton();
                done.GroupName = x.Id;
                done.IsChecked = x.Done;
                done.VerticalAlignment = VerticalAlignment.Center;
                done.Margin = new Thickness(0, 0, 8, 0);
                done.Click += delegate { x.SetDone(!x.Done, DateTime.Now); done.IsChecked = x.Done; Changed(); };
                DockPanel.SetDock(done, Dock.Left);
                StackPanel right = new StackPanel();
                right.Orientation = Orientation.Horizontal;
                DockPanel.SetDock(right, Dock.Right);
                ComboBox reset = ResetBox(x.Reset, delegate(string v) { if (x.Reset == v) return; x.Reset = v; Changed(); });
                reset.Margin = new Thickness(8, 0, 4, 0);
                right.Children.Add(reset);
                right.Children.Add(SmallButton("▲", "위로", delegate { Swap(cfg.Checklist, index, index - 1); Changed(); FillChecklist(); }));
                right.Children.Add(SmallButton("▼", "아래로", delegate { Swap(cfg.Checklist, index, index + 1); Changed(); FillChecklist(); }));
                right.Children.Add(SmallButton("✕", "삭제", delegate { cfg.Checklist.Remove(x); Changed(); FillChecklist(); }));
                TextBox text = new TextBox();
                text.Text = x.Text;
                text.VerticalContentAlignment = VerticalAlignment.Center;
                text.TextChanged += delegate { x.Text = text.Text; Changed(); };
                row.Children.Add(done);
                row.Children.Add(right);
                row.Children.Add(text);
                checkRows.Children.Add(row);
            }
            if (cfg.Checklist.Count == 0) checkRows.Children.Add(Empty("할 일이 없습니다. 아래 칸에 적고 Enter를 누르세요."));
        }
    }
}
