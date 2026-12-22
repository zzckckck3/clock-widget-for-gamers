using System;

namespace ClockWidget
{
    // 설정 창의 켜기/끄기 항목 하나
    class Toggle
    {
        public readonly string Group, Text;
        public readonly Func<bool> Get;
        public readonly Action<bool> Set;

        public Toggle(string group, string text, Func<bool> get, Action<bool> set)
        {
            Group = group; Text = text; Get = get; Set = set;
        }
    }
}
