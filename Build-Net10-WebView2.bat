@echo off
title SyncFrame v0.3.0 (.NET 10 LTS + WebView2) Builder
where dotnet >NUL 2>&1
if errorlevel 1 (
  echo [INFO] .NET 10 SDK is not installed on this PC yet.
  echo Download .NET 10 LTS SDK from https://dotnet.microsoft.com/download/dotnet/10.0
  echo Or push to GitHub to build automatically via GitHub Actions!
  pause
  exit /b 1
)
echo === Building & Testing SyncFrame.Net10 (.NET 10 LTS + C# 14 + WebView2) ===
dotnet test "%~dp0next-gen\SyncFrame.Net10\SyncFrame.Tests\SyncFrame.Tests.csproj" -c Release
if errorlevel 1 (
  echo [ERROR] .NET 10 tests failed.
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
pause
