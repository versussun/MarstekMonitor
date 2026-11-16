# Собирает установщик artifacts\MarstekMonitor-Setup-<версия>.msi
# Версия берётся из Directory.Build.props.
param(
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$publish = Join-Path $root 'artifacts\publish'
$artifacts = Join-Path $root 'artifacts'

Write-Host '1/2 Публикация приложения (single-file, self-contained)...' -ForegroundColor Cyan
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
dotnet publish "$root\src\Marstek.Tray" -c $Configuration -r win-x64 --self-contained `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none `
    -o $publish -nologo
if ($LASTEXITCODE) { throw 'dotnet publish завершился с ошибкой' }

Write-Host '2/2 Сборка MSI...' -ForegroundColor Cyan
dotnet build "$root\installer\MarstekMonitor.Installer.wixproj" -c $Configuration `
    -p:AppPublishDir="$publish" -o $artifacts -nologo
if ($LASTEXITCODE) { throw 'Сборка установщика завершилась с ошибкой' }

Get-ChildItem $artifacts -Filter *.msi | ForEach-Object {
    Write-Host ("Готово: {0} ({1:N1} МБ)" -f $_.FullName, ($_.Length / 1MB)) -ForegroundColor Green
}
