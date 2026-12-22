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
        TextBlock freeNote;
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
            Load();
            Refresh();
        }

        void Changed()
        {
            cfg.GridAreas = spec.ToString();
            cfg.Dirty = true;
            hooks.Layout();
            Load();     // 위젯이 빠진 블록을 빈 칸에 넣었을 수도 있음
            Refresh();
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
            if (cfg.Freeform)
            {
                freeNote.Text = L.T("지금은 자유 배치 중이라 이 격자가 쓰이지 않습니다. 시계를 우클릭 → 자동 배치로 되돌리기를 하면 적용됩니다.");
                freeNote.Foreground = Program.MakeBrush("#B45309");
                freeNote.FontWeight = FontWeights.SemiBold;
            }
            else
            {
                freeNote.Text = L.T("자유 배치(우클릭 → 배치 편집) 중에는 이 격자가 쓰이지 않습니다.");
                freeNote.Foreground = Program.MakeBrush("#6B7280");
                freeNote.FontWeight = FontWeights.Normal;
            }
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

            rowsBox = Count(delegate(int n) { spec.Resize(n, spec.Cols); Changed(); });
            colsBox = Count(delegate(int n) { spec.Resize(spec.Rows, n); Changed(); });
            Button reset = new Button();
            reset.Content = L.T("기본 배치");
            reset.Padding = new Thickness(14, 4, 14, 4);
            reset.Margin = new Thickness(24, 0, 0, 0);
            reset.ToolTip = L.T("지금 켜진 블록으로 격자를 처음부터 다시 만듭니다.");
            reset.Click += delegate { spec = GridSpec.FromDocks(cfg); Changed(); };
            StackPanel top = new StackPanel();
            top.Orientation = Orientation.Horizontal;
            top.Margin = new Thickness(0, 2, 0, 12);
            top.Children.Add(Label(L.T("행"), 0));
            top.Children.Add(rowsBox);
            top.Children.Add(Label(L.T("열"), 18));
            top.Children.Add(colsBox);
            top.Children.Add(reset);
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

            p.Children.Add(Note(L.T("격자를 끌어 칸을 고른 뒤(여러 칸을 고르면 합쳐짐) 넣을 블록을 고르세요. 놓인 블록을 누르면 바꾸기, 정렬, 지우기를 할 수 있습니다.")));
            p.Children.Add(Note(L.T("켜져 있는데 자리가 없는 블록은 빈 칸에 저절로 들어갑니다. 꺼진 블록의 자리는 흐리게 보이며, 켜면 그 자리에 나타납니다. 행과 열의 크기는 안에 든 내용에 맞춰집니다.")));
            freeNote = Note("");
            p.Children.Add(freeNote);
            Refresh();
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
                b.BorderBrush = Program.MakeBrush("#8A93A5");
                b.BorderThickness = new Thickness(1);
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
                b.Child = g;
                b.ToolTip = GridSpec.NameOf(a.Key) + " · " + AlignName(a.Align);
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

        void ShowSelection(bool show)
        {
            if (selection == null) return;
            if (!show) { selection.Visibility = Visibility.Collapsed; return; }
            int r = Math.Min(startR, endR), c = Math.Min(startC, endC);
            selection.Width = Span(Math.Abs(endC - startC) + 1);
            selection.Height = Span(Math.Abs(endR - startR) + 1);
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
            int r = Math.Min(startR, endR), c = Math.Min(startC, endC);
            int rs = Math.Abs(endR - startR) + 1, cs = Math.Abs(endC - startC) + 1;
            canvas.ReleaseMouseCapture();   // LostMouseCapture가 선택 표시를 지우므로 다시 보여 줌
            ShowSelection(true);
            GridArea hit = rs == 1 && cs == 1 ? spec.At(r, c) : null;
            ContextMenu menu = hit != null ? AreaMenu(hit) : PickMenu(r, c, rs, cs);
            menu.PlacementTarget = canvas;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.Closed += delegate { ShowSelection(false); };
            menu.IsOpen = true;
            e.Handled = true;
        }

        // 빈 칸(또는 끌어서 고른 영역)에 넣을 블록 고르기
        public ContextMenu PickMenu(int r, int c, int rs, int cs)
        {
            ContextMenu m = new ContextMenu();
            MenuItem title = new MenuItem();
            title.Header = L.T("여기에 놓을 블록");
            title.IsEnabled = false;
            m.Items.Add(title);
            m.Items.Add(new Separator());
            foreach (string k in GridSpec.Keys)
            {
                string key = k;
                MenuItem i = BlockItem(key);
                i.IsChecked = spec.Find(key) != null;
                i.Click += delegate { spec.Set(key, r, c, rs, cs); Changed(); };
                m.Items.Add(i);
            }
            return m;
        }

        MenuItem BlockItem(string key)
        {
            MenuItem i = new MenuItem();
            i.Header = GridSpec.NameOf(key) + (GridSpec.Shown(cfg, key) ? "" : " " + L.T("(꺼짐)"));
            return i;
        }

        // 놓인 블록: 바꾸기, 정렬, 지우기
        public ContextMenu AreaMenu(GridArea a)
        {
            ContextMenu m = new ContextMenu();
            MenuItem replace = new MenuItem();
            replace.Header = L.T("다른 블록으로 바꾸기");
            foreach (string k in GridSpec.Keys)
            {
                if (k == a.Key) continue;
                string key = k;
                MenuItem i = BlockItem(key);
                i.IsChecked = spec.Find(key) != null;
                i.Click += delegate { Replace(a, key); Changed(); };
                replace.Items.Add(i);
            }
            m.Items.Add(replace);
            m.Items.Add(new Separator());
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
            MenuItem clear = new MenuItem();
            clear.Header = L.T("지우기");
            clear.Click += delegate { spec.Areas.Remove(a); Changed(); };
            m.Items.Add(clear);
            return m;
        }

        // 영역은 그대로 두고 안에 든 블록만 바꿈
        void Replace(GridArea a, string key)
        {
            string align = a.Align;
            spec.Set(key, a.Row, a.Col, a.RowSpan, a.ColSpan);
            spec.Find(key).Align = align;
        }
    }
}
