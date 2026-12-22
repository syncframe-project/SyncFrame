# PhoneHub Phase 4 Automated Unit & Integrity Test Suite (Zero external deps - PowerShell 5.1 compatible)
param([string]$BatPath = (Join-Path (Split-Path $PSScriptRoot -Parent) "SyncFrame.bat"))

$ErrorActionPreference = "Stop"
if (-not (Test-Path $BatPath)) { throw "SyncFrame.bat not found at: $BatPath" }

$passed = 0; $failed = 0
function Assert-Test([string]$name, [scriptblock]$body) {
    try {
        $ok = & $body
        if ($ok) { $script:passed++; Write-Host "  [PASS] $name" -ForegroundColor Green }
        else     { $script:failed++; Write-Host "  [FAIL] $name" -ForegroundColor Red }
    } catch {
        $script:failed++; Write-Host "  [ERR ] $name -> $($_.Exception.Message)" -ForegroundColor Red
    }
}

Write-Host "=== SyncFrame v1.0.4 Automated Test Suite ===" -ForegroundColor Cyan
$raw = [IO.File]::ReadAllText($BatPath, [Text.Encoding]::UTF8)
$mMarker = '#---' + 'PS---'
$psOnly = $raw.Substring($raw.IndexOf($mMarker))

# 1. Static Integrity Tests
Assert-Test "AST Syntax parses with 0 errors" {
    $tks = $null; $errs = $null
    [void][System.Management.Automation.Language.Parser]::ParseInput($psOnly, [ref]$tks, [ref]$errs)
    return ($null -eq $errs -or $errs.Count -eq 0)
}

Assert-Test "Zero duplicate top-level functions" {
    $map = @{}
    foreach ($m in [regex]::Matches($psOnly, '(?m)^function\s+(?:script:)?([A-Za-z0-9_-]+)')) {
        $k = $m.Groups[1].Value; $map[$k] = if ($map.ContainsKey($k)) { $map[$k] + 1 } else { 1 }
    }
    return ((@($map.Values | Where-Object { $_ -gt 1 })).Count -eq 0)
}

Assert-Test "PhoneSafety: 0 global phone mutations & 0 wallpaper touches" {
    $exec = (($psOnly -split "`r?`n") | Where-Object { $_ -notmatch '^\s*#' -and $_ -notmatch 'unsafeHits|AppendLine|unsafeRx' }) -join "`n"
    $rx = '(?:enable_freeform_support|lineagesettings|CONFIGURATION_CHANGED|show_ime_with_hard_keyboard|wm\s+density\s+\$|SET_WALLPAPER|ATTACH_DATA)'
    return ([regex]::Matches($exec, $rx).Count -eq 0)
}

# 2. Load pure core functions into an isolated test scope (without running MainLoop or GUI)
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase, System.Windows.Forms, System.Drawing
$global:SyncFrameTestMode = $true
$global:BaseDir    = Split-Path $BatPath -Parent
$global:ScriptFile = $BatPath
$part8Idx = $psOnly.IndexOf("#=== [PART-08:")
$libCode  = $psOnly.Substring(0, $part8Idx)
# Guard adb/scrcpy existence check during pure unit tests if running on a clean machine
$libCode  = $libCode -replace 'if \(-not \(Test-Path \$script:AdbPath\) -or -not \(Test-Path \$script:ScrcpyPath\)\) \{[^}]+\}', ''
. ([scriptblock]::Create($libCode))
$script:Cfg = Load-Config
$script:L   = $script:Strings["EN"]

# 3. Pure Unit Tests
Assert-Test "Color Math: HexToHsl -> HslToHex round-trip (#2979FF)" {
    $hsl = [SyncFrameNative]::HexToHsl("#2979FF")
    $hex = [SyncFrameNative]::HslToHex($hsl[0], $hsl[1], $hsl[2])
    return ($hex -match '^#FF[0-9A-F]{6}$' -and $hsl[0] -gt 210 -and $hsl[0] -lt 225)
}

