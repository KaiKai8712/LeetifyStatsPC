@echo off
chcp 65001 >nul
setlocal EnableExtensions

set "ROOT=%~dp0.."
pushd "%ROOT%"

echo === 1. Compiling LeetifyStatsPC.exe ===
call "src\rebuild_LeetifyStatsPC.bat" /nopause
if errorlevel 1 (
  echo [ERROR] Build failed!
  popd
  exit /b 1
)

echo === 2. Assembling ultra-clean portable package: dist\LeetifyStatsPC ===
set "DIST=dist\LeetifyStatsPC"
if exist "%DIST%" rmdir /s /q "%DIST%"
mkdir "%DIST%\_internal\ui"

copy /y "LeetifyStatsPC.exe" "%DIST%\" >nul
copy /y "Setup_LeetifyStatsPC.bat" "%DIST%\" >nul

copy /y "Microsoft.Web.WebView2.Core.dll" "%DIST%\_internal\" >nul
copy /y "Microsoft.Web.WebView2.WinForms.dll" "%DIST%\_internal\" >nul
copy /y "WebView2Loader.dll" "%DIST%\_internal\" >nul

copy /y "dashboard.html" "%DIST%\_internal\ui\" >nul
copy /y "app.ico" "%DIST%\_internal\ui\" >nul
xcopy /e /i /q /y "dashboard" "%DIST%\_internal\ui\dashboard" >nul

echo === 3. Creating Zip Release: dist\LeetifyStatsPC_BetaV4.zip ===
if exist "dist\LeetifyStatsPC_BetaV4.zip" del /f /q "dist\LeetifyStatsPC_BetaV4.zip"
powershell -NoProfile -ExecutionPolicy Bypass -Command "Compress-Archive -Path 'dist\LeetifyStatsPC' -DestinationPath 'dist\LeetifyStatsPC_BetaV4.zip' -Force"

echo === 4. Ultra-Clean Root Layout ===
dir /b "%DIST%"
echo PORTABLE_BUILD_OK=%DIST%

popd
if /I not "%~1"=="/nopause" pause
exit /b 0
