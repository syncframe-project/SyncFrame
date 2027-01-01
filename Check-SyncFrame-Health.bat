@echo off
chcp 65001 >nul
title SyncFrame 2.0 - Pre-Push Health Checker
echo ========================================================================
echo   SyncFrame 2.0 - Local Pre-Push Health Checker (Windows + Android)
echo ========================================================================
echo.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\Check-Health.ps1" -RootDir "%~dp0."
set EXIT_CODE=%ERRORLEVEL%
echo.
if %EXIT_CODE% EQU 0 (
    color 0A
    echo [OK] ALL CHECKS PASSED! Safe to Commit ^& Push in GitHub Desktop.
) else (
    color 0C
    echo [FAIL] Found %EXIT_CODE% error^(s^). Fix the issues above before pushing!
)
echo.
pause
exit /b %EXIT_CODE%
