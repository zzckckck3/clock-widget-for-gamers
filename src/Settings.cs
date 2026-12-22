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
    }

    // 저장해 둔 위젯 상태 하나. Data는 settings.json과 같은 꼴(알람, 언어 제외)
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
        public string ShortcutDock = "Bottom";
        public double ShortcutSize = 36;
        public int ShortcutColumns = 6, ShortcutColumnsVertical = 2;

        // 글자 종류와 설정 창에 보이는 이름
        public static readonly string[][] TextKinds =
        {
            new string[] { "Time", "시간" }, new string[] { "Date", "날짜" }, new string[] { "Day", "요일" },
            new string[] { "Alarm", "다음 알람" }, new string[] { "Watch", "스톱워치" },
            new string[] { "System", "시스템 사용량" }, new string[] { "Shortcut", "바로가기 이름" }
        };
        public readonly Dictionary<string, TextStyle> Styles = new Dictionary<string, TextStyle>
        {
            { "Time", new TextStyle(56, "Light") }, { "Date", new TextStyle(16, "Normal") }, { "Day", new TextStyle(16, "Normal") },
            { "Alarm", new TextStyle(13, "Normal") }, { "Watch", new TextStyle(34, "Light") },
            { "System", new TextStyle(12, "Normal") }, { "Shortcut", new TextStyle(11, "Normal") }
        };
        public string DateFormat = "Korean", DayFormat = "Full";
        public string DayPlace = "Right";       // 날짜를 기준으로 한 요일 자리
        public string DatePlace = "Below";      // 시간을 기준으로 한 날짜 자리
        public string AlignX = "Center", AlignY = "Center";     // 위젯 안에서 시계가 놓이는 자리
        public double OffsetX = 0, OffsetY = 0;
        public double MinWidth = 0, MinHeight = 0;              // 0이면 내용에 맞춤
        public bool Freeform;                                   // 자유 배치
        public string Layout = "";                              // 자유 배치에서 블록 자리 ("Time:10,20;Date:12,90")

        public bool ShowTime = true, ShowDate = true, ShowYear = true, ShowWeekday = true, ShowAmPm = true, ShowAlarm = true;
        public bool ShowBack = true, ShowPhoto = true, ShowBorder = true, ShowOutline = true;
        public bool Snap = true, Locked = false, WheelZoom = true, ResizeHandle = true;

        public bool ShowSystem = true, SysCpu = true, SysRam = true, SysGpu = true, SysGpuTemp = true, SysPcTemp = true, SysBars = true;
        public string SystemDock = "Bottom";
        public string BarColor = "";            // 비어 있으면 시스템 사용량 글자 색을 따름
        public int SystemColumns = 3;

        public readonly List<Alarm> Alarms = new List<Alarm>();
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

        public static Settings Load()
        {
            Settings s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                Dictionary<string, object> d =
                    new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(FilePath));
                ReadFields(s, d);
                if (!d.ContainsKey("Language")) s.Language = "ko";    // 언어 설정이 없던 이전 버전은 한국어였음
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
            catch (Exception) { /* 설정 파일이 손상되었으면 읽은 데까지만 사용 */ }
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
                x.Id = Get(a, "Id", x.Id); x.Name = Get(a, "Name", ""); x.Target = Get(a, "Target", ""); x.Icon = Get(a, "Icon", "");
                if (x.Target != "") s.Shortcuts.Add(x);
            }
        }

        // ---------- 프리셋 ----------
        // 지금 상태를 프리셋으로 담음. 알람과 언어는 넣지 않음
        public Dictionary<string, object> Snapshot()
        {
            Dictionary<string, object> d = Write();
            d.Remove("Language");
            return d;
        }

        public void ApplySnapshot(Dictionary<string, object> d)
        {
            string language = Language;
            ReadFields(this, d);
            Language = language;
            if (d.ContainsKey("Styles")) ReadStyles(this, d);
            ReadShortcuts(this, d);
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
                x["Id"] = c.Id; x["Name"] = c.Name; x["Target"] = c.Target; x["Icon"] = c.Icon;
                shortcuts.Add(x);
            }
            d["Shortcuts"] = shortcuts;
            return d;
        }

        public void Save()
        {
            Dirty = false;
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
            try
            {
                Directory.CreateDirectory(Folder);
                string temp = FilePath + ".tmp";
                File.WriteAllText(temp, new JavaScriptSerializer().Serialize(d));
                File.Copy(temp, FilePath, true);
                File.Delete(temp);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
