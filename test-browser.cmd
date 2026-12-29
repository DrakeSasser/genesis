@echo off
cd /d "%~dp0"
rem Needs Python. The first run gets a browser to test with, which is a large download.
python -m pip install --quiet -r tests\browser\requirements.txt || goto end
python -m playwright install chromium || goto end
python tests\browser\run.py %*
:end
pause
