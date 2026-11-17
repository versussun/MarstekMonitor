# Builds the installer artifacts\MarstekMonitor-Setup-<version>.msi
# The version comes from Directory.Build.props.
param(
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$publish = Join-Path $root 'artifacts\publish'
$artifacts = Join-Path $root 'artifacts'

Write-Host '1/2 Publishing the app (single-file, self-contained)...' -ForegroundColor Cyan
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
dotnet publish "$root\src\Marstek.Tray" -c $Configuration -r win-x64 --self-contained `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none `
    -o $publish -nologo
if ($LASTEXITCODE) { throw 'dotnet publish failed' }

Write-Host '2/2 Building the MSI...' -ForegroundColor Cyan
dotnet build "$root\installer\MarstekMonitor.Installer.wixproj" -c $Configuration `
    -p:AppPublishDir="$publish" -o $artifacts -nologo
if ($LASTEXITCODE) { throw 'Installer build failed' }

Get-ChildItem $artifacts -Filter *.msi | ForEach-Object {
    Write-Host ("Done: {0} ({1:N1} MB)" -f $_.FullName, ($_.Length / 1MB)) -ForegroundColor Green
}
