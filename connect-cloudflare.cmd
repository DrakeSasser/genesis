@echo off
setlocal
cd /d "%~dp0"
set WRANGLER_HIDE_BANNER=true
set WRANGLER_SEND_METRICS=false
set TOOL=wrangler@4.177.0

echo This connects Genesis to your Cloudflare account, so the player site can update by itself.
echo You only need to do it once, or again if Genesis says to sign in. It needs Node 22.19 or newer.
echo.
echo Step 1 of 2: sign in to Cloudflare in the browser window that opens.
echo.
call npx --yes %TOOL% login
if errorlevel 1 goto failed
if exist world\site.json (
  echo.
  echo Signed in. Your site is already set up, so there is nothing else to do.
  pause
  exit /b 0
)

:name
echo.
echo Step 2 of 2: name the site. Players will see it in their link, as name.pages.dev
echo Use small letters, numbers and dashes, and nothing that gives away a secret.
set PROJECT=
set /p PROJECT=Site name: 
echo(%PROJECT%| findstr /r /x "[abcdefghijklmnopqrstuvwxyz0123456789][abcdefghijklmnopqrstuvwxyz0123456789-]*" >nul
if errorlevel 1 (
  echo That name has something other than small letters, numbers and dashes.
  goto name
)
call npx --yes %TOOL% pages project create %PROJECT% --production-branch main
if errorlevel 1 (
  echo.
  choice /m "If you made this site before, press Y to use it. Press N to pick another name"
  if errorlevel 2 goto name
)
if not exist world mkdir world
> world\site.json echo { "project": "%PROJECT%" }
echo.
echo Connected. In Genesis, open Players and click Publish.
pause
exit /b 0

:failed
echo.
echo That didn't work. Check that Node 22.19 or newer is installed, then try again.
pause
exit /b 1
