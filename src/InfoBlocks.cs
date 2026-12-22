using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ClockWidget
{
    // 위젯 안의 작은 칸들이 함께 쓰는 도구
    static class Blocks
    {
        public static OutlinedText Text(Settings cfg, string kind, string text, double ratio)
        {
            OutlinedText t = new OutlinedText();
            t.Apply(cfg, kind, ratio, false);
            t.Text = text;
            return t;
        }

        // 위젯을 끄는 동작과 겹치지 않게 누름을 처리함
        public static void OnClick(UIElement e, Action run)
        {
            e.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs a) { a.Handled = true; };
            e.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs a) { a.Handled = true; run(); };
        }

        // 누를 수 있는 글자. 마우스를 올리면 조금 진해짐
        public static FrameworkElement Clickable(OutlinedText t, Action run, double padding)
        {
            Border b = new Border();
            b.Child = t;
            b.Padding = new Thickness(padding, 0, padding, 0);
            b.Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
            b.Cursor = Cursors.Hand;
            b.Opacity = 0.75;
            b.MouseEnter += delegate { b.Opacity = 1; };
            b.MouseLeave += delegate { b.Opacity = 0.75; };
            OnClick(b, run);
            return b;
        }

        public static Brush Faded(string hex, double opacity)
        {
            SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Opacity = opacity;
            b.Freeze();
            return b;
        }
    }

    // ---------- 미니 달력 ----------
    class CalendarView
    {
        const string SundayColor = "#F0525A", SaturdayColor = "#4C8DF6";

        readonly Settings cfg;
        public readonly StackPanel Root = new StackPanel();
        DateTime month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        DateTime today = DateTime.Today;

        public CalendarView(Settings cfg) { this.cfg = cfg; }

        // 날짜가 바뀌면 다시 그림. 보고 있던 달이 이번 달이었으면 새 달로 넘어감
        public void Tick(DateTime now)
        {
            if (now.Date == today) return;
            if (month.Year == today.Year && month.Month == today.Month) month = new DateTime(now.Year, now.Month, 1);
            today = now.Date;
            Render();
        }

        public void Render()
        {
            Root.Children.Clear();
            Root.Visibility = cfg.ShowCalendar ? Visibility.Visible : Visibility.Collapsed;
            if (!cfg.ShowCalendar) return;
            TextStyle style = cfg.Styles["Calendar"];
            double size = style.Size, cellW = Math.Round(size * 2.2), cellH = Math.Round(size * 1.9);
            string fg = OutlinedText.ColorOf(cfg, "Calendar");
            Root.RenderTransform = new TranslateTransform(style.OffsetX, style.OffsetY);

            // 머리: ‹ 2026년 12월 ›  (가운데를 누르면 이번 달)
            DockPanel head = new DockPanel();
            head.Margin = new Thickness(0, 0, 0, size * 0.3);
            FrameworkElement prev = Blocks.Clickable(Blocks.Text(cfg, "Calendar", "‹", 1.3), delegate { Move(-1); }, size * 0.4);
            FrameworkElement next = Blocks.Clickable(Blocks.Text(cfg, "Calendar", "›", 1.3), delegate { Move(1); }, size * 0.4);
            DockPanel.SetDock(prev, Dock.Left);
            DockPanel.SetDock(next, Dock.Right);
            string title = L.English ? month.ToString("MMMM yyyy", CultureInfo.InvariantCulture) : month.Year + "년 " + month.Month + "월";
            OutlinedText titleText = Blocks.Text(cfg, "Calendar", title, 1.1);
            titleText.HorizontalAlignment = HorizontalAlignment.Center;
            titleText.VerticalAlignment = VerticalAlignment.Center;
            FrameworkElement titleBox = Blocks.Clickable(titleText, delegate { month = new DateTime(today.Year, today.Month, 1); Render(); }, 0);
            titleBox.ToolTip = L.T("이번 달로");
            head.Children.Add(prev);
            head.Children.Add(next);
            head.Children.Add(titleBox);
            Root.Children.Add(head);

            int first = cfg.WeekStart == "Mon" ? 1 : 0;
            Grid grid = new Grid();
            for (int i = 0; i < 7; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(cellW) });
            // 요일 이름
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(cellH * 0.9) });
            for (int i = 0; i < 7; i++)
            {
                int day = (first + i) % 7;
                string name = L.Day(day, false);
                if (L.English) name = name.Substring(0, 2);
                OutlinedText t = Blocks.Text(cfg, "Calendar", name, 0.85);
                t.Opacity = 0.7;
                if (day == 0) t.Tint(Program.MakeBrush(SundayColor));
                if (day == 6) t.Tint(Program.MakeBrush(SaturdayColor));
                Place(grid, t, 0, i);
            }
            // 날짜
            DateTime start = month.AddDays(-(((int)month.DayOfWeek - first + 7) % 7));
            DateTime end = month.AddMonths(1);
            Dictionary<DateTime, List<string>> marks = DDayMarks();
            int row = 1;
            for (DateTime d = start; d < end || (d - start).Days % 7 != 0; d = d.AddDays(1))
            {
                int col = (d - start).Days % 7;
                if (col == 0) { grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(cellH) }); row = grid.RowDefinitions.Count - 1; }
                string holiday = cfg.CalendarHolidays ? Holidays.NameOf(d) : null;
                List<string> notes = new List<string>();
                if (holiday != null) notes.Add(L.T(holiday));
                List<string> dd;
                if (marks.TryGetValue(d, out dd)) notes.AddRange(dd);

                Grid cell = new Grid();
                if (d == today)
                {
                    Ellipse dot = new Ellipse();
                    dot.Width = dot.Height = Math.Min(cellW, cellH) * 0.92;
                    dot.Fill = Blocks.Faded(fg, 0.28);
                    cell.Children.Add(dot);
                }
                OutlinedText num = Blocks.Text(cfg, "Calendar", d.Day.ToString(), 1);
                num.HorizontalAlignment = HorizontalAlignment.Center;
                num.VerticalAlignment = VerticalAlignment.Center;
                if (d.DayOfWeek == DayOfWeek.Sunday || holiday != null) num.Tint(Program.MakeBrush(SundayColor));
                else if (d.DayOfWeek == DayOfWeek.Saturday) num.Tint(Program.MakeBrush(SaturdayColor));
                if (d.Month != month.Month) num.Opacity = 0.35;
                cell.Children.Add(num);
                if (dd != null)
                {
                    // D-day가 있는 날은 숫자 아래에 점
                    Ellipse mark = new Ellipse();
                    mark.Width = mark.Height = Math.Max(3, size * 0.25);
                    mark.Fill = Program.MakeBrush(fg);
                    mark.VerticalAlignment = VerticalAlignment.Bottom;
                    mark.Margin = new Thickness(0, 0, 0, size * 0.05);
                    cell.Children.Add(mark);
                }
                if (notes.Count > 0)
                {
                    cell.Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
                    cell.ToolTip = string.Join("\n", notes.ToArray());
                }
                Place(grid, cell, row, col);
            }
            Root.Children.Add(grid);
        }

        Dictionary<DateTime, List<string>> DDayMarks()
        {
            Dictionary<DateTime, List<string>> d = new Dictionary<DateTime, List<string>>();
            foreach (DDay x in cfg.DDays)
            {
                // 매년 돌아오는 날은 보고 있는 달의 해에 맞춤
                DateTime day = x.Yearly ? x.Next(new DateTime(month.Year, 1, 1)) : x.Date.Date;
                List<string> list;
                if (!d.TryGetValue(day, out list)) d[day] = list = new List<string>();
                list.Add(x.Name.Trim() != "" ? x.Name : "D-day");
            }
            return d;
        }

        void Move(int months)
        {
            month = month.AddMonths(months);
            Render();
        }

        static void Place(Grid g, UIElement e, int row, int col)
        {
            Grid.SetRow(e, row);
            Grid.SetColumn(e, col);
            g.Children.Add(e);
        }
    }

    // ---------- D-day ----------
    class DDayView
    {
        readonly Settings cfg;
        readonly Action edit;
        public readonly StackPanel Root = new StackPanel();
        DateTime today = DateTime.Today;

        public DDayView(Settings cfg, Action edit) { this.cfg = cfg; this.edit = edit; }

        public void Tick(DateTime now)
        {
            if (now.Date == today) return;
            today = now.Date;
            Render();
        }

        public void Render()
        {
            Root.Children.Clear();
            Root.Visibility = cfg.ShowDDay ? Visibility.Visible : Visibility.Collapsed;
            if (!cfg.ShowDDay) return;
            TextStyle style = cfg.Styles["DDay"];
            Root.RenderTransform = new TranslateTransform(style.OffsetX, style.OffsetY);
            if (cfg.DDays.Count == 0)
            {
                OutlinedText hint = Blocks.Text(cfg, "DDay", L.T("D-day 추가..."), 0.9);
                Root.Children.Add(Blocks.Clickable(hint, edit, 0));
                return;
            }
            // 다가오는 날을 가까운 순으로, 지난 날은 그 뒤에
            List<DDay> list = new List<DDay>(cfg.DDays);
            list.Sort(delegate(DDay a, DDay b)
            {
                double x = (a.Next(today) - today).TotalDays, y = (b.Next(today) - today).TotalDays;
                if ((x >= 0) != (y >= 0)) return x >= 0 ? -1 : 1;
                return x >= 0 ? x.CompareTo(y) : y.CompareTo(x);
            });
            foreach (DDay x in list)
            {
                OutlinedText count = Blocks.Text(cfg, "DDay", x.Count(today), 1);
                OutlinedText name = Blocks.Text(cfg, "DDay", x.Name.Trim() != "" ? x.Name : "D-day", 1);
                name.Opacity = cfg.Styles["DDay"].Color == "" ? 0.85 : 1;
                name.Margin = new Thickness(0, 0, style.Size * 1.2, 0);
                DockPanel.SetDock(count, Dock.Right);
                DockPanel line = new DockPanel();
                line.Margin = new Thickness(0, 1, 0, 1);
                line.Children.Add(count);
                line.Children.Add(name);
                line.ToolTip = x.Next(today).ToString(L.English ? "MMM d, yyyy" : "yyyy년 M월 d일", L.English ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo("ko-KR"));
                line.Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
                Root.Children.Add(line);
            }
        }
    }

    // ---------- 체크리스트 ----------
    class ChecklistView
    {
        readonly Settings cfg;
        readonly Action edit;
        public readonly StackPanel Root = new StackPanel();
        public event Action Changed;

        public ChecklistView(Settings cfg, Action edit) { this.cfg = cfg; this.edit = edit; }

        // 매분(켤 때도) 부름. 초기화 시각이 지난 완료 항목을 다시 할 일로 되돌림
        public void Tick(DateTime now)
        {
            bool any = false;
            foreach (CheckItem x in cfg.Checklist)
                if (x.ResetIfDue(now)) any = true;
            if (!any) return;
            cfg.Dirty = true;
            Render();
            if (Changed != null) Changed();
        }

        // "매일 06:00에 초기화" 같은 안내. 초기화 안 하면 ""
        public static string ResetNote(CheckItem x)
        {
            if (x.Reset == "") return "";
            return string.Format(L.T("매일 {0}에 초기화"), x.Reset);
        }

        // 항목을 행×열로 놓음. 한 줄 개수만큼 열을 만들고, 채우는 순서에 따라 가로 또는 세로로 먼저 채움.
        // 같은 열의 버튼은 폭을 맞추고, 가로·세로 간격은 같게 둠
        Grid Arrange(List<Border> lines)
        {
            Grid g = new Grid();
            int cols = Math.Max(1, Math.Min(cfg.ChecklistColumns, lines.Count));
            int rows = (lines.Count + cols - 1) / cols;
            for (int c = 0; c < cols; c++) g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            for (int r = 0; r < rows; r++) g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            bool down = cfg.ChecklistFill == "Column";
            double gap = Math.Max(4, Math.Round(cfg.Styles["Checklist"].Size * 0.45));
            for (int i = 0; i < lines.Count; i++)
            {
                int r = down ? i % rows : i / cols, c = down ? i / rows : i % cols;
                lines[i].Margin = new Thickness(c > 0 ? gap : 0, r > 0 ? gap : 0, 0, 0);
                Grid.SetRow(lines[i], r);
                Grid.SetColumn(lines[i], c);
                g.Children.Add(lines[i]);
            }
            return g;
        }

        // 완료 표시 색. 스톱워치의 초록과 같고, 어두운 사진과 밝은 사진 어느 쪽에서도 보임
        static readonly Geometry CheckMark = Geometry.Parse("M0,5 L3.5,8.5 L10,1.5");

        static Brush Tinted(Color c, double opacity)
        {
            SolidColorBrush b = new SolidColorBrush(Color.FromArgb((byte)Math.Round(255 * opacity), c.R, c.G, c.B));
            b.Freeze();
            return b;
        }

        // 설정 창 탭처럼 둥근 버튼 모양의 항목 하나. 글자 색에서 테두리와 바탕색을 얻어 사진 위에서도 어울리게 함
        Border Pill(CheckItem x, TextStyle style)
        {
            Color ink = ParseColor(cfg.ChecklistTodoColor, OutlinedText.ColorOf(cfg, "Checklist"));
            Color done = ParseColor(cfg.ChecklistDoneColor, "#3CCB7F");
            double s = style.Size;
            OutlinedText t = Blocks.Text(cfg, "Checklist", x.Text, 1);
            t.Opacity = x.Done ? 0.65 : 1;
            t.VerticalAlignment = VerticalAlignment.Center;
            StackPanel content = new StackPanel();
            content.Orientation = Orientation.Horizontal;
            // 표시 자리는 늘 같은 크기로 둠(완료해도 버튼 폭이 변하지 않게). 남은 일은 빈 동그라미, 완료는 ✓
            Grid mark = new Grid();
            mark.Width = mark.Height = s * 0.75;
            mark.VerticalAlignment = VerticalAlignment.Center;
            mark.Margin = new Thickness(0, 0, s * 0.4, 0);
            content.Children.Add(mark);
            if (!x.Done)
            {
                Ellipse ring = new Ellipse();
                ring.Stroke = Tinted(ink, 0.6);
                ring.StrokeThickness = Math.Max(1, s * 0.09);
                ring.Margin = new Thickness(s * 0.06);
                mark.Children.Add(ring);
            }
            else
            {
                // 글꼴의 ✓는 √처럼 가늘게 나와서 직접 그림
                Path check = new Path();
                check.Data = CheckMark;
                check.Stroke = Tinted(done, 1);
                check.StrokeThickness = Math.Max(1.5, s * 0.14);
                check.StrokeStartLineCap = check.StrokeEndLineCap = PenLineCap.Round;
                check.StrokeLineJoin = PenLineJoin.Round;
                check.Stretch = Stretch.Uniform;
                mark.Children.Add(check);
            }
            content.Children.Add(t);
            double edge = x.Done ? 1.5 : 1;
            Border pill = new Border();
            pill.Child = content;
            pill.CornerRadius = new CornerRadius(Math.Max(4, s * 0.5));
            // 테두리 두께가 달라도 버튼 크기는 같게 안쪽 여백을 줄임
            pill.Padding = new Thickness(s * 0.7 + 1.5 - edge, s * 0.22 + 1.5 - edge, s * 0.7 + 1.5 - edge, s * 0.22 + 1.5 - edge);
            pill.BorderThickness = new Thickness(edge);
            pill.BorderBrush = x.Done ? Tinted(done, 0.95) : Tinted(ink, 0.35);
            Brush rest = x.Done ? Tinted(done, 0.14) : Tinted(ink, 0.10);
            Brush hover = x.Done ? Tinted(done, 0.24) : Tinted(ink, 0.20);
            pill.Background = rest;
            pill.Cursor = Cursors.Hand;
            pill.MouseEnter += delegate { pill.Background = hover; };
            pill.MouseLeave += delegate { pill.Background = rest; };
            return pill;
        }

        static Color ParseColor(string text, string fallback)
        {
            try { return (Color)ColorConverter.ConvertFromString(text != "" ? text : fallback); }
            catch (FormatException) { return (Color)ColorConverter.ConvertFromString(fallback); }
        }

        public void Render()
        {
            Root.Children.Clear();
            Root.Visibility = cfg.ShowChecklist ? Visibility.Visible : Visibility.Collapsed;
            if (!cfg.ShowChecklist) return;
            TextStyle style = cfg.Styles["Checklist"];
            Root.RenderTransform = new TranslateTransform(style.OffsetX, style.OffsetY);
            List<Border> lines = new List<Border>();
            foreach (CheckItem item in cfg.Checklist)
            {
                if (item.Done && cfg.ChecklistHideDone) continue;
                CheckItem x = item;
                Border line = Pill(x, style);
                string tip = x.Done ? L.T("누르면 다시 할 일로") : L.T("누르면 완료");
                string note = ResetNote(x);
                line.ToolTip = note == "" ? tip : tip + "\n" + note;
                Blocks.OnClick(line, delegate
                {
                    x.SetDone(!x.Done, DateTime.Now);
                    cfg.Dirty = true;
                    Render();
                    if (Changed != null) Changed();
                });
                lines.Add(line);
            }
            if (lines.Count > 0) Root.Children.Add(Arrange(lines));
            if (lines.Count == 0)
            {
                string text = cfg.Checklist.Count == 0 ? L.T("할 일 추가...") : L.T("모두 끝냈습니다 ✓");
                Root.Children.Add(Blocks.Clickable(Blocks.Text(cfg, "Checklist", text, 0.9), edit, 0));
            }
        }
    }
}
