@echo off
setlocal
cd /d "%~dp0"
if not exist "src\Genesis.Api\wwwroot\index.html" set GENESIS_BUILD=1
if not exist "src\Genesis.Api\player\player.html" set GENESIS_BUILD=1
if not exist "src\Genesis.Api\worker\worker.js" set GENESIS_BUILD=1
if defined GENESIS_BUILD (
  call build-web.cmd
  if errorlevel 1 exit /b 1
)
dotnet run --project src\Genesis.Api -- --Genesis:OpenBrowser true
if errorlevel 1 pause
