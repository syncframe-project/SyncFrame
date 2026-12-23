@echo off
title SyncFrame Next-Gen Builder v0.1.0
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0dev\Build.ps1"
set "BUILD_EC=%errorlevel%"
echo.
if "%BUILD_EC%"=="0" goto :ok
echo [ERROR] Build or tests failed - exit code %BUILD_EC%. See output above.
goto :done
:ok
echo [SUCCESS] SyncFrame.exe v0.1.0 - Phase 3 Complete is ready!
:done
pause
