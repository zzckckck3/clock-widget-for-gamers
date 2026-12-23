using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ClockWidget
{
    // 자동 배치의 격자 한 칸(여러 칸을 합친 영역)
    class GridArea
    {
        public string Key;              // Clock, System, Shortcuts, Calendar, DDay, Checklist, Weather, Media
        public int Row, Col, RowSpan = 1, ColSpan = 1;
        public string Align = "Center"; // Left, Center, Right

        // 영역을 감싸는 상자(선택). 끄더라도 모양 값은 남겨 둠
        public bool Box;
        public string BoxColor = DefBoxColor, BorderColor = DefBorderColor;
        public int BoxOpacity = DefBoxOpacity, BorderOpacity = DefBorderOpacity;   // 0~100
        public double BorderWidth = DefBorderWidth, Radius = DefRadius, Padding = DefPadding;    // Padding은 좌우 여백
        public double PaddingY = DefPadding;    // 위아래 여백

        public const string DefBoxColor = "#000000", DefBorderColor = "#FFFFFF";
        public const int DefBoxOpacity = 25, DefBorderOpacity = 35;
        public const double DefBorderWidth = 1, DefRadius = 12, DefPadding = 10;

        // 상자 모양이 기본값과 다른지(저장할 필요가 있는지)
        public bool HasBoxStyle
        {
            get
            {
                return Box || BoxColor != DefBoxColor || BorderColor != DefBorderColor || BoxOpacity != DefBoxOpacity
                    || BorderOpacity != DefBorderOpacity || BorderWidth != DefBorderWidth || Radius != DefRadius || Padding != DefPadding || PaddingY != DefPadding;
            }
        }

        public void CopyStyle(GridArea from)
        {
            Align = from.Align;
            Box = from.Box; BoxColor = from.BoxColor; BorderColor = from.BorderColor;
            BoxOpacity = from.BoxOpacity; BorderOpacity = from.BorderOpacity;
            BorderWidth = from.BorderWidth; Radius = from.Radius; Padding = from.Padding; PaddingY = from.PaddingY;
        }

        public bool Covers(int r, int c) { return r >= Row && r < Row + RowSpan && c >= Col && c < Col + ColSpan; }

        public bool Overlaps(int r, int c, int rs, int cs)
        {
            return Row < r + rs && r < Row + RowSpan && Col < c + cs && c < Col + ColSpan;
        }
    }

    // 자동 배치: 행×열 격자에 블록마다 영역을 정함. 설정에는 "행,열|키:행,열,행수,열수,정렬;..." 로 저장.
    // 상자 모양이 있으면 정렬 뒤에 ",box|nobox,상자색,상자불투명도,테두리색,테두리불투명도,테두리두께,모서리,안쪽여백"을 덧붙임
    // (예전 버전은 정렬 뒤의 값을 읽지 않으므로 그대로 열림)
    class GridSpec
    {
        public const int Max = 8;
        public static readonly string[] Keys = { "Clock", "System", "Shortcuts", "Calendar", "DDay", "Checklist", "Weather", "Media" };
        public static readonly string[] InfoKeys = { "Calendar", "DDay", "Checklist", "Weather", "Media" };

        public int Rows = 1, Cols = 1;
        public readonly List<GridArea> Areas = new List<GridArea>();

        public static string NameOf(string key)
        {
            switch (key)
            {
                case "Clock": return L.T("시계");
                case "System": return L.T("시스템 사용량");
                case "Shortcuts": return L.T("바로가기");
                case "Calendar": return L.T("달력");
                case "DDay": return "D-day";
                case "Checklist": return L.T("체크리스트");
                case "Weather": return L.T("날씨");
                case "Media": return L.T("재생 중인 곡");
            }
            return key;
        }

        public GridArea Find(string key)
        {
            foreach (GridArea a in Areas) if (a.Key == key) return a;
            return null;
        }

        public GridArea At(int r, int c)
        {
            foreach (GridArea a in Areas) if (a.Covers(r, c)) return a;
            return null;
        }

        // 영역을 정함. 겹치는 다른 영역과 같은 블록의 이전 자리는 지움
        public void Set(string key, int r, int c, int rs, int cs)
        {
            GridArea old = Find(key);
            Areas.RemoveAll(delegate(GridArea a) { return a.Key == key || a.Overlaps(r, c, rs, cs); });
            GridArea n = new GridArea();
            if (old != null) n.CopyStyle(old);
            n.Key = key; n.Row = r; n.Col = c; n.RowSpan = rs; n.ColSpan = cs;
            Areas.Add(n);
        }

        // 행·열 수를 바꿈. 밖으로 나간 영역은 잘라 내고, 완전히 밖이면 지움
        public void Resize(int rows, int cols)
        {
            Rows = Math.Max(1, Math.Min(Max, rows));
            Cols = Math.Max(1, Math.Min(Max, cols));
            Areas.RemoveAll(delegate(GridArea a) { return a.Row >= Rows || a.Col >= Cols; });
            foreach (GridArea a in Areas)
            {
                a.RowSpan = Math.Min(a.RowSpan, Rows - a.Row);
                a.ColSpan = Math.Min(a.ColSpan, Cols - a.Col);
            }
        }

        // 켜져 있는데 자리가 없는 블록을 빈 칸에 넣음. 빈 칸이 없으면 옆(세로 모드는 아래)에 줄을 늘림
        public bool PlaceMissing(Predicate<string> shown, bool vertical)
        {
            bool changed = false;
            foreach (string key in Keys)
            {
                if (!shown(key) || Find(key) != null) continue;
                int r, c;
                if (!FindEmpty(out r, out c))
                {
                    if (vertical ? Rows < Max : Cols >= Max && Rows < Max) { Rows++; r = Rows - 1; c = 0; }
                    else if (Cols < Max) { Cols++; r = 0; c = Cols - 1; }
                    else continue;
                }
                Set(key, r, c, 1, 1);
                changed = true;
            }
            return changed;
        }

        bool FindEmpty(out int row, out int col)
        {
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    if (At(r, c) == null) { row = r; col = c; return true; }
            row = col = 0;
            return false;
        }

        public override string ToString()
        {
            StringBuilder s = new StringBuilder();
            s.Append(Rows).Append(',').Append(Cols).Append('|');
            foreach (GridArea a in Areas)
            {
                s.Append(a.Key).Append(':').Append(a.Row).Append(',').Append(a.Col).Append(',')
                 .Append(a.RowSpan).Append(',').Append(a.ColSpan).Append(',').Append(a.Align);
                if (a.HasBoxStyle)
                    s.Append(',').Append(a.Box ? "box" : "nobox").Append(',').Append(a.BoxColor).Append(',').Append(a.BoxOpacity)
                     .Append(',').Append(a.BorderColor).Append(',').Append(a.BorderOpacity)
                     .Append(',').Append(Num(a.BorderWidth)).Append(',').Append(Num(a.Radius)).Append(',').Append(Num(a.Padding)).Append(',').Append(Num(a.PaddingY));
                s.Append(';');
            }
            return s.ToString();
        }

        static string Num(double v) { return v.ToString("0.##", CultureInfo.InvariantCulture); }

        static double ParseNum(string t, double min, double max, double def)
        {
            double v;
            if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v) || double.IsNaN(v)) return def;
            return Math.Max(min, Math.Min(max, v));
        }

        static string ParseColor(string t, string def)
        {
            if (t == null || t.Length != 7 || t[0] != '#') return def;
            for (int i = 1; i < 7; i++) if (Uri.IsHexDigit(t[i]) == false) return def;
            return t.ToUpperInvariant();
        }

        public static GridSpec Parse(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('|') < 0) return null;
            try
            {
                GridSpec g = new GridSpec();
                string[] head = text.Substring(0, text.IndexOf('|')).Split(',');
                g.Rows = Math.Max(1, Math.Min(Max, int.Parse(head[0], CultureInfo.InvariantCulture)));
                g.Cols = Math.Max(1, Math.Min(Max, int.Parse(head[1], CultureInfo.InvariantCulture)));
                foreach (string part in text.Substring(text.IndexOf('|') + 1).Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int colon = part.IndexOf(':');
                    if (colon < 0) continue;
                    string key = part.Substring(0, colon);
                    if (Array.IndexOf(Keys, key) < 0) continue;
                    string[] n = part.Substring(colon + 1).Split(',');
                    GridArea a = new GridArea();
                    a.Key = key;
                    a.Row = int.Parse(n[0], CultureInfo.InvariantCulture);
                    a.Col = int.Parse(n[1], CultureInfo.InvariantCulture);
                    a.RowSpan = Math.Max(1, Math.Min(Max, int.Parse(n[2], CultureInfo.InvariantCulture)));
                    a.ColSpan = Math.Max(1, Math.Min(Max, int.Parse(n[3], CultureInfo.InvariantCulture)));
                    if (a.Row < 0 || a.Col < 0) continue;   // 잘못된 자리는 버림(위젯이 빈 칸에 다시 넣을 수 있음)
                    if (n.Length > 4 && (n[4] == "Left" || n[4] == "Right" || n[4] == "Center")) a.Align = n[4];
                    if (n.Length > 12 && (n[5] == "box" || n[5] == "nobox"))
                    {
                        a.Box = n[5] == "box";
                        a.BoxColor = ParseColor(n[6], GridArea.DefBoxColor);
                        a.BoxOpacity = (int)ParseNum(n[7], 0, 100, GridArea.DefBoxOpacity);
                        a.BorderColor = ParseColor(n[8], GridArea.DefBorderColor);
                        a.BorderOpacity = (int)ParseNum(n[9], 0, 100, GridArea.DefBorderOpacity);
                        a.BorderWidth = ParseNum(n[10], 0, 20, GridArea.DefBorderWidth);
                        a.Radius = ParseNum(n[11], 0, 100, GridArea.DefRadius);
                        a.Padding = ParseNum(n[12], 0, 60, GridArea.DefPadding);
                        // 위아래 여백이 따로 없던 이전 버전은 한 값을 네 방향에 썼음
                        a.PaddingY = n.Length > 13 ? ParseNum(n[13], 0, 60, GridArea.DefPadding) : a.Padding;
                    }
                    if (g.Find(key) == null) g.Areas.Add(a);
                }
                g.Resize(g.Rows, g.Cols);
                // 앞의 영역과 겹치는 영역은 버림(한 칸에 블록 둘이 겹쳐 보이지 않게)
                List<GridArea> kept = new List<GridArea>();
                foreach (GridArea a in g.Areas)
                {
                    bool overlap = false;
                    foreach (GridArea k in kept) if (k.Overlaps(a.Row, a.Col, a.RowSpan, a.ColSpan)) { overlap = true; break; }
                    if (!overlap) kept.Add(a);
                }
                g.Areas.Clear();
                g.Areas.AddRange(kept);
                return g;
            }
            catch (FormatException) { return null; }
            catch (IndexOutOfRangeException) { return null; }
            catch (OverflowException) { return null; }
        }

        // 이전 버전의 위/아래/왼쪽/오른쪽 붙이기를 같은 모양의 격자로 옮김.
        // 시계에서 시작해 안쪽(달력 등 칸) → 시스템 → 바로가기 순으로 바깥에 줄을 덧붙임
        public static GridSpec FromDocks(Settings cfg)
        {
            GridSpec g = new GridSpec();
            GridArea clock = new GridArea();
            clock.Key = "Clock";
            g.Areas.Add(clock);
            List<string> info = new List<string>();
            foreach (string k in InfoKeys) if (Shown(cfg, k)) info.Add(k);
            g.Wrap(cfg.InfoDock, info.ToArray());
            if (cfg.ShowSystem) g.Wrap(cfg.SystemDock, new string[] { "System" });
            if (cfg.ShowShortcuts) g.Wrap(cfg.ShortcutDock, new string[] { "Shortcuts" });
            return g;
        }

        // 블록이 켜져 있는지(설정 기준)
        public static bool Shown(Settings cfg, string key)
        {
            switch (key)
            {
                case "Clock": return true;
                case "System": return cfg.ShowSystem;
                case "Shortcuts": return cfg.ShowShortcuts;
                case "Calendar": return cfg.ShowCalendar;
                case "DDay": return cfg.ShowDDay;
                case "Checklist": return cfg.ShowChecklist;
                case "Weather": return cfg.ShowWeather;
                case "Media": return cfg.ShowMedia;
            }
            return false;
        }

        void Wrap(string dock, string[] keys)
        {
            if (keys.Length == 0) return;
            bool side = dock == "Left" || dock == "Right";
            int n = keys.Length;
            if (side)
            {
                int rows = Math.Max(Rows, n);
                foreach (GridArea a in Areas) if (a.Row + a.RowSpan == Rows) a.RowSpan += rows - Rows;     // 아래 끝까지 닿던 영역은 늘림
                Rows = rows;
                int col = 0;
                if (dock == "Left") foreach (GridArea a in Areas) a.Col++;
                else col = Cols;
                Cols++;
                for (int i = 0; i < n; i++)
                {
                    GridArea a = new GridArea();
                    a.Key = keys[i]; a.Row = i; a.Col = col; a.ColSpan = 1;
                    a.RowSpan = i == n - 1 ? Rows - i : 1;
                    if (n > 1) a.Align = "Left";
                    Areas.Add(a);
                }
            }
            else
            {
                int cols = Math.Max(Cols, n);
                foreach (GridArea a in Areas) if (a.Col + a.ColSpan == Cols) a.ColSpan += cols - Cols;
                Cols = cols;
                int row = 0;
                if (dock == "Top") foreach (GridArea a in Areas) a.Row++;
                else row = Rows;
                Rows++;
                for (int i = 0; i < n; i++)
                {
                    GridArea a = new GridArea();
                    a.Key = keys[i]; a.Row = row; a.Col = i; a.RowSpan = 1;
                    a.ColSpan = i == n - 1 ? Cols - i : 1;
                    Areas.Add(a);
                }
            }
        }
    }
}
