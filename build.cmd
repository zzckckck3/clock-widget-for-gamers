@echo off
rem Builds ClockWidget.exe with the C# compiler that ships with Windows 10/11.
setlocal
cd /d "%~dp0"
set "NET=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%NET%\csc.exe" set "NET=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
"%NET%\csc.exe" /nologo /codepage:65001 /optimize+ /target:winexe /out:ClockWidget.exe ^
 /win32icon:src\app.ico /win32manifest:src\app.manifest ^
 /resource:src\app.ico,app.ico /resource:src\Clock.xaml,Clock.xaml /resource:src\Alarm.xaml,Alarm.xaml ^
 /resource:src\Ring.xaml,Ring.xaml /resource:src\Style.xaml,Style.xaml /resource:src\Shortcuts.xaml,Shortcuts.xaml /resource:src\Presets.xaml,Presets.xaml ^
 /r:"%NET%\WPF\PresentationFramework.dll" /r:"%NET%\WPF\PresentationCore.dll" /r:"%NET%\WPF\WindowsBase.dll" ^
 /r:"%NET%\System.Xaml.dll" /r:"%NET%\System.Windows.Forms.dll" /r:"%NET%\System.Drawing.dll" ^
 /r:"%NET%\System.Xml.dll" /r:"%NET%\System.Web.Extensions.dll" src\*.cs
if errorlevel 1 (echo Build failed.) else (echo Done: ClockWidget.exe)
pause