Assert-Test "Color Math: Set-HexAlpha converts 6-char & 8-char hex cleanly" {
    $a = Set-HexAlpha "#6750A4" "40"
    $b = Set-HexAlpha "#FF6750A4" "80"
    return ($a -eq "#406750A4" -and $b -eq "#806750A4")
}

Assert-Test "Privacy: Mask-SensitiveText hides IP, MAC, and Serial" {
    $sample = "Connected 192.0.2.10 MAC aa:bb:cc:dd:ee:ff`nTESTSER1234        device"
    $masked = Mask-SensitiveText $sample
    return (($masked -notmatch '192\.0\.2\.10') -and ($masked -notmatch 'aa:bb:cc') -and ($masked -match '<SERIAL>'))
}

Assert-Test "FileSafety: Test-SafePhonePath & Test-SafeDeletePath block traversal and system roots" {
    $ok1 = (Test-SafePhonePath "/sdcard/Download/test.png") -eq $true
    $ok2 = (Test-SafePhonePath "/sdcard/../system/build.prop") -eq $false
    $ok3 = (Test-SafeDeletePath "/sdcard") -eq $false
    $ok4 = (Test-SafeDeletePath "/sdcard/Android/data") -eq $false
    $ok5 = (Test-SafeDeletePath "/sdcard/Download/a;rm -rf /") -eq $false
    $ok6 = (Test-SafeDeletePath "/sdcard/Download/temp_file.txt") -eq $true
    return ($ok1 -and $ok2 -and $ok3 -and $ok4 -and $ok5 -and $ok6)
}

Assert-Test "Lyrics Parser: Parse-LrcText groups bilingual EN + FA lines within 350ms" {
    $lrc = "[00:12.10]Hello world`n[00:12.20]سلام دنیا`n[00:20.00]Second line"
    $parsed = Parse-LrcText $lrc
    return ($parsed.Count -eq 2 -and $parsed[0].Line1 -eq "سلام دنیا" -and $parsed[0].Line2 -eq "Hello world" -and $parsed[1].Ms -eq 20000)
}

Assert-Test "Media Parser: Parse-MediaStateRaw extracts playing track & advances position" {
    $sample = "100.50 50.00`n___SF_MS___`nstate=PlaybackState {state=PLAYING(3), position=10000, speed=1.0, updated=100000}`ndescription=La Isla Bonita, Madonna"
    $ms = Parse-MediaStateRaw $sample
    return ($ms.IsPlaying -and $ms.Title -eq "La Isla Bonita" -and $ms.Artist -eq "Madonna" -and $ms.PositionMs -eq 10500)
}

Assert-Test "Desktop Status Parser: Parse-DesktopStatusRaw reads battery, charging, wifi, lock" {
    $sample = "  level: 84`n  status: 2`nW=1`nB=0`nBR=180`nDND=0`nisKeyguardShowing=false"
    $st = Parse-DesktopStatusRaw $sample
    return ($st.Bat -eq 84 -and $st.Charging -and $st.Wifi -and (-not $st.Bt) -and $st.Bright -eq 180 -and (-not $st.Locked))
}

Assert-Test "Notification Parser: ignores syncframe_status and systemui, keeps real apps" {
    $raw = "NotificationRecord(pkg=com.android.shell syncframe_status android.title=String (PhoneHub))NotificationRecord(pkg=org.telegram.messenger android.title=String (Ali) android.text=String (Salam))"
    $items = Parse-PhoneNotificationsRaw "" $raw
    return ($items.Count -eq 1 -and $items[0].App -eq "messenger" -and $items[0].Title -eq "Ali" -and $items[0].Text -eq "Salam")
}

Assert-Test "Desktop DPI Badge & Dimensions parse 1440p/160 and 1080p/120" {
    $b1 = Get-DeskShortBadge "2560x1440/160"
    $b2 = Get-DeskShortBadge "1920x1080/120"
    $script:Cfg.DeskProfile = "2560x1440/160"
    $d  = Get-DesktopDimensions
    return ($b1 -eq "2K $([char]0x2022) 160" -and $b2 -eq "120 DPI" -and $d.W -eq 2560 -and $d.H -eq 1440 -and $d.Dpi -eq 160)
}


