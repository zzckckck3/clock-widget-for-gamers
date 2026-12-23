# Clock Widget for Gamers

**English** | [한국어](README.ko.md)

A desktop clock widget for Windows. It runs from a single `ClockWidget.exe` with no installation, stays off the taskbar, and lives as an icon in the system tray.

![Clock, checklist, system usage, shortcuts and now playing](docs/screenshot-1.png)

![The same layout with a monthly calendar](docs/screenshot-2.png)

![A pastel theme with weather and a D-day](docs/screenshot-3.png)

## Features

- **Clock**: digital (12/24-hour, optional seconds) or analog with 5 faces, plus date, weekday and next alarm
- **Grid layout**: arrange blocks on a rows × columns grid; merge cells so a block spans several, set alignment, and give any area its own border & background (color, transparency, border width, corner radius, padding)
- **Blocks**: shortcuts, system usage, clock, calendar, D-day, checklist, weather and now playing — turn each on or off
- **System usage**: CPU, CPU power, RAM, GPU, GPU temperature, GPU power, VRAM, PC temperature and network speed (only items your PC reports are shown); items per row, item spacing and item order are adjustable. CPU power comes from the Windows energy meter; GPU power from the AMD (ADL) or NVIDIA (NVML) driver. No admin rights needed. CPU core temperature is not available because it needs a kernel driver.
- **Shortcut panel**: launch programs and websites with one click; rename, change icons or show short text with your own colors instead, reorder, resize, set icons per row, spacing and padding
- **Calendar**: monthly calendar with Korean public holidays and D-day dots
- **D-day**: countdowns such as `D-12`, optionally repeating every year
- **Checklist**: to-dos shown as buttons in rows and columns; each item can reset daily at a chosen time (default 00:00) — handy for game dailies; colors for done/open items
- **Weather**: current weather, high/low and chance of rain (Open-Meteo, no account needed)
- **Now playing**: title and artist of the song playing in Spotify, a browser, etc., with previous/play/next buttons; the title fills its area and long titles scroll
- **Stopwatch**: opens in its own small window you can place anywhere; laps with the fastest and slowest highlighted
- **Alarms**: multiple alarms, weekly repeat, notes, 5-minute snooze
- **Hotkeys**: show/hide the clock, open settings, start/stop the stopwatch, next preset
- **Full-screen apps**: optionally hide the widget or keep it on top while a game fills the screen
- **Presets**: save the whole look (position, size, layout, photo, colors, text, shortcuts, weather location and all display options) under a name and switch between them. Alarms, checklist, D-days, language, hotkeys, full-screen behavior and the update check stay the same across presets
- **Text styling**: font (including font files you add without installing them), weight, size, color, outline and offset for each kind of text; font search
- **Look**: background color and transparency, background photo with color overlay, widget border and corners, 12 pastel themes
- **Typing values**: every slider also has a box where you can type the number
- **English/Korean**, start with Windows, always on top, snap to screen edges, update notice when a new release is out

## Requirements

- Windows 10 or 11
- .NET Framework 4.6.2 or later (included in up-to-date Windows 10 and 11)

## Getting started

1. Download `ClockWidget.exe` from [Releases](https://github.com/zzckckck3/clock-widget-for-gamers/releases) and save it in a folder where it will stay.
2. Double-click the file.

The program is not code-signed, so Windows SmartScreen may show a warning. Click "More info" and then "Run anyway". Work PCs may block it depending on security policy. To build it yourself, see [Building](#building).

If the tray icon is hidden under `^`, drag it onto the taskbar to keep it visible.

## Usage

Everything is in **Settings**. The right-click menu (on the clock or the tray icon) keeps only quick actions: show/hide, settings, blocks to show (Show), presets, lock position, always on top, exit.

| Action | How |
|---|---|
| Show / hide | Left-click the tray icon, or the hotkey (`Ctrl+Alt+C` by default) |
| Move | Drag the clock |
| Resize | Drag the grip in the bottom-right corner or use the mouse wheel; Settings → Size & position |
| Arrange blocks | Settings → Layout: click a cell or drag over several cells, then pick a block, alignment, border & background, or clear. "Clear layout" empties the grid; spacing between blocks and shortcuts is set below the grid |
| Turn blocks on/off | Right-click → Show, or Settings → On/Off |
| Add a shortcut | Click the `+` tile, or drop an icon or browser link onto the clock |
| Shortcuts, alarms, D-days, checklist, presets | Settings → Features → Edit |
| Checklist reset time | In the checklist editor, choose a time or "No reset" for each item |
| Weather location, hotkeys, full-screen behavior | Settings → Features |
| Add a font file | Settings → Text → Add font file |
| Short weekday (`Wed`) | Settings → Date → Weekday format |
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
- Weather is fetched from Open-Meteo every 20 minutes; only the latitude and longitude of the place you chose are sent.
- The update check asks GitHub for the latest release about twice a day.
- Now playing uses Windows' media controls, so it works with apps that show up in the Windows volume/media flyout.
- If you move the file after turning on "Start with Windows", run it once from the new location and the path is updated automatically.

## Where settings are stored

Settings, alarms, shortcuts, presets, added fonts, and copies of background photos and icons are stored in:

```
%APPDATA%\ClockWidget
```

## Building

No development tools are needed: it builds with the C# compiler that ships with Windows. Download the repository and double-click `build.cmd`; `ClockWidget.exe` is created in the same folder.

| File | Contents |
|---|---|
| `src/Program.cs` | Startup, single-instance check, error handling |
| `src/ClockController.cs` | Clock window, tray icon, menu, grid layout, refresh timer |
| `src/GridLayout.cs`, `src/GridEditor.cs` | Grid layout model and the Layout tab |
| `src/Settings.cs` | Saving and loading settings, presets |
| `src/StyleEditor.cs`, `src/FeatureTab.cs`, `src/Toggle.cs` | Settings window |
| `src/InfoBlocks.cs`, `src/Holidays.cs` | Calendar, D-day, checklist, Korean holidays |
| `src/Weather.cs`, `src/Media.cs` | Weather and now playing |
| `src/AnalogClock.cs`, `src/OutlinedText.cs` | Analog clock and outlined text |
| `src/StopwatchView.cs`, `src/StopwatchWindow.cs` | Stopwatch window |
| `src/SystemMonitor.cs`, `src/SystemView.cs` | Reading and showing system usage |
| `src/ShortcutManager.cs`, `src/ShellIcon.cs`, `src/SiteIcon.cs` | Shortcut panel and icons |
| `src/AlarmManager.cs`, `src/ListEditors.cs`, `src/PresetManager.cs` | Alarms, D-day/checklist editors, presets |
| `src/SystemHooks.cs`, `src/AutoStart.cs` | Hotkeys, full-screen detection, update check, start with Windows |
| `src/L.cs` | English translations |
| `src/*.xaml` | Window layouts |

## Updating and uninstalling

- **Update**: exit the widget, replace `ClockWidget.exe` with the new file, and run it again. Your settings are kept.
- **Uninstall**: turn off "Start with Windows" in Settings → On/Off, exit, then delete `ClockWidget.exe` and the settings folder above.

## License

[MIT License](LICENSE). You are free to use, modify and redistribute it. When redistributing, keep the copyright notice and license text.
