@echo off
setlocal
title LeetifyStatsPC - One-Click Upgrade to V4-Rust (Keep All Local Data)
echo ============================================================
echo   LeetifyStatsPC One-Click Upgrade to V4-Rust (Keep Data)
echo ============================================================
echo.
echo Target folder: "%~dp0"
echo This script ONLY updates program files and keeps ALL your data:
echo   - session.json, prefs.json, cache_*.json
echo   - WebView2Data\ (login cookies)
echo   - media\ (custom splash GIF/MP4)
echo.

powershell -NoProfile -ExecutionPolicy Bypass -Command ^
  "$ErrorActionPreference = 'Stop';" ^
  "$ProgressPreference = 'SilentlyContinue';" ^
  "[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12;" ^
  "$appDir = '%~dp0'.TrimEnd('\');" ^
  "$zipUrl = 'https://github.com/KaiKai8712/LeetifyStatsPC/releases/download/V4-Rust/aa_Download_This_LeetifyStatsPC_V4_Rust.zip';" ^
  "Write-Host '[1/4] Closing running LeetifyStatsPC.exe (if any)...';" ^
  "Get-Process -Name 'LeetifyStatsPC' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue;" ^
  "Start-Sleep -Milliseconds 600;" ^
  "$tmpZip = Join-Path $env:TEMP ('LeetifyStatsPC_V4Rust_' + [DateTime]::UtcNow.Ticks + '.zip');" ^
  "$tmpDir = Join-Path $env:TEMP ('LeetifyStatsPC_V4Rust_' + [DateTime]::UtcNow.Ticks);" ^
  "Write-Host '[2/4] Downloading V4-Rust release from GitHub...';" ^
  "Invoke-WebRequest -Uri $zipUrl -OutFile $tmpZip -UseBasicParsing;" ^
  "Write-Host '[3/4] Extracting and updating program files (preserving user data)...';" ^
  "Expand-Archive -LiteralPath $tmpZip -DestinationPath $tmpDir -Force;" ^
  "foreach ($f in @('LeetifyStatsPC.exe','dashboard.html','app.ico')) {" ^
  "  $hit = Get-ChildItem -LiteralPath $tmpDir -Filter $f -Recurse -File | Select-Object -First 1;" ^
  "  if ($hit) { Copy-Item -LiteralPath $hit.FullName -Destination (Join-Path $appDir $f) -Force; Write-Host ('  Updated: ' + $f) }" ^
  "}" ^
  "Remove-Item -LiteralPath $tmpDir -Recurse -Force -ErrorAction SilentlyContinue;" ^
  "Remove-Item -LiteralPath $tmpZip -Force -ErrorAction SilentlyContinue;" ^
  "Write-Host '[4/4] Done! Launching LeetifyStatsPC V4-Rust...';" ^
  "Start-Process -FilePath (Join-Path $appDir 'LeetifyStatsPC.exe') -WorkingDirectory $appDir;"

if errorlevel 1 (
  echo.
  echo [ERROR] Upgrade failed. Please check your internet connection and try again.
  pause
  exit /b 1
)
echo.
echo Done! All sessions, preferences, caches, and WebView2 login data were preserved.
timeout /t 3 >nul
endlocal
