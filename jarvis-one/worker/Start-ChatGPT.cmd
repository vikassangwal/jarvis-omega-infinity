@echo off
setlocal
cd /d "%~dp0"
set "PYTHONUTF8=1"
echo ChatGPT Manager - local Codex sign-in required
echo Closing this window stops this session. Leave sites blank to disable website reading.
set "SITE_HOSTS="
set /p "SITE_HOSTS=Allowed site hosts, comma separated (example: www.python.org): "
if exist "%LOCALAPPDATA%\Programs\Python\Python315\python.exe" (
 "%LOCALAPPDATA%\Programs\Python\Python315\python.exe" -I -B day_worker.py --chatgpt
) else (
 py -3 -I -B day_worker.py --chatgpt
)
if errorlevel 1 pause
endlocal
