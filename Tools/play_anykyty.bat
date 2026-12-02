@echo off
rem PlayroomNative: start the AnyKyty build of Astro's Playroom (Output\anykyty, made by Tools\build_anykyty_game.ps1).
rem The console output is also written to Logs\anykyty_run.log.
setlocal
rem Left mouse drag with the cursor free = touchpad swipe (see Source\input\anyps5-input.PPSA01325.ini).
if not defined ANYPS5_MOUSE_TOUCHPAD set "ANYPS5_MOUSE_TOUCHPAD=1"
set "ROOT=%~dp0.."
cd /d "%ROOT%\Output\anykyty" || exit /b 1
"%ROOT%\Output\anykyty\AstroPlayroom.exe" %* > "%ROOT%\Logs\anykyty_run.log" 2>&1
set "RC=%ERRORLEVEL%"
echo AstroPlayroom exited with code %RC% (log: Logs\anykyty_run.log)
exit /b %RC%
