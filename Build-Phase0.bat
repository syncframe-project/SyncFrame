@echo off
setlocal enabledelayedexpansion
echo === SyncFrame 2.0 (Phase 0: C++20 + Qt 6 QML/RHI + GPU Shaders) ===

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
    echo Install Qt 6.8+ ^(with Qt Shader Tools^) or push to GitHub to build automatically via Actions!
    pause
    exit /b 1
)

echo [INFO] Using Qt 6 at: %QT_DIR%
set "PATH=%QT_DIR%\bin;%PATH%"

cmake -B build -DCMAKE_BUILD_TYPE=Release -DCMAKE_PREFIX_PATH="%QT_DIR%"
if errorlevel 1 (
    echo [ERROR] CMake configure failed.
    pause
    exit /b 1
)

cmake --build build --config Release --parallel
if errorlevel 1 (
    echo [ERROR] Build failed.
    pause
    exit /b 1
)

echo.
echo === Running C++20 Phase 0 Unit Tests ===
ctest --test-dir build -C Release --output-on-failure
if errorlevel 1 (
    echo [ERROR] Unit tests failed.
    pause
    exit /b 1
)

set "EXE_DIR=build"
if exist "build\Release\SyncFrame.exe" set "EXE_DIR=build\Release"

echo.
echo === Deploying Qt 6 Runtime DLLs (LGPL Dynamic Link) ===
"%QT_DIR%\bin\windeployqt.exe" --release --qmldir qml "%EXE_DIR%\SyncFrame.exe"

echo.
echo [SUCCESS] Built %EXE_DIR%\SyncFrame.exe!
echo Launching SyncFrame 2.0 Phase 0...
start "" "%EXE_DIR%\SyncFrame.exe"
endlocal
