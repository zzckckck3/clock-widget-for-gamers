using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace ClockWidget
{
    // 자식마다 정해 둔 자리에 놓는 판. 크기는 보이는 자식을 모두 감싸는 만큼
    class FreePanel : Panel
    {
        public static readonly DependencyProperty PosProperty = DependencyProperty.RegisterAttached("Pos", typeof(Point), typeof(FreePanel),
            new FrameworkPropertyMetadata(new Point(), FrameworkPropertyMetadataOptions.AffectsParentMeasure | FrameworkPropertyMetadataOptions.AffectsParentArrange));

        public static Point GetPos(UIElement e) { return (Point)e.GetValue(PosProperty); }
        public static void SetPos(UIElement e, Point p) { e.SetValue(PosProperty, p); }

        public static bool Shown(UIElement e) { return e.DesiredSize.Width > 0 && e.DesiredSize.Height > 0; }

        protected override Size MeasureOverride(Size available)
        {
            double w = 0, h = 0;
            foreach (UIElement c in InternalChildren)
            {
                c.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                if (!Shown(c)) continue;
                Point p = GetPos(c);
                w = Math.Max(w, p.X + c.DesiredSize.Width);
                h = Math.Max(h, p.Y + c.DesiredSize.Height);
            }
            return new Size(w, h);
        }

        protected override Size ArrangeOverride(Size final)
        {
            foreach (UIElement c in InternalChildren) c.Arrange(new Rect(GetPos(c), c.DesiredSize));
            return final;
        }
    }

    // 자유 배치: 시간, 날짜, 시스템 사용량 같은 블록을 위젯 안 아무 데나 놓음.
    // 자리는 cfg.Layout에 "Time:10,20;Date:12,90" 꼴로 저장
    class FreeLayout
    {
        const double SnapGap = 6;

        class Block
        {
            public string Key;
            public Grid Wrapper;
            public StackPanel Holder;
            public Rectangle Frame;
            public FrameworkElement[] Parts;
        }

        readonly Settings cfg;
        readonly FreePanel panel;
        readonly Func<Point> cursor;            // 화면 기준 마우스 위치
        readonly List<Block> blocks = new List<Block>();
        Block moving;
        Point grab, start;
        bool editing;

        public event Action Moved;              // 블록을 놓았을 때
        public event Action<Vector> Shifted;    // 블록 전체를 당겨 빈 곳을 없앨 때 화면에서 그대로 보이도록 창을 옮길 양

        public FreeLayout(Settings cfg, FreePanel panel, Func<Point> cursor)
        {
            this.cfg = cfg;
            this.panel = panel;
            this.cursor = cursor;
        }

        public bool Editing { get { return editing; } }

        // 지금 화면에 보이는 블록인지
        public bool IsShown(string key)
        {
            Block b = blocks.Find(delegate(Block x) { return x.Key == key; });
            return b != null && panel.Children.Contains(b.Wrapper) && FreePanel.Shown(b.Wrapper);
        }
        public bool Moving { get { return moving != null; } }

        public void Add(string key, params FrameworkElement[] parts)
        {
            Block b = new Block();
            b.Key = key;
            b.Parts = parts;
            b.Holder = new StackPanel();
            b.Frame = new Rectangle();
            b.Frame.StrokeThickness = 1.2;
            b.Frame.StrokeDashArray = new DoubleCollection(new double[] { 4, 3 });
            b.Frame.RadiusX = b.Frame.RadiusY = 4;
            b.Frame.IsHitTestVisible = false;
            b.Frame.Margin = new Thickness(-3);
            b.Wrapper = new Grid();
            b.Wrapper.Children.Add(b.Holder);
            b.Wrapper.Children.Add(b.Frame);
            HookDrag(b);
            blocks.Add(b);
        }

        static void Detach(FrameworkElement e)
        {
            Panel p = e.Parent as Panel;
            if (p != null) p.Children.Remove(e);
        }

        // 블록 안으로 옮김 (자유 배치)
        public void Attach(Brush frame)
        {
            Dictionary<string, Point> saved = Read();
            List<Block> fresh = new List<Block>();
            panel.Children.Clear();
            foreach (Block b in blocks)
            {
                foreach (FrameworkElement p in b.Parts) { Detach(p); b.Holder.Children.Add(p); }
                Point pos;
                if (saved.TryGetValue(b.Key, out pos)) FreePanel.SetPos(b.Wrapper, pos);
                else fresh.Add(b);
                panel.Children.Add(b.Wrapper);
            }
            // 자리가 없는 블록(새 기능)은 크기를 잰 뒤에 다른 블록 아래에 차례로 둠
            if (fresh.Count > 0) panel.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate { PlaceFresh(fresh); }));
            SetEditing(editing, frame);
        }

        void PlaceFresh(List<Block> fresh)
        {
            if (!panel.Children.Contains(fresh[0].Wrapper)) return;     // 그사이 자동 배치로 돌아감
            double bottom = 0;
            foreach (Block b in blocks)
                if (!fresh.Contains(b) && FreePanel.Shown(b.Wrapper)) bottom = Math.Max(bottom, FreePanel.GetPos(b.Wrapper).Y + b.Wrapper.DesiredSize.Height);
            Dictionary<string, Point> saved = Read();
            foreach (Block b in fresh)
            {
                Point pos = new Point(0, Math.Round(bottom + 8));
                FreePanel.SetPos(b.Wrapper, pos);
                saved[b.Key] = pos;
                if (FreePanel.Shown(b.Wrapper)) bottom = pos.Y + b.Wrapper.DesiredSize.Height;
            }
            Write(saved);
        }

        // 블록에서 꺼냄 (자동 배치로 돌아갈 때). 원래 자리에 넣는 일은 호출한 쪽에서 함
        public void Release()
        {
            foreach (Block b in blocks) b.Holder.Children.Clear();
            panel.Children.Clear();
            SetEditing(false, null);
        }

        public void SetEditing(bool value, Brush frame)
        {
            editing = value;
            foreach (Block b in blocks)
            {
                b.Frame.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
                if (frame != null) b.Frame.Stroke = frame;
                b.Frame.Opacity = 0.75;
                b.Holder.IsHitTestVisible = !value;    // 편집 중에는 바로가기, 버튼이 눌리지 않게 함
                b.Wrapper.Background = value ? new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)) : null;
                b.Wrapper.Cursor = value ? Cursors.SizeAll : null;
            }
        }

        // 지금 자동 배치에서 보이는 자리를 그대로 출발점으로 저장
        public void Capture(UIElement origin)
        {
            origin.UpdateLayout();
            Dictionary<string, Point> pos = new Dictionary<string, Point>();
            double bottom = 0;
            List<Block> hidden = new List<Block>();
            foreach (Block b in blocks)
            {
                FrameworkElement first = null;
                foreach (FrameworkElement p in b.Parts) if (p.IsVisible && p.ActualWidth > 0) { first = p; break; }
                if (first == null) { hidden.Add(b); continue; }
                Point at = first.TranslatePoint(new Point(), origin);
                // 블록으로 옮긴 뒤에도 남는 여백과 미세 이동은 빼고 저장
                at.X -= first.Margin.Left;
                at.Y -= first.Margin.Top;
                TranslateTransform t = first.RenderTransform as TranslateTransform;
                if (t != null) { at.X -= t.X; at.Y -= t.Y; }
                at = new Point(Math.Max(0, Math.Round(at.X)), Math.Max(0, Math.Round(at.Y)));
                pos[b.Key] = at;
                foreach (FrameworkElement p in b.Parts) bottom = Math.Max(bottom, at.Y + p.ActualHeight);
            }
            // 지금 숨어 있는 블록은 아래쪽에 둠. 켜면 그 자리에 나타남
            foreach (Block b in hidden) pos[b.Key] = new Point(0, Math.Round(bottom + 8));
            Write(pos);
        }

        // ---------- 끌기 ----------
        void HookDrag(Block b)
        {
            Grid w = b.Wrapper;
            w.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (!editing) return;
                moving = b;
                grab = cursor();
                start = FreePanel.GetPos(w);
                w.CaptureMouse();
                e.Handled = true;       // 창 전체가 끌리지 않게 함
            };
            w.MouseMove += delegate
            {
                if (moving != b) return;
                Point c = cursor();
                double x = start.X + (c.X - grab.X) / cfg.Scale, y = start.Y + (c.Y - grab.Y) / cfg.Scale;
                if ((Keyboard.Modifiers & ModifierKeys.Alt) == 0) Snap(b, ref x, ref y);   // Alt를 누르면 붙지 않음
                FreePanel.SetPos(w, new Point(Math.Max(0, Math.Round(x)), Math.Max(0, Math.Round(y))));
            };
            w.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { if (moving == b) { w.ReleaseMouseCapture(); e.Handled = true; } };
            w.LostMouseCapture += delegate
            {
                if (moving != b) return;
                moving = null;
                Tighten();
                Save();
                if (Moved != null) Moved();
            };
        }

        // 다른 블록의 왼쪽, 가운데, 오른쪽(위, 가운데, 아래)에 가까우면 맞춤
        void Snap(Block me, ref double x, ref double y)
        {
            double w = me.Wrapper.DesiredSize.Width, h = me.Wrapper.DesiredSize.Height;
            double bestX = SnapGap, bestY = SnapGap, dx = 0, dy = 0;
            foreach (Block o in blocks)
            {
                if (o == me || !FreePanel.Shown(o.Wrapper)) continue;
                Point p = FreePanel.GetPos(o.Wrapper);
                Size s = o.Wrapper.DesiredSize;
                foreach (double target in new double[] { p.X, p.X + s.Width / 2, p.X + s.Width })
                    foreach (double mine in new double[] { x, x + w / 2, x + w })
                        if (Math.Abs(target - mine) < bestX) { bestX = Math.Abs(target - mine); dx = target - mine; }
                foreach (double target in new double[] { p.Y, p.Y + s.Height / 2, p.Y + s.Height })
                    foreach (double mine in new double[] { y, y + h / 2, y + h })
                        if (Math.Abs(target - mine) < bestY) { bestY = Math.Abs(target - mine); dy = target - mine; }
            }
            x += dx;
            y += dy;
        }

        // 왼쪽, 위쪽에 생긴 빈 곳을 없앰. 위젯이 블록에 꼭 맞게 유지됨
        void Tighten()
        {
            double minX = double.MaxValue, minY = double.MaxValue;
            foreach (Block b in blocks)
            {
                if (!FreePanel.Shown(b.Wrapper)) continue;
                Point p = FreePanel.GetPos(b.Wrapper);
                minX = Math.Min(minX, p.X);
                minY = Math.Min(minY, p.Y);
            }
            if (minX == double.MaxValue || (minX <= 0 && minY <= 0)) return;
            foreach (Block b in blocks)
            {
                Point p = FreePanel.GetPos(b.Wrapper);
                FreePanel.SetPos(b.Wrapper, new Point(Math.Max(0, p.X - minX), Math.Max(0, p.Y - minY)));
            }
            if (Shifted != null) Shifted(new Vector(minX, minY));
        }

        void Save()
        {
            Dictionary<string, Point> pos = Read();
            foreach (Block b in blocks) pos[b.Key] = FreePanel.GetPos(b.Wrapper);
            Write(pos);
        }

        // ---------- 저장 형식 ----------
        Dictionary<string, Point> Read()
        {
            Dictionary<string, Point> d = new Dictionary<string, Point>();
            foreach (string item in cfg.Layout.Split(';'))
            {
                string[] kv = item.Split(':');
                if (kv.Length != 2) continue;
                string[] xy = kv[1].Split(',');
                double x, y;
                if (xy.Length == 2 && double.TryParse(xy[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                    && double.TryParse(xy[1], NumberStyles.Float, CultureInfo.InvariantCulture, out y))
                    d[kv[0].Trim()] = new Point(Math.Max(0, x), Math.Max(0, y));
            }
            return d;
        }

        void Write(Dictionary<string, Point> pos)
        {
            List<string> items = new List<string>();
            foreach (KeyValuePair<string, Point> k in pos)
                items.Add(k.Key + ":" + k.Value.X.ToString("0", CultureInfo.InvariantCulture) + "," + k.Value.Y.ToString("0", CultureInfo.InvariantCulture));
            cfg.Layout = string.Join(";", items.ToArray());
            cfg.Dirty = true;
        }
    }
}