Assert-Test "Multi-Device Profiles: Save-DeviceProfile & Apply-DeviceProfile round-trip" {
    $origCfg = $script:ConfigFile
    $script:ConfigFile = Join-Path $env:TEMP ("ph_test_cfg_" + [Guid]::NewGuid().ToString("N") + ".json")
    try {
        $script:Cfg.DeskProfile = "1920x1080/120"; $script:Cfg.Quality = "High"
        Save-DeviceProfile "10.0.0.55" "TestPhone X"
        $script:Cfg.DeskProfile = "1920x1080/200"; $script:Cfg.Quality = "Low"
        $applied = Apply-DeviceProfile "10.0.0.55"
        $lbl = Get-DeviceChipLabel "10.0.0.55"
        return ($applied -and $script:Cfg.DeskProfile -eq "1920x1080/120" -and $script:Cfg.Quality -eq "High" -and $lbl -eq "TestPhone X $([char]0x2022) 10.0.0.55")
    } finally {
        if (Test-Path $script:ConfigFile) { Remove-Item $script:ConfigFile -Force -ErrorAction SilentlyContinue }
        $script:ConfigFile = $origCfg
    }
}

Assert-Test "Clipboard History: Add-ClipHistoryItem keeps max 6 deduplicated recent entries" {
    $script:ClipHistory.Clear()
    for ($i = 1; $i -le 8; $i++) { Add-ClipHistoryItem "ClipItem_$i" }
    Add-ClipHistoryItem "ClipItem_5"
    return ($script:ClipHistory.Count -eq 6 -and $script:ClipHistory[0] -eq "ClipItem_5")
}

Assert-Test "Phone->PC Virtual Drag: implements IDataObjectAsyncCapability + TCP sync:RECV" {
    return (($psOnly -match '3D8B0590-F691-11D2-8EA9-006097DF5BD4') -and ($psOnly -match 'TryDirectSyncRecv') -and ($psOnly -match 'CoMarshalInterThreadInterfaceInStream'))
}

Assert-Test "No Exit Wake Flash: Restore-PhoneScreenSync omits keyevent 224" {
    $m = [regex]::Match($psOnly, '(?ms)^function Restore-PhoneScreenSync \{.*?^\}')
    return ($m.Success -and ($m.Value -notmatch 'keyevent 224'))
}

Assert-Test "Display Power Fix: Set-MainDisplayPower uses Android 16/17 power-reset 0" {
    return ($psOnly -match 'cmd display power-reset 0')
}


Assert-Test "Stage 1 Profiles: 1920x1080/112 and 1920x1080/140 are removed" {
    $specs = @($script:DeskScaleProfiles | ForEach-Object { $_.Spec })
    return (($specs.Count -eq 4) -and ($specs -notcontains "1920x1080/112") -and ($specs -notcontains "1920x1080/140") -and ($specs -contains "1920x1080/120") -and ($specs -contains "2560x1440/160"))
}

Assert-Test "Stage 1 Smart Media Play & Safe LRC Read exist" {
    return ([bool](Get-Command Invoke-SmartMediaToggle -ErrorAction SilentlyContinue) -and [bool](Get-Command Read-PhoneFileBytesSafe -ErrorAction SilentlyContinue) -and [bool](Get-Command Toggle-DeskResPicker -ErrorAction SilentlyContinue))
}

Assert-Test "Stage 1 Brand Identity: AppName is SyncFrame with SyncFrame vector icon" {
    return ($script:AppName -eq "SyncFrame" -and $script:VectorIcons.ContainsKey("SyncFrame"))
}


