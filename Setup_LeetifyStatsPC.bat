@echo off
chcp 65001 >nul
setlocal EnableExtensions
title LeetifyStatsPC Setup

set "APP_DIR=%~dp0"
set "EXE_PATH=%APP_DIR%LeetifyStatsPC.exe"

if not exist "%EXE_PATH%" (
  echo [ERROR] LeetifyStatsPC.exe not found in "%APP_DIR%".
  pause
  exit /b 1
)

echo ========================================================
echo   LeetifyStatsPC - One-Click Setup & Launcher
echo ========================================================
echo.

REM 1. Check Microsoft Edge WebView2 Runtime in Registry
set "WV2_OK=0"
reg query "HKLM\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}" /v pv >nul 2>&1 && set "WV2_OK=1"
reg query "HKCU\Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}" /v pv >nul 2>&1 && set "WV2_OK=1"

if "%WV2_OK%"=="1" (
  echo [OK] Microsoft Edge WebView2 Runtime detected.
) else (
  echo [WARN] WebView2 Runtime not detected.
  echo Opening official Microsoft WebView2 Runtime download page...
  start "" "https://developer.microsoft.com/microsoft-edge/webview2/"
  echo Please install WebView2 Runtime, then re-run Setup_LeetifyStatsPC.bat.
  pause
  exit /b 1
)

REM 2. Create Desktop Shortcut
powershell -NoProfile -ExecutionPolicy Bypass -Command "$ws = New-Object -ComObject WScript.Shell; $lnk = $ws.CreateShortcut([Environment]::GetFolderPath('Desktop') + '\LeetifyStatsPC.lnk'); $lnk.TargetPath = '%EXE_PATH%'; $lnk.WorkingDirectory = '%APP_DIR%'; if (Test-Path '%APP_DIR%_internal\ui\app.ico') { $lnk.IconLocation = '%APP_DIR%_internal\ui\app.ico' } elseif (Test-Path '%APP_DIR%ui\app.ico') { $lnk.IconLocation = '%APP_DIR%ui\app.ico' } elseif (Test-Path '%APP_DIR%app.ico') { $lnk.IconLocation = '%APP_DIR%app.ico' }; $lnk.Save()" >nul 2>&1
if "%ERRORLEVEL%"=="0" (
  echo [OK] Desktop shortcut created: LeetifyStatsPC
) else (
  echo [INFO] Skipped desktop shortcut creation.
)

REM 3. Launch App (optional /nopause for automated tests)
echo.
if /I "%~1"=="/nopause" exit /b 0
echo Starting LeetifyStatsPC... (You can enable CS2 GSI in 1 click inside the app.)
start "" "%EXE_PATH%"
exit /b 0
