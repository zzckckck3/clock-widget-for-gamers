using System;
using System.IO;
using System.Reflection;
using Microsoft.Win32;

namespace ClockWidget
{
    static class AutoStart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "ClockWidget";

        static string Command { get { return "\"" + Assembly.GetExecutingAssembly().Location + "\""; } }

        public static bool Enabled
        {
            get
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                    return k != null && k.GetValue(ValueName) != null;
            }
            set
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue(ValueName, Command);
                    else k.DeleteValue(ValueName, false);
                }
            }
        }

        public static void Refresh()
        {
            try
            {
                // 이전 PowerShell 버전의 시작 프로그램 바로가기를 새 방식으로 교체
                string old = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "ClockWidget.lnk");
                if (File.Exists(old)) { Enabled = true; File.Delete(old); }
                // 실행 파일을 옮겼으면 경로 갱신
                else if (Enabled) Enabled = true;
            }
            catch (Exception) { }
        }
    }
}
