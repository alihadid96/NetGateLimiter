<#
    build.ps1  —  one-shot build for NetGate Limiter
    Run from an elevated "Developer PowerShell" on Windows 10/11 x64.

    Prerequisites (one time):
      1. .NET 10 SDK            https://dotnet.microsoft.com/download
      2. WinDivert 2.2 binaries https://reqrypt.org/windivert.html
         Unzip and copy from its  x64  folder into:
             third_party\windivert\
         so you have:
             third_party\windivert\WinDivert.dll
             third_party\windivert\WinDivert64.sys
      3. (optional, for the .exe installer) Inno Setup 6
             https://jrsoftware.org/isdl.php
#>

$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

$wd = Join-Path $root "third_party\windivert"
if (-not (Test-Path (Join-Path $wd "WinDivert.dll"))) {
    throw "WinDivert.dll not found in $wd — see the prerequisites in this script."
}

Write-Host "==> Publishing NetGateLimiter (Release, win-x64, self-contained)..." -ForegroundColor Cyan
dotnet publish "src\NetGateLimiter.App\NetGateLimiter.App.csproj" `
    -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=false `
    -o "publish"

Write-Host "==> Copying WinDivert native files next to the exe..." -ForegroundColor Cyan
Copy-Item (Join-Path $wd "WinDivert.dll")   "publish\windivert.dll" -Force
Copy-Item (Join-Path $wd "WinDivert64.sys") "publish\WinDivert64.sys" -Force
if (Test-Path (Join-Path $wd "WinDivert32.sys")) {
    Copy-Item (Join-Path $wd "WinDivert32.sys") "publish\WinDivert32.sys" -Force
}

Write-Host "==> Build complete. Portable app is in .\publish\NetGateLimiter.exe" -ForegroundColor Green

$iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
if (Test-Path $iscc) {
    Write-Host "==> Building installer with Inno Setup..." -ForegroundColor Cyan
    & $iscc "installer\setup.iss"
    Write-Host "==> Installer written to .\installer\Output\NetGateLimiter-Setup.exe" -ForegroundColor Green
} else {
    Write-Host "Inno Setup not found; skipped the .exe installer. The portable build in .\publish still works." -ForegroundColor Yellow
}
