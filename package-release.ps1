param(
    [string]$Version = "",
    [switch]$SkipBuild
)

if ([string]::IsNullOrWhiteSpace($Version)) {
    $Version = (Get-Date -Format "yyyy.MM.dd-HHmm")
}

$root = $PSScriptRoot
$solution = Join-Path $root "Polsimer.SimHub.Plugin.sln"
$dllPath = Join-Path $root "bin\Release\net48\Polsimer.SimHub.Plugin.dll"
$distRoot = Join-Path $root "dist"
$packageDir = Join-Path $distRoot "RaceDex.Polsimer.Plugin-$Version"
$zipPath = "$packageDir.zip"

if (!$SkipBuild) {
    Write-Host "Building Release..." -ForegroundColor Cyan
    dotnet build "$solution" -c Release
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Build failed."
        exit 1
    }
}

if (!(Test-Path $dllPath)) {
    Write-Error "Release DLL not found: $dllPath"
    exit 1
}

if (Test-Path $packageDir) { Remove-Item -Recurse -Force $packageDir }
if (Test-Path $zipPath) { Remove-Item -Force $zipPath }
New-Item -ItemType Directory -Force -Path $packageDir | Out-Null

Copy-Item $dllPath (Join-Path $packageDir "Polsimer.SimHub.Plugin.dll")
Copy-Item (Join-Path $root "install-from-package.ps1") (Join-Path $packageDir "install.ps1")
Copy-Item (Join-Path $root "README.md") (Join-Path $packageDir "README.md")

$quick = @"
RaceDex.gg Polsimer Plugin - Quick Install
==========================================

1) Close SimHub.
2) Right-click install.ps1 -> Run with PowerShell
   (or run: powershell -ExecutionPolicy Bypass -File .\install.ps1)
3) Start SimHub and enable "RaceDex.gg Polsimer Plugin".

What's new in this build:
- Custom color points support hex input (#RRGGBB) + Copy/Paste.
- Shift flash colors support hex input + Copy/Paste.
- Optional Secondary Shift Flash (higher RPM) with separate mode/speed/colors.

If your SimHub path is custom:
powershell -ExecutionPolicy Bypass -File .\install.ps1 -SimHubPath "D:\Apps\SimHub"
"@

Set-Content -Path (Join-Path $packageDir "INSTALL.txt") -Value $quick -Encoding UTF8

Compress-Archive -Path (Join-Path $packageDir "*") -DestinationPath $zipPath -CompressionLevel Optimal

Write-Host "Package ready:" -ForegroundColor Green
Write-Host "  $zipPath"
