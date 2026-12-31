@echo off
setlocal enabledelayedexpansion
echo === SyncFrame 2.0 (Phase 0 + Lumina Motion 2.0) ===

set "QT_DIR="
if not "%Qt6_DIR%"=="" set "QT_DIR=%Qt6_DIR%"
if "%QT_DIR%"=="" (
    for /d %%V in ("C:\Qt\6.*") do (
        for /d %%K in ("%%V\msvc2022_64" "%%V\msvc2019_64" "%%V\mingw_64") do (
            if exist "%%K\bin\windeployqt.exe" set "QT_DIR=%%K"
        )
    )
)

if "%QT_DIR%"=="" (
    echo [ERROR] Qt 6 was not found in C:\Qt\6.* or %%Qt6_DIR%%.
    echo Push to GitHub branch v2-phase0 to build automatically via GitHub Actions!
    pause
    exit /b 1
)

set "PATH=%QT_DIR%\bin;%PATH%"
cmake -B build -G Ninja -DCMAKE_BUILD_TYPE=Release -DCMAKE_PREFIX_PATH="%QT_DIR%"
if errorlevel 1 ( pause & exit /b 1 )

cmake --build build --parallel
if errorlevel 1 ( pause & exit /b 1 )

ctest --test-dir build --output-on-failure
if errorlevel 1 ( pause & exit /b 1 )

if exist "dist\SyncFrame_v2_Phase0" rmdir /s /q "dist\SyncFrame_v2_Phase0"
mkdir "dist\SyncFrame_v2_Phase0\runtime"
copy /y "build\SyncFrame.exe" "dist\SyncFrame_v2_Phase0\SyncFrame.exe" >nul
copy /y "build\SyncFrameCore.exe" "dist\SyncFrame_v2_Phase0\runtime\SyncFrameCore.exe" >nul
xcopy /e /i /y "assets" "dist\SyncFrame_v2_Phase0\assets" >nul

"%QT_DIR%\bin\windeployqt.exe" --release --no-translations --no-compiler-runtime --qmldir qml "dist\SyncFrame_v2_Phase0\runtime\SyncFrameCore.exe"

echo [SUCCESS] Launching dist\SyncFrame_v2_Phase0\SyncFrame.exe ...
start "" "dist\SyncFrame_v2_Phase0\SyncFrame.exe"
endlocal
