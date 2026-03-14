param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [string]$SimHubPath = "C:\Program Files (x86)\SimHub"
)

$source = Join-Path $PSScriptRoot ("bin\" + $Configuration + "\net48\Polsimer.SimHub.Plugin.dll")
$dest = Join-Path $SimHubPath "Polsimer.SimHub.Plugin.dll"

if (!(Test-Path $source)) {
    Write-Error "Build output not found: $source"
    Write-Host "Build first, then run this script again." -ForegroundColor Yellow
    exit 1
}

if (!(Test-Path $SimHubPath)) {
    Write-Error "SimHub path not found: $SimHubPath"
    exit 1
}

try {
    Copy-Item -Path $source -Destination $dest -Force -ErrorAction Stop
    Write-Host "Installed plugin to: $dest" -ForegroundColor Green
    Write-Host "Restart SimHub to load latest version." -ForegroundColor Cyan
}
catch {
    Write-Error "Failed to copy plugin DLL. Ensure SimHub is fully closed, then retry."
    Write-Error $_
    exit 1
}
