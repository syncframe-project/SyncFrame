@echo off
setlocal
title SyncFrame v0.5.0-p5 (.NET 10 LTS + WebView2) Builder
where dotnet >NUL 2>&1
if errorlevel 1 goto :nosdk
dotnet --list-sdks 2>NUL | findstr /B "10." >NUL
if errorlevel 1 goto :nosdk

echo === Building and Testing SyncFrame.Net10 (.NET 10 LTS + C# 14 + WebView2) ===
dotnet test "%~dp0next-gen\SyncFrame.Net10\SyncFrame.Tests\SyncFrame.Tests.csproj" -c Release
if errorlevel 1 (
  echo [ERROR] .NET 10 unit tests failed.
  pause
  exit /b 1
)
dotnet build "%~dp0next-gen\SyncFrame.Net10\SyncFrame.App\SyncFrame.App.csproj" -c Release
if errorlevel 1 (
  echo [ERROR] .NET 10 App build failed.
  pause
  exit /b 1
)
echo [SUCCESS] SyncFrame.NextGen (.NET 10 + WebView2) built and tested cleanly!
echo Output EXE: %~dp0next-gen\SyncFrame.Net10\SyncFrame.App\bin\Release\net10.0-windows\SyncFrame.NextGen.exe
pause
exit /b 0

:nosdk
echo [INFO] .NET 10 LTS SDK is not installed on this PC yet (only .NET Runtime was found, or dotnet is missing).
echo You do NOT need this file to run SyncFrame.exe - use Build-SyncFrame.bat instead!
echo To build the next-gen .NET 10 WebView2 host locally, install .NET 10 SDK from:
echo   https://dotnet.microsoft.com/download/dotnet/10.0
echo Or push to GitHub to let GitHub Actions build SyncFrame.NextGen.exe automatically.
pause
exit /b 1
