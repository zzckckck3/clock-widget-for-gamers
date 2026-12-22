# Clock Widget for Gamers

**English** | [한국어](README.ko.md)

A desktop clock widget for Windows. It runs from a single `ClockWidget.exe` with no installation, stays off the taskbar, and lives as an icon in the system tray.

![ClockWidget showing shortcuts, system usage and the clock](docs/screenshot.png)

## Features

- **Clock**: time, date and weekday (12/24-hour, optional seconds)
- **Text styling**: set the font, weight, size and color separately for the time, date, weekday, next alarm, stopwatch, system usage and shortcut names. Everything except shortcut names also supports an outline and position offset
- **Date and weekday**: choose the format (`December 22, 2026`, `2026.12.22`, `Tuesday`, `Tue`, `(Tue)` and more) and where they appear
- **System usage**: CPU, RAM and GPU usage, GPU temperature and PC temperature (only items your PC reports are shown)
- **English/Korean**: menus, settings, date and weekday in either language
- **On/off toggles**: show or hide every element and behavior on its own: time, date, year, weekday, background, border, shortcuts and more
- **Shortcut panel**: launch programs and websites with one click. Rename, change icons, reorder, resize, set icons per row and move the panel
- **Vertical mode**: a narrow layout with hours, minutes and seconds stacked
- **Snap to edges**: drag near a screen edge or corner and it snaps into place (can be turned off)
- **Resizing**: scale everything with the grip, mouse wheel or menu; drag the right or bottom edge to change only the width or height
- **Colors**: text and background colors by RGB or hex code, plus 12 pastel themes
- **Border and corners**: border width, color and transparency, corner radius, and which corners are rounded
- **Background transparency**: 0–100%
- **Background photo**: use any photo as the background
- **Stopwatch**: start/stop, laps, reset
- **Alarms**: multiple alarms, weekly repeat, notes, 5-minute snooze
- **Presets**: save the clock's position and size, background photo, colors, text, shortcuts and panel layout under a name and switch between them from the menu (alarms and language stay as they are)
- **Tray icon**: left-click to show or hide the clock, right-click for the menu
- **Other**: always on top, start with Windows, position and settings saved automatically

## Requirements

- Windows 10 or 11
- .NET Framework 4.6.2 or later (included in up-to-date Windows 10 and 11)

## Getting started

1. Download `ClockWidget.exe` from [Releases](https://github.com/zzckckck3/clock-widget-for-gamers/releases) and save it in a folder where it will stay.
2. Double-click the file.

The program is not code-signed, so Windows SmartScreen may show a warning. Click "More info" and then "Run anyway". Work PCs may block it depending on security policy. To build it yourself, see [Building](#building).

If the tray icon is hidden under `^`, drag it onto the taskbar to keep it visible.

## Usage

Right-click the clock or the tray icon to open the menu.

| Action | How |
|---|---|
| Show / hide | Left-click the tray icon |
| Move | Drag the clock |
| Resize | Drag the grip in the bottom-right corner, use the mouse wheel, or right-click → Size |
| Add a shortcut | Click the `+` tile, or drop an icon or browser link onto the clock |
| Edit shortcuts | Right-click → Edit shortcuts |
| Vertical mode | Right-click → Vertical mode |
| Change only width or height | Drag the right or bottom edge |
| Move only the clock inside the widget | Hold `Shift` and drag |
| Toggles, fonts, size, colors, photo, border, system usage | Right-click → Settings |
| Alarms | Right-click → Alarms |
| Save / switch presets | Right-click → Presets (rename, overwrite, reorder and delete under Manage presets) |
| Short weekday (`Wed`) | Right-click → Settings → Date → Weekday format |
| Stopwatch | Right-click → Stopwatch |
| Start with Windows | Right-click → Start with Windows |
| Switch language | Right-click → `한국어로 전환` or `Switch to English` |
| Exit | Right-click → Exit |

If the photo makes the text hard to read, raise "Color overlay" under Settings → Background.

## Good to know

- Alarms ring only while the PC is on and the widget is running. Alarms missed during sleep ring after the PC wakes up; alarms missed while the widget was closed do not ring.
- The alarm sound stops automatically after 5 minutes; the alarm window stays until you close it.
- Pressing `Win+D` (show desktop) may hide the widget as well.
- When you add a website, the widget contacts that site to fetch its icon. If it can't, the first letter is shown instead, and you can pick your own icon.
- PC temperature is the sensor value the motherboard reports to Windows. It may differ from CPU core temperature and is hidden on PCs that don't report it.
- GPU temperature is shown only when the graphics driver reports it to Windows.
- Alarms still ring while the clock is hidden.
- If you move the file after turning on "Start with Windows", run it once from the new location and the path is updated automatically.

## Where settings are stored

Settings, alarms, shortcuts, presets, and copies of background photos and icons are stored in:

```
%APPDATA%\ClockWidget
```

## Building

No development tools are needed: it builds with the C# compiler that ships with Windows. Download the repository and double-click `build.cmd`; `ClockWidget.exe` is created in the same folder.

| File | Contents |
|---|---|
| `src/Program.cs` | Startup, single-instance check, error handling |
| `src/ClockController.cs` | Clock window, tray icon, menu, stopwatch |
| `src/AlarmManager.cs` | Alarms |
| `src/L.cs` | English translations |
| `src/StyleEditor.cs`, `src/Toggle.cs` | Settings window and on/off items |
| `src/OutlinedText.cs` | Clock text with outlines |
| `src/SystemMonitor.cs`, `src/SystemView.cs` | Reading and showing system usage |
| `src/ShortcutManager.cs` | Shortcut panel and editor |
| `src/PresetManager.cs` | Saving, applying and managing presets |
| `src/ShellIcon.cs`, `src/SiteIcon.cs` | Program and website icons |
| `src/Settings.cs` | Saving and loading settings |
| `src/AutoStart.cs` | Start with Windows |
| `src/*.xaml` | Window layouts |

## Updating and uninstalling

- **Update**: exit the widget, replace `ClockWidget.exe` with the new file, and run it again. Your settings are kept.
- **Uninstall**: turn off "Start with Windows" in the menu, exit, then delete `ClockWidget.exe` and the settings folder above.

## License

[MIT License](LICENSE). You are free to use, modify and redistribute it. When redistributing, keep the copyright notice and license text.
