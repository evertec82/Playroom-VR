@echo off
rem PlayroomNative: one-step install (tools, dump detection, AnyKyty build, game conversion). See install.ps1.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1" %*
set "RC=%ERRORLEVEL%"
pause
exit /b %RC%
