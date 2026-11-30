# MarstekMonitor

Shows the charge of a Marstek battery (tested on a Venus E 3.0, firmware 150) in the Windows system tray
and warns you when the charge drops below a threshold. It talks to the battery over the Local API on your
local network and only reads data — it never changes modes, DOD or any other battery settings.

## Features

- The window and the exe have a static "M" icon; only the tray icon shows the charge.
- The tray icon is a solid battery in the level color with the percentage in black: green ≥ 50 %, amber < 50 %, gray when offline,
  blue when fully charged on grid power;
  red at or below the warning threshold. On a light taskbar the battery gets a darker edge.
  On grid power (charging, or full with the grid powering the socket) a light yellow lightning bolt runs across
  the battery, past its edges, under the digits; during an outage there is no bolt.
- Input and output power (W) in the window and the tooltip. Output is the load on the backup (off-grid) socket
  plus power the battery feeds into the house. Input is everything coming in: grid power for charging, solar,
  and — when the station runs on grid power — the backup socket load the grid powers directly, so
  input − output is what goes into the battery; that battery power is also shown on its own inside the ring
  (+ charging, − discharging). When only the backup socket draws power, the app assumes grid power right away
  ("on grid power") and switches to an outage as soon as the remaining Wh drops by 5 Wh (about 2 minutes at
  150 W); after an outage, 15 Wh drawn without the battery going down confirms the grid is back.
- Time estimate: how long the battery will last at the current load, or how long until it is full
  while charging. It is based on the current power (smoothed over a few polls) and counts down to the
  discharge limit: set "Discharge depth (DOD)" to the same value as in the Marstek app (88 % by default,
  i.e. the battery stops at 12 %). The Local API can set DOD but not read it, so the app can't learn it by itself.
- A chart of output power over the last hour under the ring: hover to see the time and value, gaps mark
  periods without a connection. Kept in `%LOCALAPPDATA%\MarstekMonitor\output-history.json` across restarts.
  A yellow line on the same chart shows how long the battery took to reply (the slowest request of each poll,
  retries and timeouts included; seconds scale on the left), kept in `reply-time-history.json` next to it.
- A refresh button in the top right corner of the display polls the battery at once (`Bat.GetStatus` too while watching for an outage); its icon
  spins while a poll runs. Under the status line: the requests of the last poll and how long each reply took
  (`ES.GetStatus 0.31 s · Bat.GetStatus 0.35 s`), with retries and requests left unanswered.
- Hover tooltip: percentage, charging/discharging, time estimate, Wh, temperature, power.
- Windows notifications: low charge, critical charge, connection lost for more than 5 minutes.
  Each fires once and fires again only after the charge rises 5 % above the threshold.
- A window styled like the display of a portable power station: a ring of segments filled to the charge level
  (the next segment blinks while charging), input power on the left, output on the right, time left or time to full
  on top. Settings fold away below it (open on first run). The close button hides the window to the tray;
  quit with "Exit" in the icon menu.
- Start with Windows (checkbox in the window or in the icon menu).
- Finds the battery on the network by itself on first run.
- Update check: about 30 s after startup and then once a day the app asks GitHub for the latest release
  (`/releases/latest`, tag `vX.Y.Z`) and shows a notification once per new version; clicking it opens the
  release page. "Check for updates" is also in the icon menu and in Settings, next to the running version,
  and the automatic check can be turned off there. The app never downloads or installs anything by itself.
- Interface in English and Ukrainian. By default it follows the Windows display language
  (Ukrainian Windows → Ukrainian, anything else → English); the language can be changed in the window
  and switches immediately, without a restart.

## Build and run

Requires the .NET 10 SDK.

```powershell
dotnet build MarstekMonitor.slnx
dotnet test MarstekMonitor.slnx
dotnet run --project src\Marstek.Tray
```

## Installer

A ready-made `.msi` is on the [Releases](../../releases) page: download it and double-click.
The installer is not signed, so Windows may show "Windows protected your PC" —
click "More info" → "Run anyway".

To build it yourself:

```powershell
.\build-installer.ps1   # → artifacts\MarstekMonitor-Setup-<version>.msi
```

If PowerShell refuses to run the script because script execution is disabled, run it as
`powershell -ExecutionPolicy Bypass -File .\build-installer.ps1`.

It is a single `.msi` file; neither .NET nor administrator rights are needed on the target computer.
The installer puts the app into `%LOCALAPPDATA%\Programs\MarstekMonitor`, creates a Start menu shortcut,
adds an entry to Settings → Apps (uninstall from there) and starts the app.
The first install turns autostart on; upgrades leave it alone (if you switched it off, it stays off);
uninstalling removes it. The installer closes a running instance itself before install and uninstall
(`MarstekMonitor.exe --exit`).

