param(
    [string]$RootDir = "."
)

$ErrorActionPreference = "Stop"
$root = (Resolve-Path $RootDir).Path
$script:Errors = New-Object System.Collections.Generic.List[string]
$script:Warnings = New-Object System.Collections.Generic.List[string]

function Add-Err([string]$msg) {
    $script:Errors.Add($msg)
    Write-Host "  [FAIL] $msg" -ForegroundColor Red
}

function Add-Warn([string]$msg) {
    $script:Warnings.Add($msg)
    Write-Host "  [WARN] $msg" -ForegroundColor Yellow
}

function Pass-Step([string]$msg) {
    Write-Host "  [PASS] $msg" -ForegroundColor Green
}

function Strip-CLike([string]$code) {
    # Single-pass lexer: accurately strips comments, C++ raw strings R"d(...)d", Kotlin """...""", "..." and '...'
    $sb = New-Object System.Text.StringBuilder($code.Length)
    $n = $code.Length
    $i = 0
    while ($i -lt $n) {
        $c = $code[$i]
        $nxt = if (($i + 1) -lt $n) { $code[$i + 1] } else { [char]0 }

        # Line comment //
        if ($c -eq '/' -and $nxt -eq '/') {
            $i += 2
            while ($i -lt $n -and $code[$i] -ne "`n") { $i++ }
            continue
        }
        # Block comment /* ... */
        if ($c -eq '/' -and $nxt -eq '*') {
            $i += 2
            while (($i + 1) -lt $n -and -not ($code[$i] -eq '*' -and $code[$i + 1] -eq '/')) {
                if ($code[$i] -eq "`n") { [void]$sb.Append("`n") }
                $i++
            }
            $i += 2
            continue
        }
        # C++ raw string literal R"delim(...)delim"
        if ($c -eq 'R' -and $nxt -eq '"') {
            $prevIsIdent = ($i -gt 0 -and $code[$i - 1] -match '[A-Za-z0-9_]')
            if (-not $prevIsIdent) {
                $j = $i + 2
                while ($j -lt $n -and $code[$j] -ne '(' -and ($j - $i) -lt 20 -and $code[$j] -ne "`n") { $j++ }
                if ($j -lt $n -and $code[$j] -eq '(') {
                    $delim = $code.Substring($i + 2, $j - ($i + 2))
                    $endSeq = ")" + $delim + '"'
                    $endPos = $code.IndexOf($endSeq, $j + 1, [System.StringComparison]::Ordinal)
                    if ($endPos -ge 0) {
                        [void]$sb.Append('""')
                        $i = $endPos + $endSeq.Length
                        continue
                    }
                }
            }
        }
        # Kotlin triple-quoted string """..."""
        if ($c -eq '"' -and ($i + 2) -lt $n -and $code[$i + 1] -eq '"' -and $code[$i + 2] -eq '"') {
            $endPos = $code.IndexOf('"""', $i + 3, [System.StringComparison]::Ordinal)
            [void]$sb.Append('""')
            if ($endPos -ge 0) { $i = $endPos + 3 } else { $i = $n }
            continue
        }
        # Double-quoted string "..."
        if ($c -eq '"') {
            $i++
            while ($i -lt $n) {
                if ($code[$i] -eq '\') { $i += 2; continue }
                if ($code[$i] -eq '"') { $i++; break }
                $i++
            }
            [void]$sb.Append('""')
            continue
        }
        # Single-quoted char/string '...'
        if ($c -eq "'") {
            $i++
            while ($i -lt $n) {
                if ($code[$i] -eq '\') { $i += 2; continue }
                if ($code[$i] -eq "'") { $i++; break }
                $i++
            }
            [void]$sb.Append("''")
            continue
        }

        [void]$sb.Append($c)
        $i++
    }
    return $sb.ToString()
}

function Check-Delimiters([string]$relPath, [string]$clean) {
    $openCurly  = ([regex]::Matches($clean, '\{')).Count
    $closeCurly = ([regex]::Matches($clean, '\}')).Count
    if ($openCurly -ne $closeCurly) {
        Add-Err "$relPath : Unbalanced curly braces '{' ($openCurly) vs '}' ($closeCurly)"
    }
    $openParen  = ([regex]::Matches($clean, '\(')).Count
    $closeParen = ([regex]::Matches($clean, '\)')).Count
    if ($openParen -ne $closeParen) {
        Add-Err "$relPath : Unbalanced parentheses '(' ($openParen) vs ')' ($closeParen)"
    }
}

Write-Host "[1/8] Checking for empty (0-byte) files..." -ForegroundColor Cyan
$allFiles = Get-ChildItem -Path $root -Recurse -File | Where-Object {
    $_.FullName -notmatch '\\\.git\\' -and
    $_.FullName -notmatch '\\build\\' -and
    $_.FullName -notmatch '\\dist\\' -and
    $_.FullName -notmatch '\\third_party\\' -and
    $_.FullName -notmatch '\\\.gradle\\'
}
$zeroFiles = @($allFiles | Where-Object { $_.Length -eq 0 })
if ($zeroFiles.Count -gt 0) {
    foreach ($zf in $zeroFiles) {
        $rel = $zf.FullName.Substring($root.Length + 1).Replace('\', '/')
        Add-Err "Zero-byte (empty) file detected: $rel"
    }
} else {
    Pass-Step "Checked $($allFiles.Count) files - 0 empty files."
}

Write-Host "[2/8] Auditing CMakeLists.txt & project file registration..." -ForegroundColor Cyan
$cmakePath = Join-Path $root "CMakeLists.txt"
$cmakeTxt = ""
if (-not (Test-Path $cmakePath)) {
    Add-Err "CMakeLists.txt is missing!"
} else {
    $cmakeTxt = Get-Content -Raw -Encoding UTF8 $cmakePath
    $missingInCmake = 0
    foreach ($dir in @("src", "qml", "shaders")) {
        $fullDir = Join-Path $root $dir
        if (-not (Test-Path $fullDir)) { continue }
        $items = Get-ChildItem -Path $fullDir -Recurse -File | Where-Object { $_.Extension -in @(".cpp", ".hpp", ".qml", ".frag", ".vert") }
        foreach ($it in $items) {
            $rel = $it.FullName.Substring($root.Length + 1).Replace('\', '/')
            if ($cmakeTxt -notmatch [regex]::Escape($rel)) {
                Add-Err "File not listed in CMakeLists.txt: $rel"
                $missingInCmake++
            }
        }
    }
    if ($missingInCmake -eq 0) { Pass-Step "All C++20, QML, and Shader files are properly registered in CMakeLists.txt." }
}

Write-Host "[3/8] Auditing C++20 sources (braces, OpenSSL BIO safety, syntax traps)..." -ForegroundColor Cyan
$cppFiles = Get-ChildItem -Path (Join-Path $root "src") -Recurse -File | Where-Object { $_.Extension -in @(".cpp", ".hpp") }
$cppErrBefore = $script:Errors.Count
foreach ($f in $cppFiles) {
    $rel = $f.FullName.Substring($root.Length + 1).Replace('\', '/')
    $raw = Get-Content -Raw -Encoding UTF8 $f.FullName
    $clean = Strip-CLike $raw
    Check-Delimiters $rel $clean
    if ($clean -match '\bPEM_(?:read|write)_(?!bio_)') { Add-Err "$rel : Non-BIO OpenSSL PEM call (causes Win32 OPENSSL_Applink crash)" }
    if ($clean -match '\bBIO_new_fp\b') { Add-Err "$rel : BIO_new_fp call (causes Win32 OPENSSL_Applink crash)" }
    if ($clean -match '\}\s*else\s*\{[^{}]*\}\s*else\b') { Add-Err "$rel : Duplicate '} else { ... } else' block detected" }
    if ($f.Extension -eq ".cpp") {
        $hppPath = $f.FullName -replace '\.cpp$', '.hpp'
        $hdrTxt = if (Test-Path $hppPath) { Get-Content -Raw -Encoding UTF8 $hppPath } else { "" }
        $both = $raw + "`n" + $hdrTxt
        foreach ($rule in @(
            @('std::mutex', '<mutex>'), @('std::lock_guard', '<mutex>'),
            @('std::atomic', '<atomic>'), @('std::array', '<array>'),
            @('std::clamp', '<algorithm>'), @('std::memcpy', '<cstring>'),
            @('std::thread', '<thread>')
        )) {
            if ($clean.Contains($rule[0]) -and -not $both.Contains($rule[1])) {
                Add-Err "$rel : Missing standard header $($rule[1]) for $($rule[0]) (MSVC strict)"
            }
        }
    }
}
if ($script:Errors.Count -eq $cppErrBefore) { Pass-Step "Audited $($cppFiles.Count) C++20 files cleanly." }

Write-Host "[4/8] Auditing QML files against C++ Q_PROPERTY / Q_INVOKABLE APIs..." -ForegroundColor Cyan
function Extract-QtApi([string]$headerRel) {
    $p = Join-Path $root $headerRel
    $set = New-Object 'System.Collections.Generic.HashSet[string]'
    if (-not (Test-Path $p)) { return $set }
    $h = Get-Content -Raw -Encoding UTF8 $p
    foreach ($m in [regex]::Matches($h, 'Q_PROPERTY\(\s*[A-Za-z0-9_:<>\*]+\s+([A-Za-z0-9_]+)\b')) { [void]$set.Add($m.Groups[1].Value) }
    foreach ($m in [regex]::Matches($h, 'Q_INVOKABLE\s+[A-Za-z0-9_:<>\*]+\s+([A-Za-z0-9_]+)\s*\(')) { [void]$set.Add($m.Groups[1].Value) }
    return $set
}

$apis = @{
    "appState"    = Extract-QtApi "src/core/AppState.hpp"
    "netState"    = Extract-QtApi "src/transport/ConnectivityController.hpp"
    "mirrorState" = Extract-QtApi "src/video/MirrorController.hpp"
    "webcamState" = Extract-QtApi "src/video/WebcamController.hpp"
    "syncState"   = Extract-QtApi "src/sync/SyncHubController.hpp"
    "dexState"    = Extract-QtApi "src/dex/DexController.hpp"
    "audioState"  = Extract-QtApi "src/audio/AudioStudioController.hpp"
    "releaseState"= Extract-QtApi "src/system/ReleaseServices.hpp"
}

$qmlFiles = Get-ChildItem -Path (Join-Path $root "qml") -Filter "*.qml" -File
$qmlErrBefore = $script:Errors.Count
foreach ($qf in $qmlFiles) {
    $rel = "qml/" + $qf.Name
    $raw = Get-Content -Raw -Encoding UTF8 $qf.FullName
    $clean = Strip-CLike $raw
    Check-Delimiters $rel $clean
    if ($clean -match ':\s*[A-Z][A-Za-z0-9_]*\s*\{[^{}]*\}\s*;') {
        Add-Err "$rel : Semicolon after QML object binding (fails qmlcachegen)"
    }
    if ($clean -match 'origin\.[xy]\s*:\s*(?:width|height)\b') {
        Add-Err "$rel : Scale origin references unqualified width/height (must use explicit item id)"
    }
    foreach ($objName in $apis.Keys) {
        $allowed = $apis[$objName]
        foreach ($m in [regex]::Matches($clean, "\b$objName\.([A-Za-z0-9_]+)\b")) {
            $member = $m.Groups[1].Value
            if (-not $allowed.Contains($member)) {
                Add-Err "$rel : Unknown C++ API reference '$objName.$member'"
            }
        }
    }
}
# Cross-component custom QML signal verification
$qmlSignals = @{}
$qmlProps = @{}
foreach ($qf in $qmlFiles) {
    $cname = [System.IO.Path]::GetFileNameWithoutExtension($qf.Name)
    $qraw = Get-Content -Raw -Encoding UTF8 $qf.FullName
    $sSet = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($sm in [regex]::Matches($qraw, '(?m)^\s{0,8}signal\s+([A-Za-z0-9_]+)\b')) {
        $sn = $sm.Groups[1].Value
        [void]$sSet.Add("on" + $sn.Substring(0,1).ToUpper() + $sn.Substring(1))
    }
    foreach ($pm in [regex]::Matches($qraw, '(?m)^\s{0,8}(?:required\s+|readonly\s+)?property\s+[A-Za-z0-9_<>.]+\s+([A-Za-z0-9_]+)\b')) {
        $pn = $pm.Groups[1].Value
        [void]$sSet.Add("on" + $pn.Substring(0,1).ToUpper() + $pn.Substring(1) + "Changed")
    }
    $qmlSignals[$cname] = $sSet
}
$qtStdHandlers = @("onCompleted","onDestruction","onWidthChanged","onHeightChanged","onXChanged","onYChanged","onVisibleChanged","onActiveChanged","onClosing","onOpacityChanged","onFocusChanged","onEnabledChanged","onClicked","onPressed","onReleased","onMoved","onSelected","onOpenChanged")
foreach ($qf in $qmlFiles) {
    $rel = "qml/" + $qf.Name
    $qraw = Strip-CLike (Get-Content -Raw -Encoding UTF8 $qf.FullName)
    foreach ($cname in $qmlSignals.Keys) {
        foreach ($cm in [regex]::Matches($qraw, "\b$([regex]::Escape($cname))\s*\{")) {
            $pos = $cm.Index + $cm.Length
            $depth = 1; $buf = New-Object System.Text.StringBuilder
            while ($pos -lt $qraw.Length -and $depth -gt 0) {
                $ch = $qraw[$pos]
                if ($ch -eq '{') { $depth++ }
                elseif ($ch -eq '}') { $depth-- }
                elseif ($depth -eq 1) { [void]$buf.Append($ch) }
                $pos++
            }
            $body = $buf.ToString()
            foreach ($hm in [regex]::Matches($body, '(?m)(?:^|;)\s*(on[A-Z][A-Za-z0-9_]*)\s*:')) {
                $hname = $hm.Groups[1].Value
                if (-not $qmlSignals[$cname].Contains($hname) -and ($qtStdHandlers -notcontains $hname)) {
                    Add-Err "$rel : Unknown signal handler '$hname' on custom component '$cname'"
                }
            }
        }
    }
}
if ($script:Errors.Count -eq $qmlErrBefore) { Pass-Step "Audited $($qmlFiles.Count) QML files - all C++ bindings & component signals valid." }

Write-Host "[5/8] Auditing Android Companion Kotlin code (companion/)..." -ForegroundColor Cyan
$ktFiles = Get-ChildItem -Path (Join-Path $root "companion\app\src") -Recurse -Filter "*.kt" -File
$ktErrBefore = $script:Errors.Count
foreach ($kf in $ktFiles) {
    $rel = $kf.FullName.Substring($root.Length + 1).Replace('\', '/')
    $lines = Get-Content -Encoding UTF8 $kf.FullName
    $raw = $lines -join "`n"
    $clean = Strip-CLike $raw
    Check-Delimiters $rel $clean

    $seenImports = New-Object 'System.Collections.Generic.HashSet[string]'
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $ln = $lines[$i]
        $num = $i + 1
        if ($ln -notmatch '"""') {
            $inQ = $false; $esc = $false
            for ($ci = 0; $ci -lt $ln.Length; $ci++) {
                $ch = $ln[$ci]
                if ($esc) { $esc = $false; continue }
                if ($ch -eq '\') { $esc = $true; continue }
                if (-not $inQ -and $ch -eq '/' -and ($ci + 1) -lt $ln.Length -and $ln[$ci + 1] -eq '/') { break }
                if ($ch -eq '"') { $inQ = -not $inQ }
            }
            if ($inQ) { Add-Err "${rel}:${num} : Unclosed single-line string literal (raw newline inside quotes)" }
        }
        if ($ln -match '\bfontSize\s*=\s*\d+(?!\d|\s*\.\s*sp\b)') {
            Add-Err "${rel}:${num} : fontSize uses raw Int instead of .sp TextUnit"
        }
        if ($ln -match '^\s*import\s+([A-Za-z0-9_.*]+(?:\s+as\s+[A-Za-z0-9_]+)?)\s*$') {
            $imp = $Matches[1]
            if (-not $seenImports.Add($imp)) {
                Add-Err "${rel}:${num} : Duplicate Kotlin import '$imp'"
            }
            if ($imp -match 'ServiceInfoChannel|ServiceInfoManager') {
                Add-Err "${rel}:${num} : Corrupted Android import '$imp'"
            }
        }
    }

    if ($kf.Name -eq "MainActivity.kt") {
        $idxHelper = $raw.IndexOf("private fun GlassOrM3Card(")
        if ($idxHelper -gt 0) {
            $helperTail = $raw.Substring($idxHelper)
            foreach ($leaked in @("pColor", "sColor", "surfaceBg")) {
                if ($helperTail -match "\b$leaked\b") {
                    Add-Err "$rel : Out-of-scope variable '$leaked' referenced inside helper @Composable!"
                }
            }
        }
    }
}
# Cross-class Kotlin member resolution check
$ktMembers = @{}
foreach ($kf in $ktFiles) {
    $cls = [System.IO.Path]::GetFileNameWithoutExtension($kf.Name)
    $kraw = Get-Content -Raw -Encoding UTF8 $kf.FullName
    $mSet = New-Object 'System.Collections.Generic.HashSet[string]'
    [void]$mSet.Add("class"); [void]$mSet.Add("java")
    foreach ($fm in [regex]::Matches($kraw, '\bfun\s+([A-Za-z0-9_]+)\s*\(')) { [void]$mSet.Add($fm.Groups[1].Value) }
    foreach ($vm in [regex]::Matches($kraw, '\b(?:val|var)\s+([A-Za-z0-9_]+)\b')) { [void]$mSet.Add($vm.Groups[1].Value) }
    $ktMembers[$cls] = $mSet
}
foreach ($kf in $ktFiles) {
    $rel = $kf.FullName.Substring($root.Length + 1).Replace('\', '/')
    $kclean = Strip-CLike (Get-Content -Raw -Encoding UTF8 $kf.FullName)
    foreach ($tcls in @("SyncFrameNotificationListener","ApkUpdateHelper","ThemeBridge","SyncFrameLinkService","WidgetHostBridge","Camera2WebcamStreamer")) {
        if (-not $ktMembers.ContainsKey($tcls)) { continue }
        foreach ($rm in [regex]::Matches($kclean, "\b${tcls}\.([A-Za-z0-9_]+)\b")) {
            $mem = $rm.Groups[1].Value
            if (-not $ktMembers[$tcls].Contains($mem)) {
                Add-Err "$rel : Unresolved Kotlin member '${tcls}.${mem}'"
            }
        }
    }
}
if ($script:Errors.Count -eq $ktErrBefore) { Pass-Step "Audited $($ktFiles.Count) Kotlin Companion files cleanly." }

Write-Host "[6/8] Auditing Android Daemon Java code (daemon/)..." -ForegroundColor Cyan
$javaFiles = Get-ChildItem -Path (Join-Path $root "daemon\src") -Recurse -Filter "*.java" -File
$javaErrBefore = $script:Errors.Count
foreach ($jf in $javaFiles) {
    $rel = $jf.FullName.Substring($root.Length + 1).Replace('\', '/')
    $raw = Get-Content -Raw -Encoding UTF8 $jf.FullName
    $clean = Strip-CLike $raw
    Check-Delimiters $rel $clean
    foreach ($badImp in @("android.view.SurfaceControl", "com.android.server.", "android.hardware.input.InputManagerGlobal", "android.hardware.display.DisplayManagerGlobal", "com.android.internal.os.ClassLoaderFactory")) {
        if ($clean -match [regex]::Escape("import $badImp")) {
            Add-Err "$rel : Compile-time hidden Android import '$badImp' (must use reflection)"
        }
    }
}
if ($script:Errors.Count -eq $javaErrBefore) { Pass-Step "Audited $($javaFiles.Count) Java Daemon files cleanly." }

Write-Host "[7/8] Auditing GLSL 440 shaders..." -ForegroundColor Cyan
$glslReserved = @("active","asm","cast","class","common","enum","extern","external","filter","fixed","fvec2","fvec3","fvec4","goto","half","hvec2","hvec3","hvec4","inline","input","interface","long","namespace","noinline","output","packed","partition","patch","public","resource","sample","short","sizeof","static","subroutine","superp","template","this","typedef","union","unsigned","using","volatile")
$shaderFiles = Get-ChildItem -Path (Join-Path $root "shaders") -File
$shErrBefore = $script:Errors.Count
foreach ($sf in $shaderFiles) {
    $rel = "shaders/" + $sf.Name
    $raw = Get-Content -Raw -Encoding UTF8 $sf.FullName
    $clean = Strip-CLike $raw
    Check-Delimiters $rel $clean
    if ($clean -notmatch '#version\s+440') { Add-Err "$rel : Missing '#version 440'" }
    foreach ($m in [regex]::Matches($clean, '\b([A-Za-z_][A-Za-z0-9_]*)\b')) {
        if ($glslReserved -contains $m.Groups[1].Value) {
            Add-Err "$rel : Reserved GLSL keyword '$($m.Groups[1].Value)'"
        }
    }
}
if ($script:Errors.Count -eq $shErrBefore) { Pass-Step "Audited $($shaderFiles.Count) GLSL shaders cleanly." }

Write-Host "[8/8] Checking GitHub Actions workflow & optional local compilers..." -ForegroundColor Cyan
$wfDir = Join-Path $root ".github\workflows"
$wfs = @(Get-ChildItem -Path $wfDir -Filter "*.yml" -File -ErrorAction SilentlyContinue)
if ($wfs.Count -ne 1) {
    Add-Warn "Expected 1 active workflow in .github/workflows, found $($wfs.Count) ($($wfs.Name -join ', '))."
}
foreach ($wf in $wfs) {
    $wtxt = Get-Content -Raw -Encoding UTF8 $wf.FullName
    if ($wtxt -match 'actions/checkout@v4|actions/upload-artifact@v4|ilammy/msvc-dev-cmd@v1') {
        Add-Err "$($wf.Name) : Contains deprecated Node.js 20 action!"
    }
}

if (Get-Command gradle -ErrorAction SilentlyContinue) {
    Write-Host "  [INFO] Local Gradle detected - running fast Kotlin compile check..." -ForegroundColor Gray
    Push-Location (Join-Path $root "companion")
    try {
        & gradle :app:compileReleaseKotlin --no-daemon --quiet
        if ($LASTEXITCODE -ne 0) { Add-Err "Local Gradle :app:compileReleaseKotlin FAILED!" }
        else { Pass-Step "Local Gradle :app:compileReleaseKotlin PASSED!" }
    } finally { Pop-Location }
} else {
    Write-Host "  [INFO] Local Gradle not installed (skipped local APK compile; static Kotlin checks passed)." -ForegroundColor DarkGray
}

Write-Host ""
Write-Host "========================================================================" -ForegroundColor Cyan
Write-Host "  Summary: $($script:Errors.Count) Error(s), $($script:Warnings.Count) Warning(s)" -ForegroundColor $(if ($script:Errors.Count -eq 0) { "Green" } else { "Red" })
Write-Host "========================================================================" -ForegroundColor Cyan
exit $script:Errors.Count
