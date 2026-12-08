<p align="center">
  <img src="docs/icon.png" width="112" alt="WinStats icon">
</p>

<h1 align="center">WinStats</h1>

<p align="center">
  System monitor for the Windows taskbar, inspired by <a href="https://github.com/exelban/stats">Stats</a> for macOS.<br>
  CPU, memory, graphics card, storage, network, sensors, batteries and Claude limits, one click away.
</p>

<p align="center">
  <a href="https://github.com/Witti/WinStats/releases/latest"><b>Download the latest release</b></a>
</p>

<p align="center">
  <img src="docs/taskbar.png" width="720" alt="The values on the taskbar: CPU, RAM, GPU, SSD, temperature, battery, Claude limits and network rates">
</p>

![The CPU, memory, graphics card, storage and network panels](docs/panels.png)

<details>
<summary><b>More screenshots:</b> sensors, Claude limits, batteries, the menu, and the light theme</summary>

![The sensors, Claude limits and battery panels next to two pages of the menu](docs/more.png)

![The CPU, memory and graphics card panels and the menu in the light theme](docs/light.png)

</details>

The screenshots use sample data for addresses and program names.

## Install

Download `WinStats-Setup-<version>-win-x64.exe` from the
[latest release](https://github.com/Witti/WinStats/releases/latest) and start it. It asks whether to install:
WinStats then copies itself to `%LocalAppData%\Programs\WinStats`, adds a Start menu entry and appears under
*Installed apps* in the Windows settings, from where it can be removed again. No administrator rights are needed.
"Run without installing" starts it once from where it is; the ZIP in each release is the same exe for portable use.

The exe is not code-signed, so Windows SmartScreen may warn on the first start ("More info" → "Run anyway").

- **Start with Windows:** a switch in the menu. "Start as administrator" additionally shows network traffic per process
  without a prompt at every sign-in; switching it on or off asks for administrator rights once.
- **Updates:** once a day WinStats asks GitHub for the latest release of this project (can be switched off in the
  menu). A newer version shows up as a button in the menu; clicking it downloads that version's installer from
  GitHub over HTTPS and replaces the installed one.
- **Scripted setup:** `WinStats.exe --install --silent` and `WinStats.exe --uninstall --silent`
  (`--purge` also removes the settings).

## On the taskbar

CPU, RAM, GPU, SSD (active time) and network upload/download sit left of the notification area in normal-sized text,
on the taskbar of every monitor. Clicking a value opens that module's panel, right-clicking opens the menu.

In the menu you choose which values appear (also temperature, battery and the Claude limits), the text size, one
line instead of two, and whether the network rates are on the left or right. The values hide on a monitor while a
full-screen app covers it; optionally a one-line overlay with graphics card, CPU, memory and latency is shown in a
corner of that monitor instead. The overlay works over borderless full-screen windows, not over exclusive full screen.

The tray icon also shows the network rates (as numbers or a small history chart) and opens the network panel.

## Modules

- **CPU:** total load (system/user), clock, cores, uptime, history, load per thread with P- and E-cores,
  processes/threads/handles, top processes
- **Memory:** usage, composition as in Task Manager (in use, modified, standby, free), compressed, committed,
  pools, top processes
- **Graphics card:** load per engine, temperature, fan, power, clocks, video memory, top processes
- **Storage:** drives with fill level, model, health and active time, read/write rates, totals since startup,
  top processes by I/O
- **Network:** rates, history, totals since startup, data usage per day and month (kept across restarts, with the
  programs that used most when running as administrator), interface, addresses, latency and jitter,
  top processes by traffic
- **Sensors:** temperatures, fans, voltages and power through
  [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor). Graphics card sensors work
  right away. Drive temperature and wear need WinStats running as administrator; CPU temperature, mainboard fans
  and voltages additionally need the [PawnIO](https://pawnio.eu) driver, which WinStats does not install.
  The library is only loaded when the sensors panel is opened.
- **Battery:** the computer's battery (charge, time left, health, cycles, power) and the charge of Bluetooth
  devices that report one, such as mice, keyboards, headsets and controllers

- **Claude limits** (optional, off by default): how much of the 5-hour and the weekly limit of a Claude Pro or Max
  subscription is used, and when each resets

**In every panel:** the pin in the corner keeps a panel open and on top; a pinned panel can be dragged anywhere,
for example onto a second monitor, and comes back there after a restart. Right-clicking a row in a "top processes"
list opens the program's folder or ends it (all its processes).

**Notifications** (can be switched off): graphics card at 85 °C or more, a drive at least 95 % full, memory at
least 95 % full, connection lost and restored, a battery at 10 % or less, a Claude limit at 90 % or more.
Each is reported once and then stays quiet for ten minutes. The two thresholds for temperature and drives are
`GpuTemperatureAlert` and `DriveFullAlert` in the settings file.

Apart from network traffic per process (ETW kernel events) and the sensors named above, nothing needs
administrator rights.
The public IP is only looked up when that is switched on in the menu.

## Claude limits

Switching on "Show Claude limits" in the menu registers WinStats as the
[status line](https://code.claude.com/docs/en/statusline) of Claude Code in `~/.claude/settings.json`. Claude Code
then passes its usage limits to `WinStats.exe --claude-statusline` whenever it refreshes the status line; WinStats
stores them and prints a line such as `Opus · 5h 42% · 7d 18%` for Claude Code to show. This is the documented way
to get these numbers; WinStats does not read Claude's sign-in data or call any Anthropic service.

- The numbers arrive with the first answer of a Claude Code session and update while it is used in a terminal.
  In between, WinStats shows the last report with its age; usage elsewhere (claude.ai, other devices) appears with
  the next report.
- Claude Code only reports limits for Pro and Max subscriptions.
- A status line you already had is replaced while the option is on and put back when you switch it off or uninstall
  WinStats. The original settings file is kept once as `settings.json.winstats-backup`.

## Languages

English, German, French and Spanish. WinStats follows the Windows display language and falls back to English;
numbers use the regional format. Texts live in `WinStats.Core/Resources/Strings.<language>.resx`; to add a language,
add a file with the same keys (the tests check that none is missing) and the language code to
`SatelliteResourceLanguages` in `WinStats/WinStats.csproj`.

## Appearance

In the menu: light, dark or following Windows, plus the colour palettes Default, Ocean, Sunset, Forest, Lavender,
Grayscale and the Windows accent colour.

## Build and run

Requires the .NET 9 SDK.

```powershell
dotnet run --project WinStats
```

`WinStats.exe --snapshot <folder>` writes all panels, the menu and the taskbar values as PNG files and exits.
For that run, `--theme Dark|Light|System`, `--palette <id>` and `--lang en|de|fr|es` choose a theme and language
without saving them, and `--demo` replaces addresses and program names by sample data, which is how the
screenshots above were made.

Settings are stored in `%APPDATA%\WinStats\settings.json`, the data usage history in `traffic.json` next to it,
errors in `error.log`.

## Structure and tests

- `WinStats` – the Windows app (WPF): data sources, panels, taskbar, tray
- `WinStats.Core` – platform-independent logic: translations, formatting, parsing of performance counter names,
  GPU load calculation, grouping of process lists, contrast of theme colours, version comparison, reading
  the release feed, the data usage ledger and the rules for when a notification is due
- `WinStats.Tests` – xUnit tests for `WinStats.Core` and the translations; they run on Windows and Linux

```powershell
dotnet test WinStats.sln
```

## Pipelines

There are two workflows each for GitHub (`.github/workflows`) and Gitea (`.gitea/workflows`):

- **CI** checks every pull request: build and all tests. To block merging on a red check, add it ("Build and test")
  as a required status check in the branch protection of `main`.
- **Release** runs on every push to `main` (i.e. after each merge): tests, then a self-contained `WinStats.exe`
  (runs without an installed .NET) published as a new release `v1.0.<run number>`, once as
  `WinStats-Setup-<version>-win-x64.exe` and once zipped. Every build looks for updates in the GitHub releases
  (`UpdateFeed` in `WinStats/WinStats.csproj`), so the GitHub releases are the ones to hand out.

On GitHub both run on `windows-latest`. For Gitea they are set up for a Linux runner (`ubuntu-latest`), which builds
the Windows app with `EnableWindowsTargeting`. With a Windows runner, change `runs-on` to its label.

## Privacy

WinStats has no telemetry, accounts or analytics. By itself it makes these network connections, and each can be
switched off in the menu:

- **Update check** (on by default): once a day it requests the latest release of this project from
  `api.github.com`. Nothing about you or your computer is sent beyond what any web request reveals (your IP address
  and the WinStats version in the user agent). Installing an update downloads it from `github.com`.
- **Latency** (on by default): a ping to `1.1.1.1` every two seconds, to show latency and jitter.
- **Public IP** (off by default): when switched on, it asks `api.ipify.org` for your public IP address.

The install dialog says this before anything is installed. Everything else WinStats shows is read locally and
stays on your computer. The Claude limits module makes no network connection of its own.

## License

[MIT](LICENSE) © 2026 Daniel Wittberger.

Libraries used: [Microsoft.Diagnostics.Tracing.TraceEvent](https://github.com/microsoft/perfview) and
[System.Management](https://github.com/dotnet/runtime) (both MIT),
[LibreHardwareMonitorLib](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) (MPL 2.0) with its own
dependencies, for the tests [xUnit](https://github.com/xunit/xunit) (Apache 2.0). WinStats is inspired by [Stats](https://github.com/exelban/stats) for macOS but contains no code from it.
