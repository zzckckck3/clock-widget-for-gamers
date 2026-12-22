using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace ClockWidget
{
    class WeatherNow
    {
        public double Temp, Max, Min;
        public int Code, Rain;
        public bool Day;
        public DateTime Fetched;
    }

    class Place
    {
        public string Name;
        public double Lat, Lon;
        public override string ToString() { return Name; }
    }

    // Open-Meteo(키가 필요 없는 무료 날씨 서비스)에서 읽음
    static class WeatherService
    {
        // 한국어 이름으로는 잘 찾지 못하므로 자주 쓰는 지역은 영어 이름으로 바꿔 찾음
        static readonly Dictionary<string, string> KoreanCities = new Dictionary<string, string>
        {
            { "서울", "Seoul" }, { "부산", "Busan" }, { "인천", "Incheon" }, { "대구", "Daegu" }, { "대전", "Daejeon" },
            { "광주", "Gwangju" }, { "울산", "Ulsan" }, { "세종", "Sejong" }, { "수원", "Suwon" }, { "성남", "Seongnam" },
            { "고양", "Goyang" }, { "용인", "Yongin" }, { "창원", "Changwon" }, { "청주", "Cheongju" }, { "전주", "Jeonju" },
            { "천안", "Cheonan" }, { "포항", "Pohang" }, { "제주", "Jeju City" }, { "서귀포", "Seogwipo" }, { "춘천", "Chuncheon" },
            { "강릉", "Gangneung" }, { "원주", "Wonju" }, { "여수", "Yeosu" }, { "목포", "Mokpo" }, { "김해", "Gimhae" },
            { "안산", "Ansan" }, { "안양", "Anyang" }, { "부천", "Bucheon" }, { "화성", "Hwaseong" }, { "평택", "Pyeongtaek" },
            { "파주", "Paju" }, { "김포", "Gimpo" }, { "남양주", "Namyangju" }, { "의정부", "Uijeongbu" }, { "구미", "Gumi" },
            { "경주", "Gyeongju" }, { "진주", "Jinju" }, { "순천", "Suncheon" }, { "속초", "Sokcho" }, { "도쿄", "Tokyo" },
            { "오사카", "Osaka" }, { "뉴욕", "New York" }, { "런던", "London" }, { "파리", "Paris" }
        };

        static string Get(string url)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;     // TLS 1.2
            using (WebClient w = new WebClient())
            {
                w.Encoding = Encoding.UTF8;
                w.Headers[HttpRequestHeader.UserAgent] = "ClockWidget";
                return w.DownloadString(url);
            }
        }

        static Dictionary<string, object> Json(string url)
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            return js.Deserialize<Dictionary<string, object>>(Get(url));
        }

        static double Num(object o) { return Convert.ToDouble(o, CultureInfo.InvariantCulture); }

        static object First(object o)
        {
            IList list = o as IList;
            return list != null && list.Count > 0 ? list[0] : null;
        }

        public static List<Place> Search(string text)
        {
            string q = text.Trim(), english;
            if (KoreanCities.TryGetValue(q.TrimEnd('시'), out english)) q = english;
            string url = "https://geocoding-api.open-meteo.com/v1/search?count=8&format=json&language=" + (L.English ? "en" : "ko")
                + "&name=" + Uri.EscapeDataString(q);
            List<Place> found = new List<Place>();
            object results;
            if (!Json(url).TryGetValue("results", out results) || !(results is IList)) return found;
            foreach (object o in (IList)results)
            {
                Dictionary<string, object> r = o as Dictionary<string, object>;
                if (r == null) continue;
                List<string> parts = new List<string>();
                foreach (string k in new string[] { "name", "admin1", "country" })
                {
                    object v;
                    if (r.TryGetValue(k, out v) && v != null && v.ToString() != "" && !parts.Contains(v.ToString())) parts.Add(v.ToString());
                }
                Place p = new Place();
                p.Name = string.Join(", ", parts.ToArray());
                p.Lat = Num(r["latitude"]);
                p.Lon = Num(r["longitude"]);
                found.Add(p);
            }
            return found;
        }

        public static WeatherNow Fetch(double lat, double lon)
        {
            string url = string.Format(CultureInfo.InvariantCulture,
                "https://api.open-meteo.com/v1/forecast?latitude={0:0.####}&longitude={1:0.####}&current=temperature_2m,weather_code,is_day" +
                "&daily=temperature_2m_max,temperature_2m_min,precipitation_probability_max&timezone=auto&forecast_days=1", lat, lon);
            Dictionary<string, object> d = Json(url);
            Dictionary<string, object> cur = (Dictionary<string, object>)d["current"], day = (Dictionary<string, object>)d["daily"];
            WeatherNow w = new WeatherNow();
            w.Temp = Num(cur["temperature_2m"]);
            w.Code = (int)Num(cur["weather_code"]);
            w.Day = Num(cur["is_day"]) != 0;
            w.Max = Num(First(day["temperature_2m_max"]));
            w.Min = Num(First(day["temperature_2m_min"]));
            object rain = First(day["precipitation_probability_max"]);
            w.Rain = rain == null ? -1 : (int)Num(rain);
            w.Fetched = DateTime.Now;
            return w;
        }

        // WMO 날씨 코드 → 기호, 이름
        public static string[] Describe(int code, bool day)
        {
            if (code == 0) return new string[] { day ? "☀" : "☾", "맑음" };
            if (code <= 2) return new string[] { day ? "⛅" : "☾", "구름 조금" };
            if (code == 3) return new string[] { "☁", "흐림" };
            if (code == 45 || code == 48) return new string[] { "≋", "안개" };
            if (code >= 51 && code <= 57) return new string[] { "☂", "이슬비" };
            if (code >= 61 && code <= 67) return new string[] { "☂", "비" };
            if (code >= 71 && code <= 77) return new string[] { "❄", "눈" };
            if (code >= 80 && code <= 82) return new string[] { "☂", "소나기" };
            if (code == 85 || code == 86) return new string[] { "❄", "눈" };
            if (code >= 95) return new string[] { "⚡", "뇌우" };
            return new string[] { "☁", "흐림" };
        }
    }

    // 위젯 안의 날씨 칸. 20분마다 새로 읽음
    class WeatherView
    {
        const int RefreshMinutes = 20, RetryMinutes = 5;

        readonly Settings cfg;
        readonly Action openSettings;
        public readonly StackPanel Root = new StackPanel();
        WeatherNow last;
        string lastKey = "";
        bool failed, loading;
        DateTime nextFetch = DateTime.MinValue;

        public WeatherView(Settings cfg, Action openSettings) { this.cfg = cfg; this.openSettings = openSettings; }

        string Key { get { return cfg.WeatherLat.ToString(CultureInfo.InvariantCulture) + "," + cfg.WeatherLon.ToString(CultureInfo.InvariantCulture); } }

        bool HasPlace { get { return cfg.WeatherPlace != ""; } }

        // 지역을 바꿨을 때 바로 다시 읽음
        public void Refresh()
        {
            nextFetch = DateTime.MinValue;
            Tick(DateTime.Now, true);
        }

        public void Tick(DateTime now, bool visible)
        {
            if (!cfg.ShowWeather || !visible || !HasPlace || loading || now < nextFetch) return;
            loading = true;
            double lat = cfg.WeatherLat, lon = cfg.WeatherLon;
            string key = Key;
            Dispatcher d = Root.Dispatcher;
            ThreadPool.QueueUserWorkItem(delegate
            {
                WeatherNow w = null;
                try { w = WeatherService.Fetch(lat, lon); }
                catch (Exception) { }
                d.BeginInvoke(new Action(delegate
                {
                    loading = false;
                    failed = w == null;
                    if (w != null) { last = w; lastKey = key; }
                    nextFetch = DateTime.Now.AddMinutes(w == null ? RetryMinutes : RefreshMinutes);
                    Render();
                }));
            });
        }

        public void Render()
        {
            Root.Children.Clear();
            Root.Visibility = cfg.ShowWeather ? Visibility.Visible : Visibility.Collapsed;
            if (!cfg.ShowWeather) return;
            TextStyle style = cfg.Styles["Weather"];
            Root.RenderTransform = new TranslateTransform(style.OffsetX, style.OffsetY);
            if (!HasPlace)
            {
                Root.Children.Add(Blocks.Clickable(Blocks.Text(cfg, "Weather", L.T("날씨: 지역 정하기..."), 0.9), openSettings, 0));
                return;
            }
            WeatherNow w = lastKey == Key ? last : null;
            if (w == null)
            {
                OutlinedText t = Blocks.Text(cfg, "Weather", failed ? L.T("날씨를 불러오지 못했습니다") : L.T("날씨 불러오는 중…"), 0.85);
                t.Opacity = 0.7;
                Root.Children.Add(t);
                return;
            }
            string[] desc = WeatherService.Describe(w.Code, w.Day);
            StackPanel top = new StackPanel();
            top.Orientation = Orientation.Horizontal;
            OutlinedText icon = Blocks.Text(cfg, "Weather", desc[0], 1.6);
            icon.VerticalAlignment = VerticalAlignment.Center;
            icon.Margin = new Thickness(0, 0, style.Size * 0.4, 0);
            OutlinedText temp = Blocks.Text(cfg, "Weather", Math.Round(w.Temp).ToString("0") + "°", 1.6);
            temp.VerticalAlignment = VerticalAlignment.Center;
            OutlinedText name = Blocks.Text(cfg, "Weather", L.T(desc[1]), 0.95);
            name.VerticalAlignment = VerticalAlignment.Center;
            name.Margin = new Thickness(style.Size * 0.5, 0, 0, 0);
            top.Children.Add(icon);
            top.Children.Add(temp);
            top.Children.Add(name);
            Root.Children.Add(top);

            string detail = string.Format(L.T("최고 {0}° / 최저 {1}°"), Math.Round(w.Max), Math.Round(w.Min));
            if (w.Rain >= 0) detail += string.Format(L.T(" · 강수 {0}%"), w.Rain);
            OutlinedText line = Blocks.Text(cfg, "Weather", detail, 0.8);
            line.Opacity = 0.85;
            line.HorizontalAlignment = HorizontalAlignment.Left;
            Root.Children.Add(line);
            string place = cfg.WeatherPlace.Split(',')[0];
            OutlinedText where = Blocks.Text(cfg, "Weather", place, 0.75);
            where.Opacity = 0.65;
            where.HorizontalAlignment = HorizontalAlignment.Left;
            Root.Children.Add(where);
            Root.ToolTip = cfg.WeatherPlace + "\n" + L.T("업데이트: ") + w.Fetched.ToString("HH:mm") + "\nOpen-Meteo.com";
        }
    }
}
