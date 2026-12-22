using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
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
                if (Days == 0) return "한 번";
                if (Days == 127) return "매일";
                if (Days == 62) return "평일";
                if (Days == 65) return "주말";
                List<string> names = new List<string>();
                foreach (int d in Settings.WeekOrder) if ((Days & (1 << d)) != 0) names.Add(Settings.DayNames[d]);
                return string.Join("·", names.ToArray());
            }
        }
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
        public readonly List<Alarm> Alarms = new List<Alarm>();
        public bool Dirty;

        public string FormatTime(DateTime t, bool seconds)
        {
            string tail = seconds ? ":ss" : "";
            if (Use24) return t.ToString("HH:mm" + tail, CultureInfo.InvariantCulture);
            return AmPm(t) + " " + t.ToString("h:mm" + tail, CultureInfo.InvariantCulture);
        }

        public static string AmPm(DateTime t) { return t.Hour < 12 ? "오전" : "오후"; }

        public static Settings Load()
        {
            Settings s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                Dictionary<string, object> d =
                    new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(FilePath));
                s.Left = Get(d, "Left", s.Left); s.Top = Get(d, "Top", s.Top); s.Scale = Get(d, "Scale", s.Scale);
                s.AnchorX = Get(d, "AnchorX", s.AnchorX); s.AnchorY = Get(d, "AnchorY", s.AnchorY);
                s.Topmost = Get(d, "Topmost", s.Topmost); s.Use24 = Get(d, "Use24", s.Use24);
                s.Seconds = Get(d, "Seconds", s.Seconds); s.ShowStopwatch = Get(d, "ShowStopwatch", s.ShowStopwatch);
                s.TextColor = Get(d, "TextColor", s.TextColor); s.BackColor = Get(d, "BackColor", s.BackColor);
                s.Transparency = Get(d, "Transparency", s.Transparency);
                s.Photo = Get(d, "Photo", s.Photo); s.PhotoTint = Get(d, "PhotoTint", s.PhotoTint);
                object list;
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

        static T Get<T>(Dictionary<string, object> d, string key, T fallback)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return fallback;
            try { return (T)Convert.ChangeType(v, typeof(T), CultureInfo.InvariantCulture); }
            catch (Exception) { return fallback; }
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
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["Left"] = Left; d["Top"] = Top; d["Scale"] = Scale; d["AnchorX"] = AnchorX; d["AnchorY"] = AnchorY;
            d["Topmost"] = Topmost; d["Use24"] = Use24; d["Seconds"] = Seconds; d["ShowStopwatch"] = ShowStopwatch;
            d["TextColor"] = TextColor; d["BackColor"] = BackColor; d["Transparency"] = Transparency;
            d["Photo"] = Photo; d["PhotoTint"] = PhotoTint; d["Alarms"] = alarms;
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
