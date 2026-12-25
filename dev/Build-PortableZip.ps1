# SyncFrame v0.2.1 Portable Release Packager (Generates GitHub Release ZIP + SHA256SUMS.txt for 1-Click Self-Updater)
$ErrorActionPreference = "Stop"
$RootDir = Split-Path $PSScriptRoot -Parent
$AppDir  = Join-Path $RootDir "app"
$Version = "v0.2.1"
$DistDir = Join-Path $RootDir "dist"
$Stage   = Join-Path $DistDir ("SyncFrame_" + $Version)
$ZipOut  = Join-Path $DistDir ("SyncFrame_" + $Version + "_Portable.zip")

Write-Host "=== Building & Packaging SyncFrame $Version Portable Release ===" -ForegroundColor Cyan
& (Join-Path $PSScriptRoot "Build.ps1")

if (Test-Path $Stage) { Remove-Item $Stage -Recurse -Force }
if (Test-Path $ZipOut) { Remove-Item $ZipOut -Force }
New-Item -ItemType Directory -Path (Join-Path $Stage "app\assets") -Force | Out-Null
New-Item -ItemType Directory -Path (Join-Path $Stage "app\bin") -Force | Out-Null

Copy-Item (Join-Path $RootDir "SyncFrame.exe") $Stage -Force
Copy-Item (Join-Path $AppDir "assets\*") (Join-Path $Stage "app\assets") -Recurse -Force
if (Test-Path (Join-Path $AppDir "bin\SyncFrameLink.apk")) {
    Copy-Item (Join-Path $AppDir "bin\SyncFrameLink.apk") (Join-Path $Stage "app\bin") -Force
}
foreach ($doc in @("README.md", "CHANGELOG.md", "LICENSE")) {
    $dp = Join-Path $RootDir $doc
    if (Test-Path $dp) { Copy-Item $dp $Stage -Force }
}

Compress-Archive -Path (Join-Path $Stage "*") -DestinationPath $ZipOut -CompressionLevel Optimal

$zipHash = (Get-FileHash $ZipOut -Algorithm SHA256).Hash
$exeHash = (Get-FileHash (Join-Path $RootDir "SyncFrame.exe") -Algorithm SHA256).Hash
$sumLines = @(
    "$zipHash  $(Split-Path $ZipOut -Leaf)",
    "$exeHash  SyncFrame.exe"
)
$sumPath = Join-Path $DistDir "SHA256SUMS.txt"
[IO.File]::WriteAllLines($sumPath, $sumLines, [Text.Encoding]::UTF8)

Write-Host "[OK] Release ZIP : $ZipOut" -ForegroundColor Green
Write-Host "[OK] Checksums   : $sumPath" -ForegroundColor Green
Write-Host "Upload BOTH files to your GitHub Release so 1-Click In-App Self-Update works automatically!" -ForegroundColor Cyan
