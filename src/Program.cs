using System;
using System.IO;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;

[assembly: AssemblyTitle("Clock Widget for Gamers")]
[assembly: AssemblyProduct("Clock Widget for Gamers")]
[assembly: AssemblyVersion("2.2.0.0")]
[assembly: AssemblyFileVersion("2.2.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.6.2", FrameworkDisplayName = ".NET Framework 4.6.2")]

namespace ClockWidget
{
    static class Program
    {
        const string AppTitle = "게이머용 시계 위젯";
        const string ShowEventName = @"Local\ClockWidget_Show";

        [STAThread]
        static void Main()
        {
            bool owned;
            using (Mutex mutex = new Mutex(false, @"Local\ClockWidget_SingleInstance"))
            {
                try { owned = mutex.WaitOne(0); }
                catch (AbandonedMutexException) { owned = true; }
                if (!owned) { NotifyRunningInstance(); return; }

                try { Run(); }
                catch (Exception ex) { ShowError(ex); }
                finally { mutex.ReleaseMutex(); }
            }
        }

        static void Run()
        {
            System.Windows.Forms.Application.EnableVisualStyles();
            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            app.DispatcherUnhandledException += delegate(object s, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
            {
                e.Handled = true;
                ShowError(e.Exception);
            };

            using (EventWaitHandle showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName))
            using (ClockController clock = new ClockController(app))
            {
                // 이미 실행 중일 때 다시 실행하면 숨겨 둔 시계를 보여 줌
                RegisteredWaitHandle wait = ThreadPool.RegisterWaitForSingleObject(showEvent,
                    delegate { app.Dispatcher.BeginInvoke(new Action(clock.ShowClock)); }, null, -1, false);
                app.Run();
                wait.Unregister(null);
            }
        }

        static void NotifyRunningInstance()
        {
            EventWaitHandle showEvent;
            if (EventWaitHandle.TryOpenExisting(ShowEventName, out showEvent))
            {
                showEvent.Set();
                showEvent.Dispose();
                return;
            }
            MessageBox.Show(L.T("이전 버전(PowerShell) 시계가 실행 중입니다.\n시계를 우클릭해 종료한 뒤 다시 실행해 주세요."), L.T(AppTitle));
        }

        public static void ShowError(Exception ex)
        {
            MessageBox.Show(L.T("게이머용 시계 위젯에 오류가 발생했습니다.\n\n") + ex, L.T(AppTitle), MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        public static void ShowMessage(string text)
        {
            MessageBox.Show(text, L.T(AppTitle));
        }

        public static Stream Resource(string name)
        {
            return Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        }

        public static Window LoadWindow(string name)
        {
            using (Stream s = Resource(name))
            {
                Window w = (Window)XamlReader.Load(s);
                L.Localize(w);
                return w;
            }
        }

        public static Brush MakeBrush(string hex)
        {
            SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }
    }
}
