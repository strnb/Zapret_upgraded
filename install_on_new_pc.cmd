@echo off
setlocal
cd /d "%~dp0"
net session >nul 2>&1
if %errorlevel% neq 0 (
    powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)
echo Installing zapret (strategy: ALT12 TUNED)...
call set_strategy.cmd "general (ALT12 TUNED).bat"
sc failure zapret reset= 86400 actions= restart/5000/restart/10000/restart/30000 >nul
schtasks /Create /TN "Zapret Tray" /TR "\"%~dp0tray\ZapretTray.exe\"" /SC ONLOGON /RL HIGHEST /F >nul
start "" "%~dp0tray\ZapretTray.exe"
echo.
echo Done. Service + tray installed, autostart enabled.
pause