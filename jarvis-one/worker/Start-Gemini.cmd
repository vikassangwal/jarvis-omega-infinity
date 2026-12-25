@echo off
setlocal
cd /d "%~dp0"
set "PYTHONUTF8=1"
echo Gemini Manager - sign in with Google in Antigravity CLI first (agy login)
echo Closing this window stops this session. Leave sites blank to disable website reading.
set "SITE_HOSTS="
set /p "SITE_HOSTS=Allowed site hosts, comma separated (example: www.python.org): "
if exist "%LOCALAPPDATA%\Programs\Python\Python315\python.exe" (
 "%LOCALAPPDATA%\Programs\Python\Python315\python.exe" -I -B day_worker.py --gemini
) else (
 py -3 -I -B day_worker.py --gemini
)
if errorlevel 1 pause
endlocal
