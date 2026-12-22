using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace ClockWidget
{
    // 위젯에 쓰는 글자. 테두리를 그릴 수 있고, 숫자 폭을 맞춰 초가 바뀌어도 흔들리지 않음
    class OutlinedText : FrameworkElement
    {
        string text = "";
        Typeface face = new Typeface("Segoe UI");
        double size = 56, strokeWidth;
        Brush fill = Brushes.White, stroke = Brushes.Black;
        bool tight;     // 여러 줄을 촘촘하게(세로 모드)
        readonly List<KeyValuePair<Point, FormattedText>> glyphs = new List<KeyValuePair<Point, FormattedText>>();
        Size total;
        readonly Dictionary<char, double> widths = new Dictionary<char, double>();
        double digitWidth;

        public string Text
        {
            set { if (text != value) { text = value; Rebuild(); } }
        }

        // 설정된 글자 모양 적용. ratio는 같은 모양을 작게 쓸 때의 비율
        public void Apply(Settings cfg, string kind, double ratio, bool newTight)
        {
            TextStyle s = cfg.Styles[kind];
            FontWeight weight = (FontWeight)new FontWeightConverter().ConvertFromInvariantString(s.Weight);
            SetFont(FamilyOf(s), weight, s.Size * ratio, newTight);
            SetColors(Program.MakeBrush(ColorOf(cfg, kind)), Program.MakeBrush(s.OutlineColor), cfg.ShowOutline ? s.OutlineWidth * ratio : 0);
        }

        // 추가한 글꼴(./fonts/...)은 설정 폴더를 기준으로 찾음. 파일이 없으면 뒤의 글꼴로 대신함
        public static FontFamily FamilyOf(TextStyle s) { return FontFiles.Family(s.Font + ", Segoe UI, Malgun Gothic, Segoe UI Symbol"); }

        // 글자 모양은 그대로 두고 색만 바꿈(달력의 일요일 등). Apply 뒤에 부름
        public void Tint(Brush b)
        {
            fill = b;
            InvalidateVisual();
        }

        public static string ColorOf(Settings cfg, string kind)
        {
            string c = cfg.Styles[kind].Color;
            return c != "" ? c : cfg.TextColor;
        }

        void SetFont(FontFamily family, FontWeight weight, double newSize, bool newTight)
        {
            if (digitWidth > 0 && face.FontFamily.Source == family.Source && face.Weight == weight && size == newSize && tight == newTight) return;
            face = new Typeface(family, FontStyles.Normal, weight, FontStretches.Normal);
            size = newSize;
            tight = newTight;
            widths.Clear();
            digitWidth = 0;
            for (char c = '0'; c <= '9'; c++) digitWidth = Math.Max(digitWidth, Layout(c).WidthIncludingTrailingWhitespace);
            Rebuild();
        }

        void SetColors(Brush newFill, Brush newStroke, double newWidth)
        {
            fill = newFill;
            stroke = newStroke;
            bool resized = strokeWidth != newWidth;
            strokeWidth = newWidth;
            if (resized) Rebuild(); else InvalidateVisual();
        }

        FormattedText Layout(char c)
        {
            return new FormattedText(c.ToString(), CultureInfo.GetCultureInfo("ko-KR"), FlowDirection.LeftToRight, face, size, Brushes.Black);
        }

        double WidthOf(char c)
        {
            if (c >= '0' && c <= '9') return digitWidth;
            double w;
            if (!widths.TryGetValue(c, out w)) widths[c] = w = Layout(c).WidthIncludingTrailingWhitespace;
            return w;
        }

        void Rebuild()
        {
            string[] lines = text.Split('\n');
            double widest = 0;
            foreach (string line in lines)
            {
                double w = 0;
                foreach (char c in line) w += WidthOf(c);
                widest = Math.Max(widest, w);
            }
            glyphs.Clear();
            double y = strokeWidth;
            foreach (string line in lines)
            {
                double w = 0, height = size;
                foreach (char c in line) w += WidthOf(c);
                double x = strokeWidth + (widest - w) / 2;
                foreach (char c in line)
                {
                    FormattedText f = Layout(c);
                    double cell = WidthOf(c), top = y;
                    if (tight) top += (size - f.Height) / 2; else height = Math.Max(height, f.Height);
                    glyphs.Add(new KeyValuePair<Point, FormattedText>(new Point(x + (cell - f.WidthIncludingTrailingWhitespace) / 2, top), f));
                    x += cell;
                }
                y += height;
            }
            total = new Size(widest + strokeWidth * 2, y + strokeWidth);
            InvalidateMeasure();
            InvalidateVisual();
        }

        protected override Size MeasureOverride(Size available) { return total; }

        protected override void OnRender(DrawingContext dc)
        {
            foreach (KeyValuePair<Point, FormattedText> g in glyphs) g.Value.SetForegroundBrush(fill);
            if (strokeWidth > 0)
            {
                // 글자 안쪽을 가리지 않도록 두 배 두께로 먼저 그리고 글자를 위에 그림
                Pen pen = new Pen(stroke, strokeWidth * 2);
                pen.LineJoin = PenLineJoin.Round;
                GeometryGroup shape = new GeometryGroup();
                shape.FillRule = FillRule.Nonzero;
                foreach (KeyValuePair<Point, FormattedText> g in glyphs)
                {
                    Geometry outline = g.Value.BuildGeometry(g.Key);
                    if (outline != null && !outline.IsEmpty()) shape.Children.Add(outline);
                }
                dc.DrawGeometry(null, pen, shape);
                dc.DrawGeometry(fill, null, shape);
                return;
            }
            foreach (KeyValuePair<Point, FormattedText> g in glyphs) dc.DrawText(g.Value, g.Key);
        }
    }
}
