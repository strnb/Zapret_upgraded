@echo off
cd /d "%~dp0"
net session >nul 2>&1
if %errorlevel% neq 0 (
    powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)
sc stop zapret >nul 2>&1
sc delete zapret >nul 2>&1
schtasks /Delete /TN "Zapret Tray" /F >nul 2>&1
taskkill /IM winws.exe /F >nul 2>&1
taskkill /IM ZapretTray.exe /F >nul 2>&1
echo Uninstalled. Service, tray task and processes removed.
pause