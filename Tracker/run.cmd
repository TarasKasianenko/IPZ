@echo off
REM Запуск трекера у Windows: за потреби ставить uv, створює .venv з Python 3.13 і залежностями, потім запускає tracker.py.
setlocal
cd /d "%~dp0"

REM Середовище вже є — одразу запуск.
if exist ".venv\Scripts\python.exe" goto run

where uv >nul 2>nul
if not errorlevel 1 goto create
echo Installing uv...
powershell -NoProfile -ExecutionPolicy Bypass -Command "irm https://astral.sh/uv/install.ps1 | iex"
if errorlevel 1 goto failed
set "PATH=%USERPROFILE%\.local\bin;%PATH%"

:create
rem A managed Python, because Windows can deny the Microsoft Store one camera access.
uv venv --python-preference only-managed --python 3.13 .venv
if errorlevel 1 goto failed
uv pip install --python .venv\Scripts\python.exe -r requirements.txt
if errorlevel 1 goto failed

REM Оновлення залежностей і запуск; при помилці вікно не закривається, щоб було видно повідомлення.
:run
set "PATH=%USERPROFILE%\.local\bin;%PATH%"
where uv >nul 2>nul && uv pip install -q --python .venv\Scripts\python.exe -r requirements.txt
".venv\Scripts\python.exe" tracker.py --show %*
if errorlevel 1 pause
exit /b %errorlevel%

REM Невдале встановлення: прибираємо недороблене середовище.
:failed
echo Setup failed.
if exist .venv rmdir /s /q .venv
pause
exit /b 1
