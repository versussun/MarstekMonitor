# Diagnostics: the real state of the Marstek Monitor install as seen by an ordinary user process.
# Needed because processes inside MSIX containers (e.g. started from Claude Desktop)
# see a virtualized HKCU and AppData. Run it outside the container (Task Scheduler, a regular console).
param([string]$Out = "$PSScriptRoot\..\artifacts\real-state.txt")

$run = (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name MarstekMonitor -ErrorAction SilentlyContinue).MarstekMonitor
$procs = Get-CimInstance Win32_Process -Filter "Name='MarstekMonitor.exe'" | ForEach-Object { "$($_.ProcessId) $($_.CommandLine)" }
$settings = Get-Content "$env:APPDATA\MarstekMonitor\settings.json" -Raw -ErrorAction SilentlyContinue

@(
    "time      : $(Get-Date -Format 'HH:mm:ss')"
    "autostart : $(if ($run) { $run } else { '(none)' })"
    "exe       : $(Test-Path "$env:LOCALAPPDATA\Programs\MarstekMonitor\MarstekMonitor.exe")"
    "shortcut  : $(Test-Path "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Marstek Monitor.lnk")"
    "settings  : $(if ($settings) { ($settings | ConvertFrom-Json).DeviceIp } else { '(none)' })"
    "processes : $(if ($procs) { $procs -join ' | ' } else { '(none)' })"
    "log       :"
    (Get-Content "$env:LOCALAPPDATA\MarstekMonitor\service.log" -Tail 6 -ErrorAction SilentlyContinue)
) | Set-Content -Path $Out -Encoding UTF8
