@echo off
cd /d "%~dp0.."
powershell -NoProfile -ExecutionPolicy Bypass -Command "if (Test-Path 'src\dashboard_bundle.zip') { Remove-Item 'src\dashboard_bundle.zip' -Force }; Compress-Archive -Path 'dashboard' -DestinationPath 'src\dashboard_bundle.zip' -Force"
"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /win32icon:app.ico /resource:src\dashboard_bundle.zip,LeetifyStatsPC.dashboard_bundle.zip /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Net.Http.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Security.dll /r:"C:\Windows\System32\WinMetadata\Windows.Media.winmd" /r:"C:\Windows\System32\WinMetadata\Windows.Foundation.winmd" /r:"C:\Windows\System32\WinMetadata\Windows.Storage.winmd" /r:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.dll" /r:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.InteropServices.WindowsRuntime.dll" /r:Microsoft.Web.WebView2.Core.dll /r:Microsoft.Web.WebView2.WinForms.dll /out:LeetifyStatsPC.exe src\Main\*.cs
if errorlevel 1 (
  echo BUILD FAILED
  if /I not "%~1"=="/nopause" pause
  exit /b 1
)
echo BUILD OK: LeetifyStatsPC.exe
if /I not "%~1"=="/nopause" pause
