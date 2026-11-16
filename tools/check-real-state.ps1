# Диагностика: реальное состояние установки Marstek Monitor глазами обычного процесса пользователя.
# Нужен потому, что процессы внутри MSIX-контейнеров (например, запущенные из Claude Desktop)
# видят виртуализированные HKCU и AppData. Запускайте вне контейнера (Планировщик, обычная консоль).
param([string]$Out = "$PSScriptRoot\..\artifacts\real-state.txt")

$run = (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name MarstekMonitor -ErrorAction SilentlyContinue).MarstekMonitor
$procs = Get-CimInstance Win32_Process -Filter "Name='MarstekMonitor.exe'" | ForEach-Object { "$($_.ProcessId) $($_.CommandLine)" }
$settings = Get-Content "$env:APPDATA\MarstekMonitor\settings.json" -Raw -ErrorAction SilentlyContinue

@(
    "time      : $(Get-Date -Format 'HH:mm:ss')"
    "autostart : $(if ($run) { $run } else { '(нет)' })"
    "exe       : $(Test-Path "$env:LOCALAPPDATA\Programs\MarstekMonitor\MarstekMonitor.exe")"
    "shortcut  : $(Test-Path "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Marstek Monitor.lnk")"
    "settings  : $(if ($settings) { ($settings | ConvertFrom-Json).DeviceIp } else { '(нет)' })"
    "processes : $(if ($procs) { $procs -join ' | ' } else { '(нет)' })"
    "log       :"
    (Get-Content "$env:LOCALAPPDATA\MarstekMonitor\service.log" -Tail 6 -ErrorAction SilentlyContinue)
) | Set-Content -Path $Out -Encoding UTF8
