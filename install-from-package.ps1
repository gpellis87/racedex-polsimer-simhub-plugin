param(
    [string]$SimHubPath = "C:\Program Files (x86)\SimHub"
)

$source = Join-Path $PSScriptRoot "Polsimer.SimHub.Plugin.dll"
$dest = Join-Path $SimHubPath "Polsimer.SimHub.Plugin.dll"

if (!(Test-Path $source)) {
    Write-Error "Plugin DLL not found beside installer script: $source"
    exit 1
}

if (!(Test-Path $SimHubPath)) {
    Write-Error "SimHub path not found: $SimHubPath"
    exit 1
}

try {
    Copy-Item -Path $source -Destination $dest -Force -ErrorAction Stop
    Write-Host "Installed plugin to: $dest" -ForegroundColor Green
    Write-Host "Restart SimHub to load the updated plugin." -ForegroundColor Cyan
}
catch {
    Write-Error "Failed to install plugin. Close SimHub and retry."
    Write-Error $_
    exit 1
}