Assert-Test "Stage 2 Audio Header Parser: FLAC STREAMINFO extracts 44.1kHz 16-bit & bitrate" {
    # Synthetic minimal FLAC header: fLaC + STREAMINFO (sr=44100, ch=2, bps=16, totalSamples=4410000 => 100s)
    $b = New-Object byte[] 44
    $b[0]=0x66; $b[1]=0x4C; $b[2]=0x61; $b[3]=0x43; $b[4]=0x80; $b[7]=34
    # 44100 = 0x0AC44 -> b18=0x0A, b19=0xC4, b20=(4<<4)|(1<<1)|0=0x42, b21=(15<<4)=0xF0
    $b[18]=0x0A; $b[19]=0xC4; $b[20]=0x42; $b[21]=0xF0
    # totalSamples = 4410000 = 0x00434AA0 -> b22=0x00, b23=0x43, b24=0x4A, b25=0xA0
    $b[22]=0x00; $b[23]=0x43; $b[24]=0x4A; $b[25]=0xA0
    $raw = [SyncFrameAudioMeta]::Inspect($b, "song.flac", 12500000, 0)
    $sp  = Format-AudioSpecsString $raw
    return ($sp.Format -eq "FLAC" -and $sp.SampleRateHz -eq 44100 -and $sp.BitDepth -eq 16 -and $sp.DurationMs -eq 100000 -and $sp.BitrateKbps -eq 1000)
}

Assert-Test "Stage 2 Frosty Glass Naming & Drag Blur Preservation" {
    $enSkin = $script:Strings["EN"].SkinGlass
    $noPause = ($psOnly -notmatch 'SetDwmBackdrop\(\$h,\s*\$false\)')
    return ($enSkin -eq "Frosty Glass" -and $noPause)
}

Assert-Test "Stage 2 Quick Screenshot & Pro Audio Functions exist" {
    return ([bool](Get-Command Invoke-QuickPhoneScreenshot -ErrorAction SilentlyContinue) -and [bool](Get-Command Invoke-PhoneMediaSeek -ErrorAction SilentlyContinue) -and [bool](Get-Command Clear-AudioCache -ErrorAction SilentlyContinue))
}


Assert-Test "Stage 3 Audio 3-View & DAC Picker functions exist" {
    return ([bool](Get-Command Show-DacPlayerPicker -ErrorAction SilentlyContinue) -and [bool](Get-Command Get-InstalledAudioPlayers -ErrorAction SilentlyContinue) -and [bool](Get-Command Get-ThumbCacheFile -ErrorAction SilentlyContinue))
}

Assert-Test "Stage 3 Phone Seek uses smart fast-forward/rewind fallback" {
    $m = [regex]::Match($psOnly, '(?ms)^function Invoke-PhoneMediaSeek.*?^\}')
    return ($m.Success -and ($m.Value -match 'fast-forward') -and ($m.Value -match 'rewind'))
}


Assert-Test "Stage 4 Final: Zero personal/device traces & clean SyncFrameNative symbols" {
    return (($psOnly -notmatch 'POCO|PocoNative|Ehsan|ab51a156|00 item 00') -and ([bool]([System.Management.Automation.PSTypeName]'SyncFrameNative').Type))
}

Assert-Test "Stage 4 Final: Audio Seek uses named Invoke-AudioSeek (no dangling local & closure)" {
    return (($psOnly -notmatch '& \$doSeek') -and [bool](Get-Command Invoke-AudioSeek -ErrorAction SilentlyContinue))
}

Assert-Test "v1.0.4 Audio Studio: 3-Column Pro Studio, Folder Library & Click-to-Seek Lyrics exist" {
    return ([bool](Get-Command Get-LibraryTracks -ErrorAction SilentlyContinue) -and [bool](Get-Command Get-LibrarySubfolders -ErrorAction SilentlyContinue) -and [bool](Get-Command Show-MusicFolderPicker -ErrorAction SilentlyContinue) -and [bool](Get-Command Toggle-HeartCurrentTrack -ErrorAction SilentlyContinue) -and [bool](Get-Command Get-ModernScrollBarStyleXaml -ErrorAction SilentlyContinue) -and ($psOnly -notmatch 'Get-UpNextTracks'))
}

