@echo off
cd /d "%~dp0src\Genesis.Web"
call npm install --no-audit --no-fund
if errorlevel 1 goto failed
call npm run build
if errorlevel 1 goto failed
exit /b 0
:failed
echo.
echo The front end did not build. It needs Node 22.12 or newer.
pause
exit /b 1
