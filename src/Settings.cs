using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Web.Script.Serialization;

namespace ClockWidget
{
    class Alarm
    {
        public string Id = Guid.NewGuid().ToString("N");
        public int Hour, Minute;
        public int Days;            // 요일 비트(일=1, 월=2 ...). 0이면 한 번만
        public string Label = "";
        public bool Enabled = true;
        public long Due;            // 다음에 울릴 시각(DateTime.Ticks)

        public DateTime NextDue(DateTime from)
        {
            for (int i = 0; i <= 7; i++)
            {
                DateTime d = from.Date.AddDays(i).AddHours(Hour).AddMinutes(Minute);
                if (d > from && (Days == 0 || (Days & (1 << (int)d.DayOfWeek)) != 0)) return d;
            }
            return from.AddDays(1);
        }

        public string DaysText
        {
            get
            {
                if (Days == 0) return L.T("한 번");
                if (Days == 127) return L.T("매일");
                if (Days == 62) return L.T("평일");
                if (Days == 65) return L.T("주말");
                List<string> names = new List<string>();
                foreach (int d in Settings.WeekOrder) if ((Days & (1 << d)) != 0) names.Add(L.Day(d, false));
                return string.Join("·", names.ToArray());
            }
        }
    }

    // 글자 종류 하나의 모양
    class TextStyle
    {
        public string Font = "Segoe UI", Weight = "Normal";
        public double Size = 12;
        public string Color = "";               // 비어 있으면 기본 글자 색을 따름
        public double OutlineWidth = 0;
        public string OutlineColor = "#000000";
        public double OffsetX = 0, OffsetY = 0;

        public TextStyle(double size, string weight) { Size = size; Weight = weight; }
    }