Assert-Test "v1.0.4 Universal Bug Reporter: Show-QuickBugReporter wired into Audio, Sync, Mirror & Desktop" {
    return ([bool](Get-Command Show-QuickBugReporter -ErrorAction SilentlyContinue) -and ($psOnly -match 'BtnAudioBug') -and ($psOnly -match 'BtnSyncBug') -and ($psOnly -match 'BtnMirrorBug') -and ($psOnly -match 'BtnDeskBug'))
}

Assert-Test "v1.0.4 Library Path Filter: Test-TrackUnderDir matches root & subfolders accurately" {
    $a = Test-TrackUnderDir "/storage/emulated/0/Music/Pop/Hits" "/sdcard/Music"
    $b = Test-TrackUnderDir "/storage/emulated/0/Download" "/sdcard/Music"
    $c = Test-TrackUnderDir "/storage/emulated/0/Music" ""
    return ($a -and (-not $b) -and $c)
}

Assert-Test "Stage 4 Polish: Default first-launch language is English (EN)" {
    return ($psOnly -match 'Lang = "EN"; Theme = "Glass"')
}

Assert-Test "Stage 4 Polish: Capsule/Cover MiniSeekBar & Cover Volume HUD exist" {
    return (($psOnly -match 'x:Name="MiniSeekBar"') -and ($psOnly -match 'x:Name="CovVolHud"'))
}


Assert-Test "v1.0.4 Speedup: Ensure-AdbConnected uses 10s cache & fast get-state before connect" {
    $m = [regex]::Match($psOnly, '(?ms)^function Ensure-AdbConnected.*?^\}')
    return ($m.Success -and ($m.Value -match 'AdbVerifiedTarget') -and ($m.Value -match 'get-state'))
}

Assert-Test "v1.0.4 HyperOS Guard: Detect-DeviceCapabilities checks ro.mi.os & persist.security.adbinput (read-only)" {
    $m = [regex]::Match($psOnly, '(?ms)^function Detect-DeviceCapabilities.*?^\}')
    return ($m.Success -and ($m.Value -match 'ro\.mi\.os\.version\.name') -and ($m.Value -match 'persist\.security\.adbinput'))
}

Assert-Test "v1.0.4 Desktop Rescue: 3-stage fallback & 7s No-Window Watchdog exist" {
    return (($psOnly -match 'FallbackArgs2') -and ($psOnly -match 'NoWinEscalated') -and ($psOnly -match '1280x720/160'))
}


Assert-Test "v1.0.4 Audio Studio: Centered Lyrics, Cover Scroll Volume HUD & PC Engine Confirm Dialog exist" {
    return ([bool](Get-Command Center-ActiveLyricLine -ErrorAction SilentlyContinue) -and [bool](Get-Command Confirm-SwitchToPcEngine -ErrorAction SilentlyContinue) -and ($psOnly -match 'x:Name="ProVolHud"') -and ($psOnly -match 'x:Name="CapSeekBar"'))
}

Assert-Test "v1.0.4 Multi-Playlist, Collapsible Library & Folder Direct Fallback exist" {
    return ([bool](Get-Command Ensure-AudioPlaylists -ErrorAction SilentlyContinue) -and [bool](Get-Command Get-FolderAudioFilesDirect -ErrorAction SilentlyContinue) -and ($psOnly -match 'x:Name="BtnToggleLib"') -and ($psOnly -match 'x:Name="BtnPlayFolder"') -and ($psOnly -match 'x:Name="BtnAddFolderToPl"'))
}

Assert-Test "v1.0.4 Cover Dominant Color Sync & Multi-Select Bug Categories exist" {
    return ([bool](Get-Command Get-CoverDominantHex -ErrorAction SilentlyContinue) -and ($psOnly -match 'x:Name="ChkSyncCoverColor"') -and ($psOnly -match 'Toggle-BugCat'))
}


