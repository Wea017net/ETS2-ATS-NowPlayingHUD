@echo off
rem Installs the plugin and the HUD mod into American Truck Simulator / Euro Truck Simulator 2.
rem The same as the ATS / ETS2 items at the top of the tray menu. Run with the games closed.
rem   install.bat          both games (whichever are installed)
rem   install.bat ets2     only one game (ats / ets2)
rem   install.bat ats uninstall
setlocal EnableExtensions
cd /d "%~dp0"

set "GAME=%~1"
if "%GAME%"=="" set "GAME=all"
set "VERB=install"
if /i "%~2"=="uninstall" set "VERB=uninstall"
set "OK="
for %%g in (all ats ets2) do if /i "%GAME%"=="%%g" set "OK=1"
if not defined OK (
    echo usage: install.bat [all^|ats^|ets2] [uninstall]
    exit /b 1
)

set "APP=%~dp0dist\app\ETS2-ATS-NowPlayingHUD.exe"
if not exist "%APP%" (
    echo not found: %APP%
    echo Build it first with build.ps1.
    exit /b 1
)
rem the app shows the result (and asks for administrator rights if the game folder needs them)
start "" /wait "%APP%" --%VERB% %GAME%
exit /b %errorlevel%
