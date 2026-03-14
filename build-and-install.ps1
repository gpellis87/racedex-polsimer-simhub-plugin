param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",
    [string]$SimHubPath = "C:\Program Files (x86)\SimHub"
)

$solution = Join-Path $PSScriptRoot "Polsimer.SimHub.Plugin.sln"

if (!(Test-Path $solution)) {
    Write-Error "Solution not found: $solution"
    exit 1
}

Write-Host "Building $Configuration..." -ForegroundColor Cyan
dotnet build "$solution" -c $Configuration
if ($LASTEXITCODE -ne 0) {
    Write-Error "Build failed."
    exit 1
}

Write-Host "Build succeeded. Installing..." -ForegroundColor Green
& (Join-Path $PSScriptRoot "install-to-simhub.ps1") -Configuration $Configuration -SimHubPath $SimHubPath