Assert-Test "v1.0.4 WPF XAML Guard: Zero illegal Grid/StackPanel Padding or CornerRadius attributes" {
    $bad = [regex]::Matches($psOnly, '<(?:Grid|StackPanel|DockPanel|WrapPanel|Canvas)[^>]*(?:Padding|CornerRadius|BorderBrush)\s*=')
    return ($bad.Count -eq 0)
}

Assert-Test "v1.0.4 Clean UI: Dedicated Settings Window & Compact Mode Switcher Popup exist" {
    return (($psOnly -match 'function Show-SettingsWindow') -and [bool](Get-Command Show-ModeMenuPopup -ErrorAction SilentlyContinue) -and ($psOnly -match 'x:Name="BtnSyncMenu"') -and ($psOnly -match 'x:Name="BtnAudioMenu"'))
}


Assert-Test "v1.0.4 Audio Index Parser: Parse-AudioIndexRaw handles digits, NULL & special chars without clobbering Matches" {
    $sample = "Row: 0 _id=101, _data=/storage/emulated/0/Music/Pop/[2020] Hit (Remix).flac, title=Hit (Remix), artist=Artist A, album=Album X, duration=231131, _size=35000000, _display_name=[2020] Hit (Remix).flac`n" +
              "Row: 1 _id=102, _data=/storage/emulated/0/Music/NoMeta.mp3, title=NULL, artist=<unknown>, album=NULL, duration=NULL, _size=NULL, _display_name=NoMeta.mp3`n" +
              "Row: 2 _id=103, _data=/storage/emulated/0/Notifications/ping.ogg, title=Ping, artist=NULL, album=NULL, duration=2000, _size=12000, _display_name=ping.ogg"
    $rows = Parse-AudioIndexRaw $sample
    return ($rows.Count -eq 2 -and $rows[0].DurationMs -eq 231131 -and $rows[0].Size -eq 35000000 -and $rows[0].Format -eq "FLAC" -and $rows[1].TitleRaw -eq "NoMeta" -and $rows[1].DurationMs -eq 0)
}


Assert-Test "v1.0.4 Queue Safety: Set-AudioActiveQueue accepts Generic List without PS5.1 Argument types mismatch" {
    $gl = New-Object System.Collections.Generic.List[object]
    $gl.Add([PSCustomObject]@{ Path="/sdcard/Music/a.flac"; Title="Track A" })
    $gl.Add([PSCustomObject]@{ Path="/sdcard/Music/b.mp3";  Title="Track B" })
    Set-AudioActiveQueue $gl
    return ($script:AudioActiveQueue.Count -eq 2 -and $script:AudioActiveQueue[0].Title -eq "Track A")
}

Assert-Test "v1.0.4 Pro Audio Layout: Rounded RectCoverPro, Phone-only ReadOnly Seek & 4-Button Bottom Dock exist" {
    return (($psOnly -match 'x:Name="RectCoverPro"') -and ($psOnly -match 'x:Name="PrgPhoneSeek"') -and ($psOnly -match 'System.Windows.Media.ImageBrush') -and ($psOnly -match 'Refresh-AudioWindowRoundClip'))
}


Assert-Test "v1.0.4 Init Safety: AudioActiveQueue & MetaCache initialized at top-level (no self-recursion)" {
    $m = [regex]::Match($psOnly, '(?ms)^function script:Set-AudioActiveQueue.*?^\}')
    return ($m.Success -and ($null -ne $script:AudioActiveQueue) -and ($null -ne $script:MetaCache) -and ($m.Value -match '\$script:AudioActiveQueue\.Clear\(\)') -and ($m.Value -notmatch 'Set-AudioActiveQueue\s+\$null'))
}

Assert-Test "v1.0.4 Startup & Audio Optimizations: Cold-ADB process check, ScHasWindow headless fast-path & MetaCache + single LRC probe" {
    return (($psOnly -match 'GetProcessesByName\("adb"\)') -and ($psOnly -match '\$script:ScHasWindow') -and ($psOnly -match 'Read-PhoneLrcBytesSafe') -and ($psOnly -match '\$script:MetaCache\['))
}

