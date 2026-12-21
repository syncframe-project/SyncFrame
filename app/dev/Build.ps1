# SyncFrame Phase 4 Build Tool - Assemble dev/modules/*.ps1 into verified single-file SyncFrame.bat
param(
    [string]$OutBat = (Join-Path (Split-Path $PSScriptRoot -Parent) "SyncFrame.bat"),
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$modDir = Join-Path $PSScriptRoot "modules"
$manPath = Join-Path $modDir "manifest.json"
if (-not (Test-Path $manPath)) { throw "manifest.json not found. Run Split-Modules.ps1 first." }

$man = Get-Content $manPath -Raw -Encoding UTF8 | ConvertFrom-Json
$hdr = [IO.File]::ReadAllText((Join-Path $modDir "00_Header.bat.txt"), [Text.Encoding]::UTF8).TrimEnd()
$sb  = New-Object System.Text.StringBuilder
[void]$sb.AppendLine($hdr)
[void]$sb.AppendLine("")

$slotTag = '#=== ' + '[EXTENSION-SLOT]' + ' ==='
foreach ($pidTag in $man.Order) {
    if ($pidTag -eq $man.ExtensionBefore) { [void]$sb.AppendLine($slotTag) }
    $pFile = Join-Path $modDir "$pidTag.ps1"
    if (-not (Test-Path $pFile)) { throw "Missing module file: $pFile" }
    [void]$sb.AppendLine(([IO.File]::ReadAllText($pFile, [Text.Encoding]::UTF8)).Trim())
    [void]$sb.AppendLine("")
}

$assembled = ($sb.ToString().TrimEnd() + "`r`n") -replace "`r?`n", "`r`n"

# 1. Full PowerShell 5.1 AST validation
$mMarker = '#---' + 'PS---'
$psOnly = $assembled.Substring($assembled.IndexOf($mMarker))
$tks = $null; $errs = $null
[void][System.Management.Automation.Language.Parser]::ParseInput($psOnly, [ref]$tks, [ref]$errs)
if ($errs -and $errs.Count -gt 0) {
    foreach ($er in ($errs | Select-Object -First 5)) {
        Write-Host "AST ERR Line $($er.Extent.StartLineNumber): $($er.Message)" -ForegroundColor Red
    }
    throw "Build aborted: AST syntax errors ($($errs.Count))."
}

# 2. Zero-Duplicate Function Guard
$fnMap = @{}
foreach ($fm in [regex]::Matches($psOnly, '(?m)^function\s+(?:script:)?([A-Za-z0-9_-]+)')) {
    $fn = $fm.Groups[1].Value
    $fnMap[$fn] = if ($fnMap.ContainsKey($fn)) { $fnMap[$fn] + 1 } else { 1 }
}
$dups = @($fnMap.GetEnumerator() | Where-Object { $_.Value -gt 1 } | ForEach-Object { "$($_.Key)($($_.Value))" })
if ($dups.Count -gt 0) { throw "Build aborted: Duplicate functions -> $($dups -join ', ')" }

# 3. PhoneSafety Guard
$execOnly = (($psOnly -split "`r?`n") | Where-Object { $_ -notmatch '^\s*#' -and $_ -notmatch 'unsafeHits|AppendLine|unsafeRx' }) -join "`n"
$unsafeRx = '(?:enable_freeform_support|lineagesettings|CONFIGURATION_CHANGED|show_ime_with_hard_keyboard|wm\s+density\s+\$|SET_WALLPAPER|ATTACH_DATA)'
$unsafeHits = [regex]::Matches($execOnly, $unsafeRx)
if ($unsafeHits.Count -gt 0) { throw "Build aborted: PhoneSafety violation ($($unsafeHits.Count) hit(s))." }

# 4. Atomic write + Backup
$bkDir = Join-Path (Split-Path $OutBat -Parent) "backups"
if ((Test-Path $OutBat)) {
    if (-not (Test-Path $bkDir)) { New-Item -ItemType Directory -Path $bkDir -Force | Out-Null }
    Copy-Item $OutBat (Join-Path $bkDir ("SyncFrame_prebuild_" + (Get-Date -Format "yyyyMMdd_HHmmss") + ".bat")) -Force
}
$tmp = "$OutBat.tmp"
[IO.File]::WriteAllText($tmp, $assembled, [Text.Encoding]::UTF8)
try { [IO.File]::Replace($tmp, $OutBat, $null) } catch { Copy-Item $tmp $OutBat -Force; Remove-Item $tmp -Force -ErrorAction SilentlyContinue }

Write-Host "[OK] Build OK: $OutBat | Functions=$($fnMap.Count) | Duplicates=0 | PhoneSafety=OK" -ForegroundColor Green
if (-not $SkipTests) {
    $testRunner = Join-Path $PSScriptRoot "Run-SyncFrameTests.ps1"
    if (Test-Path $testRunner) { & $testRunner -BatPath $OutBat }
}
