@echo off
title SyncFrame v0.4.0-rc1 Builder
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0dev\Build.ps1"
set "BUILD_EC=%errorlevel%"
echo.
if "%BUILD_EC%"=="0" goto :ok
echo [ERROR] Build or tests failed - exit code %BUILD_EC%. See output above.
goto :done
:ok
echo [SUCCESS] SyncFrame.exe v0.4.0-rc1 is ready!
:done
pause
