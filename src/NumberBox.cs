using System;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Controls;
using System.Windows.Input;

namespace ClockWidget
{
    // 슬라이더 옆 칸에 숫자를 직접 적게 함. Enter나 다른 곳을 누르면 적용, Esc는 취소
    static class NumberBox
    {
        // zero: 숫자 대신 이 글자(예: "자동")를 적거나 비우면 0으로 봄. 없으면 null
        public static void Hook(TextBox box, Slider slider, string zero, Action refresh)
        {
            box.ToolTip = string.Format(L.T("{0} ~ {1} 사이 숫자를 적고 Enter"), slider.Minimum, slider.Maximum);
            box.GotKeyboardFocus += delegate { box.Dispatcher.BeginInvoke(new Action(box.SelectAll)); };
            box.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { e.Handled = true; box.Tag = "cancel"; Keyboard.ClearFocus(); }
                else if (e.Key == Key.Return) { e.Handled = true; Keyboard.ClearFocus(); }
            };
            box.LostKeyboardFocus += delegate
            {
                bool cancel = (box.Tag as string) == "cancel";
                box.Tag = null;
                if (!cancel)
                {
                    string text = box.Text.Trim();
                    Match m = Regex.Match(text, @"-?\d+(?:[.,]\d+)?");
                    double v;
                    if (m.Success && double.TryParse(m.Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                        slider.Value = Math.Max(slider.Minimum, Math.Min(slider.Maximum, v));
                    else if (zero != null && (text == "" || text == zero || text == "자동" || text.ToLowerInvariant() == "auto"))
                        slider.Value = 0;
                }
                refresh();      // 받아들인 값(반올림, 범위)으로 칸을 다시 씀
            };
        }

        // 입력 중인 칸은 덮어쓰지 않음
        public static void Show(TextBox box, string text)
        {
            if (!box.IsKeyboardFocused) box.Text = text;
        }
    }
}
