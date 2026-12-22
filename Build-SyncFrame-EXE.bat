@echo off & setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0app\dev\Build-Exe.ps1"
echo.
pause
