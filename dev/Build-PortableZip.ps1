# SyncFrame v0.4.0-rc1 Portable Release Packager (Release ZIP + SHA256SUMS.txt + WinGet/Scoop Hash)
param([string]$Version = "v0.4.0-rc1")

$ErrorActionPreference = "Stop"
$RootDir = Split-Path $PSScriptRoot -Parent
$AppDir  = Join-Path $RootDir "app"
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
if (Test-Path (Join-Path $AppDir "plugins")) {
    Copy-Item (Join-Path $AppDir "plugins") (Join-Path $Stage "app\plugins") -Recurse -Force
}
if (Test-Path (Join-Path $AppDir "bin\SyncFrameLink.apk")) {
    Copy-Item (Join-Path $AppDir "bin\SyncFrameLink.apk") (Join-Path $Stage "app\bin") -Force
}
foreach ($doc in @("README.md", "CHANGELOG.md", "LICENSE", "NOTICE", "TRADEMARK.md")) {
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
Write-Host "[INFO] WinGet / Scoop SHA-256: $zipHash" -ForegroundColor Yellow
Write-Host "Upload BOTH files to GitHub Releases so 1-Click Self-Update, WinGet & Scoop stay verified!" -ForegroundColor Cyan
