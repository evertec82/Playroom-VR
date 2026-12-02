@echo off
rem PlayroomNative: start the AnyKyty build with stutter telemetry (AnyKyty docs/user/ANYKYTY.md).
rem Writes Logs\measure_<date>_<time>\videoout.jsonl and session.log; analyse with
rem   python References\simnJS_AnyKyty\tools\kyty_pipeline_stalls.py <dir>\videoout.jsonl <dir>\session.log --top 10
setlocal
rem Left mouse drag with the cursor free = touchpad swipe (see Source\input\anyps5-input.PPSA01325.ini).
if not defined ANYPS5_MOUSE_TOUCHPAD set "ANYPS5_MOUSE_TOUCHPAD=1"
set "ROOT=%~dp0.."
for /f %%t in ('powershell -NoProfile -Command "Get-Date -Format yyyyMMdd_HHmmss"') do set "STAMP=%%t"
set "MDIR=%ROOT%\Logs\measure_%STAMP%"
mkdir "%MDIR%" 2>nul
set "APS5_VIDEOOUT_TELEMETRY_DIR=%MDIR%"
set "KYTY_SESSION_LOG=%MDIR%\session.log"
if not defined KYTY_PIPELINE_STALL_LOG_MS set "KYTY_PIPELINE_STALL_LOG_MS=16"
cd /d "%ROOT%\Output\anykyty" || exit /b 1
"%ROOT%\Output\anykyty\AstroPlayroom.exe" %* > "%MDIR%\run.log" 2>&1
echo AstroPlayroom exited with code %ERRORLEVEL% (telemetry: %MDIR%)
