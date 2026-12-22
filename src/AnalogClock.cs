using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace ClockWidget
{
    // 바늘 시계. 크기(지름), 색, 숫자 글꼴은 "Analog" 글자 설정을 따르고 초침은 AnalogAccent 색
    class AnalogClock : FrameworkElement
    {
        // 설정 값, 화면 이름
        public static readonly string[][] Faces =
        {
            new string[] { "Classic", "클래식" }, new string[] { "Minimal", "미니멀" }, new string[] { "Modern", "모던" },
            new string[] { "Roman", "로마 숫자" }, new string[] { "Ring", "초 링" }
        };
        static readonly string[] Romans = { "XII", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI" };

        readonly Settings cfg;
        DateTime time = DateTime.Now;
        // 그리는 중에 쓰는 값. 테두리를 먼저 한 번(outlinePass), 그 위에 본래 모양을 한 번 그림
        bool outlinePass;
        double outlineWidth;
        Brush outline;
        Typeface face;

        public AnalogClock(Settings cfg) { this.cfg = cfg; }

        TextStyle Look { get { return cfg.Styles["Analog"]; } }
        double Diameter { get { return Math.Max(40, Look.Size); } }

        public void SetTime(DateTime now)
        {
            bool changed = cfg.Seconds ? now.Second != time.Second : now.Minute != time.Minute;
            time = now;
            if (changed) InvalidateVisual();
        }

        public void Refresh()
        {
            InvalidateMeasure();
            InvalidateVisual();
        }

        protected override Size MeasureOverride(Size available)
        {
            double pad = Pad;
            return new Size(Diameter + pad * 2, Diameter + pad * 2);
        }

        double Pad { get { return cfg.ShowOutline ? Look.OutlineWidth : 0; } }

        protected override void OnRender(DrawingContext dc)
        {
            TextStyle s = Look;
            double d = Diameter, r = d / 2, pad = Pad;
            Point c = new Point(r + pad, r + pad);
            Brush fg = Program.MakeBrush(OutlinedText.ColorOf(cfg, "Analog"));
            Brush accent = Program.MakeBrush(cfg.AnalogAccent);
            face = new Typeface(OutlinedText.FamilyOf(s), FontStyles.Normal,
                (FontWeight)new FontWeightConverter().ConvertFromInvariantString(s.Weight), FontStretches.Normal);
            outlineWidth = pad;
            outline = Program.MakeBrush(s.OutlineColor);

            double hour = (time.Hour % 12 + time.Minute / 60.0) * 30;
            double minute = (time.Minute + time.Second / 60.0) * 6;
            double second = time.Second * 6;
            bool sec = cfg.Seconds;

            for (int pass = outlineWidth > 0 ? 0 : 1; pass < 2; pass++)
            {
                outlinePass = pass == 0;
                switch (cfg.AnalogFace)
                {
                    case "Minimal": Minimal(dc, c, r, d, fg, accent, hour, minute, second, sec); break;
                    case "Modern": Modern(dc, c, r, d, fg, accent, hour, minute, second, sec); break;
                    case "Roman": Roman(dc, c, r, d, fg, accent, hour, minute, second, sec); break;
                    case "Ring": Ring(dc, c, r, d, fg, accent, hour, minute, second, sec); break;
                    default: Classic(dc, c, r, d, fg, accent, hour, minute, second, sec); break;
                }
            }
        }

        // ---------- 모양 ----------
        void Classic(DrawingContext dc, Point c, double r, double d, Brush fg, Brush accent, double h, double m, double s, bool sec)
        {
            Circle(dc, c, r - d * 0.0125, fg, d * 0.025);
            for (int i = 0; i < 60; i++)
            {
                bool big = i % 5 == 0;
                Line(dc, At(c, i * 6, r * (big ? 0.84 : 0.9)), At(c, i * 6, r * 0.95), fg, d * (big ? 0.02 : 0.008), PenLineCap.Flat);
            }
            for (int i = 1; i <= 12; i++) Text(dc, i.ToString(), At(c, i * 30, r * 0.7), d * 0.11, fg);
            Line(dc, At(c, h + 180, r * 0.1), At(c, h, r * 0.5), fg, d * 0.045, PenLineCap.Round);
            Line(dc, At(c, m + 180, r * 0.1), At(c, m, r * 0.76), fg, d * 0.03, PenLineCap.Round);
            if (sec) Line(dc, At(c, s + 180, r * 0.18), At(c, s, r * 0.86), accent, d * 0.012, PenLineCap.Round);
            Dot(dc, c, d * 0.04, fg);
            if (sec) Dot(dc, c, d * 0.018, accent);
        }

        void Minimal(DrawingContext dc, Point c, double r, double d, Brush fg, Brush accent, double h, double m, double s, bool sec)
        {
            for (int i = 0; i < 12; i++) Dot(dc, At(c, i * 30, r * 0.9), d * (i == 0 ? 0.03 : 0.018), fg);
            Line(dc, c, At(c, h, r * 0.5), fg, d * 0.03, PenLineCap.Round);
            Line(dc, c, At(c, m, r * 0.78), fg, d * 0.02, PenLineCap.Round);
            if (sec) Line(dc, At(c, s + 180, r * 0.12), At(c, s, r * 0.88), accent, d * 0.008, PenLineCap.Round);
            Dot(dc, c, d * 0.025, sec ? accent : fg);
        }

        void Modern(DrawingContext dc, Point c, double r, double d, Brush fg, Brush accent, double h, double m, double s, bool sec)
        {
            if (!outlinePass)
            {
                Brush fill = fg.Clone();
                fill.Opacity = 0.12;
                dc.DrawEllipse(fill, null, c, r, r);
            }
            for (int i = 0; i < 12; i++)
            {
                bool quarter = i % 3 == 0;
                Line(dc, At(c, i * 30, r * (quarter ? 0.7 : 0.8)), At(c, i * 30, r * 0.9), fg, d * (quarter ? 0.045 : 0.025), PenLineCap.Round);
            }
            Line(dc, c, At(c, h, r * 0.48), fg, d * 0.065, PenLineCap.Round);
            Line(dc, c, At(c, m, r * 0.72), fg, d * 0.045, PenLineCap.Round);
            if (sec)
            {
                Line(dc, At(c, s + 180, r * 0.15), At(c, s, r * 0.8), accent, d * 0.016, PenLineCap.Round);
                Dot(dc, At(c, s, r * 0.8), d * 0.03, accent);
            }
            Dot(dc, c, d * 0.05, sec ? accent : fg);
        }

        void Roman(DrawingContext dc, Point c, double r, double d, Brush fg, Brush accent, double h, double m, double s, bool sec)
        {
            Circle(dc, c, r - d * 0.01, fg, d * 0.02);
            Circle(dc, c, r * 0.9, fg, d * 0.006);
            for (int i = 0; i < 60; i++)
                Line(dc, At(c, i * 6, r * 0.9), At(c, i * 6, r * (i % 5 == 0 ? 0.97 : 0.94)), fg, d * (i % 5 == 0 ? 0.012 : 0.006), PenLineCap.Flat);
            for (int i = 0; i < 12; i++) Text(dc, Romans[i], At(c, i * 30, r * 0.72), d * 0.09, fg);
            Blade(dc, c, h, r * 0.5, d * 0.06, fg);
            Blade(dc, c, m, r * 0.78, d * 0.042, fg);
            if (sec) Line(dc, At(c, s + 180, r * 0.15), At(c, s, r * 0.88), accent, d * 0.008, PenLineCap.Flat);
            Dot(dc, c, d * 0.03, fg);
        }

        void Ring(DrawingContext dc, Point c, double r, double d, Brush fg, Brush accent, double h, double m, double s, bool sec)
        {
            double rr = r * 0.9, w = d * 0.06;
            if (!outlinePass)
            {
                Brush track = fg.Clone();
                track.Opacity = 0.2;
                dc.DrawEllipse(null, new Pen(track, w), c, rr, rr);
            }
            // 초가 지난 만큼(초를 끄면 분이 지난 만큼) 고리를 채움
            double sweep = sec ? (time.Second + 1) * 6 : (time.Minute + 1) * 6;
            Arc(dc, c, rr, sweep, accent, w);
            for (int i = 0; i < 4; i++) Dot(dc, At(c, i * 90, r * 0.68), d * 0.022, fg);
            Line(dc, c, At(c, h, r * 0.42), fg, d * 0.06, PenLineCap.Round);
            Line(dc, c, At(c, m, r * 0.62), fg, d * 0.04, PenLineCap.Round);
            Dot(dc, c, d * 0.045, fg);
        }

        // ---------- 그리기 도구 ----------
        static Point At(Point c, double degrees, double radius)
        {
            double a = degrees * Math.PI / 180;
            return new Point(c.X + radius * Math.Sin(a), c.Y - radius * Math.Cos(a));
        }

        Pen MakePen(Brush brush, double width, PenLineCap cap)
        {
            Pen p = outlinePass ? new Pen(outline, width + outlineWidth * 2) : new Pen(brush, width);
            p.StartLineCap = p.EndLineCap = outlinePass ? PenLineCap.Round : cap;
            p.LineJoin = PenLineJoin.Round;
            return p;
        }

        void Line(DrawingContext dc, Point a, Point b, Brush brush, double width, PenLineCap cap)
        {
            dc.DrawLine(MakePen(brush, width, cap), a, b);
        }

        void Circle(DrawingContext dc, Point c, double radius, Brush brush, double width)
        {
            dc.DrawEllipse(null, MakePen(brush, width, PenLineCap.Flat), c, radius, radius);
        }

        void Dot(DrawingContext dc, Point c, double radius, Brush brush)
        {
            double rr = radius + (outlinePass ? outlineWidth : 0);
            dc.DrawEllipse(outlinePass ? outline : brush, null, c, rr, rr);
        }

        void Arc(DrawingContext dc, Point c, double radius, double degrees, Brush brush, double width)
        {
            degrees = Math.Min(359.99, Math.Max(0.01, degrees));
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext ctx = g.Open())
            {
                ctx.BeginFigure(At(c, 0, radius), false, false);
                ctx.ArcTo(At(c, degrees, radius), new Size(radius, radius), 0, degrees > 180, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            dc.DrawGeometry(null, MakePen(brush, width, PenLineCap.Round), g);
        }

        // 가운데가 넓은 마름모꼴 바늘
        void Blade(DrawingContext dc, Point c, double degrees, double length, double width, Brush brush)
        {
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext ctx = g.Open())
            {
                ctx.BeginFigure(At(c, degrees + 180, length * 0.15), true, true);
                Point mid = At(c, degrees, length * 0.25);
                double a = degrees * Math.PI / 180;
                Vector side = new Vector(Math.Cos(a), Math.Sin(a)) * (width / 2);
                ctx.LineTo(mid + side, true, true);
                ctx.LineTo(At(c, degrees, length), true, true);
                ctx.LineTo(mid - side, true, true);
            }
            g.Freeze();
            if (outlinePass) dc.DrawGeometry(outline, new Pen(outline, outlineWidth * 2), g);
            else dc.DrawGeometry(brush, null, g);
        }

        void Text(DrawingContext dc, string text, Point center, double size, Brush brush)
        {
            FormattedText f = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, Math.Max(4, size), brush);
            Point at = new Point(center.X - f.WidthIncludingTrailingWhitespace / 2, center.Y - f.Height / 2);
            if (outlinePass)
            {
                Pen p = new Pen(outline, outlineWidth * 2);
                p.LineJoin = PenLineJoin.Round;
                dc.DrawGeometry(null, p, f.BuildGeometry(at));
            }
            else dc.DrawText(f, at);
        }
    }
}
