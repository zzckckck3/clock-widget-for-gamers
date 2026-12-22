using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace ClockWidget
{
    // 스톱워치를 시계와 따로 띄우는 작은 창. 끌어서 옮기고, 자리는 저장됨
    class StopwatchWindow
    {
        readonly Settings cfg;
        readonly Window owner;
        readonly Window win = new Window();
        readonly Border back = new Border(), edge = new Border();
        readonly Action hide;
        readonly ScaleTransform scale = new ScaleTransform();
        bool placing;

        public StopwatchWindow(Settings cfg, Window owner, FrameworkElement content, Action hide)
        {
            this.cfg = cfg;
            this.owner = owner;
            this.hide = hide;
            win.WindowStyle = WindowStyle.None;
            win.AllowsTransparency = true;
            win.Background = Brushes.Transparent;
            win.ResizeMode = ResizeMode.NoResize;
            win.ShowInTaskbar = false;
            win.ShowActivated = false;
            win.SizeToContent = SizeToContent.WidthAndHeight;
            win.Title = L.T("스톱워치");
            win.FontFamily = owner.FontFamily;
            Grid root = new Grid();
            edge.IsHitTestVisible = false;
            content.Margin = new Thickness(22, 14, 22, 16);
            root.Children.Add(back);
            root.Children.Add(content);
            root.Children.Add(edge);
            root.LayoutTransform = scale;
            win.Content = root;
            // 빈 곳을 끌면 창이 옮겨짐(버튼과 숫자는 자기 클릭을 먼저 처리)
            root.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (cfg.Locked) return;
                try { win.DragMove(); } catch (InvalidOperationException) { }
            };
            win.LocationChanged += delegate
            {
                if (placing || !win.IsVisible) return;
                cfg.WatchLeft = Math.Round(win.Left);
                cfg.WatchTop = Math.Round(win.Top);
                cfg.WatchPlaced = true;
                cfg.Dirty = true;
            };
            ContextMenu menu = new ContextMenu();
            MenuItem close = new MenuItem();
            close.Header = L.T("스톱워치 숨기기");
            close.Click += delegate { hide(); };
            menu.Items.Add(close);
            root.ContextMenu = menu;
            menu.Opened += delegate { close.Header = L.T("스톱워치 숨기기"); };
        }

        // 위젯 바탕 색·투명도·모서리·테두리를 따름(사진은 쓰지 않음)
        public void Style()
        {
            double r = cfg.CornerRadius, t = cfg.ShowBorder ? cfg.BorderWidth : 0;
            Color c = ((SolidColorBrush)Program.MakeBrush(cfg.BackColor)).Color;
            double alpha = cfg.ShowBack ? 1 - cfg.Transparency / 100 : 0;
            c.A = (byte)Math.Max(2, Math.Round(255 * alpha));   // 완전히 투명해도 끌 수 있게 조금 남김
            back.Background = new SolidColorBrush(c);
            back.CornerRadius = edge.CornerRadius = new CornerRadius(r);
            edge.CornerRadius = new CornerRadius(Math.Max(0, r - t / 2));
            edge.BorderThickness = new Thickness(t);
            edge.BorderBrush = Program.MakeBrush(cfg.BorderColor);
            edge.Opacity = 1 - cfg.BorderTransparency / 100;
            scale.ScaleX = scale.ScaleY = cfg.Scale;
            win.Topmost = cfg.Topmost;
            win.Title = L.T("스톱워치");
        }

        // 위젯이 보일 때만, 스톱워치를 켰을 때만 보임
        public void Sync(bool clockVisible)
        {
            bool show = cfg.ShowStopwatch && clockVisible;
            if (show && !win.IsVisible)
            {
                placing = true;     // 처음 뜰 때의 기본 자리는 저장하지 않음
                win.Show();
                Place();
            }
            else if (!show && win.IsVisible) win.Hide();
        }

        // 프리셋을 적용했을 때 떠 있는 창도 저장된 자리로 옮김(숨어 있으면 다음에 뜰 때 놓임)
        public void Replace()
        {
            if (win.IsVisible) Place();
        }

        // 창 핸들(아직 만들지 않았으면 IntPtr.Zero)
        public IntPtr Handle { get { return new WindowInteropHelper(win).Handle; } }

        // 처음에는 위젯 오른쪽에 둠. 저장한 자리가 화면 밖이면 다시 둠
        void Place()
        {
            placing = true;
            win.UpdateLayout();
            double x = cfg.WatchLeft, y = cfg.WatchTop;
            Rect screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                                   SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
            if (!cfg.WatchPlaced || !screen.IntersectsWith(new Rect(x, y, Math.Max(40, win.ActualWidth), Math.Max(40, win.ActualHeight))))
            {
                Rect area = SystemParameters.WorkArea;
                x = owner.Left + owner.ActualWidth + 12;
                if (x + win.ActualWidth > area.Right) x = owner.Left - win.ActualWidth - 12;
                y = owner.Top;
            }
            // 어떤 경우에도 화면 안에 보이게 함
            x = Math.Max(screen.Left, Math.Min(x, screen.Right - win.ActualWidth));
            y = Math.Max(screen.Top, Math.Min(y, screen.Bottom - win.ActualHeight));
            win.Left = x;
            win.Top = y;
            placing = false;
        }

        public void Close() { win.Close(); }
    }
}
