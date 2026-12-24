# SyncFrame Next-Gen v0.2.0 Integrity, Build & Test Verifier
$ErrorActionPreference = "Stop"
$RootDir = Split-Path $PSScriptRoot -Parent
$AppDir  = Join-Path $RootDir "app"

Write-Host "=== SyncFrame Next-Gen v0.2.0 Verification ===" -ForegroundColor Cyan
& (Join-Path $PSScriptRoot "Build.ps1")

$targets = @(
    @{ Base=$RootDir; Rel="SyncFrame.exe" },
    @{ Base=$AppDir;  Rel="assets\logo.png" },
    @{ Base=$AppDir;  Rel="assets\SyncFrame.ico" }
)
$lines = New-Object System.Collections.Generic.List[string]
foreach ($t in $targets) {
    $fp = Join-Path $t.Base $t.Rel
    if (Test-Path $fp) {
        $h = (Get-FileHash $fp -Algorithm SHA256).Hash
        $sz = (Get-Item $fp).Length
        $disp = if ($t.Base -eq $AppDir) { "app\$($t.Rel)" } else { $t.Rel }
        $ln = "$h  $disp ($sz bytes)"
        $lines.Add($ln)
        Write-Host "  [HASH] $ln" -ForegroundColor Green
    }
}
$sumPath = Join-Path $RootDir "SHA256SUMS.txt"
[IO.File]::WriteAllLines($sumPath, $lines, [Text.Encoding]::UTF8)
Write-Host "[OK] Saved checksums to $sumPath" -ForegroundColor Cyan
