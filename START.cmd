@echo off
setlocal
cd /d "%~dp0"
echo Phoenix + Sunbird Friends Pack
if not exist "%~dp0Phoenix-Sunbird-Setup.exe" (
  echo Setup EXE is missing. Read README.md or run BUILD.cmd to build from source.
  pause
  exit /b 1
)
start "" "%~dp0Phoenix-Sunbird-Setup.exe"
endlocal
