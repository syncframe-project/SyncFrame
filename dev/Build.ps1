# SyncFrame v0.5.1 — Instant 0ms Privacy Sync, Pure Black AMOLED (#000000), True Translucent Frosty Glass & Zero-Warning .NET 10 Zero-VS Native C# WPF Builder & Test Runner Zero-VS Native C# WPF Builder & Test Runner
param([switch]$SkipTests)

$ErrorActionPreference = "Stop"
$RootDir = Split-Path $PSScriptRoot -Parent
$SrcDir  = Join-Path $RootDir "src"
$AppDir  = Join-Path $RootDir "app"
$IcoPath = Join-Path $AppDir "assets\SyncFrame.ico"
$ManPath = Join-Path $RootDir "app.manifest"
$OutExe  = Join-Path $RootDir "SyncFrame.exe"
$TestExe = Join-Path $PSScriptRoot "SyncFrame.Tests.exe"

$fxCandidates = @(
    "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319",
    "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319"
)
$fxDir = $fxCandidates | Where-Object { Test-Path (Join-Path $_ "csc.exe") } | Select-Object -First 1
if (-not $fxDir) { throw "Built-in .NET Framework 4.8 csc.exe not found on this Windows machine." }

$csc    = Join-Path $fxDir "csc.exe"
$wpfDir = Join-Path $fxDir "WPF"

$refs = @(
    "/r:$fxDir\System.dll",
    "/r:$fxDir\System.Core.dll",
    "/r:$fxDir\System.Drawing.dll",
    "/r:$fxDir\System.Windows.Forms.dll",
    "/r:$fxDir\System.Web.Extensions.dll",
    "/r:$fxDir\System.IO.Compression.dll",
    "/r:$fxDir\System.IO.Compression.FileSystem.dll",
    "/r:$fxDir\System.Xml.dll",
    "/r:$fxDir\System.Xaml.dll",
    "/r:$wpfDir\WindowsBase.dll",
    "/r:$wpfDir\PresentationCore.dll",
    "/r:$wpfDir\PresentationFramework.dll"
)

$coreFiles  = @(Get-ChildItem (Join-Path $SrcDir "Core")     -Filter "*.cs" -Recurse | Sort-Object FullName | ForEach-Object { $_.FullName })
$svcFiles   = @(Get-ChildItem (Join-Path $SrcDir "Services") -Filter "*.cs" -Recurse | Sort-Object FullName | ForEach-Object { $_.FullName })
$audioFiles = @(Get-ChildItem (Join-Path $SrcDir "Audio")    -Filter "*.cs" -Recurse | Sort-Object FullName | ForEach-Object { $_.FullName })
$uiFiles    = @(Get-ChildItem (Join-Path $SrcDir "UI")       -Filter "*.cs" -Recurse | Sort-Object FullName | ForEach-Object { $_.FullName })
$allAppSrc  = $coreFiles + $svcFiles + $audioFiles + $uiFiles

Write-Host "=== Building SyncFrame v0.5.1 (Native C# WPF, $($allAppSrc.Count) source files) ===" -ForegroundColor Cyan

$asmInfo = Join-Path $env:TEMP ("SyncFrameAsm_" + [Guid]::NewGuid().ToString("N") + ".cs")
try {
    $asmSrc = @'
using System.Reflection;
[assembly: AssemblyTitle("SyncFrame")]
[assembly: AssemblyProduct("SyncFrame")]
[assembly: AssemblyDescription("Next-Gen Zero-Install Android to Windows Companion Suite")]
[assembly: AssemblyCompany("SyncFrame Project")]
[assembly: AssemblyCopyright("Copyright (c) 2026 SyncFrame Project. Dual Licensed (GNU AGPLv3 / Commercial).")]
[assembly: AssemblyVersion("0.5.1.0")]
[assembly: AssemblyFileVersion("0.5.1.0")]
'@
    [IO.File]::WriteAllText($asmInfo, $asmSrc, [Text.Encoding]::UTF8)

    # 1. Build self-contained SyncFrame.exe (winexe + embedded icon)
    $appArgs = @("/nologo", "/target:winexe", "/optimize+", "/debug-", "/out:$OutExe") + $refs
    if (Test-Path $IcoPath) { $appArgs += "/win32icon:$IcoPath" }
    if (Test-Path $ManPath) { $appArgs += "/win32manifest:$ManPath" }
    $appArgs += $asmInfo
    $appArgs += $allAppSrc

    & $csc @appArgs
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $OutExe)) { throw "SyncFrame.exe compilation failed (exit $LASTEXITCODE)." }
    $sz = [Math]::Round((Get-Item $OutExe).Length / 1KB, 1)
    Write-Host "[OK] Compiled SyncFrame.exe ($sz KB, native WPF, icon embedded)" -ForegroundColor Green

    # 2. Build & run compiled C# Unit Tests (SyncFrame.Tests.exe)
    if (-not $SkipTests) {
        $themeFiles = @(Get-ChildItem (Join-Path $SrcDir "UI\Theme") -Filter "*.cs" -Recurse | Sort-Object FullName | ForEach-Object { $_.FullName })
        $dexFiles   = @(Get-ChildItem (Join-Path $SrcDir "UI\Dex")   -Filter "*.cs" -Recurse | Sort-Object FullName | ForEach-Object { $_.FullName })
        $testSrc = @((Join-Path $RootDir "tests\SyncFrameTests.cs")) + $themeFiles + $dexFiles + $coreFiles + $svcFiles + $audioFiles
        $testArgs = @("/nologo", "/target:exe", "/optimize+", "/debug-", "/out:$TestExe") + $refs + $testSrc
        & $csc @testArgs
        if ($LASTEXITCODE -ne 0 -or -not (Test-Path $TestExe)) { throw "SyncFrame.Tests.exe compilation failed (exit $LASTEXITCODE)." }
        & $TestExe
        if ($LASTEXITCODE -ne 0) { throw "Unit tests failed (exit $LASTEXITCODE)." }
    }
} finally {
    if (Test-Path $asmInfo) { Remove-Item $asmInfo -Force -ErrorAction SilentlyContinue }
    if (Test-Path $TestExe) { Remove-Item $TestExe -Force -ErrorAction SilentlyContinue }
    foreach ($stale in @(
        (Join-Path $PSScriptRoot "syncframe_error.log"),
        (Join-Path $PSScriptRoot "logs"),
        (Join-Path $RootDir "syncframe_error.log"),
        (Join-Path $RootDir "logs"),
        (Join-Path $AppDir "syncframe_error.log"),
        (Join-Path $AppDir "logs")
    )) {
        if (Test-Path $stale) { Remove-Item $stale -Recurse -Force -ErrorAction SilentlyContinue }
    }
}
