@echo off
cd /d "%~dp0"
net session >nul 2>&1
if %errorlevel% neq 0 (
    powershell -NoProfile -Command "Start-Process -FilePath \"%~f0\" -Verb RunAs"
    exit /b
)
sc stop zapret >nul 2>&1
ping -n 3 127.0.0.1 >nul
sc delete zapret >nul 2>&1
schtasks /Delete /TN "Zapret Tray" /F >nul 2>&1
taskkill /IM ZapretTray.exe /F >nul 2>&1
taskkill /IM winws.exe /F >nul 2>&1
sc stop "WinDivert" >nul 2>&1
sc delete "WinDivert" >nul 2>&1
sc stop "WinDivert14" >nul 2>&1
sc delete "WinDivert14" >nul 2>&1
echo Uninstalled. Service, tray task, driver and processes removed.
echo Files are left in "%ProgramFiles%\Zapret"; delete that folder manually if you want.
if /i not "%~1"=="-y" pause
