<#
.SYNOPSIS
    Downloads the official wintun.dll (x64) and tun2socks.exe (windows-amd64) into NetBridge/Resources/
    so they are automatically embedded inside the single-file NetBridge.exe build.
#>

$ErrorActionPreference = "Stop"
$ResourcesDir = Join-Path $PSScriptRoot "..\NetBridge\Resources"
New-Item -ItemType Directory -Force -Path $ResourcesDir | Out-Null

$TempDir = Join-Path $env:TEMP "NetBridge_Fetch_Bins"
New-Item -ItemType Directory -Force -Path $TempDir | Out-Null

Write-Host "[1/2] Downloading official Wintun 0.14.1..." -ForegroundColor Cyan
$WintunZip = Join-Path $TempDir "wintun.zip"
Invoke-WebRequest -Uri "https://www.wintun.net/builds/wintun-0.14.1.zip" -OutFile $WintunZip
Expand-Archive -Path $WintunZip -DestinationPath (Join-Path $TempDir "wintun") -Force
Copy-Item -Path (Join-Path $TempDir "wintun\wintun\bin\amd64\wintun.dll") -Destination (Join-Path $ResourcesDir "wintun.dll") -Force

Write-Host "[2/2] Downloading tun2socks (windows-amd64)..." -ForegroundColor Cyan
$ReleaseApi = Invoke-RestMethod -Uri "https://api.github.com/repos/xjasonlyu/tun2socks/releases/latest"
$Asset = $ReleaseApi.assets | Where-Object { $_.name -like "*windows-amd64.zip" } | Select-Object -First 1
$TunZip = Join-Path $TempDir "tun2socks.zip"
Invoke-WebRequest -Uri $Asset.browser_download_url -OutFile $TunZip
Expand-Archive -Path $TunZip -DestinationPath (Join-Path $TempDir "tun2socks") -Force
$TunExe = Get-ChildItem -Path (Join-Path $TempDir "tun2socks") -Filter "*.exe" -Recurse | Select-Object -First 1
Copy-Item -Path $TunExe.FullName -Destination (Join-Path $ResourcesDir "tun2socks.exe") -Force

Remove-Item -Path $TempDir -Recurse -Force
Write-Host "Done! wintun.dll and tun2socks.exe are ready in NetBridge/Resources/." -ForegroundColor Green
