using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ClockWidget
{
    // 설정 창의 '배치' 탭: 자동 배치 격자(행×열)와 블록마다 차지할 영역을 정함
    class GridEditor
    {
        const double Cell = 64, Gap = 4;

        static readonly Dictionary<string, string> Colors = new Dictionary<string, string>
        {
            { "Clock", "#CBE7FB" }, { "System", "#DDF2C4" }, { "Shortcuts", "#FFDFC8" }, { "Calendar", "#DDD3F7" },
            { "DDay", "#FFD6E0" }, { "Checklist", "#C9F2E0" }, { "Weather", "#FFF4BD" }, { "Media", "#F0D3F2" }
        };

        readonly Settings cfg;
        readonly FeatureHooks hooks;
        GridSpec spec;
        Canvas canvas;
        ComboBox rowsBox, colsBox;
        Rectangle selection;
        bool syncing, dragging;
        int startR, startC, endR, endC;

        public GridEditor(Settings cfg, FeatureHooks hooks)
        {
            this.cfg = cfg;
            this.hooks = hooks;
        }

        void Load()
        {
            spec = GridSpec.Parse(cfg.GridAreas) ?? GridSpec.FromDocks(cfg);
        }

        // 설정에서 다시 읽어 화면에 반영 (프리셋 등으로 바뀌었을 때)
        public void Sync()
        {
            if (canvas == null) return;
            if (cfg.GridAreas != lastWritten) trimmed.Clear();     // 다른 곳(프리셋 등)에서 배치가 바뀌면 줄이기 전 기억은 버림
            Load();
            Refresh();
            foreach (Action a in spacingSyncs) a();
        }

        void Changed()
        {
            cfg.GridAreas = spec.ToString();
            lastWritten = cfg.GridAreas;
            cfg.Dirty = true;
            hooks.Layout();
            Load();     // 위젯이 빠진 블록을 빈 칸에 넣었을 수도 있음
            lastWritten = cfg.GridAreas;
            Refresh();
        }

        // ---------- 행·열 수 바꾸기 ----------
        // 행·열을 줄여 격자 밖으로 나가거나 잘린 영역(줄이기 전 모양과 테두리·배경 그대로).
        // 다시 늘려 들어갈 자리가 비어 있으면 되살림. 설정 창이 떠 있는 동안만 기억
        readonly List<GridArea> trimmed = new List<GridArea>();
        string lastWritten;

        static GridArea Clone(GridArea a)
        {
            GridArea n = new GridArea();
            n.CopyStyle(a);
            n.Key = a.Key; n.Row = a.Row; n.Col = a.Col; n.RowSpan = a.RowSpan; n.ColSpan = a.ColSpan;
            return n;
        }

        void Forget(string key) { trimmed.RemoveAll(delegate(GridArea t) { return t.Key == key; }); }

        // 줄이면 빠지는 블록이 있으면 먼저 물어봄. 아니요면 콤보 상자를 되돌림
        void ResizeTo(int rows, int cols)
        {
            List<string> lost = new List<string>();
            foreach (GridArea a in spec.Areas) if (a.Row >= rows || a.Col >= cols) lost.Add(GridSpec.NameOf(a.Key));
            if (lost.Count > 0 && MessageBox.Show(Window.GetWindow(canvas),
                    string.Format(L.T("행이나 열을 줄이면 이 블록이 배치에서 빠집니다: {0}\n계속할까요? 다시 늘리면 같은 자리에 돌아옵니다."), string.Join(", ", lost.ToArray())),
                    L.T("게이머용 시계 위젯"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                Refresh();
                return;
            }
            Resize(rows, cols);
            Changed();
        }

        // 행·열 수를 바꾸고(줄일 때는 잘리는 영역을 기억) 늘린 자리에 기억해 둔 영역을 되살림
        void Resize(int rows, int cols)
        {
            foreach (GridArea a in spec.Areas)
            {
                if (a.Row + a.RowSpan <= rows && a.Col + a.ColSpan <= cols) continue;
                GridArea old = trimmed.Find(delegate(GridArea t) { return t.Key == a.Key; });
                if (old != null && old.Row == a.Row && old.Col == a.Col) continue;   // 이미 더 큰 원래 모양을 기억함
                Forget(a.Key);
                trimmed.Add(Clone(a));
            }
            spec.Resize(rows, cols);
            foreach (GridArea t in new List<GridArea>(trimmed))
            {
                GridArea cur = spec.Find(t.Key);
                if (cur != null && (cur.Row != t.Row || cur.Col != t.Col)) { trimmed.Remove(t); continue; }   // 사용자가 다른 자리에 놓음
                if (t.Row >= spec.Rows || t.Col >= spec.Cols) continue;      // 아직 밖
                int rs = Math.Min(t.RowSpan, spec.Rows - t.Row), cs = Math.Min(t.ColSpan, spec.Cols - t.Col);
                bool full = rs == t.RowSpan && cs == t.ColSpan;
                if (cur != null && cur.RowSpan >= rs && cur.ColSpan >= cs) { if (full) trimmed.Remove(t); continue; }
                bool free = true;
                foreach (GridArea x in spec.Areas) if (x != cur && x.Overlaps(t.Row, t.Col, rs, cs)) { free = false; break; }
                if (!free) continue;
                if (cur == null) { cur = Clone(t); spec.Areas.Add(cur); }
                cur.RowSpan = rs; cur.ColSpan = cs;
                if (full) trimmed.Remove(t);
            }
        }

        void Refresh()
        {
            syncing = true;
            try
            {
                rowsBox.SelectedIndex = spec.Rows - 1;
                colsBox.SelectedIndex = spec.Cols - 1;
            }
            finally { syncing = false; }
            Draw();
        }

        // ---------- 만들기 ----------
        static TextBlock Note(string text)
        {
            TextBlock t = new TextBlock();
            t.Text = text;
            t.FontSize = 12;
            t.Foreground = Program.MakeBrush("#6B7280");
            t.TextWrapping = TextWrapping.Wrap;
            t.Margin = new Thickness(0, 4, 0, 2);
            return t;
        }

        ComboBox Count(Action<int> set)
        {
            ComboBox c = new ComboBox();
            c.Width = 60;
            c.VerticalAlignment = VerticalAlignment.Center;
            for (int i = 1; i <= GridSpec.Max; i++) c.Items.Add(i);
            c.SelectionChanged += delegate
            {
                if (syncing || c.SelectedItem == null) return;
                set((int)c.SelectedItem);
            };
            return c;
        }

        static TextBlock Label(string text, double left)
        {
            TextBlock t = new TextBlock();
            t.Text = text;
            t.VerticalAlignment = VerticalAlignment.Center;
            t.Margin = new Thickness(left, 0, 8, 0);
            return t;
        }

        public void Build(Panel host)
        {
            Load();
            StackPanel p = new StackPanel();
            p.Margin = new Thickness(14, 14, 14, 16);
            ScrollViewer scroll = new ScrollViewer();
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroll.MaxHeight = 560;
            scroll.Content = p;
            host.Children.Add(scroll);

            TextBlock head = new TextBlock();
            head.Text = L.T("자동 배치 격자");
            head.FontWeight = FontWeights.SemiBold;
            head.Margin = new Thickness(0, 0, 0, 6);
            p.Children.Add(head);

            rowsBox = Count(delegate(int n) { ResizeTo(n, spec.Cols); });
            colsBox = Count(delegate(int n) { ResizeTo(spec.Rows, n); });
            Button reset = new Button();
            reset.Content = L.T("기본 배치");
            reset.Padding = new Thickness(14, 4, 14, 4);
            reset.Margin = new Thickness(24, 0, 0, 0);
            reset.ToolTip = L.T("지금 켜진 블록으로 격자를 처음부터 다시 만듭니다.");
            reset.Click += delegate { spec = GridSpec.FromDocks(cfg); trimmed.Clear(); Changed(); };
            Button clear = new Button();
            clear.Content = L.T("배치 비우기");
            clear.Padding = new Thickness(14, 4, 14, 4);
            clear.Margin = new Thickness(8, 0, 0, 0);
            clear.ToolTip = L.T("격자에서 블록을 모두 뺍니다. 행과 열 수는 그대로입니다.");
            clear.Click += delegate { spec.Areas.Clear(); trimmed.Clear(); Changed(); };
            StackPanel top = new StackPanel();
            top.Orientation = Orientation.Horizontal;
            top.Margin = new Thickness(0, 2, 0, 12);
            top.Children.Add(Label(L.T("행"), 0));
            top.Children.Add(rowsBox);
            top.Children.Add(Label(L.T("열"), 18));
            top.Children.Add(colsBox);
            top.Children.Add(reset);
            top.Children.Add(clear);
            p.Children.Add(top);

            canvas = new Canvas();
            canvas.Background = Brushes.Transparent;
            canvas.HorizontalAlignment = HorizontalAlignment.Left;
            canvas.Cursor = Cursors.Cross;
            canvas.Margin = new Thickness(0, 0, 0, 8);
            canvas.MouseLeftButtonDown += Down;
            canvas.MouseMove += Move;
            canvas.MouseLeftButtonUp += Up;
            canvas.LostMouseCapture += delegate { dragging = false; ShowSelection(false); };
            p.Children.Add(canvas);

            p.Children.Add(Note(L.T("칸을 누르거나 여러 칸을 끌어서 고르면 메뉴가 열립니다. 블록 넣기·옮기기, 정렬, 테두리·배경, 비우기를 할 수 있습니다. 여러 칸을 고르면 한 영역으로 합쳐집니다.")));
            p.Children.Add(Note(L.T("블록을 새로 켜면 빈 칸에 저절로 들어갑니다. 비운 블록은 다시 놓을 때까지 위젯에 보이지 않습니다. 꺼진 블록의 자리는 흐리게 보이며, 켜면 그 자리에 나타납니다. 행과 열의 크기는 안에 든 내용에 맞춰집니다.")));
            p.Children.Add(Spacing("블록 사이 간격", 0, 60, delegate { return cfg.GridGap; }, delegate(double v) { cfg.GridGap = v; }));
            p.Children.Add(Spacing("바로가기 아이콘 사이 간격", 0, 40, delegate { return cfg.ShortcutGap; }, delegate(double v) { cfg.ShortcutGap = v; }));
            p.Children.Add(Spacing("바로가기 칸 안쪽 여백", 0, 30, delegate { return cfg.ShortcutPadding; }, delegate(double v) { cfg.ShortcutPadding = v; }));
            p.Children.Add(Spacing("시스템 항목 사이 간격", 0, 40, delegate { return cfg.SystemGapX; }, delegate(double v) { cfg.SystemGapX = v; }));
            p.Children.Add(Spacing("시스템 줄 간격", 0, 30, delegate { return cfg.SystemGapY; }, delegate(double v) { cfg.SystemGapY = v; }));
            p.Children.Add(Note(L.T("영역 하나의 안쪽 여백은 그 영역의 테두리·배경에서 정합니다.")));
            Refresh();
        }

        // 간격 슬라이더 한 줄. 숫자를 직접 적어도 됨
        readonly List<Action> spacingSyncs = new List<Action>();

        DockPanel Spacing(string label, double min, double max, Func<double> get, Action<double> set)
        {
            DockPanel row = new DockPanel();
            row.Margin = new Thickness(0, 6, 0, 0);
            TextBlock name = new TextBlock();
            name.Text = L.T(label);
            name.Width = 170;
            name.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(name);
            TextBox box = new TextBox();
            box.Width = 52;
            box.Margin = new Thickness(6, 0, 0, 0);
            box.TextAlignment = TextAlignment.Right;
            box.VerticalContentAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(box, Dock.Right);
            row.Children.Add(box);
            Slider s = new Slider();
            s.Minimum = min; s.Maximum = max; s.LargeChange = 4;
            s.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(s);
            bool busy = false;
            Action show = delegate { busy = true; s.Value = get(); NumberBox.Show(box, get().ToString("0")); busy = false; };
            s.ValueChanged += delegate
            {
                if (busy) return;
                set(Math.Round(s.Value));
                NumberBox.Show(box, Math.Round(s.Value).ToString("0"));
                cfg.Dirty = true;
                hooks.Layout();
            };
            NumberBox.Hook(box, s, null, show);
            spacingSyncs.Add(show);
            show();
            return row;
        }

        // ---------- 그리기 ----------
        static double Pos(int i) { return i * (Cell + Gap); }
        static double Span(int n) { return n * Cell + (n - 1) * Gap; }

        void Draw()
        {
            canvas.Children.Clear();
            canvas.Width = Span(spec.Cols);
            canvas.Height = Span(spec.Rows);
            for (int r = 0; r < spec.Rows; r++)
                for (int c = 0; c < spec.Cols; c++)
                {
                    if (spec.At(r, c) != null) continue;
                    Rectangle e = new Rectangle();
                    e.Width = e.Height = Cell;
                    e.RadiusX = e.RadiusY = 6;
                    e.Fill = Program.MakeBrush("#F1F2F5");
                    e.Stroke = Program.MakeBrush("#C5C9D3");
                    e.StrokeDashArray = new DoubleCollection(new double[] { 3, 3 });
                    Place(e, r, c);
                }
            foreach (GridArea a in spec.Areas)
            {
                bool shown = GridSpec.Shown(cfg, a.Key);
                Border b = new Border();
                b.Width = Span(a.ColSpan);
                b.Height = Span(a.RowSpan);
                b.CornerRadius = new CornerRadius(6);
                string color;
                if (!Colors.TryGetValue(a.Key, out color)) color = "#E5E7EB";
                b.Background = Program.MakeBrush(color);
                b.BorderBrush = Program.MakeBrush(a.Box ? "#2B3240" : "#8A93A5");
                b.BorderThickness = new Thickness(a.Box ? 2 : 1);
                if (!shown) b.Opacity = 0.45;
                Grid g = new Grid();
                TextBlock t = new TextBlock();
                t.Text = GridSpec.NameOf(a.Key) + (shown ? "" : "\n" + L.T("(꺼짐)"));
                t.FontSize = 11;
                t.TextAlignment = TextAlignment.Center;
                t.TextWrapping = TextWrapping.Wrap;
                t.Foreground = Program.MakeBrush("#2B3240");
                t.VerticalAlignment = VerticalAlignment.Center;
                t.HorizontalAlignment = HorizontalAlignment.Center;
                t.Margin = new Thickness(3, 0, 3, 6);
                g.Children.Add(t);
                // 정렬 표시: 아래쪽 작은 막대가 왼쪽/가운데/오른쪽에 붙음
                Rectangle mark = new Rectangle();
                mark.Width = 14;
                mark.Height = 3;
                mark.RadiusX = mark.RadiusY = 1.5;
                mark.Fill = Program.MakeBrush("#4B5563");
                mark.VerticalAlignment = VerticalAlignment.Bottom;
                mark.HorizontalAlignment = a.Align == "Left" ? HorizontalAlignment.Left
                                         : a.Align == "Right" ? HorizontalAlignment.Right : HorizontalAlignment.Center;
                mark.Margin = new Thickness(6, 0, 6, 5);
                g.Children.Add(mark);
                if (a.Box)
                {
                    // 상자 표시: 오른쪽 위에 상자 색·테두리를 담은 작은 네모
                    Border chip = new Border();
                    chip.Width = chip.Height = 12;
                    chip.CornerRadius = new CornerRadius(3);
                    chip.Background = Program.MakeBrush(a.BoxColor);
                    chip.BorderBrush = Program.MakeBrush(a.BorderColor == a.BoxColor ? "#2B3240" : a.BorderColor);
                    chip.BorderThickness = new Thickness(2);
                    chip.HorizontalAlignment = HorizontalAlignment.Right;
                    chip.VerticalAlignment = VerticalAlignment.Top;
                    chip.Margin = new Thickness(0, 4, 4, 0);
                    Border ring = new Border();     // 바깥 선이 있어야 밝은/어두운 색 모두 보임
                    ring.CornerRadius = new CornerRadius(4);
                    ring.BorderBrush = Program.MakeBrush("#4B5563");
                    ring.BorderThickness = new Thickness(1);
                    ring.HorizontalAlignment = HorizontalAlignment.Right;
                    ring.VerticalAlignment = VerticalAlignment.Top;
                    ring.Margin = new Thickness(0, 3, 3, 0);
                    ring.Child = chip;
                    chip.Margin = new Thickness(0);
                    g.Children.Add(ring);
                }
                b.Child = g;
                b.ToolTip = GridSpec.NameOf(a.Key) + " · " + AlignName(a.Align) + (a.Box ? " · " + L.T("테두리") : "");
                Place(b, a.Row, a.Col);
            }
            selection = new Rectangle();
            selection.Fill = Program.MakeBrush("#334F8EF7");
            selection.Stroke = Program.MakeBrush("#4F8EF7");
            selection.StrokeThickness = 2;
            selection.RadiusX = selection.RadiusY = 6;
            selection.IsHitTestVisible = false;
            selection.Visibility = Visibility.Collapsed;
            canvas.Children.Add(selection);
        }

        void Place(FrameworkElement e, int r, int c)
        {
            Canvas.SetLeft(e, Pos(c));
            Canvas.SetTop(e, Pos(r));
            canvas.Children.Add(e);
        }

        static string AlignName(string align)
        {
            return align == "Left" ? L.T("왼쪽") : align == "Right" ? L.T("오른쪽") : L.T("가운데");
        }

        // ---------- 끌어서 고르기 ----------
        void CellAt(Point pt, out int r, out int c)
        {
            r = Math.Max(0, Math.Min(spec.Rows - 1, (int)Math.Floor(pt.Y / (Cell + Gap))));
            c = Math.Max(0, Math.Min(spec.Cols - 1, (int)Math.Floor(pt.X / (Cell + Gap))));
        }

        // 고른 칸. 누르거나 끈 범위가 한 영역 안에만 있으면 그 영역 전체를 고름
        public void Selected(int r1, int c1, int r2, int c2, out int r, out int c, out int rs, out int cs)
        {
            GridArea a = spec.At(r1, c1);
            if (a != null && a == spec.At(r2, c2))
            {
                r = a.Row; c = a.Col; rs = a.RowSpan; cs = a.ColSpan;
                return;
            }
            r = Math.Min(r1, r2); c = Math.Min(c1, c2);
            rs = Math.Abs(r2 - r1) + 1; cs = Math.Abs(c2 - c1) + 1;
        }

        void ShowSelection(bool show)
        {
            if (selection == null) return;
            if (!show) { selection.Visibility = Visibility.Collapsed; return; }
            int r, c, rs, cs;
            Selected(startR, startC, endR, endC, out r, out c, out rs, out cs);
            selection.Width = Span(cs);
            selection.Height = Span(rs);
            Canvas.SetLeft(selection, Pos(c));
            Canvas.SetTop(selection, Pos(r));
            selection.Visibility = Visibility.Visible;
        }

        void Down(object sender, MouseButtonEventArgs e)
        {
            CellAt(e.GetPosition(canvas), out startR, out startC);
            endR = startR; endC = startC;
            dragging = true;
            canvas.CaptureMouse();
            ShowSelection(true);
            e.Handled = true;
        }

        void Move(object sender, MouseEventArgs e)
        {
            if (!dragging) return;
            int r, c;
            CellAt(e.GetPosition(canvas), out r, out c);
            if (r == endR && c == endC) return;
            endR = r; endC = c;
            ShowSelection(true);
        }

        void Up(object sender, MouseButtonEventArgs e)
        {
            if (!dragging) return;
            dragging = false;
            int r, c, rs, cs;
            Selected(startR, startC, endR, endC, out r, out c, out rs, out cs);
            canvas.ReleaseMouseCapture();   // LostMouseCapture가 선택 표시를 지우므로 다시 보여 줌
            ShowSelection(true);
            ContextMenu menu = Menu(r, c, rs, cs);
            menu.PlacementTarget = canvas;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.Closed += delegate { ShowSelection(false); };
            menu.IsOpen = true;
            e.Handled = true;
        }

        // 고른 칸의 메뉴. 누르든 끌든 같은 메뉴:
        // 넣을 블록 목록, 그리고 고른 칸이 놓인 영역 하나와 꼭 맞으면 정렬·테두리·배경·비우기
        public ContextMenu Menu(int r, int c, int rs, int cs)
        {
            GridArea area = null;
            foreach (GridArea x in spec.Areas)
                if (x.Row == r && x.Col == c && x.RowSpan == rs && x.ColSpan == cs) { area = x; break; }

            ContextMenu m = new ContextMenu();
            m.Items.Add(Title(L.T("여기에 놓을 블록")));
            foreach (string k in GridSpec.Keys)
            {
                string key = k;
                MenuItem i = new MenuItem();
                i.Header = GridSpec.NameOf(key) + (GridSpec.Shown(cfg, key) ? "" : " " + L.T("(꺼짐)"));
                i.IsChecked = spec.Find(key) != null;
                if (area != null && area.Key == key) i.FontWeight = FontWeights.SemiBold;   // 지금 이 자리에 있는 블록
                i.Click += delegate
                {
                    if (area == null) spec.Set(key, r, c, rs, cs);
                    else if (area.Key != key) Replace(area, key);
                    else return;
                    Forget(key);
                    Changed();
                };
                m.Items.Add(i);
            }
            if (area == null) return m;

            GridArea a = area;
            m.Items.Add(new Separator());
            m.Items.Add(Title(L.T("정렬")));
            foreach (string al in new string[] { "Left", "Center", "Right" })
            {
                string align = al;
                MenuItem i = new MenuItem();
                i.Header = AlignName(align);
                i.IsChecked = a.Align == align;
                i.Click += delegate { a.Align = align; Changed(); };
                m.Items.Add(i);
            }
            m.Items.Add(new Separator());
            MenuItem box = new MenuItem();
            box.Header = L.T("테두리·배경...");
            box.IsChecked = a.Box;
            string boxKey = a.Key;
            box.Click += delegate { OpenBox(boxKey); };
            m.Items.Add(box);
            MenuItem clear = new MenuItem();
            clear.Header = L.T("비우기");
            clear.Click += delegate { spec.Areas.Remove(a); Forget(a.Key); Changed(); };
            m.Items.Add(clear);
            return m;
        }

        static MenuItem Title(string text)
        {
            MenuItem t = new MenuItem();
            t.Header = text;
            t.IsEnabled = false;
            return t;
        }

        // 영역은 그대로 두고 안에 든 블록만 바꿈
        void Replace(GridArea a, string key)
        {
            GridArea style = new GridArea();
            style.CopyStyle(a);
            spec.Set(key, a.Row, a.Col, a.RowSpan, a.ColSpan);
            spec.Find(key).CopyStyle(style);
        }

        // 한국어는 같은데 영어가 다른 문구: 열쇠를 "한국어|구분" 꼴로 쓰고 한국어로 보일 때는 구분을 뗌
        static string Tx(string key)
        {
            string s = L.T(key);
            int bar = s.IndexOf('|');
            return bar < 0 ? s : s.Substring(0, bar);
        }

        // ---------- 테두리·배경 ----------
        static readonly string[] BoxSwatches =
        {
            "#000000", "#3A3F4B", "#6B7280", "#FFFFFF", "#FFD6E0", "#FFDFC8", "#FFF4BD", "#DDF2C4", "#CBE7FB", "#DDD3F7", "#F0D3F2"
        };

        Window boxWin;

        // 블록 영역을 감싸는 박스의 모양을 고르는 작은 창. 바꾸는 즉시 위젯에 적용
        void OpenBox(string key)
        {
            if (boxWin != null) boxWin.Close();
            GridArea first = spec.Find(key);
            if (first == null) return;
            first.Box = true;     // 박스를 고르러 왔으니 켜서 바로 보이게 함(처음이면 기본 모양)
            Changed();

            Window w = new Window();
            boxWin = w;
            w.Title = L.T("테두리·배경") + " - " + GridSpec.NameOf(key);
            w.Owner = Window.GetWindow(canvas);
            w.WindowStartupLocation = w.Owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            w.SizeToContent = SizeToContent.WidthAndHeight;
            w.ResizeMode = ResizeMode.NoResize;
            w.ShowInTaskbar = false;
            w.Closed += delegate { if (boxWin == w) boxWin = null; };

            StackPanel p = new StackPanel();
            p.Width = 340;
            Border frame = new Border();
            frame.Padding = new Thickness(16, 14, 16, 14);
            frame.Child = p;
            w.Content = frame;

            // 편집기가 설정을 다시 읽을 때마다 영역 객체가 바뀌므로 매번 키로 찾음
            Func<GridArea> area = delegate { return spec.Find(key); };
            bool[] loading = { true };
            Action<Action<GridArea>> edit = delegate(Action<GridArea> change)
            {
                if (loading[0]) return;
                GridArea a = area();
                if (a == null) { w.Close(); return; }
                change(a);
                Changed();
            };

            CheckBox use = new CheckBox();
            use.Content = L.T("테두리·배경 사용");
            use.FontWeight = FontWeights.SemiBold;
            use.IsChecked = first.Box;
            use.Margin = new Thickness(0, 0, 0, 10);
            use.Click += delegate { edit(delegate(GridArea a) { a.Box = use.IsChecked == true; }); };
            p.Children.Add(use);

            p.Children.Add(ColorRow(L.T("배경 색"), first.BoxColor, delegate(string hex) { edit(delegate(GridArea a) { a.BoxColor = hex; }); }));
            p.Children.Add(SliderRow(L.T("배경 투명도"), 0, 100, 1, 100 - first.BoxOpacity, "%",
                delegate(double v) { edit(delegate(GridArea a) { a.BoxOpacity = 100 - (int)Math.Round(v); }); }));
            p.Children.Add(ColorRow(L.T("테두리 색"), first.BorderColor, delegate(string hex) { edit(delegate(GridArea a) { a.BorderColor = hex; }); }));
            p.Children.Add(SliderRow(Tx("테두리 투명도|테두리·배경"), 0, 100, 1, 100 - first.BorderOpacity, "%",
                delegate(double v) { edit(delegate(GridArea a) { a.BorderOpacity = 100 - (int)Math.Round(v); }); }));
            p.Children.Add(SliderRow(L.T("테두리 두께"), 0, 6, 0.5, first.BorderWidth, "px",
                delegate(double v) { edit(delegate(GridArea a) { a.BorderWidth = v; }); }));
            p.Children.Add(SliderRow(L.T("모서리 둥글기"), 0, 40, 1, first.Radius, "px",
                delegate(double v) { edit(delegate(GridArea a) { a.Radius = v; }); }));
            p.Children.Add(SliderRow(L.T("좌우 여백"), 0, 60, 1, first.Padding, "px",
                delegate(double v) { edit(delegate(GridArea a) { a.Padding = v; }); }));
            p.Children.Add(SliderRow(L.T("상하 여백"), 0, 60, 1, first.PaddingY, "px",
                delegate(double v) { edit(delegate(GridArea a) { a.PaddingY = v; }); }));

            Button close = new Button();
            close.Content = L.T("닫기");
            close.Padding = new Thickness(18, 4, 18, 4);
            close.Margin = new Thickness(0, 12, 0, 0);
            close.HorizontalAlignment = HorizontalAlignment.Right;
            close.IsCancel = true;
            close.Click += delegate { w.Close(); };
            p.Children.Add(close);

            loading[0] = false;
            w.Show();
        }

        static TextBlock RowLabel(string text)
        {
            TextBlock t = new TextBlock();
            t.Text = text;
            t.Margin = new Thickness(0, 6, 0, 3);
            return t;
        }

        // 색 한 줄: 미리 정한 색 견본 + #RRGGBB 입력 칸
        static StackPanel ColorRow(string label, string start, Action<string> set)
        {
            StackPanel p = new StackPanel();
            p.Children.Add(RowLabel(label));
            WrapPanel row = new WrapPanel();
            TextBox hex = new TextBox();
            Border current = new Border();
            Action<string> show = delegate(string h)
            {
                current.Background = Program.MakeBrush(h);
                if (!hex.IsKeyboardFocused) hex.Text = h;
            };
            current.Width = 22; current.Height = 22;
            current.CornerRadius = new CornerRadius(4);
            current.BorderBrush = Program.MakeBrush("#4B5563");
            current.BorderThickness = new Thickness(1);
            current.Margin = new Thickness(0, 0, 6, 0);
            current.VerticalAlignment = VerticalAlignment.Center;
            hex.Width = 74;
            hex.VerticalContentAlignment = VerticalAlignment.Center;
            hex.Margin = new Thickness(0, 0, 10, 0);
            hex.ToolTip = "#RRGGBB";
            Action commit = delegate
            {
                string t = "#" + hex.Text.Trim().TrimStart('#').ToUpperInvariant();
                bool ok = t.Length == 7;
                for (int i = 1; ok && i < 7; i++) ok = Uri.IsHexDigit(t[i]);
                if (ok) { show(t); set(t); }
            };
            hex.LostKeyboardFocus += delegate { commit(); };
            hex.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Return) { commit(); e.Handled = true; } };
            row.Children.Add(current);
            row.Children.Add(hex);
            foreach (string c in BoxSwatches)
            {
                string color = c;
                Border sw = new Border();
                sw.Width = sw.Height = 16;
                sw.CornerRadius = new CornerRadius(3);
                sw.Background = Program.MakeBrush(color);
                sw.BorderBrush = Program.MakeBrush("#9CA3AF");
                sw.BorderThickness = new Thickness(1);
                sw.Margin = new Thickness(0, 3, 3, 3);
                sw.Cursor = Cursors.Hand;
                sw.ToolTip = color;
                sw.MouseLeftButtonUp += delegate { show(color); hex.Text = color; set(color); };
                row.Children.Add(sw);
            }
            show(start);
            p.Children.Add(row);
            return p;
        }

        // 숫자 한 줄: 슬라이더 + 값 표시
        static StackPanel SliderRow(string label, double min, double max, double step, double start, string unit, Action<double> set)
        {
            StackPanel p = new StackPanel();
            p.Children.Add(RowLabel(label));
            DockPanel row = new DockPanel();
            TextBlock value = new TextBlock();
            value.Width = 46;
            value.TextAlignment = TextAlignment.Right;
            value.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(value, Dock.Right);
            Slider s = new Slider();
            s.Minimum = min; s.Maximum = max;
            s.SmallChange = step; s.LargeChange = step * 5;
            s.TickFrequency = step; s.IsSnapToTickEnabled = true;
            s.VerticalAlignment = VerticalAlignment.Center;
            s.Value = Math.Max(min, Math.Min(max, start));
            value.Text = s.Value.ToString("0.#") + unit;
            s.ValueChanged += delegate
            {
                value.Text = s.Value.ToString("0.#") + unit;
                set(s.Value);
            };
            row.Children.Add(value);
            row.Children.Add(s);
            p.Children.Add(row);
            return p;
        }
    }
}
