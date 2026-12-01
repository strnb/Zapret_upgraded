@echo off
setlocal
cd /d "%~dp0"
net session >nul 2>&1
if %errorlevel% neq 0 (
    powershell -NoProfile -Command "Start-Process -FilePath \"%~f0\" -Verb RunAs"
    exit /b
)
set "DEST=%ProgramFiles%\Zapret"
echo Installing zapret to "%DEST%"...
taskkill /IM ZapretTray.exe /F >nul 2>&1
sc stop zapret >nul 2>&1
ping -n 3 127.0.0.1 >nul
taskkill /IM winws.exe /F >nul 2>&1
:: Recreate the driver service from the installed copy, not the old folder.
sc stop "WinDivert" >nul 2>&1
sc delete "WinDivert" >nul 2>&1
sc stop "WinDivert14" >nul 2>&1
sc delete "WinDivert14" >nul 2>&1

:: Copy only the runtime. The source folder stays free for editing and git.
robocopy "%~dp0bin" "%DEST%\bin" /E /NFL /NDL /NJH /NJS >nul
robocopy "%~dp0tray" "%DEST%\tray" /E /NFL /NDL /NJH /NJS >nul
robocopy "%~dp0lists" "%DEST%\lists" /E /XO /NFL /NDL /NJH /NJS >nul
robocopy "%~dp0utils" "%DEST%\utils" /E /NFL /NDL /NJH /NJS >nul
copy /Y "%~dp0*.bat" "%DEST%\" >nul
copy /Y "%~dp0set_strategy.cmd" "%DEST%\" >nul
copy /Y "%~dp0uninstall.cmd" "%DEST%\" >nul
copy /Y "%~dp0LICENSE.txt" "%DEST%\" >nul

if not exist "%DEST%\bin\winws.exe" goto copy_error
if not exist "%DEST%\lists\list-general.txt" goto copy_error

call "%DEST%\set_strategy.cmd" "general (ALT12 TUNED).bat"
schtasks /Create /TN "Zapret Tray" /TR "\"%DEST%\tray\ZapretTray.exe\"" /SC ONLOGON /RL HIGHEST /F >nul
:: Start through the task so install does not wait on the tray process.
schtasks /Run /TN "Zapret Tray" >nul
echo.
echo Done. Service and tray installed to "%DEST%".
if /i not "%~1"=="-y" pause
exit /b 0

:copy_error
echo ERROR: could not copy the files to "%DEST%".
if /i not "%~1"=="-y" pause
exit /b 1