Assert-Test "v1.0.4 Atomic Config & Resource Safety: Atomic Save-Config (-Depth 6) & VolTimer stopped on close" {
    $m = [regex]::Match($psOnly, '(?ms)^function Save-Config \{.*?^\}')
    return ($m.Success -and ($m.Value -match 'ConvertTo-Json -Depth 6') -and ($m.Value -match '\.tmp') -and ($psOnly -match 'VolTimer\.Stop\(\)'))
}


Assert-Test "v1.0.4 Live WPF Runtime: Init-AudioPanel loads XAML, builds all controls & switches Pro/Cover/Capsule cleanly" {
    if ([System.Threading.Thread]::CurrentThread.ApartmentState -ne [System.Threading.ApartmentState]::STA) { return $true }
    try {
        Init-AudioPanel $true
        $okW = ($null -ne $script:AudioCtx -and $null -ne $script:AudioCtx.Win)
        $okC = ($null -ne (AF "RectCoverPro") -and $null -ne (AF "PrgPhoneSeek") -and $null -ne (AF "SldSeek") -and $null -ne (AF "LstLibTracks") -and $null -ne (AF "LstLibFolders") -and $null -ne (AF "LstLyrics") -and $null -ne (AF "BtnToggleLib") -and $null -ne (AF "BtnHeart") -and $null -ne (AF "BtnShuffle") -and $null -ne (AF "BtnLyrics") -and $null -ne (AF "BtnAudioMenu"))
        Set-AudioViewMode "Cover"   $false
        Set-AudioViewMode "Capsule" $false
        Set-AudioViewMode "Pro"     $false
        return ($okW -and $okC -and $script:AudioCtx.ViewMode -eq "Pro")
    } finally {
        if ($script:AudioCtx) {
            try { if ($script:AudioCtx.LrcTimer) { $script:AudioCtx.LrcTimer.Stop() } } catch {}
            try { if ($script:AudioCtx.AuxTimer) { $script:AudioCtx.AuxTimer.Stop() } } catch {}
            try { if ($script:AudioCtx.VolTimer) { $script:AudioCtx.VolTimer.Stop() } } catch {}
            try { if ($script:AudioCtx.Win)      { $script:AudioCtx.Win.Close()     } } catch {}
            $script:AudioCtx = $null
        }
    }
}

Assert-Test "v1.0.4 Recursion Guard: Zero unintended self-recursive functions across codebase" {
    $badRec = 0
    $fnStarts = [regex]::Matches($psOnly, '(?m)^function\s+(?:script:)?([A-Za-z0-9_-]+)')
    for ($i = 0; $i -lt $fnStarts.Count; $i++) {
        $fn = $fnStarts[$i].Groups[1].Value
        if ($fn -eq "Get-VisualScrollViewer") { continue }
        $st = $fnStarts[$i].Index
        $en = if ($i + 1 -lt $fnStarts.Count) { $fnStarts[$i+1].Index } else { $psOnly.Length }
        $chunk = $psOnly.Substring($st, $en - $st)
        $mEnd = [regex]::Match($chunk, '(?m)^\}')
        $body = if ($mEnd.Success) { $chunk.Substring(0, $mEnd.Index + 1) } else { $chunk }
        $nl = $body.IndexOf("`n")
        if ($nl -gt 0) {
            $rest = $body.Substring($nl + 1)
            $rest = [regex]::Replace($rest, '(?s)@"?
.*??
"@', '""')
            $rest = [regex]::Replace($rest, "(?s)@'?
.*??
'@", "''")
            if ($rest -match ("(?<![A-Za-z0-9_-])" + [regex]::Escape($fn) + "(?![A-Za-z0-9_-])")) { $badRec++ }
        }
    }
    return ($badRec -eq 0)
}

Write-Host "`nResult: $passed Passed, $failed Failed" -ForegroundColor $(if ($failed -eq 0) { "Green" } else { "Red" })
if ($failed -gt 0) { exit 1 }
