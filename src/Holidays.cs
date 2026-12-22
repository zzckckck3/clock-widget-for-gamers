using System;
using System.Collections.Generic;
using System.Globalization;

namespace ClockWidget
{
    // 한국 공휴일과 대체공휴일. 선거일, 임시공휴일은 미리 알 수 없어 넣지 않음
    static class Holidays
    {
        static readonly KoreanLunisolarCalendar Lunar = new KoreanLunisolarCalendar();
        static readonly Dictionary<int, Dictionary<DateTime, string>> cache = new Dictionary<int, Dictionary<DateTime, string>>();

        public static string NameOf(DateTime day)
        {
            string name;
            return Of(day.Year).TryGetValue(day.Date, out name) ? name : null;
        }

        static Dictionary<DateTime, string> Of(int year)
        {
            Dictionary<DateTime, string> d;
            if (cache.TryGetValue(year, out d)) return d;
            d = new Dictionary<DateTime, string>();
            try { Build(year, d); }
            catch (ArgumentOutOfRangeException) { /* 음력 계산 범위(918~2050년) 밖 */ }
            cache[year] = d;
            return d;
        }

        static void Build(int year, Dictionary<DateTime, string> d)
        {
            // 양력 공휴일
            Add(d, new DateTime(year, 1, 1), "신정");
            Add(d, new DateTime(year, 3, 1), "삼일절");
            Add(d, new DateTime(year, 5, 5), "어린이날");
            Add(d, new DateTime(year, 6, 6), "현충일");
            Add(d, new DateTime(year, 8, 15), "광복절");
            Add(d, new DateTime(year, 10, 3), "개천절");
            Add(d, new DateTime(year, 10, 9), "한글날");
            Add(d, new DateTime(year, 12, 25), "성탄절");

            // 음력 공휴일. 설날 연휴는 앞날이 지난해 12월 31일일 수 있으므로 다음 해 설날도 봄
            List<DateTime> seollal = new List<DateTime>(), chuseok = new List<DateTime>();
            foreach (int y in new int[] { year, year + 1 })
            {
                DateTime s = FromLunar(y, 1, 1);
                foreach (DateTime x in new DateTime[] { s.AddDays(-1), s, s.AddDays(1) })
                    if (x.Year == year) { Add(d, x, "설날"); seollal.Add(x); }
            }
            DateTime c = FromLunar(year, 8, 15);
            foreach (DateTime x in new DateTime[] { c.AddDays(-1), c, c.AddDays(1) }) { Add(d, x, "추석"); chuseok.Add(x); }
            DateTime buddha = FromLunar(year, 4, 8);
            Add(d, buddha, "부처님오신날");

            // 대체공휴일 (2014년부터, 국경일은 2021년부터, 부처님오신날과 성탄절은 2023년부터)
            if (year < 2014) return;
            Dictionary<DateTime, string> original = new Dictionary<DateTime, string>(d);
            // 설날, 추석: 일요일이나 다른 공휴일과 겹치면 연휴 다음 첫 평일
            foreach (List<DateTime> days in new List<DateTime>[] { seollal, chuseok })
            {
                if (days.Count == 0) continue;
                int overlaps = 0;
                foreach (DateTime x in days)
                    if (x.DayOfWeek == DayOfWeek.Sunday || original[x] != (days == seollal ? "설날" : "추석")) overlaps++;
                for (int i = 0; i < overlaps; i++) Substitute(d, days[days.Count - 1], false);
            }
            // 어린이날: 토요일, 일요일, 다른 공휴일과 겹치면
            DateTime kids = new DateTime(year, 5, 5);
            if (Weekend(kids) || original[kids] != "어린이날") Substitute(d, kids, true);
            // 국경일, 부처님오신날, 성탄절: 토요일, 일요일이면
            List<DateTime> weekendRule = new List<DateTime>();
            if (year >= 2021)
                foreach (int[] md in new int[][] { new int[] { 3, 1 }, new int[] { 8, 15 }, new int[] { 10, 3 }, new int[] { 10, 9 } })
                    weekendRule.Add(new DateTime(year, md[0], md[1]));
            if (year >= 2023) { weekendRule.Add(buddha); weekendRule.Add(new DateTime(year, 12, 25)); }
            foreach (DateTime x in weekendRule) if (Weekend(x)) Substitute(d, x, true);
        }

        static bool Weekend(DateTime x) { return x.DayOfWeek == DayOfWeek.Saturday || x.DayOfWeek == DayOfWeek.Sunday; }

        // after 다음의 첫 '쉬지 않는 날'을 대체공휴일로. saturday가 false면 토요일도 쉬는 날이 아닌 것으로 봄(설날, 추석)
        static void Substitute(Dictionary<DateTime, string> d, DateTime after, bool saturday)
        {
            DateTime x = after.AddDays(1);
            while (d.ContainsKey(x) || x.DayOfWeek == DayOfWeek.Sunday || (saturday && x.DayOfWeek == DayOfWeek.Saturday)) x = x.AddDays(1);
            d[x] = "대체공휴일";
        }

        static void Add(Dictionary<DateTime, string> d, DateTime day, string name)
        {
            string old;
            d[day] = d.TryGetValue(day, out old) ? old + " · " + name : name;
        }

        // 음력 날짜를 양력으로. 윤달이 있는 해는 윤달 뒤의 달 번호가 하나씩 밀림
        static DateTime FromLunar(int year, int month, int day)
        {
            int leap = Lunar.GetLeapMonth(year);
            int index = leap > 0 && month >= leap ? month + 1 : month;
            return Lunar.ToDateTime(year, index, day, 0, 0, 0, 0);
        }
    }
}