    class Shortcut
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Name = "";
        public string Target = "";  // 웹 주소, 전체 경로, 또는 설정 폴더 기준 상대 경로
        public string Icon = "";    // 직접 고른 아이콘(설정 폴더 기준 상대 경로)
        public string Label = "";   // 아이콘 대신 보일 글자. 비우면 아이콘
        public string LabelBack = "", LabelFore = "";   // 글자 칸의 바탕·글자 색. 비우면 자동 색, 흰 글자
    }

    class DDay
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Name = "";
        public DateTime Date = DateTime.Today;
        public bool Yearly;         // 생일처럼 매년 돌아옴

        // 다음에 올 날짜(매년이면 올해나 내년)
        public DateTime Next(DateTime today)
        {
            if (!Yearly) return Date.Date;
            DateTime d = SameDay(Date, today.Year);
            return d >= today.Date ? d : SameDay(Date, today.Year + 1);
        }

        static DateTime SameDay(DateTime d, int year)
        {
            return new DateTime(year, d.Month, Math.Min(d.Day, DateTime.DaysInMonth(year, d.Month)));
        }

        // D-12, D-Day, D+3
        public string Count(DateTime today)
        {
            int n = (int)(Next(today) - today.Date).TotalDays;
            return n == 0 ? "D-Day" : n > 0 ? "D-" + n : "D+" + (-n);
        }
    }

    class CheckItem
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Text = "";
        public bool Done;
        public string Reset = "00:00";              // 매일 이 시각(HH:mm)이 지나면 다시 할 일로. ""이면 초기화 안 함
        public DateTime DoneAt = DateTime.MinValue; // 완료로 표시한 때

        public void SetDone(bool done, DateTime now)
        {
            Done = done;
            DoneAt = done ? now : DateTime.MinValue;
        }

        // 초기화 시각이 지났으면 완료 표시를 풀고 true
        public bool ResetIfDue(DateTime now)
        {
            if (!Done || Reset == "") return false;
            TimeSpan t;
            if (!TryParseReset(Reset, out t)) return false;
            // now 이전에 가장 최근 돌아온 초기화 시각
            DateTime last = now.Date + t;
            if (last > now) last = last.AddDays(-1);
            if (DoneAt >= last) return false;
            SetDone(false, now);
            return true;
        }

        static bool TryParseReset(string s, out TimeSpan t)
        {
            t = TimeSpan.Zero;
            string n = NormalizeReset(s);
            if (n == null || n == "") return false;
            t = new TimeSpan(int.Parse(n.Substring(0, 2), CultureInfo.InvariantCulture), int.Parse(n.Substring(3, 2), CultureInfo.InvariantCulture), 0);
            return true;
        }

        // 사용자가 적은 시각을 "HH:mm"으로. "6", "6:30", "0630", "18시" 같은 꼴을 받음. 알아볼 수 없으면 null
        public static string NormalizeReset(string s)
        {
            if (s == null) return null;
            s = s.Trim().Replace("시", ":").Replace("분", "").Replace(" ", "").TrimEnd(':');
            if (s == "") return null;
            string h, m;
            int colon = s.IndexOf(':');
            if (colon >= 0) { h = s.Substring(0, colon); m = s.Substring(colon + 1); }
            else if (s.Length <= 2) { h = s; m = "0"; }
            else if (s.Length <= 4) { h = s.Substring(0, s.Length - 2); m = s.Substring(s.Length - 2); }
            else return null;
            if (m == "") m = "0";
            int hour, minute;
            if (!int.TryParse(h, NumberStyles.None, CultureInfo.InvariantCulture, out hour) ||
                !int.TryParse(m, NumberStyles.None, CultureInfo.InvariantCulture, out minute)) return null;
            if (hour < 0 || hour > 23 || minute < 0 || minute > 59 || m.Length > 2) return null;
            return hour.ToString("00", CultureInfo.InvariantCulture) + ":" + minute.ToString("00", CultureInfo.InvariantCulture);
        }
    }

    // 저장해 둔 위젯 상태 하나. Data는 settings.json과 같은 꼴(알람, D-day, 체크리스트, 프리셋, 언어·단축키 등 NotInPreset 값 제외)
    class Preset
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Name = "";
        public Dictionary<string, object> Data = new Dictionary<string, object>();
    }

    class Settings
    {
        public static readonly string[] DayNames = { "일", "월", "화", "수", "목", "금", "토" };
        public static readonly int[] WeekOrder = { 1, 2, 3, 4, 5, 6, 0 };

        public static readonly string Folder =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClockWidget");
        static readonly string FilePath = Path.Combine(Folder, "settings.json");

        public double Left = 60, Top = 60, Scale = 1;
        public string AnchorX = "", AnchorY = "";
        public bool Topmost, Use24 = true, Seconds = true, ShowStopwatch;
        // 스톱워치 창 자리(따로 띄움)
        public double WatchLeft, WatchTop;
        public bool WatchPlaced;
        public string TextColor = "#FFFFFF", BackColor = "#141A24";
        public double Transparency = 30;    // 바탕 전체(색+사진) 투명도 0~100
        public string Photo = "";
        public double PhotoTint = 25;       // 사진 위에 덮는 바탕색 농도 0~100
        public bool Vertical;
        public string Language = L.English ? "en" : "ko";

        public string BorderColor = "#FFFFFF";
        public double BorderWidth = 0, BorderTransparency = 0;
        public double CornerRadius = 18;
        public int Corners = 15;            // 둥글게 할 모서리 비트(왼쪽 위=1, 오른쪽 위=2, 오른쪽 아래=4, 왼쪽 아래=8)

        public bool ShowShortcuts = true, ShortcutNames = false, ShortcutAdd = true;
        // 처음 실행: 왼쪽부터 바로가기 칸, 시스템 사용량, 시계
        public string ShortcutDock = "Left";
        public double ShortcutSize = 28;
        public double GridGap = 16;          // 배치 격자에서 블록 사이 간격
        public double ShortcutGap = 4;       // 바로가기 칸 사이 간격
        public double ShortcutPadding = 5;   // 칸 안쪽 여백(아이콘과 칸 테두리 사이, 마우스를 올리면 밝아지는 부분)
        public int ShortcutColumns = 2, ShortcutColumnsVertical = 2;

        // 글자 종류와 설정 창에 보이는 이름
        public static readonly string[][] TextKinds =
        {
            new string[] { "Time", "시간" }, new string[] { "Date", "날짜" }, new string[] { "Day", "요일" },
            new string[] { "Alarm", "다음 알람" }, new string[] { "Watch", "스톱워치" },
            new string[] { "System", "시스템 사용량" }, new string[] { "Shortcut", "바로가기 이름" },
            new string[] { "Analog", "아날로그 시계" }, new string[] { "Calendar", "달력" }, new string[] { "DDay", "D-day" },
            new string[] { "Checklist", "체크리스트" }, new string[] { "Weather", "날씨" }, new string[] { "Media", "재생 중인 곡" }
        };
        public readonly Dictionary<string, TextStyle> Styles = new Dictionary<string, TextStyle>
        {
            { "Time", new TextStyle(56, "Light") }, { "Date", new TextStyle(16, "Normal") }, { "Day", new TextStyle(16, "Normal") },
            { "Alarm", new TextStyle(13, "Normal") }, { "Watch", new TextStyle(34, "Light") },
            { "System", new TextStyle(12, "Normal") }, { "Shortcut", new TextStyle(11, "Normal") },
            { "Analog", new TextStyle(120, "Normal") },     // 크기는 시계 지름
            { "Calendar", new TextStyle(12, "Normal") }, { "DDay", new TextStyle(14, "Normal") },
            { "Checklist", new TextStyle(13, "Normal") }, { "Weather", new TextStyle(14, "Normal") }, { "Media", new TextStyle(12, "Normal") }
        };
        public string DateFormat = "Korean", DayFormat = "English";
        public string DayPlace = "Right";       // 날짜를 기준으로 한 요일 자리
        public string DatePlace = "Below";      // 시간을 기준으로 한 날짜 자리
        public string AlignX = "Center", AlignY = "Center";     // 위젯 안에서 시계가 놓이는 자리
        public double OffsetX = 0, OffsetY = 0;
        public double MinWidth = 0, MinHeight = 0;              // 0이면 내용에 맞춤
        // 이전 버전의 자유 배치. 지금은 늘 자동 배치 격자를 쓰므로 읽은 뒤 false로 돌림(블록 자리 "Layout" 값은 읽지 않음)
        public bool Freeform;

        public bool ShowTime = true, ShowDate = true, ShowYear = false, ShowWeekday = true, ShowAmPm = true, ShowAlarm = true;
        public bool ShowBack = true, ShowPhoto = true, ShowBorder = true, ShowOutline = true;
        public bool Snap = true, Locked = false, WheelZoom = true, ResizeHandle = true;

        public bool ShowSystem = true, SysCpu = true, SysRam = true, SysGpu = true, SysGpuTemp = false, SysPcTemp = false, SysBars = true;
        public string SystemDock = "Left";
        public string BarColor = "";            // 비어 있으면 시스템 사용량 글자 색을 따름
        public int SystemColumns = 1;
        // 2.2부터 한 줄 개수를 어느 배치에서나 그대로 씀. 이 값이 없는 이전 설정은 보이던 모양을 지키도록 옮김
        public bool SystemColumnsEverywhere = true;
        public bool SysVram = true, SysNet;
        public bool SysCpuPower, SysGpuPower;      // CPU 전력, 그래픽 카드 전력(W)
        public double SystemGapX = 12, SystemGapY = 6;  // 시스템 사용량 항목 사이 좌우·위아래 간격
        public string SystemOrder = "";             // 시스템 사용량 항목 순서(SystemView.Keys를 쉼표로). 비면 기본 순서

        // 추가 블록
        public bool ShowAnalog, ShowCalendar, ShowDDay, ShowChecklist, ShowWeather, ShowMedia;
        public int MediaWidth = 14;   // 곡 제목 칸 너비(곡 글자 크기의 배수). 넘치는 제목은 흘러감
        // 자동 배치 격자(GridSpec 문자열). 비어 있으면 위의 ...Dock 값으로 처음 한 번 만듦
        public string GridAreas = "";
        public string InfoDock = "Right";           // 자동 배치에서 달력·D-day·체크리스트·날씨·곡 칸의 자리
        public string AnalogFace = "Classic";
        public string AnalogAccent = "#E5484D";     // 초침 색
        public bool CalendarHolidays = true;
        public string WeekStart = "Sun";            // Sun, Mon
        public bool ChecklistHideDone;
        public string ChecklistDoneColor = "#3CCB7F";   // 완료한 할 일 버튼 색
        public string ChecklistTodoColor = "";          // 남은 할 일 버튼 색. 비우면 체크리스트 글자 색
        public int ChecklistColumns = 1;            // 할 일 한 줄 개수
        public string ChecklistFill = "Row";        // Row: 가로로 먼저 채움, Column: 세로로 먼저 채움
        public string WeatherPlace = "";
        public double WeatherLat, WeatherLon;

        // 동작
        public string HotkeyToggle = "Ctrl+Alt+C", HotkeySettings = "", HotkeyStopwatch = "", HotkeyPreset = "";
        public string FullscreenMode = "None";      // None, Hide(숨기기), Top(맨 위에)
        public bool CheckUpdates = true;

        // 프리셋에 담지 않는 값(모양이 아니라 내 정보나 동작)
        static readonly string[] NotInPreset =
        {
            "Language",
            "HotkeyToggle", "HotkeySettings", "HotkeyStopwatch", "HotkeyPreset", "FullscreenMode", "CheckUpdates"
        };

        public readonly List<Alarm> Alarms = new List<Alarm>();
        public readonly List<DDay> DDays = new List<DDay>();
        public readonly List<CheckItem> Checklist = new List<CheckItem>();
        public readonly List<Shortcut> Shortcuts = new List<Shortcut>();
        public readonly List<Preset> Presets = new List<Preset>();
        bool dirty;
        public bool Dirty { get { return dirty; } set { dirty = value; } }

        public string FormatTime(DateTime t, bool seconds)
        {
            string tail = seconds ? ":ss" : "";
            if (Use24) return t.ToString("HH:mm" + tail, CultureInfo.InvariantCulture);
            return WithAmPm(t, t.ToString("h:mm" + tail, CultureInfo.InvariantCulture));
        }

        // 한국어는 앞에, 영어는 뒤에 붙임
        public static string WithAmPm(DateTime t, string time) { return L.English ? time + " " + AmPm(t) : AmPm(t) + " " + time; }

        public static string AmPm(DateTime t) { return t.Hour < 12 ? (L.English ? "AM" : "오전") : (L.English ? "PM" : "오후"); }

        public static Settings Load() { return LoadFrom(FilePath); }

        static JavaScriptSerializer Json()
        {
            JavaScriptSerializer j = new JavaScriptSerializer();
            j.MaxJsonLength = int.MaxValue;     // 기본 2MB를 넘는 설정(프리셋이 많을 때)도 읽고 씀
            return j;
        }

        // 파일 하나를 읽음. 없거나 읽을 수 없으면 null
        static Dictionary<string, object> ReadFile(string path, out bool broken)
        {
            broken = false;
            if (!File.Exists(path)) return null;
            try
            {
                Dictionary<string, object> d = Json().Deserialize<Dictionary<string, object>>(File.ReadAllText(path));
                if (d != null) return d;
            }
            catch (Exception) { }
            broken = true;
            return null;
        }

        // 설정 파일을 읽음. 손상된 파일은 settings.json.broken-날짜로 이름을 바꿔 남기고 백업(.bak)을 읽음.
        // 손상된 파일을 그대로 두면 다음 저장이 하나뿐인 사본을 덮어씀
        internal static Settings LoadFrom(string path)
        {
            Settings s = new Settings();
            bool broken, bakBroken;
            Dictionary<string, object> d = ReadFile(path, out broken);
            if (broken)
            {
                try { File.Move(path, path + ".broken-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            if (d == null)
            {
                d = ReadFile(path + ".bak", out bakBroken);
                if (d != null) s.Dirty = true;      // 백업에서 되살렸으면 바로 settings.json을 다시 씀
            }
            if (d == null) return s;
            try
            {
                ReadFields(s, d);
                if (!d.ContainsKey("Language")) s.Language = "ko";    // 언어 설정이 없던 이전 버전은 한국어였음
                s.KeepOldSystemColumns(d);
                if (s.Freeform) { s.Freeform = false; s.Dirty = true; }
                ReadStyles(s, d);
                ReadShortcuts(s, d);
                object list;
                foreach (Dictionary<string, object> a in Records(d, "Presets"))
                {
                    object data;
                    Preset p = new Preset();
                    p.Id = Get(a, "Id", p.Id); p.Name = Get(a, "Name", "");
                    if (a.TryGetValue("Data", out data) && data is Dictionary<string, object>)
                    {
                        p.Data = (Dictionary<string, object>)data;
                        s.Presets.Add(p);
                    }
                }
                ReadLists(s, d);
                if (d.TryGetValue("Alarms", out list) && list is IEnumerable)
                {
                    foreach (object o in (IEnumerable)list)
                    {
                        Dictionary<string, object> a = o as Dictionary<string, object>;
                        if (a == null) continue;
                        Alarm x = new Alarm();
                        x.Id = Get(a, "Id", x.Id); x.Hour = Get(a, "Hour", 0); x.Minute = Get(a, "Minute", 0);
                        x.Days = Get(a, "Days", 0); x.Label = Get(a, "Label", ""); x.Enabled = Get(a, "Enabled", false);
                        x.Due = Get(a, "Due", 0L);
                        s.Alarms.Add(x);
                    }
                }
            }
            catch (Exception) { /* 값이 이상하면 읽은 데까지만 사용 */ }
            return s;
        }

        // 목록 안의 항목들(JSON 객체)
        static IEnumerable<Dictionary<string, object>> Records(Dictionary<string, object> d, string key)
        {
            object list;
            if (!d.TryGetValue(key, out list) || !(list is IEnumerable) || list is string) yield break;
            foreach (object o in (IEnumerable)list)
            {
                Dictionary<string, object> a = o as Dictionary<string, object>;
                if (a != null) yield return a;
            }
        }

        static void ReadShortcuts(Settings s, Dictionary<string, object> d)
        {
            if (!d.ContainsKey("Shortcuts")) return;
            s.Shortcuts.Clear();
            foreach (Dictionary<string, object> a in Records(d, "Shortcuts"))
            {
                Shortcut x = new Shortcut();
                x.Id = Get(a, "Id", x.Id); x.Name = Get(a, "Name", ""); x.Target = Get(a, "Target", ""); x.Icon = Get(a, "Icon", ""); x.Label = Get(a, "Label", ""); x.LabelBack = Get(a, "LabelBack", ""); x.LabelFore = Get(a, "LabelFore", "");
                if (x.Target != "") s.Shortcuts.Add(x);
            }
        }

        // ---------- 프리셋 ----------
        // 지금 상태를 프리셋으로 담음. 알람, D-day, 체크리스트(모든 프리셋이 함께 씀)와 NotInPreset 값은 넣지 않음
        public Dictionary<string, object> Snapshot()
        {
            Dictionary<string, object> d = Write();
            foreach (string k in NotInPreset) d.Remove(k);
            d.Remove("DDays"); d.Remove("Checklist");
            return d;
        }

        public void ApplySnapshot(Dictionary<string, object> d)
        {
            // 프리셋에 담지 않는 값은 예전 프리셋에 들어 있어도 지금 값을 지킴
            Dictionary<string, object> keep = new Dictionary<string, object>();
            foreach (string k in NotInPreset) keep[k] = GetType().GetField(k).GetValue(this);
            // 예전 버전 프리셋에 없는 값(그 뒤에 생긴 설정)은 기본값으로. 지금 값이 남아 프리셋과 다르게 보이지 않게 함
            Settings fresh = new Settings();
            foreach (FieldInfo f in SimpleFields(GetType()))
                if (!d.ContainsKey(f.Name)) f.SetValue(this, f.GetValue(fresh));
            ReadFields(this, d);
            foreach (KeyValuePair<string, object> k in keep) GetType().GetField(k.Key).SetValue(this, k.Value);
            KeepOldSystemColumns(d);
            Freeform = false;       // 자유 배치로 저장한 예전 프리셋도 격자로 보임
            if (!d.ContainsKey("GridAreas")) GridAreas = "";     // 격자 이전 프리셋은 붙이기 값으로 다시 만듦
            if (d.ContainsKey("Styles"))
            {
                foreach (KeyValuePair<string, TextStyle> k in fresh.Styles)
                    foreach (FieldInfo f in SimpleFields(typeof(TextStyle))) f.SetValue(Styles[k.Key], f.GetValue(k.Value));
                ReadStyles(this, d);
            }
            ReadShortcuts(this, d);
            // D-day와 체크리스트는 프리셋과 상관없이 하나. 예전에 이 목록을 담아 둔 프리셋이어도 지금 목록을 지킴
        }

        // 이 글꼴(추가한 글꼴의 파일·폴더 위치)을 쓰는 프리셋 이름
        public List<string> PresetsUsingFont(string location)
        {
            List<string> names = new List<string>();
            if (location == null) return names;
            foreach (Preset p in Presets)
            {
                object o;
                Dictionary<string, object> styles = p.Data.TryGetValue("Styles", out o) ? o as Dictionary<string, object> : null;
                if (styles == null) continue;
                foreach (object v in styles.Values)
                {
                    Dictionary<string, object> st = v as Dictionary<string, object>;
                    string font = st != null ? Get(st, "Font", "") : "";
                    if (font != "" && FontFiles.LocationOf(font) == location) { names.Add(p.Name); break; }
                }
            }
            return names;
        }

        // 이전 버전은 세로 모드나 왼쪽·오른쪽 배치에서 시스템 사용량을 한 줄에 하나만 보였음. 보이던 모양을 지킴
        void KeepOldSystemColumns(Dictionary<string, object> d)
        {
            if (d.ContainsKey("SystemColumnsEverywhere")) return;
            SystemColumnsEverywhere = true;
            if (!Freeform && (Vertical || SystemDock == "Left" || SystemDock == "Right")) SystemColumns = 1;
        }

        // 상태 하나가 쓰는, 설정 폴더 안의 파일(바탕 사진, 바로가기 복사본, 아이콘)
        static IEnumerable<string> FilesOf(Dictionary<string, object> d)
        {
            yield return Get(d, "Photo", "");
            foreach (Dictionary<string, object> a in Records(d, "Shortcuts"))
            {
                yield return Get(a, "Target", "");
                yield return Get(a, "Icon", "");
            }
        }

        bool InUse(string relative)
        {
            List<Dictionary<string, object>> states = new List<Dictionary<string, object>>();
            states.Add(Write());
            foreach (Preset p in Presets) states.Add(p.Data);
            foreach (Dictionary<string, object> d in states)
                foreach (string f in FilesOf(d))
                    if (string.Equals(f, relative, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // 위젯이 만든 복사본만, 지금 상태와 어느 프리셋에서도 쓰지 않을 때 지움. 원본 파일은 건드리지 않음
        public void DeleteIfUnused(string relative)
        {
            if (string.IsNullOrEmpty(relative) || Path.IsPathRooted(relative) || relative.Contains(":") || relative.Contains("..")) return;
            if (!relative.StartsWith("shortcuts\\", StringComparison.OrdinalIgnoreCase) &&
                !relative.StartsWith("background", StringComparison.OrdinalIgnoreCase)) return;
            if (InUse(relative)) return;
            try { File.Delete(Path.Combine(Folder, relative)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // 버린 상태(지운 프리셋, 바꾸기 전 상태)가 쓰던 파일 정리
        public void DeleteUnusedFiles(Dictionary<string, object> old)
        {
            foreach (string f in new List<string>(FilesOf(old))) DeleteIfUnused(f);
        }

        static void ReadFields(object target, Dictionary<string, object> d)
        {
            foreach (FieldInfo f in SimpleFields(target.GetType()))
            {
                object v;
                if (!d.TryGetValue(f.Name, out v) || v == null) continue;
                try { f.SetValue(target, Convert.ChangeType(v, f.FieldType, CultureInfo.InvariantCulture)); }
                catch (Exception) { /* 잘못된 값은 기본값 사용 */ }
            }
        }

        static void ReadStyles(Settings s, Dictionary<string, object> d)
        {
            object o;
            Dictionary<string, object> saved = d.TryGetValue("Styles", out o) ? o as Dictionary<string, object> : null;
            if (saved != null)
            {
                foreach (KeyValuePair<string, TextStyle> k in s.Styles)
                {
                    Dictionary<string, object> values = saved.TryGetValue(k.Key, out o) ? o as Dictionary<string, object> : null;
                    if (values != null) ReadFields(k.Value, values);
                }
                return;
            }
            // 이전 버전: 시간에만 있던 글자 설정을 옮김
            TextStyle t = s.Styles["Time"];
            t.Font = Get(d, "ClockFont", t.Font); t.Weight = Get(d, "ClockWeight", t.Weight); t.Size = Get(d, "ClockSize", t.Size);
            t.OutlineColor = Get(d, "OutlineColor", t.OutlineColor); t.OutlineWidth = Get(d, "OutlineWidth", t.OutlineWidth);
            s.Styles["System"].Size = Get(d, "SystemSize", s.Styles["System"].Size);
            if (Get(d, "FontForAll", false)) foreach (TextStyle x in s.Styles.Values) x.Font = t.Font;
        }

        static Dictionary<string, object> WriteFields(object source)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            foreach (FieldInfo f in SimpleFields(source.GetType())) d[f.Name] = f.GetValue(source);
            return d;
        }

        // 저장할 단순 값(숫자, 문자, 켜기/끄기) 전부
        static IEnumerable<FieldInfo> SimpleFields(Type type)
        {
            foreach (FieldInfo f in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
                if (!f.IsInitOnly) yield return f;
        }

        static T Get<T>(Dictionary<string, object> d, string key, T fallback)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return fallback;
            try { return (T)Convert.ChangeType(v, typeof(T), CultureInfo.InvariantCulture); }
            catch (Exception) { return fallback; }
        }

        // 알람, 프리셋을 뺀 전부
        Dictionary<string, object> Write()
        {
            Dictionary<string, object> d = WriteFields(this);
            Dictionary<string, object> styles = new Dictionary<string, object>();
            foreach (KeyValuePair<string, TextStyle> k in Styles) styles[k.Key] = WriteFields(k.Value);
            d["Styles"] = styles;
            List<object> shortcuts = new List<object>();
            foreach (Shortcut c in Shortcuts)
            {
                Dictionary<string, object> x = new Dictionary<string, object>();
                x["Id"] = c.Id; x["Name"] = c.Name; x["Target"] = c.Target; x["Icon"] = c.Icon; x["Label"] = c.Label; x["LabelBack"] = c.LabelBack; x["LabelFore"] = c.LabelFore;
                shortcuts.Add(x);
            }
            d["Shortcuts"] = shortcuts;
            List<object> ddays = new List<object>();
            foreach (DDay x in DDays)
            {
                Dictionary<string, object> o = new Dictionary<string, object>();
                o["Id"] = x.Id; o["Name"] = x.Name; o["Date"] = x.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); o["Yearly"] = x.Yearly;
                ddays.Add(o);
            }
            List<object> checks = new List<object>();
            foreach (CheckItem x in Checklist)
            {
                Dictionary<string, object> o = new Dictionary<string, object>();
                o["Id"] = x.Id; o["Text"] = x.Text; o["Done"] = x.Done; o["Reset"] = x.Reset;
                o["DoneAt"] = x.Done ? x.DoneAt.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) : "";
                checks.Add(o);
            }
            d["DDays"] = ddays; d["Checklist"] = checks;
            return d;
        }

        // D-day와 체크리스트(settings.json에서만 읽음. 프리셋에는 담지 않음). 목록이 들어 있을 때만 바꿈
        static void ReadLists(Settings s, Dictionary<string, object> d)
        {
            if (d.ContainsKey("DDays"))
            {
                s.DDays.Clear();
                foreach (Dictionary<string, object> a in Records(d, "DDays"))
                {
                    DDay x = new DDay();
                    DateTime date;
                    x.Id = Get(a, "Id", x.Id); x.Name = Get(a, "Name", ""); x.Yearly = Get(a, "Yearly", false);
                    if (DateTime.TryParseExact(Get(a, "Date", ""), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date)) x.Date = date;
                    s.DDays.Add(x);
                }
            }
            if (d.ContainsKey("Checklist"))
            {
                s.Checklist.Clear();
                foreach (Dictionary<string, object> a in Records(d, "Checklist"))
                {
                    CheckItem x = new CheckItem();
                    x.Id = Get(a, "Id", x.Id); x.Text = Get(a, "Text", ""); x.Done = Get(a, "Done", false);
                    // 초기화 시각이 없던 이전 버전 항목은 매일 0시. 완료한 때를 모르면 지금으로 보아 바로 풀리지 않게 함
                    string reset = Get(a, "Reset", "00:00");
                    x.Reset = reset == "" ? "" : (CheckItem.NormalizeReset(reset) ?? "00:00");
                    DateTime at;
                    if (x.Done)
                    {
                        if (DateTime.TryParseExact(Get(a, "DoneAt", ""), "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out at)) x.DoneAt = at;
                        else { x.DoneAt = DateTime.Now; s.Dirty = true; }
                    }
                    s.Checklist.Add(x);
                }
            }
        }

        public void Save() { SaveTo(FilePath); }

        // 임시 파일에 쓴 뒤 한 번에 바꿔 끼움(이전 파일은 .bak으로 남김). 저장하다 꺼져도 설정 파일이 반만 쓰이지 않음.
        // 저장하지 못하면 Dirty를 그대로 두어 다음에 다시 시도
        internal void SaveTo(string path)
        {
            List<object> alarms = new List<object>();
            foreach (Alarm a in Alarms)
            {
                Dictionary<string, object> x = new Dictionary<string, object>();
                x["Id"] = a.Id; x["Hour"] = a.Hour; x["Minute"] = a.Minute; x["Days"] = a.Days;
                x["Label"] = a.Label; x["Enabled"] = a.Enabled; x["Due"] = a.Due;
                alarms.Add(x);
            }
            List<object> presets = new List<object>();
            foreach (Preset p in Presets)
            {
                Dictionary<string, object> x = new Dictionary<string, object>();
                x["Id"] = p.Id; x["Name"] = p.Name; x["Data"] = p.Data;
                presets.Add(x);
            }
            Dictionary<string, object> d = Write();
            d["Alarms"] = alarms; d["Presets"] = presets;
            string json;
            try { json = Json().Serialize(d); }
            catch (Exception) { return; }   // 저장할 수 없는 값이 있으면 지금 파일을 건드리지 않음
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temp = path + ".tmp";
                File.WriteAllText(temp, json);
                if (File.Exists(path))
                {
                    try { File.Replace(temp, path, path + ".bak"); }
                    catch (IOException)
                    {
                        // 바꿔 끼우기를 지원하지 않는 곳(일부 네트워크·FAT 드라이브)이면 덮어씀
                        File.Copy(temp, path, true);
                        File.Delete(temp);
                    }
                }
                else File.Move(temp, path);
                Dirty = false;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
