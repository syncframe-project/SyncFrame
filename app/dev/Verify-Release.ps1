# SyncFrame v1.0.0 Release Integrity & Checksum Verifier
param([string]$AppDir = (Split-Path $PSScriptRoot -Parent))

$ErrorActionPreference = "Stop"
$RootDir = Split-Path $AppDir -Parent
Write-Host "=== SyncFrame v1.0.0 Release Verification ===" -ForegroundColor Cyan

$targets = @(
    @{ Base=$RootDir; Rel="SyncFrame.exe" },
    @{ Base=$RootDir; Rel="SyncFrame.vbs" },
    @{ Base=$AppDir;  Rel="SyncFrame.bat" },
    @{ Base=$AppDir;  Rel="SyncFrameCoreV1_1.dll" },
    @{ Base=$AppDir;  Rel="assets\logo.png" },
    @{ Base=$AppDir;  Rel="assets\SyncFrame.ico" }
)
$outLines = New-Object System.Collections.Generic.List[string]
foreach ($t in $targets) {
    $fp = Join-Path $t.Base $t.Rel
    $disp = if ($t.Base -eq $AppDir) { "app\$($t.Rel)" } else { $t.Rel }
    if (Test-Path $fp) {
        $h = (Get-FileHash $fp -Algorithm SHA256).Hash
        $sz = (Get-Item $fp).Length
        $ln = "$h  $disp ($sz bytes)"
        $outLines.Add($ln)
        Write-Host "  [HASH] $ln" -ForegroundColor Green
    } else {
        Write-Host "  [INFO] $disp not built yet (optional / auto-compiled on first run)" -ForegroundColor Yellow
    }
}

$sumPath = Join-Path $RootDir "SHA256SUMS.txt"
[IO.File]::WriteAllLines($sumPath, $outLines, [Text.Encoding]::UTF8)
Write-Host "[OK] Saved checksums to $sumPath" -ForegroundColor Cyan

$runner = Join-Path $PSScriptRoot "Run-SyncFrameTests.ps1"
if (Test-Path $runner) { & $runner -BatPath (Join-Path $AppDir "SyncFrame.bat") }
