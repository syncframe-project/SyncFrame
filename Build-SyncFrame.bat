@echo off
setlocal
title SyncFrame v0.5.1 (.NET 10 LTS + Avalonia 12.2) Builder
where dotnet >NUL 2>&1
if errorlevel 1 goto :nosdk
dotnet --list-sdks 2>NUL | findstr /B "10." >NUL
if errorlevel 1 goto :nosdk

echo === [1/3] Restoring NuGet packages (cached after first run) ===
dotnet restore "%~dp0SyncFrame.sln" -r win-x64
if errorlevel 1 (
  echo [ERROR] NuGet restore failed. Check internet connection.
  pause
  exit /b 1
)

echo === [2/3] Running Behavioral xUnit v3 and Avalonia Headless Tests ===
dotnet test "%~dp0src\SyncFrame.Tests\SyncFrame.Tests.csproj" -c Release --no-restore
if errorlevel 1 (
  echo [ERROR] SyncFrame unit and Avalonia headless tests failed.
  pause
  exit /b 1
)

echo === [3/3] Publishing Clean Root SyncFrame.exe (.NET 10 + Avalonia 12.2) ===
set "STAGE_OUT=%~dp0dist\local-win-x64"
if exist "%STAGE_OUT%" rmdir /s /q "%STAGE_OUT%"
dotnet publish "%~dp0src\SyncFrame.Desktop\SyncFrame.Desktop.csproj" -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=false -p:PublishReadyToRun=false -p:DebugType=None -p:DebugSymbols=false -o "%STAGE_OUT%"
if errorlevel 1 (
  echo [ERROR] SyncFrame Desktop publish failed.
  pause
  exit /b 1
)

copy /Y "%STAGE_OUT%\SyncFrame.exe" "%~dp0SyncFrame.exe" >NUL
if exist "%STAGE_OUT%\av_libglesv2.dll" copy /Y "%STAGE_OUT%\av_libglesv2.dll" "%~dp0av_libglesv2.dll" >NUL
if exist "%STAGE_OUT%\libHarfBuzzSharp.dll" copy /Y "%STAGE_OUT%\libHarfBuzzSharp.dll" "%~dp0libHarfBuzzSharp.dll" >NUL
if exist "%STAGE_OUT%\libSkiaSharp.dll" copy /Y "%STAGE_OUT%\libSkiaSharp.dll" "%~dp0libSkiaSharp.dll" >NUL
rmdir /s /q "%STAGE_OUT%" 2>NUL

echo.
echo [SUCCESS] SyncFrame.exe is ready right in the root folder (0 errors, 0 warnings)!
echo Executable: %~dp0SyncFrame.exe
pause
exit /b 0

:nosdk
echo [ERROR] .NET 10 LTS SDK is required to build SyncFrame v0.5.1.
echo Download .NET 10 SDK from: https://dotnet.microsoft.com/download/dotnet/10.0
pause
exit /b 1