To release an update, bump `<Version>` in `Directory.Build.props`, build, and run the new `.msi` over the old one.
Settings are stored in `%AppData%\MarstekMonitor\settings.json` and are kept on uninstall.

Windows 11 hides new tray icons behind the arrow — pin it via
Settings → Personalization → Taskbar → Other system tray icons → Marstek Monitor.

## Command-line tool

```powershell
cd src\Marstek.Cli
dotnet run -- discover                       # find the battery
dotnet run -- probe 192.168.1.63             # check the connection, replies go to the responses folder
dotnet run -- watch 192.168.1.63 --local-port 0 --interval 60
```

## Development

`MarstekMonitor.exe --preview <folder>` renders tray icons for various states, window snapshots in every
language, and `texts-<language>.txt` with all tooltips and notifications — handy for checking the look
and proofreading a translation without a battery.

### Adding a language

Interface texts live in `src/Marstek.Tray/Localization`. Copy `English.cs` to a new file (e.g. `Polish.cs`),
translate the strings and add the language to `Localizer.All`. Every string is a required property,
so a translation that misses one does not compile. The command-line tool stays in English.

The service commands called by the installer (`--exit`, `--enable-autostart`, `--remove-autostart`)
write a log to `%LOCALAPPDATA%\MarstekMonitor\service.log`.

Every request to the battery goes to `%LOCALAPPDATA%\MarstekMonitor\network.log`: the method, how long the
reply took, whether it was a reply to a retry, requests left unanswered, and the pauses while the battery is
silent. A run of unanswered polls followed by "answers again after N min of silence" is what a battery
reboot looks like. Past 1 MB the file becomes `network.old.log`.

`tools\check-real-state.ps1` shows the real install state (autostart, files, processes).
Run it from a regular console: processes inside MSIX apps (for example, a terminal started
from Claude Desktop) see a virtualized HKCU and AppData, so the result would be wrong.

## Layout

```
src/
  Marstek.Core/    UDP client, models, device discovery, monitoring and notification logic (no UI)
  Marstek.Cli/     command-line tool for checking the connection
  Marstek.Tray/    WPF tray app
installer/         MSI installer (WiX Toolset 5)
tests/
  Marstek.Core.Tests/
```

## Local API quirks (Venus E 3.0, FW 150)

- Replies go to the port the request came from, so the app listens on a random port.
- The network module is weak: many requests go unanswered or are answered after several seconds, and
  other Local API users report freezes and reboots (with settings reset) under frequent polling. So the app
  is gentle: at most once a minute, 4 s between requests, waits 10 s for a reply and retries only once
  (an early retry would make the battery process the same request twice), and while the battery is silent
  the pause between polls doubles after each failure, up to 10 minutes. "Refresh now" still polls at once.
- `Bat.GetStatus` is the request other users link to the freezes, and `ES.GetStatus` already carries the charge
  (`bat_soc`) and the rated capacity (`bat_cap` is 5120 at any charge, not the remaining Wh). So every poll asks
  `ES.GetStatus`, and `Bat.GetStatus` (exact remaining Wh, temperature) only to detect an outage: every 5 minutes
  (and on "Refresh now") while only the backup socket draws power — the exact Wh is what reveals an outage, see
  below. At any other time it is never sent: not at start, not while charging or feeding the house, and not when
  `ES.GetStatus` fails to answer. Otherwise the remaining Wh is the last exact value moved by the change of
  `bat_soc` (1 % = 51.2 Wh), or `bat_soc` × capacity if there is none yet, and only an exact value is compared
  to detect an outage. An outage is therefore noticed within about 5 minutes instead of 1–2. The temperature is
  only known from a `Bat.GetStatus` reply, so it is the one read during the last outage watch, or absent.
- `soc` arrives as a number although the documentation describes it as a string; the parser accepts both.
- Powers are signed from the battery's point of view: `ongrid_power` is negative while the battery charges
  from the grid and positive while it feeds the house. `offgrid_power` is the backup socket load.
- With the grid present, the backup socket runs straight from the grid: its load is not part of `ongrid_power`
  and does not drain the battery. During an outage the battery feeds it. Both cases read the same
  (`ongrid_power` 0, `offgrid_power` = load), so the app tells them apart by whether the remaining Wh goes down.
  `total_grid_input_energy` doesn't help: it counts only energy that goes into the battery, not the bypass.
- `ES.GetStatus` has no `bat_power`, so the battery power is worked out from the above. Without ES data the app
  falls back to changes in the remaining Wh.
- `bat_capacity` (remaining Wh) moves in steps and lags behind a change of load, so the time estimate uses power.
