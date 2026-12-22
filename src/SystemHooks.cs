using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace ClockWidget
{
    // ---------- 전역 단축키 ----------
    // "Ctrl+Alt+C" 꼴로 저장. 다른 프로그램이 먼저 쓰고 있으면 등록에 실패함
    class Hotkeys
    {
        const int WM_HOTKEY = 0x0312, WM_TIMECHANGE = 0x001E;
        const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_WIN = 8, MOD_NOREPEAT = 0x4000;

        readonly Dictionary<int, Action> actions = new Dictionary<int, Action>();
        IntPtr handle;
        int nextId = 1;

        // 윈도우 시각이나 시간대가 바뀌었을 때(모든 최상위 창에 알려 옴)
        public Action TimeChanged;

        public void Attach(Window w)
        {
            handle = new WindowInteropHelper(w).Handle;
            HwndSource.FromHwnd(handle).AddHook(WndProc);
        }

        IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            Action a;
            if (msg == WM_HOTKEY && actions.TryGetValue(wParam.ToInt32(), out a)) { handled = true; a(); }
            else if (msg == WM_TIMECHANGE && TimeChanged != null) TimeChanged();
            return IntPtr.Zero;
        }

        // 모두 다시 등록하고, 등록하지 못한 단축키 글자를 돌려줌
        public List<string> Register(List<KeyValuePair<string, Action>> keys)
        {
            foreach (int id in actions.Keys) UnregisterHotKey(handle, id);
            actions.Clear();
            List<string> failed = new List<string>();
            if (handle == IntPtr.Zero) return failed;
            foreach (KeyValuePair<string, Action> k in keys)
            {
                uint mod, vk;
                if (!Parse(k.Key, out mod, out vk)) continue;
                int id = nextId++;
                if (RegisterHotKey(handle, id, mod | MOD_NOREPEAT, vk)) actions[id] = k.Value;
                else failed.Add(k.Key);
            }
            return failed;
        }

        public static bool Parse(string text, out uint mod, out uint vk)
        {
            mod = 0; vk = 0;
            if (string.IsNullOrEmpty(text)) return false;
            string[] parts = text.Split('+');
            for (int i = 0; i < parts.Length - 1; i++)
            {
                switch (parts[i].Trim())
                {
                    case "Ctrl": mod |= MOD_CONTROL; break;
                    case "Alt": mod |= MOD_ALT; break;
                    case "Shift": mod |= MOD_SHIFT; break;
                    case "Win": mod |= MOD_WIN; break;
                    default: return false;
                }
            }
            Key key;
            if (!Enum.TryParse(parts[parts.Length - 1].Trim(), out key) || key == Key.None) return false;
            vk = (uint)KeyInterop.VirtualKeyFromKey(key);
            return vk != 0;
        }

        // 설정 창의 입력 칸에서 누른 키를 단축키 글자로. 단축키로 쓸 수 없으면 null
        public static string FromKeys(ModifierKeys m, Key key)
        {
            if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt ||
                key == Key.LeftShift || key == Key.RightShift || key == Key.LWin || key == Key.RWin || key == Key.None) return null;
            bool function = key >= Key.F1 && key <= Key.F24;
            // 글자 키만 누르면 평소 입력을 가로채므로 Ctrl, Alt, Win 중 하나는 함께 눌러야 함
            if (!function && (m & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == 0) return null;
            StringBuilder s = new StringBuilder();
            if ((m & ModifierKeys.Control) != 0) s.Append("Ctrl+");
            if ((m & ModifierKeys.Alt) != 0) s.Append("Alt+");
            if ((m & ModifierKeys.Shift) != 0) s.Append("Shift+");
            if ((m & ModifierKeys.Windows) != 0) s.Append("Win+");
            s.Append(key.ToString());
            return s.ToString();
        }

        // 화면에 보일 글자 (D1 → 1)
        public static string Display(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string[] parts = text.Split('+');
            string last = parts[parts.Length - 1];
            if (last.Length == 2 && last[0] == 'D' && char.IsDigit(last[1])) last = last.Substring(1);
            else if (last.StartsWith("NumPad")) last = "Num " + last.Substring(6);
            parts[parts.Length - 1] = last;
            return string.Join(" + ", parts);
        }

        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    }

    // ---------- 전체 화면 프로그램 감지 ----------
    static class Fullscreen
    {
        const int GWL_STYLE = -16;
        const int WS_CAPTION = 0x00C00000, WS_THICKFRAME = 0x00040000;

        public static IntPtr Foreground { get { return GetForegroundWindow(); } }

        // 작업 표시줄, 바탕 화면처럼 전체 화면 판단에서 빼는 창
        public static bool IsShell(IntPtr h)
        {
            if (h == IntPtr.Zero) return true;
            string c = ClassOf(h);
            return c == "Progman" || c == "WorkerW" || IsTaskbar(c);
        }

        // 트레이 아이콘을 누르면 잠깐 앞으로 오는 작업 표시줄 창
        public static bool IsTaskbar(IntPtr h) { return h != IntPtr.Zero && IsTaskbar(ClassOf(h)); }

        static bool IsTaskbar(string c)
        {
            return c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd" || c == "NotifyIconOverflowWindow" ||
                   c == "TopLevelWindowForOverflowXamlIsland";
        }

        static string ClassOf(IntPtr h)
        {
            StringBuilder cls = new StringBuilder(64);
            GetClassName(h, cls, cls.Capacity);
            return cls.ToString();
        }

        // 위젯이 있는 모니터를 앞쪽 창이 꽉 채우고 있으면 그 창, 아니면 IntPtr.Zero
        public static IntPtr Covering(IntPtr own)
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == own || IsShell(fg)) return IntPtr.Zero;
            IntPtr monitor = MonitorFromWindow(fg, 2);
            if (monitor != MonitorFromWindow(own, 2)) return IntPtr.Zero;
            MONITORINFO mi = new MONITORINFO();
            mi.Size = Marshal.SizeOf(typeof(MONITORINFO));
            RECT r;
            if (!GetMonitorInfo(monitor, ref mi) || !GetWindowRect(fg, out r)) return IntPtr.Zero;
            bool full = IsFullscreen(r.Left, r.Top, r.Right, r.Bottom, mi.Monitor.Left, mi.Monitor.Top, mi.Monitor.Right, mi.Monitor.Bottom,
                                     GetWindowLong(fg, GWL_STYLE), IsZoomed(fg));
            return full ? fg : IntPtr.Zero;
        }

        public static bool Covers(IntPtr own) { return Covering(own) != IntPtr.Zero; }

        // 창 자리와 모양만으로 판단(시험할 수 있게 따로 둠).
        // 제목 표시줄이나 크기 조절 테두리가 있는 창은 최대화하면 보이지 않는 테두리만큼 모니터보다 커서
        // (작업 표시줄 자동 숨기기, 작업 표시줄 없는 모니터) 전체 화면처럼 보이므로 뺌.
        // 테두리 없는 창(보더리스 전체 화면, 전체 화면 게임)은 최대화 상태여도 모니터를 덮으면 전체 화면
        public static bool IsFullscreen(int left, int top, int right, int bottom,
                                        int monLeft, int monTop, int monRight, int monBottom, int style, bool zoomed)
        {
            if ((style & WS_CAPTION) == WS_CAPTION || (style & WS_THICKFRAME) != 0) return false;
            // 최대화한 창이 모니터보다 크면 테두리가 바깥에 숨은 보통 창
            if (zoomed && (left < monLeft || top < monTop || right > monRight || bottom > monBottom)) return false;
            return left <= monLeft && top <= monTop && right >= monRight && bottom >= monBottom;
        }

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder name, int max);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    }

    // ---------- 새 버전 알림 ----------
    // GitHub의 최신 릴리스를 확인. 보내는 정보는 일반 이름("ClockWidget")뿐
    class Updater
    {
        public const string Repo = "zzckckck3/clock-widget-for-gamers";
        public const string Page = "https://github.com/" + Repo + "/releases/latest";

        public string NewVersion = "";      // 확인한 새 버전("2.3.0"), 없으면 ""
        public DateTime NextCheck = DateTime.Now.AddSeconds(20);
        bool checking;

        public static Version Current { get { return Assembly.GetExecutingAssembly().GetName().Version; } }

        public static string Short(Version v) { return v.Major + "." + v.Minor + "." + Math.Max(0, v.Build); }

        // report(새 버전 또는 "", 실패하면 null)는 화면 스레드에서 불림
        public void Check(Dispatcher d, Action<string> report)
        {
            if (checking) return;
            checking = true;
            NextCheck = DateTime.Now.AddHours(12);
            ThreadPool.QueueUserWorkItem(delegate
            {
                string found = null;
                try
                {
                    ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
                    using (WebClient w = new WebClient())
                    {
                        w.Encoding = Encoding.UTF8;
                        w.Headers[HttpRequestHeader.UserAgent] = "ClockWidget";
                        w.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                        Dictionary<string, object> r = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(
                            w.DownloadString("https://api.github.com/repos/" + Repo + "/releases/latest"));
                        string tag = Convert.ToString(r["tag_name"], CultureInfo.InvariantCulture).TrimStart('v', 'V');
                        Version v;
                        found = Version.TryParse(tag, out v) && Normalize(v) > Normalize(Current) ? Short(v) : "";
                    }
                }
                catch (Exception) { found = null; }
                d.BeginInvoke(new Action(delegate
                {
                    checking = false;
                    if (found != null) NewVersion = found;
                    report(found);
                }));
            });
        }

        static Version Normalize(Version v) { return new Version(v.Major, v.Minor, Math.Max(0, v.Build)); }
    }
}
