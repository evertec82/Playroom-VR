@echo off
setlocal
"%~dp0PlayroomNative.exe" --play --vr %*
exit /b %ERRORLEVEL%
