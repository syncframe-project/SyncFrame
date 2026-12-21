# SyncFrame Phase 4 Dev Tool - Split single-file SyncFrame.bat into modular dev/modules/*.ps1 files
param([string]$BatPath = (Join-Path (Split-Path $PSScriptRoot -Parent) "SyncFrame.bat"))

$ErrorActionPreference = "Stop"
if (-not (Test-Path $BatPath)) { throw "SyncFrame.bat not found at: $BatPath" }

$modDir = Join-Path $PSScriptRoot "modules"
if (-not (Test-Path $modDir)) { New-Item -ItemType Directory -Path $modDir -Force | Out-Null }

$raw = [IO.File]::ReadAllText($BatPath, [Text.Encoding]::UTF8)
$mMarker = '#---' + 'PS---'
$idx = $raw.IndexOf($mMarker)
if ($idx -lt 0) { throw "Batch-to-PowerShell marker not found." }

$header = $raw.Substring(0, $idx + $mMarker.Length)
$psBody = $raw.Substring($idx + $mMarker.Length)
$addTypeMatch = [regex]::Match($psBody, '(?m)^\s*Add-Type\s+-AssemblyName[^\r\n]+')
if ($addTypeMatch.Success) { $header += "`r`n" + $addTypeMatch.Value.Trim() }
[IO.File]::WriteAllText((Join-Path $modDir "00_Header.bat.txt"), $header, [Text.Encoding]::UTF8)

$partRx = '(?s)#===\s*\[(PART-\d{2})[^\]]*\]\s*===.*?#===\s*\[/\1\]\s*==='
$matches = [regex]::Matches($psBody, $partRx)
$order = New-Object System.Collections.Generic.List[string]
$slotBefore = "PART-08"

foreach ($m in $matches) {
    $pidTag = $m.Groups[1].Value
    $outFile = Join-Path $modDir "$pidTag.ps1"
    [IO.File]::WriteAllText($outFile, $m.Value.Trim() + "`r`n", [Text.Encoding]::UTF8)
    $order.Add($pidTag)
}

$manifest = [PSCustomObject]@{
    SplitAt       = (Get-Date).ToString("o")
    Order         = @($order)
    ExtensionBefore = $slotBefore
}
($manifest | ConvertTo-Json -Depth 3) | Set-Content (Join-Path $modDir "manifest.json") -Encoding UTF8
Write-Host "[OK] Split $($order.Count) modules into $modDir" -ForegroundColor Green
