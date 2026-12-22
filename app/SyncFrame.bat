@echo off & setlocal
if exist "%~dp0SyncFrame.vbs" (start "" wscript.exe //nologo "%~dp0SyncFrame.vbs" & exit /b)
start "" /b powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -Command "try { $global:BaseDir='%~dp0'.TrimEnd('\'); $global:ScriptFile='%~f0'; $c=[IO.File]::ReadAllText('%~f0',[Text.Encoding]::UTF8); $m='#---'+'PS---'; Invoke-Expression $c.Substring($c.IndexOf($m)) } catch { try { [IO.File]::AppendAllText((Join-Path '%~dp0' 'syncframe_error.log'), ('['+(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')+'] [ERR] [Startup] '+$_.Exception.Message+[Environment]::NewLine), [Text.Encoding]::UTF8) } catch {}; Add-Type -AssemblyName System.Windows.Forms; [System.Windows.Forms.MessageBox]::Show($_.Exception.Message, 'SyncFrame Startup Error', 0, 16) | Out-Null }"
exit /b
#---PS---
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase, System.Windows.Forms, System.Drawing

#=== [PART-01: CORE, UNIFIED NATIVE DLL, GLASS, DRAG & VECTOR ICONS] ===
#--- [SUB-01.1: PATHS, VERSION, LOGGING & ERROR HANDLER] ---
$script:AppName            = "SyncFrame"
$script:AppVersion         = "v1.0.4"
$script:LogFile            = Join-Path $global:BaseDir "syncframe_error.log"
$script:LogDir             = Join-Path $global:BaseDir "logs"
$script:JsonlCleaned       = $false
$script:DiagFile           = Join-Path $global:BaseDir "SyncFrame_DiagReport.txt"
$script:AiGuideFile        = Join-Path $global:BaseDir "SyncFrame_AI_Guide.txt"
$script:ConfigFile         = Join-Path $global:BaseDir "syncframe_config.json"
$script:BackupDir          = Join-Path $global:BaseDir "backups"
$script:WallpaperDir       = Join-Path $global:BaseDir "wallpapers"
$script:AudioCacheDir      = Join-Path $global:BaseDir "audio_cache"
$script:AudioThumbDir      = Join-Path $script:AudioCacheDir "_thumbs"
$script:AssetsDir          = Join-Path $global:BaseDir "assets"
$script:BrandLogoPng       = Join-Path $script:AssetsDir "logo.png"
$script:BrandLogoIco       = Join-Path $script:AssetsDir "SyncFrame.ico"
$script:NativeDll          = Join-Path $global:BaseDir "SyncFrameCoreV1_1.dll"

$script:RootDir = try { Split-Path $global:BaseDir -Parent } catch { $global:BaseDir }
function Find-SyncFrameBinary([string]$exeName) {
    $candidates = @(
        (Join-Path $global:BaseDir $exeName),
        (Join-Path (Join-Path $global:BaseDir "bin") $exeName),
        (Join-Path $script:RootDir $exeName)
    )
    foreach ($p in $candidates) {
        if ($p -and (Test-Path $p -PathType Leaf)) { return $p }
    }
    $cmd = Get-Command $exeName -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    return (Join-Path (Join-Path $global:BaseDir "bin") $exeName)
}
$script:AdbPath    = Find-SyncFrameBinary "adb.exe"
$script:ScrcpyPath = Find-SyncFrameBinary "scrcpy.exe"

$script:DiagEvents         = New-Object System.Collections.Generic.List[string]
$script:LastErrMsg         = ""
$script:PhoneNotifArmed    = $false
$script:PhoneNotifTimer    = $null
$script:RemoteDisconnected = $false
$script:ActiveQualityInfo  = "Auto"
$script:BgPool             = $null
$script:NotifBgJob         = $null
$script:LastNotifPollAt    = [DateTime]::MinValue
$script:NotifMissCount     = 0
$script:DragState          = $null
$script:DeskAuraWinRef     = $null
$script:DeskWallWinRef     = $null
$script:AiGuideWin         = $null
$script:PushedClipTmp      = $false
$script:ScreenTurnedOff    = $false
$script:Session            = @{ State = "Idle"; Mode = "None"; Since = [DateTime]::Now; LastError = ""; RecoveryCount = 0; History = (New-Object System.Collections.Generic.List[string]) }
$script:AdbStats           = @{ Total = 0; Failed = 0; Timeouts = 0; LastErr = ""; LastErrAt = [DateTime]::MinValue; LastLogAt = [DateTime]::MinValue }
$script:LastAdbResult      = $null
$script:ScErrTask          = $null
$script:ScIntentionalStop  = $false
$script:ScLaunchMeta       = @{ PrimaryArgs = ""; FallbackArgs = ""; FallbackArgs2 = ""; Mode = ""; Hidden = $false }
$script:AdbVerifiedTarget  = ""
$script:AdbVerifiedAt      = [DateTime]::MinValue
$script:LastProbeRttMs     = -1
$script:ScRecoverAttempts  = 0
$script:ScLastStderr       = ""
$script:ScLastExitCode     = 0
$script:LastNotifSig       = ""
$script:RecProc            = $null
$script:RecFile            = ""
$script:RecStartedAt       = [DateTime]::MinValue
$script:ClipHistory        = New-Object System.Collections.Generic.List[string]
$script:DeskSwitching      = $false
$script:LocalPlayer        = $null
$script:LocalTrackPath     = ""
$script:LocalTrackKey      = ""
$script:LocalCacheJob      = $null
$script:LocalCacheTarget   = $null
$script:DacWin             = $null
$script:BugWin             = $null
$script:MusicFolderWin     = $null
$script:ConfirmWin         = $null
$script:ModeMenuWin        = $null
$script:SettingsWin        = $null
$script:AudioActiveQueue   = New-Object System.Collections.ArrayList
$script:LibRefreshing      = $false
$script:MetaCache          = @{}
$script:ScHasWindow        = $false
$script:LogDirReady        = $false
$script:LogWriteCount      = 0

function Write-PhoneHubLog([string]$level, [string]$source, [string]$message, [string]$detail = "") {
    try {
        $now  = Get-Date
        $ts   = $now.ToString("yyyy-MM-dd HH:mm:ss")
        $line = "[$ts] [$level] [$source] $message"
        if (-not [string]::IsNullOrWhiteSpace($detail)) { $line += "`r`n    $detail" }
        if ($null -ne $script:DiagEvents) {
            if ($script:DiagEvents.Count -ge 250) { $script:DiagEvents.RemoveAt(0) }
            $script:DiagEvents.Add($line)
        }
        $script:LogWriteCount++
        if (($script:LogWriteCount % 20) -eq 1 -and (Test-Path $script:LogFile) -and ((Get-Item $script:LogFile).Length -gt 524288)) {
            $tail = Get-Content $script:LogFile -Tail 250 -Encoding UTF8
            $tail | Set-Content $script:LogFile -Encoding UTF8
        }
        Add-Content -Path $script:LogFile -Value $line -Encoding UTF8

        # ثبت ساختاریافته روزانه (JSONL) با نگهداری ۷ روزه برای حفظ رویدادهای ابتدای سشن
        if (-not $script:LogDirReady) {
            if (-not (Test-Path $script:LogDir)) { New-Item -ItemType Directory -Path $script:LogDir -Force | Out-Null }
            $script:LogDirReady = $true
        }
        if (-not $script:JsonlCleaned) {
            $script:JsonlCleaned = $true
            $cutoff = $now.AddDays(-7)
            Get-ChildItem $script:LogDir -Filter "syncframe_*.jsonl" -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -lt $cutoff } | Remove-Item -Force -ErrorAction SilentlyContinue
        }
        $jFile = Join-Path $script:LogDir ("syncframe_" + $now.ToString("yyyyMMdd") + ".jsonl")
        $entry = ([ordered]@{ ts = $now.ToString("o"); lvl = $level; src = $source; msg = $message; det = $detail } | ConvertTo-Json -Compress)
        Add-Content -Path $jFile -Value $entry -Encoding UTF8
    } catch {}
}

function Write-PhoneHubException([string]$source, $errObj, [bool]$notifyUser = $true) {
    try {
        $ex = $errObj
        $posInfo = ""
        $stack   = ""
        if ($errObj -is [System.Management.Automation.ErrorRecord]) {
            $ex = $errObj.Exception
            if ($errObj.InvocationInfo) {
                $lnTxt = if ($errObj.InvocationInfo.Line) { $errObj.InvocationInfo.Line.Trim() } else { "" }
                $posInfo = "Line=$($errObj.InvocationInfo.ScriptLineNumber) Cmd=$($errObj.InvocationInfo.MyCommand) Code=$lnTxt"
            }
            if ($errObj.ScriptStackTrace) { $stack = $errObj.ScriptStackTrace }
        }
        $msg = if ($ex -and $ex.Message) { $ex.Message } else { [string]$errObj }
        $inner = if ($ex -and $ex.InnerException) { " | Inner: $($ex.InnerException.Message)" } else { "" }
        $detParts = New-Object System.Collections.Generic.List[string]
        if ($posInfo) { $detParts.Add($posInfo) }
        if ($stack)   { $detParts.Add("Stack: $($stack -replace '\r?\n',' -> ')") }
        elseif ($ex -and $ex.StackTrace) {
            $topStack = (($ex.StackTrace -split "`r?`n") | Select-Object -First 3) -join " -> "
            $detParts.Add("ClrStack: $topStack")
        }
        $script:LastErrMsg = "[$source] $msg"
        Write-PhoneHubLog "ERR" $source "$msg$inner" ($detParts -join " | ")

        if ($notifyUser) {
            if ($script:LaunchWin -and $script:LaunchWin.IsVisible) {
                try {
                    $stCtrl = $script:LaunchWin.FindName("TxtStatus")
                    if ($stCtrl) { $stCtrl.Text = "⚠ [$source] $msg" }
                } catch {}
            } elseif ($script:TrayIcon) {
                try { $script:TrayIcon.ShowBalloonTip(4000, "SyncFrame Error ($source)", $msg, [System.Windows.Forms.ToolTipIcon]::Error) } catch {}
            }
        }
    } catch {}
}

[System.Windows.Threading.Dispatcher]::CurrentDispatcher.add_UnhandledException({
    param($s,$e)
    Write-PhoneHubException "Dispatcher" $e.Exception $true
    $e.Handled = $true
})
[AppDomain]::CurrentDomain.add_UnhandledException({
    param($s,$e)
    Write-PhoneHubException "AppDomain" $e.ExceptionObject $false
})
#--- [/SUB-01.1] ---

#--- [SUB-01.2: UNIFIED NATIVE DLL (WIN32, DWM GLASS, 60FPS DRAG, KNOWN FOLDERS & HSL)] ---
if (-not ([System.Management.Automation.PSTypeName]'SyncFrameNative').Type -or
    -not ([System.Management.Automation.PSTypeName]'SyncFrameGlass').Type -or
    -not ([System.Management.Automation.PSTypeName]'SyncFrameFastDrag').Type -or
    -not ([System.Management.Automation.PSTypeName]'SyncFrameVirtualDrag').Type -or
    -not ([System.Management.Automation.PSTypeName]'SyncFrameAudioMeta').Type) {
    $coreCs = @'
using System;
using System.Runtime.InteropServices;

public class SyncFrameNative {
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    [DllImport("user32.dll")] public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
    [DllImport("shell32.dll")] private static extern int SHGetKnownFolderPath(ref Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);
    [DllImport("kernel32.dll")] private static extern bool FreeConsole();

    public static readonly IntPtr HWND_TOPMOST   = new IntPtr(-1);
    public static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
    public static readonly IntPtr HWND_TOP       = new IntPtr(0);
    public const uint SWP_NOMOVE      = 0x0002;
    public const uint SWP_NOSIZE      = 0x0001;
    public const uint SWP_NOACTIVATE  = 0x0010;
    public const uint KEYEVENTF_KEYUP = 0x0002;
    public const int  SW_HIDE         = 0;
    public const int  SW_MINIMIZE     = 6;
    public const int  SW_RESTORE      = 9;
    public const int  GWL_EXSTYLE     = -20;
    public const int  WS_EX_TOOLWINDOW = 0x00000080;
    public const int  WS_EX_APPWINDOW  = 0x00040000;

    public static void DetachConsole() {
        try { FreeConsole(); } catch {}
    }

    public static string GetVideosPath() {
        IntPtr ptr = IntPtr.Zero;
        try {
            Guid vidGuid = new Guid("18989B1D-99B5-455B-841C-AB7C74E4DDFC");
            if (SHGetKnownFolderPath(ref vidGuid, 0, IntPtr.Zero, out ptr) == 0 && ptr != IntPtr.Zero) {
                string path = Marshal.PtrToStringUni(ptr);
                if (!string.IsNullOrEmpty(path)) return path;
            }
        } catch {} finally {
            if (ptr != IntPtr.Zero) Marshal.FreeCoTaskMem(ptr);
        }
        return Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
    }

    public static string GetDownloadsPath() {
        IntPtr ptr = IntPtr.Zero;
        try {
            Guid dlGuid = new Guid("374DE290-123F-4565-9164-39C4925E467B");
            if (SHGetKnownFolderPath(ref dlGuid, 0, IntPtr.Zero, out ptr) == 0 && ptr != IntPtr.Zero) {
                string path = Marshal.PtrToStringUni(ptr);
                if (!string.IsNullOrEmpty(path)) return path;
            }
        } catch {} finally {
            if (ptr != IntPtr.Zero) Marshal.FreeCoTaskMem(ptr);
        }
        return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }

    public static void HideCompletely(IntPtr hWnd) {
        if (hWnd == IntPtr.Zero) return;
        ShowWindow(hWnd, SW_HIDE);
        int ex = GetWindowLong(hWnd, GWL_EXSTYLE);
        ex = (ex | WS_EX_TOOLWINDOW) & ~WS_EX_APPWINDOW;
        SetWindowLong(hWnd, GWL_EXSTYLE, ex);
        ShowWindow(hWnd, SW_HIDE);
    }

    public static void SendWinCtrlV() {
        keybd_event(0x5B, 0, 0, UIntPtr.Zero);
        keybd_event(0x11, 0, 0, UIntPtr.Zero);
        keybd_event(0x56, 0, 0, UIntPtr.Zero);
        keybd_event(0x56, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        keybd_event(0x11, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        keybd_event(0x5B, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    public static void SendAltKey(IntPtr hWnd, byte vk, bool withShift) {
        if (hWnd == IntPtr.Zero) return;
        SetForegroundWindow(hWnd);
        System.Threading.Thread.Sleep(35);
        keybd_event(0x12, 0, 0, UIntPtr.Zero);
        if (withShift) keybd_event(0x10, 0, 0, UIntPtr.Zero);
        keybd_event(vk, 0, 0, UIntPtr.Zero);
        keybd_event(vk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        if (withShift) keybd_event(0x10, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        keybd_event(0x12, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }

    public static string HslToHex(double h, double s, double l) {
        h = ((h % 360) + 360) % 360;
        s = Math.Max(0, Math.Min(1, s));
        l = Math.Max(0, Math.Min(1, l));
        double c = (1 - Math.Abs(2 * l - 1)) * s;
        double x = c * (1 - Math.Abs((h / 60.0) % 2 - 1));
        double m = l - c / 2.0;
        double r = 0, g = 0, b = 0;
        if (h < 60) { r = c; g = x; }
        else if (h < 120) { r = x; g = c; }
        else if (h < 180) { g = c; b = x; }
        else if (h < 240) { g = x; b = c; }
        else if (h < 300) { r = x; b = c; }
        else { r = c; b = x; }
        int R = (int)Math.Round((r + m) * 255);
        int G = (int)Math.Round((g + m) * 255);
        int B = (int)Math.Round((b + m) * 255);
        return string.Format("#FF{0:X2}{1:X2}{2:X2}", R, G, B);
    }

    public static double[] HexToHsl(string hex) {
        hex = hex.Replace("#", "").Trim();
        if (hex.Length == 8) hex = hex.Substring(2);
        if (hex.Length != 6) return new double[] { 265, 0.7, 0.6 };
        double r = Convert.ToInt32(hex.Substring(0, 2), 16) / 255.0;
        double g = Convert.ToInt32(hex.Substring(2, 2), 16) / 255.0;
        double b = Convert.ToInt32(hex.Substring(4, 2), 16) / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double h = 0, s = 0, l = (max + min) / 2.0;
        if (max != min) {
            double d = max - min;
            s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);
            if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
            else if (max == g) h = (b - r) / d + 2;
            else h = (r - g) / d + 4;
            h *= 60.0;
        }
        return new double[] { h, s, l };
    }

    public static byte[] ExtractCoverArt(byte[] data) {
        if (data == null || data.Length < 64) return null;
        int limit = data.Length;
        if (data[0] == 0x49 && data[1] == 0x44 && data[2] == 0x33 && data.Length > 10) {
            int tagSize = ((data[6] & 0x7F) << 21) | ((data[7] & 0x7F) << 14) | ((data[8] & 0x7F) << 7) | (data[9] & 0x7F);
            if (tagSize > 64) limit = Math.Min(data.Length, tagSize + 10);
        }
        for (int i = 0; i < limit - 16; i++) {
            if (data[i] == 0x89 && data[i+1] == 0x50 && data[i+2] == 0x4E && data[i+3] == 0x47 &&
                data[i+4] == 0x0D && data[i+5] == 0x0A && data[i+6] == 0x1A && data[i+7] == 0x0A) {
                for (int j = i + 12; j < limit - 8; j++) {
                    if (data[j] == 0x49 && data[j+1] == 0x45 && data[j+2] == 0x4E && data[j+3] == 0x44) {
                        int len = (j + 8) - i;
                        if (len > 512) { byte[] img = new byte[len]; Array.Copy(data, i, img, 0, len); return img; }
                    }
                }
            }
        }
        for (int i = 0; i < limit - 16; i++) {
            if (data[i] == 0xFF && data[i+1] == 0xD8 && data[i+2] == 0xFF &&
               (data[i+3] == 0xE0 || data[i+3] == 0xE1 || data[i+3] == 0xE2 || data[i+3] == 0xDB || data[i+3] == 0xEE || data[i+3] == 0xED || data[i+3] == 0xFE || data[i+3] == 0xC0)) {
                for (int j = limit - 2; j > i + 512; j--) {
                    if (data[j] == 0xFF && data[j+1] == 0xD9) {
                        int len = (j + 2) - i;
                        byte[] img = new byte[len]; Array.Copy(data, i, img, 0, len); return img;
                    }
                }
            }
        }
        return null;
    }
}

public class SyncFrameGlass {
    [StructLayout(LayoutKind.Sequential)]
    public struct AccentPolicy {
        public int AccentState;
        public int AccentFlags;
        public int GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct WindowCompositionAttributeData {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [DllImport("user32.dll")] public static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);
    [DllImport("gdi32.dll")]  public static extern IntPtr CreateRoundRectRgn(int nLeftRect, int nTopRect, int nRightRect, int nBottomRect, int nWidthEllipse, int nHeightEllipse);
    [DllImport("gdi32.dll")]  public static extern bool DeleteObject(IntPtr hObject);
    [DllImport("user32.dll")] public static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);

    public static void SetDwmBackdrop(IntPtr hwnd, bool enableGlass) {
        if (hwnd == IntPtr.Zero) return;
        try {
            int dark = 1;
            DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
            int corner = 2;
            DwmSetWindowAttribute(hwnd, 33, ref corner, sizeof(int));

            var accent = new AccentPolicy {
                AccentState   = enableGlass ? 3 : 0,
                AccentFlags   = 0,
                GradientColor = 0,
                AnimationId   = 0
            };
            int size = Marshal.SizeOf(accent);
            IntPtr ptr = Marshal.AllocHGlobal(size);
            Marshal.StructureToPtr(accent, ptr, false);
            var data = new WindowCompositionAttributeData { Attribute = 19, SizeOfData = size, Data = ptr };
            SetWindowCompositionAttribute(hwnd, ref data);
            Marshal.FreeHGlobal(ptr);

            if (!enableGlass) {
                SetWindowRgn(hwnd, IntPtr.Zero, true);
            }
        } catch {}
    }

    public static void ClipRoundedGlass(IntPtr hwnd, int widthPx, int heightPx, int radiusPx) {
        if (hwnd == IntPtr.Zero || widthPx < 12 || heightPx < 12) return;
        try {
            int diam = Math.Max(4, radiusPx * 2);
            IntPtr rgn = CreateRoundRectRgn(0, 0, widthPx + 1, heightPx + 1, diam, diam);
            if (rgn != IntPtr.Zero) {
                if (SetWindowRgn(hwnd, rgn, true) == 0) {
                    DeleteObject(rgn);
                }
            }
        } catch {}
    }
}

public class SyncFrameFastDrag {
    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X; public int Y; }

    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT pt);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);

    private const uint GW_HWNDPREV     = 3;
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out SyncFrameNative.RECT lpRect);
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int nIndex);
    [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, out SyncFrameNative.RECT pvParam, uint fWinIni);
    private const int  GWL_STYLE       = -16;
    private const int  WS_CAPTION      = 0x00C00000;
    private const int  GWL_EXSTYLE     = -20;
    private const int  WS_EX_TOPMOST   = 0x00000008;
    private const uint SWP_ZONLY       = 0x0013; // SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE
    private static readonly IntPtr HWND_TOP       = new IntPtr(0);
    private static readonly IntPtr HWND_TOPMOST   = new IntPtr(-1);
    private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);

    // تشخیص دقیق تمام‌صفحه واقعی (فقط وقتی نوار عنوان WS_CAPTION حذف شده و کل صفحه فیزیکی پر شده باشد؛ پنجره Maximize هرگز اشتباه گرفته نمی‌شود)
    public static bool IsTrueFullscreen(IntPtr hwnd) {
        if (hwnd == IntPtr.Zero) return false;
        try {
            int style = GetWindowLong(hwnd, GWL_STYLE);
            if ((style & WS_CAPTION) != 0) return false;
            SyncFrameNative.RECT r;
            if (!GetWindowRect(hwnd, out r)) return false;
            int sw = GetSystemMetrics(0);
            int sh = GetSystemMetrics(1);
            return (r.Left <= 2 && r.Top <= 2 && r.Right >= (sw - 2) && r.Bottom >= (sh - 2));
        } catch { return false; }
    }

    // قفل ابعاد پنجره در فضای واقعی مانیتور با مختصات فیزیکی یکسان (حل قطعی بیرون‌زدگی 1440p روی مانیتور 1080p با اسکیل 125%)
    public static bool ClampWindowToWorkArea(IntPtr hwnd, double aspectRatio, bool borderless) {
        if (hwnd == IntPtr.Zero) return false;
        try {
            if (IsTrueFullscreen(hwnd)) return false;
            SyncFrameNative.RECT r, wa;
            if (!GetWindowRect(hwnd, out r)) return false;
            if (!SystemParametersInfo(0x0030, 0, out wa, 0)) return false;

            int waW = wa.Right - wa.Left;
            int waH = wa.Bottom - wa.Top;
            int curW = r.Right - r.Left;
            int curH = r.Bottom - r.Top;
            if (waW < 300 || waH < 200 || curW < 100 || curH < 100) return false;

            bool overflow = (curW > waW - 4) || (curH > waH - 4) || (r.Right > wa.Right + 2) || (r.Bottom > wa.Bottom + 2) || (r.Left < wa.Left - 8) || (r.Top < wa.Top - 8);
            if (!overflow) return false;

            int padX = borderless ? 0 : 16;
            int padY = borderless ? 0 : 39;
            int maxClientW = Math.Max(480, waW - 24 - padX);
            int maxClientH = Math.Max(300, waH - 20 - padY);
            double ar = (aspectRatio > 0.3 && aspectRatio < 4.0) ? aspectRatio : (16.0 / 9.0);

            int cw = maxClientW;
            int ch = (int)Math.Round(cw / ar);
            if (ch > maxClientH) {
                ch = maxClientH;
                cw = (int)Math.Round(ch * ar);
            }
            int newW = cw + padX;
            int newH = ch + padY;
            int newX = wa.Left + Math.Max(4, (waW - newW) / 2);
            int newY = wa.Top  + Math.Max(4, (waH - newH) / 2);
            SetWindowPos(hwnd, IntPtr.Zero, newX, newY, newW, newH, 0x0014);
            return true;
        } catch { return false; }
    }

    public static void MoveFast(IntPtr hwnd, int x, int y) {
        if (hwnd == IntPtr.Zero) return;
        SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, 0x0415);
    }

    public static void PlaceBehindFast(IntPtr hwnd, IntPtr insertAfter, int x, int y, int w, int h) {
        if (hwnd == IntPtr.Zero) return;
        SetWindowPos(hwnd, insertAfter, x, y, w, h, 0x0410);
    }

    // قفل هوشمند Z-Order: وقتی دسکتاپ فعال یا پین است همیشه فوری روی دسکتاپ دیده می‌شود (حتی هنگام اولین اجرا در حالت Windowed)؛ وقتی برنامه دیگری فعال است همراه دسکتاپ زیر آن می‌رود
    public static void SyncOverlayZOrder(IntPtr barHwnd, IntPtr targetHwnd, bool pinned, bool isDeskActive, bool popupOpen) {
        if (barHwnd == IntPtr.Zero || targetHwnd == IntPtr.Zero) return;
        try {
            bool barTopmost = (GetWindowLong(barHwnd, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0;

            if (pinned) {
                if (!barTopmost) {
                    SetWindowPos(targetHwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_ZONLY);
                    SetWindowPos(barHwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_ZONLY);
                } else if (!popupOpen && GetWindow(targetHwnd, GW_HWNDPREV) != barHwnd) {
                    SetWindowPos(barHwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_ZONLY);
                }
                return;
            }

            if (isDeskActive) {
                // تا زمانی که پنجره دسکتاپ یا ابزارهای SyncFrame فوکوس دارند، نوار روی Topmost می‌ماند تا هرگز پشت scrcpy پنهان نشود
                if (!barTopmost) {
                    SetWindowPos(barHwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_ZONLY);
                }
                return;
            }

            // کاربر روی برنامه دیگری در ویندوز کلیک کرده: خروج از Topmost و قرارگیری دقیقاً بین برنامه فعال و پنجره دسکتاپ
            if (barTopmost) {
                SetWindowPos(barHwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_ZONLY);
            }
            if (GetWindow(targetHwnd, GW_HWNDPREV) == barHwnd) return;

            IntPtr cur = GetWindow(targetHwnd, GW_HWNDPREV);
            IntPtr aboveNonTopmost = IntPtr.Zero;
            int guard = 0;
            while (cur != IntPtr.Zero && guard++ < 80) {
                if (cur != barHwnd && IsWindowVisible(cur)) {
                    bool isTop = (GetWindowLong(cur, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0;
                    if (!isTop) {
                        aboveNonTopmost = cur;
                        break;
                    }
                }
                cur = GetWindow(cur, GW_HWNDPREV);
            }

            if (aboveNonTopmost != IntPtr.Zero) {
                SetWindowPos(barHwnd, aboveNonTopmost, 0, 0, 0, 0, SWP_ZONLY);
            } else {
                SetWindowPos(barHwnd, HWND_TOP, 0, 0, 0, 0, SWP_ZONLY);
            }
        } catch {}
    }
}

// انتقال فایل کاملاً غیرمسدودکننده و پرسرعت از گوشی به ویندوز:
// IDataObjectAsyncCapability (بازگشت فوری DoDragDrop در <1ms) + MTA IStream (صفر فریز روی UI) + Direct ADB TCP sync:RECV با بافر حلقوی 8MB
[ComImport]
[Guid("3D8B0590-F691-11D2-8EA9-006097DF5BD4")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface ISyncFrameAsyncOp {
    [PreserveSig] int SetAsyncMode([In] int fDoOpAsync);
    [PreserveSig] int GetAsyncMode([Out] out int pfIsOpAsync);
    [PreserveSig] int StartOperation([In] IntPtr pbcReserved);
    [PreserveSig] int InOperation([Out] out int pfInAsyncOp);
    [PreserveSig] int EndOperation([In] int hResult, [In] IntPtr pbcReserved, [In] uint dwEffects);
}

[ComImport]
[Guid("00000121-0000-0000-C000-000000000046")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface ISyncFrameDropSource {
    [PreserveSig] int QueryContinueDrag([In] int fEscapePressed, [In] uint grfKeyState);
    [PreserveSig] int GiveFeedback([In] uint dwEffect);
}

public class SyncFrameVirtualDrag : System.Runtime.InteropServices.ComTypes.IDataObject, ISyncFrameAsyncOp {
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegisterClipboardFormat(string lpszFormat);
    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);
    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalLock(IntPtr hMem);
    [DllImport("kernel32.dll")]
    private static extern bool GlobalUnlock(IntPtr hMem);
    [DllImport("ole32.dll")]
    private static extern int DoDragDrop(System.Runtime.InteropServices.ComTypes.IDataObject pDataObj, ISyncFrameDropSource pDropSource, uint dwOKEffects, out uint pdwEffect);
    [DllImport("ole32.dll")]
    private static extern int CoMarshalInterThreadInterfaceInStream([In] ref Guid riid, IntPtr pUnk, out IntPtr ppStm);
    [DllImport("ole32.dll")]
    private static extern int CoGetInterfaceAndReleaseStream(IntPtr pStm, [In] ref Guid riid, out IntPtr ppv);

    private static readonly short CF_FILEDESCRIPTORW = (short)RegisterClipboardFormat("FileGroupDescriptorW");
    private static readonly short CF_FILECONTENTS    = (short)RegisterClipboardFormat("FileContents");
    private static readonly Guid  IID_ISTREAM        = new Guid("0000000C-0000-0000-C000-000000000046");

    private static readonly object _progLock = new object();
    private static volatile bool _cancelRequested = false;
    private static int  _activeStreams   = 0;
    private static string _curFileName = "";
    private static long   _curDone     = 0;
    private static long   _curTotal    = 0;
    private static long   _curStartTicks = 0;

    public static void CancelAll() {
        _cancelRequested = true;
    }

    public static bool IsTransferActive() {
        return _activeStreams > 0;
    }

    public static string GetProgressSnapshot() {
        if (_activeStreams <= 0) return "";
        lock (_progLock) {
            if (_activeStreams <= 0) return "";
            double sec = Math.Max(0.2, (DateTime.UtcNow.Ticks - _curStartTicks) / 10000000.0);
            double mbps = (_curDone / 1048576.0) / sec;
            int pct = (_curTotal > 0) ? Math.Max(1, Math.Min(99, (int)Math.Round((_curDone * 100.0) / _curTotal))) : 0;
            return string.Format("{0}|{1}|{2}|{3}|{4:0.0}", pct, _curDone, _curTotal, _curFileName.Replace("|", " "), mbps);
        }
    }

    private sealed class SimpleDropSource : ISyncFrameDropSource {
        public int QueryContinueDrag(int fEscapePressed, uint grfKeyState) {
            if (fEscapePressed != 0) return 0x00040101;
            if ((grfKeyState & 1) == 0) return 0x00040100;
            return 0;
        }
        public int GiveFeedback(uint dwEffect) {
            return 0x00040102;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FILEDESCRIPTORW {
        public uint dwFlags;
        public Guid clsid;
        public int sizelCx;
        public int sizelCy;
        public int pointlX;
        public int pointlY;
        public uint dwFileAttributes;
        public long ftCreationTime;
        public long ftLastAccessTime;
        public long ftLastWriteTime;
        public uint nFileSizeHigh;
        public uint nFileSizeLow;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string cFileName;
    }

    private sealed class AdbPullIStream : System.Runtime.InteropServices.ComTypes.IStream {
        private readonly string _adbPath;
        private readonly string _target;
        private readonly string _remotePath;
        private readonly string _fileName;
        private readonly long   _size;

        private const int RING_SIZE = 8 * 1024 * 1024;
        private readonly byte[] _ring = new byte[RING_SIZE];
        private readonly object _lock = new object();
        private int  _rPos = 0;
        private int  _wPos = 0;
        private int  _count = 0;
        private bool _eof = false;
        private bool _started = false;
        private bool _disposed = false;
        private long _pos = 0;
        private long _bytesSent = 0;
        private System.Threading.Thread _bgThread;
        private System.Net.Sockets.TcpClient _tcp;
        private System.Diagnostics.Process _proc;

        public AdbPullIStream(string adbPath, string target, string remotePath, string fileName, long size) {
            _adbPath = adbPath; _target = target; _remotePath = remotePath; _fileName = fileName; _size = size;
        }

        ~AdbPullIStream() { Cleanup(); }

        private void EnsureStarted() {
            lock (_lock) {
                if (_started) return;
                _started = true;
            }
            System.Threading.Interlocked.Increment(ref _activeStreams);
            lock (_progLock) {
                _curFileName = _fileName;
                _curDone = 0;
                _curTotal = _size;
                _curStartTicks = DateTime.UtcNow.Ticks;
            }
            _bgThread = new System.Threading.Thread(ProducerLoop) { IsBackground = true };
            _bgThread.Start();
        }

        private static bool ReadExact(System.IO.Stream s, byte[] buf, int offset, int count) {
            int done = 0;
            while (done < count) {
                int n = s.Read(buf, offset + done, count - done);
                if (n <= 0) return false;
                done += n;
            }
            return true;
        }

        private static void WriteAdbReq(System.IO.Stream s, string req) {
            byte[] payload = System.Text.Encoding.UTF8.GetBytes(req);
            byte[] hdr = System.Text.Encoding.ASCII.GetBytes(payload.Length.ToString("X4"));
            s.Write(hdr, 0, hdr.Length);
            s.Write(payload, 0, payload.Length);
            s.Flush();
        }

        private bool PushToRing(byte[] src, int offset, int len) {
            int copied = 0;
            while (copied < len) {
                lock (_lock) {
                    while (_count == RING_SIZE && !_disposed && !_cancelRequested) {
                        System.Threading.Monitor.Wait(_lock, 100);
                    }
                    if (_disposed || _cancelRequested) return false;
                    int free = RING_SIZE - _count;
                    int toCopy = Math.Min(free, len - copied);
                    int tail = RING_SIZE - _wPos;
                    if (toCopy <= tail) {
                        Buffer.BlockCopy(src, offset + copied, _ring, _wPos, toCopy);
                        _wPos = (_wPos + toCopy) % RING_SIZE;
                    } else {
                        Buffer.BlockCopy(src, offset + copied, _ring, _wPos, tail);
                        int rem = toCopy - tail;
                        Buffer.BlockCopy(src, offset + copied + tail, _ring, 0, rem);
                        _wPos = rem;
                    }
                    _count += toCopy;
                    copied += toCopy;
                    System.Threading.Monitor.PulseAll(_lock);
                }
            }
            return true;
        }

        private bool TryDirectSyncRecv() {
            int port = 5037;
            string envP = Environment.GetEnvironmentVariable("ANDROID_ADB_SERVER_PORT");
            if (!string.IsNullOrEmpty(envP)) { int pTmp; if (int.TryParse(envP, out pTmp) && pTmp > 0 && pTmp < 65536) port = pTmp; }

            var tcp = new System.Net.Sockets.TcpClient();
            _tcp = tcp;
            try {
                tcp.NoDelay = true;
                tcp.ReceiveBufferSize = 4 * 1024 * 1024;
                tcp.SendBufferSize    = 512 * 1024;
                tcp.Connect("127.0.0.1", port);
                var ns = tcp.GetStream();
                byte[] resp = new byte[4];

                WriteAdbReq(ns, "host:transport:" + _target);
                if (!ReadExact(ns, resp, 0, 4) || resp[0] != (byte)'O' || resp[1] != (byte)'K') return false;

                WriteAdbReq(ns, "sync:");
                if (!ReadExact(ns, resp, 0, 4) || resp[0] != (byte)'O' || resp[1] != (byte)'K') return false;

                byte[] pathBytes = System.Text.Encoding.UTF8.GetBytes(_remotePath);
                byte[] recvCmd = new byte[8 + pathBytes.Length];
                recvCmd[0] = (byte)'R'; recvCmd[1] = (byte)'E'; recvCmd[2] = (byte)'C'; recvCmd[3] = (byte)'V';
                byte[] lenB = BitConverter.GetBytes((uint)pathBytes.Length);
                Buffer.BlockCopy(lenB, 0, recvCmd, 4, 4);
                Buffer.BlockCopy(pathBytes, 0, recvCmd, 8, pathBytes.Length);
                ns.Write(recvCmd, 0, recvCmd.Length);
                ns.Flush();

                byte[] pktHdr = new byte[8];
                byte[] chunk = new byte[131072];
                while (!_disposed && !_cancelRequested) {
                    if (!ReadExact(ns, pktHdr, 0, 8)) break;
                    byte c0 = pktHdr[0], c1 = pktHdr[1], c2 = pktHdr[2], c3 = pktHdr[3];
                    int dLen = BitConverter.ToInt32(pktHdr, 4);

                    if (c0 == (byte)'D' && c1 == (byte)'A' && c2 == (byte)'T' && c3 == (byte)'A') {
                        if (dLen < 0 || dLen > 16 * 1024 * 1024) break;
                        if (dLen > chunk.Length) chunk = new byte[dLen];
                        if (!ReadExact(ns, chunk, 0, dLen)) break;
                        if (!PushToRing(chunk, 0, dLen)) break;
                    } else if (c0 == (byte)'D' && c1 == (byte)'O' && c2 == (byte)'N' && c3 == (byte)'E') {
                        try {
                            byte[] q = new byte[] { (byte)'Q', (byte)'U', (byte)'I', (byte)'T', 0, 0, 0, 0 };
                            ns.Write(q, 0, 8); ns.Flush();
                        } catch {}
                        return true;
                    } else {
                        return false;
                    }
                }
                return true;
            } catch {
                return false;
            } finally {
                _tcp = null;
                try { tcp.Close(); } catch {}
            }
        }

        private void FallbackExecOut() {
            System.Diagnostics.Process p = null;
            try {
                string esc = _remotePath.Replace("'", "'\\''");
                var psi = new System.Diagnostics.ProcessStartInfo {
                    FileName = _adbPath,
                    Arguments = "-s " + _target + " exec-out \"cat '" + esc + "'\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden,
                    RedirectStandardOutput = true
                };
                p = System.Diagnostics.Process.Start(psi);
                _proc = p;
                if (p == null) return;
                var stm = p.StandardOutput.BaseStream;
                byte[] buf = new byte[262144];
                while (!_disposed && !_cancelRequested) {
                    int n = stm.Read(buf, 0, buf.Length);
                    if (n <= 0) break;
                    if (!PushToRing(buf, 0, n)) break;
                }
            } catch {} finally {
                _proc = null;
                if (p != null) {
                    try { if (!p.HasExited) p.Kill(); } catch {}
                    try { p.Dispose(); } catch {}
                }
            }
        }

        private void ProducerLoop() {
            try {
                if (!TryDirectSyncRecv() && !_disposed && !_cancelRequested) {
                    bool noDataYet;
                    lock (_lock) { noDataYet = (_bytesSent == 0 && _count == 0); }
                    if (noDataYet) FallbackExecOut();
                }
            } finally {
                lock (_lock) {
                    _eof = true;
                    System.Threading.Monitor.PulseAll(_lock);
                }
            }
        }

        private void Cleanup() {
            bool dec = false;
            lock (_lock) {
                if (_disposed) return;
                _disposed = true;
                _eof = true;
                if (_started) dec = true;
                System.Threading.Monitor.PulseAll(_lock);
            }
            if (_tcp != null) { try { _tcp.Close(); } catch {} _tcp = null; }
            if (_proc != null) { try { if (!_proc.HasExited) _proc.Kill(); } catch {} _proc = null; }
            if (dec) {
                int left = System.Threading.Interlocked.Decrement(ref _activeStreams);
                if (left < 0) System.Threading.Interlocked.Exchange(ref _activeStreams, 0);
            }
        }

        public void Read(byte[] pv, int cb, IntPtr pcbRead) {
            EnsureStarted();
            int totalRead = 0;
            while (totalRead < cb) {
                lock (_lock) {
                    while (_count == 0 && !_eof && !_disposed && !_cancelRequested) {
                        System.Threading.Monitor.Wait(_lock, 100);
                    }
                    if (_count == 0 || _disposed || _cancelRequested) break;
                    int take = Math.Min(_count, cb - totalRead);
                    int tail = RING_SIZE - _rPos;
                    if (take <= tail) {
                        Buffer.BlockCopy(_ring, _rPos, pv, totalRead, take);
                        _rPos = (_rPos + take) % RING_SIZE;
                    } else {
                        Buffer.BlockCopy(_ring, _rPos, pv, totalRead, tail);
                        int rem = take - tail;
                        Buffer.BlockCopy(_ring, 0, pv, totalRead + tail, rem);
                        _rPos = rem;
                    }
                    _count -= take;
                    totalRead += take;
                    _pos += take;
                    _bytesSent += take;
                    System.Threading.Monitor.PulseAll(_lock);
                }
            }
            if (totalRead > 0) {
                lock (_progLock) { _curDone = _bytesSent; }
            }
            if (totalRead == 0 || _cancelRequested) Cleanup();
            if (pcbRead != IntPtr.Zero) Marshal.WriteInt32(pcbRead, totalRead);
        }

        public void Stat(out System.Runtime.InteropServices.ComTypes.STATSTG pstatstg, int grfStatFlag) {
            pstatstg = new System.Runtime.InteropServices.ComTypes.STATSTG {
                pwcsName = _fileName,
                type = 2,
                cbSize = _size > 0 ? _size : 0
            };
        }

        public void Seek(long dlibMove, int dwOrigin, IntPtr plibNewPosition) {
            if (plibNewPosition != IntPtr.Zero) Marshal.WriteInt64(plibNewPosition, _pos);
        }
        public void Write(byte[] pv, int cb, IntPtr pcbWritten) { throw new NotSupportedException(); }
        public void SetSize(long libNewSize) { throw new NotSupportedException(); }
        public void CopyTo(System.Runtime.InteropServices.ComTypes.IStream pstm, long cb, IntPtr pcbRead, IntPtr pcbWritten) { throw new NotSupportedException(); }
        public void Commit(int grfCommitFlags) {}
        public void Revert() {}
        public void LockRegion(long libOffset, long cb, int dwLockType) {}
        public void UnlockRegion(long libOffset, long cb, int dwLockType) {}
        public void Clone(out System.Runtime.InteropServices.ComTypes.IStream ppstm) { ppstm = null; throw new NotSupportedException(); }
    }

    private sealed class SimpleEnumFormatEtc : System.Runtime.InteropServices.ComTypes.IEnumFORMATETC {
        private readonly System.Runtime.InteropServices.ComTypes.FORMATETC[] _formats;
        private int _index;
        public SimpleEnumFormatEtc(System.Runtime.InteropServices.ComTypes.FORMATETC[] formats) { _formats = formats; _index = 0; }
        public int Next(int celt, System.Runtime.InteropServices.ComTypes.FORMATETC[] rgelt, int[] pceltFetched) {
            int fetched = 0;
            while (fetched < celt && _index < _formats.Length) { rgelt[fetched++] = _formats[_index++]; }
            if (pceltFetched != null && pceltFetched.Length > 0) pceltFetched[0] = fetched;
            return (fetched == celt) ? 0 : 1;
        }
        public int Skip(int celt) { _index += celt; return (_index <= _formats.Length) ? 0 : 1; }
        public int Reset() { _index = 0; return 0; }
        public void Clone(out System.Runtime.InteropServices.ComTypes.IEnumFORMATETC newEnum) {
            var c = new SimpleEnumFormatEtc(_formats); c._index = _index; newEnum = c;
        }
    }

    private readonly string _adbPath;
    private readonly string _target;
    private readonly string[] _names;
    private readonly string[] _remotePaths;
    private readonly long[] _sizes;
    private int _isAsync = 1;
    private int _inOperation = 0;

    public SyncFrameVirtualDrag(string adbPath, string target, string[] names, string[] remotePaths, long[] sizes) {
        _adbPath = adbPath; _target = target; _names = names; _remotePaths = remotePaths; _sizes = sizes;
    }

    public static int StartAsyncDrag(string adbPath, string target, string[] names, string[] remotePaths, long[] sizes) {
        _cancelRequested = false;
        var obj = new SyncFrameVirtualDrag(adbPath, target, names, remotePaths, sizes);
        var src = new SimpleDropSource();
        uint effect = 0;
        return DoDragDrop(obj, src, 1u, out effect);
    }

    public int SetAsyncMode(int fDoOpAsync) { _isAsync = (fDoOpAsync != 0) ? 1 : 0; return 0; }
    public int GetAsyncMode(out int pfIsOpAsync) { pfIsOpAsync = _isAsync; return 0; }
    public int StartOperation(IntPtr pbcReserved) { _inOperation = 1; return 0; }
    public int InOperation(out int pfInAsyncOp) { pfInAsyncOp = _inOperation; return 0; }
    public int EndOperation(int hResult, IntPtr pbcReserved, uint dwEffects) { _inOperation = 0; return 0; }

    private static IntPtr CreateMtaStreamPointer(AdbPullIStream stm) {
        IntPtr marshalStm = IntPtr.Zero;
        Guid iid = IID_ISTREAM;
        var mta = new System.Threading.Thread(() => {
            IntPtr raw = IntPtr.Zero;
            try {
                raw = Marshal.GetComInterfaceForObject(stm, typeof(System.Runtime.InteropServices.ComTypes.IStream));
                int hr = CoMarshalInterThreadInterfaceInStream(ref iid, raw, out marshalStm);
                if (hr != 0) marshalStm = IntPtr.Zero;
            } catch {
                marshalStm = IntPtr.Zero;
            } finally {
                if (raw != IntPtr.Zero) Marshal.Release(raw);
            }
        });
        mta.SetApartmentState(System.Threading.ApartmentState.MTA);
        mta.IsBackground = true;
        mta.Start();
        mta.Join();

        if (marshalStm != IntPtr.Zero) {
            IntPtr proxyPtr = IntPtr.Zero;
            int hr2 = CoGetInterfaceAndReleaseStream(marshalStm, ref iid, out proxyPtr);
            if (hr2 == 0 && proxyPtr != IntPtr.Zero) return proxyPtr;
        }
        return Marshal.GetComInterfaceForObject(stm, typeof(System.Runtime.InteropServices.ComTypes.IStream));
    }

    public int QueryGetData(ref System.Runtime.InteropServices.ComTypes.FORMATETC format) {
        if (format.cfFormat == CF_FILEDESCRIPTORW && (format.tymed & System.Runtime.InteropServices.ComTypes.TYMED.TYMED_HGLOBAL) != 0) return 0;
        if (format.cfFormat == CF_FILECONTENTS && (format.tymed & System.Runtime.InteropServices.ComTypes.TYMED.TYMED_ISTREAM) != 0) return 0;
        return unchecked((int)0x80040064);
    }

    public void GetData(ref System.Runtime.InteropServices.ComTypes.FORMATETC format, out System.Runtime.InteropServices.ComTypes.STGMEDIUM medium) {
        medium = new System.Runtime.InteropServices.ComTypes.STGMEDIUM();
        if (format.cfFormat == CF_FILEDESCRIPTORW) {
            int descSize = Marshal.SizeOf(typeof(FILEDESCRIPTORW));
            int totalSize = 4 + (descSize * _names.Length);
            IntPtr hMem = GlobalAlloc(0x0042, (UIntPtr)totalSize);
            IntPtr ptr = GlobalLock(hMem);
            try {
                Marshal.WriteInt32(ptr, _names.Length);
                IntPtr cur = new IntPtr(ptr.ToInt64() + 4);
                for (int i = 0; i < _names.Length; i++) {
                    long sz = (i < _sizes.Length && _sizes[i] > 0) ? _sizes[i] : 0;
                    var fd = new FILEDESCRIPTORW {
                        dwFlags          = sz > 0 ? 0x00004044u : 0x00004004u,
                        dwFileAttributes = 0x80u,
                        nFileSizeHigh    = (uint)((sz >> 32) & 0xFFFFFFFF),
                        nFileSizeLow     = (uint)(sz & 0xFFFFFFFF),
                        cFileName        = _names[i]
                    };
                    Marshal.StructureToPtr(fd, cur, false);
                    cur = new IntPtr(cur.ToInt64() + descSize);
                }
            } finally { GlobalUnlock(hMem); }
            medium.tymed = System.Runtime.InteropServices.ComTypes.TYMED.TYMED_HGLOBAL;
            medium.unionmember = hMem;
            medium.pUnkForRelease = null;
            return;
        }
        if (format.cfFormat == CF_FILECONTENTS) {
            int idx = (format.lindex >= 0 && format.lindex < _names.Length) ? format.lindex : 0;
            long sz = (idx < _sizes.Length) ? _sizes[idx] : 0;
            var stm = new AdbPullIStream(_adbPath, _target, _remotePaths[idx], _names[idx], sz);
            medium.tymed = System.Runtime.InteropServices.ComTypes.TYMED.TYMED_ISTREAM;
            medium.unionmember = CreateMtaStreamPointer(stm);
            medium.pUnkForRelease = null;
            return;
        }
        Marshal.ThrowExceptionForHR(unchecked((int)0x80040064));
    }

    public System.Runtime.InteropServices.ComTypes.IEnumFORMATETC EnumFormatEtc(System.Runtime.InteropServices.ComTypes.DATADIR direction) {
        if (direction == System.Runtime.InteropServices.ComTypes.DATADIR.DATADIR_GET) {
            var list = new System.Runtime.InteropServices.ComTypes.FORMATETC[] {
                new System.Runtime.InteropServices.ComTypes.FORMATETC { cfFormat = CF_FILEDESCRIPTORW, dwAspect = System.Runtime.InteropServices.ComTypes.DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = System.Runtime.InteropServices.ComTypes.TYMED.TYMED_HGLOBAL },
                new System.Runtime.InteropServices.ComTypes.FORMATETC { cfFormat = CF_FILECONTENTS,    dwAspect = System.Runtime.InteropServices.ComTypes.DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = System.Runtime.InteropServices.ComTypes.TYMED.TYMED_ISTREAM }
            };
            return new SimpleEnumFormatEtc(list);
        }
        throw new NotImplementedException();
    }

    public void GetDataHere(ref System.Runtime.InteropServices.ComTypes.FORMATETC format, ref System.Runtime.InteropServices.ComTypes.STGMEDIUM medium) { throw new NotImplementedException(); }
    public int GetCanonicalFormatEtc(ref System.Runtime.InteropServices.ComTypes.FORMATETC formatIn, out System.Runtime.InteropServices.ComTypes.FORMATETC formatOut) { formatOut = formatIn; return 0x00040130; }
    public void SetData(ref System.Runtime.InteropServices.ComTypes.FORMATETC formatIn, ref System.Runtime.InteropServices.ComTypes.STGMEDIUM medium, bool release) { throw new NotSupportedException(); }
    public int DAdvise(ref System.Runtime.InteropServices.ComTypes.FORMATETC pFormatetc, System.Runtime.InteropServices.ComTypes.ADVF advf, System.Runtime.InteropServices.ComTypes.IAdviseSink adviseSink, out int connection) { connection = 0; return unchecked((int)0x80040003); }
    public void DUnadvise(int connection) {}
    public int EnumDAdvise(out System.Runtime.InteropServices.ComTypes.IEnumSTATDATA enumAdvise) { enumAdvise = null; return unchecked((int)0x80040003); }
}

// استخراج دقیق مشخصات صوتی (فرمت، بیت‌ریت واقعی، نرخ نمونه‌برداری، عمق بیت و مدت‌زمان) از هدر فایل‌های FLAC/WAV/MP3/M4A/OGG
public class SyncFrameAudioMeta {
    private static readonly int[] Mp3BrV1L3 = new int[] { 0,32,40,48,56,64,80,96,112,128,160,192,224,256,320,0 };
    private static readonly int[] Mp3BrV2L3 = new int[] { 0,8,16,24,32,40,48,56,64,80,96,112,128,144,160,0 };
    private static readonly int[] Mp3SrV1   = new int[] { 44100, 48000, 32000, 0 };
    private static readonly int[] Mp3SrV2   = new int[] { 22050, 24000, 16000, 0 };
    private static readonly int[] Mp3SrV25  = new int[] { 11025, 12000, 8000, 0 };

    public static string Inspect(byte[] data, string fileName, long fileSize, long hintDurationMs) {
        string ext = "";
        if (!string.IsNullOrEmpty(fileName)) {
            int dot = fileName.LastIndexOf('.');
            if (dot >= 0 && dot < fileName.Length - 1) ext = fileName.Substring(dot + 1).ToUpperInvariant();
        }
        string fmt = string.IsNullOrEmpty(ext) ? "AUDIO" : ext;
        int brKbps = 0;
        int srHz   = 0;
        int bits   = 0;
        long durMs = hintDurationMs > 0 ? hintDurationMs : 0;

        if (data != null && data.Length >= 42) {
            // 1) FLAC: fLaC + STREAMINFO (34 bytes)
            if (data[0] == 0x66 && data[1] == 0x4C && data[2] == 0x61 && data[3] == 0x43) {
                fmt = "FLAC";
                int blkType = data[4] & 0x7F;
                if (blkType == 0 && data.Length >= 42) {
                    int b0 = data[18], b1 = data[19], b2 = data[20], b3 = data[21];
                    srHz = (b0 << 12) | (b1 << 4) | ((b2 >> 4) & 0x0F);
                    bits = (((b2 & 0x01) << 4) | ((b3 >> 4) & 0x0F)) + 1;
                    long totalSamples = ((long)(b3 & 0x0F) << 32) | ((long)data[22] << 24) | ((long)data[23] << 16) | ((long)data[24] << 8) | (long)data[25];
                    if (srHz > 0 && totalSamples > 0) durMs = (totalSamples * 1000L) / srHz;
                }
            }
            // 2) WAV: RIFF....WAVE
            else if (data[0] == 0x52 && data[1] == 0x49 && data[2] == 0x46 && data[3] == 0x46 &&
                     data[8] == 0x57 && data[9] == 0x41 && data[10] == 0x56 && data[11] == 0x45) {
                fmt = "WAV";
                int pos = 12;
                while (pos + 8 <= data.Length) {
                    int cLen = BitConverter.ToInt32(data, pos + 4);
                    if (data[pos] == 0x66 && data[pos+1] == 0x6D && data[pos+2] == 0x74 && data[pos+3] == 0x20 && pos + 24 <= data.Length) {
                        int ch = BitConverter.ToInt16(data, pos + 10);
                        srHz   = BitConverter.ToInt32(data, pos + 12);
                        int byteRate = BitConverter.ToInt32(data, pos + 16);
                        bits   = BitConverter.ToInt16(data, pos + 22);
                        if (byteRate > 0) brKbps = (int)Math.Round((byteRate * 8.0) / 1000.0);
                        else if (srHz > 0 && bits > 0 && ch > 0) brKbps = (int)Math.Round((srHz * bits * ch) / 1000.0);
                        break;
                    }
                    if (cLen <= 0) break;
                    pos += 8 + cLen + (cLen & 1);
                }
            }
            // 3) OGG / OPUS
            else if (data[0] == 0x4F && data[1] == 0x67 && data[2] == 0x67 && data[3] == 0x53) {
                fmt = "OGG";
                for (int i = 24; i < Math.Min(data.Length - 16, 128); i++) {
                    if (data[i] == 0x4F && data[i+1] == 0x70 && data[i+2] == 0x75 && data[i+3] == 0x73 && data[i+4] == 0x48) {
                        fmt = "OPUS"; srHz = 48000; break;
                    }
                    if (data[i] == 0x76 && data[i+1] == 0x6F && data[i+2] == 0x72 && data[i+3] == 0x62 && data[i+4] == 0x69 && data[i+5] == 0x73 && i + 15 < data.Length) {
                        fmt = "OGG"; srHz = BitConverter.ToInt32(data, i + 11); break;
                    }
                }
            }
            // 4) M4A / MP4 / ALAC
            else if (data.Length > 12 && data[4] == 0x66 && data[5] == 0x74 && data[6] == 0x79 && data[7] == 0x70) {
                fmt = "M4A";
                int lim = Math.Min(data.Length - 8, 65536);
                for (int i = 12; i < lim; i++) {
                    if (data[i] == 0x61 && data[i+1] == 0x6C && data[i+2] == 0x61 && data[i+3] == 0x63) { fmt = "ALAC"; break; }
                    if (data[i] == 0x6D && data[i+1] == 0x70 && data[i+2] == 0x34 && data[i+3] == 0x61) { fmt = "AAC"; break; }
                }
            }
            // 5) MP3 (optional ID3v2 + MPEG frame sync)
            else {
                int start = 0;
                if (data[0] == 0x49 && data[1] == 0x44 && data[2] == 0x33 && data.Length > 10) {
                    int tagSize = ((data[6] & 0x7F) << 21) | ((data[7] & 0x7F) << 14) | ((data[8] & 0x7F) << 7) | (data[9] & 0x7F);
                    start = Math.Min(data.Length - 4, tagSize + 10);
                }
                int scanEnd = Math.Min(data.Length - 4, start + 16384);
                for (int i = start; i < scanEnd; i++) {
                    if (data[i] == 0xFF && (data[i + 1] & 0xE0) == 0xE0) {
                        int verId = (data[i + 1] >> 3) & 0x03;
                        int layer = (data[i + 1] >> 1) & 0x03;
                        int brIdx = (data[i + 2] >> 4) & 0x0F;
                        int srIdx = (data[i + 2] >> 2) & 0x03;
                        if (verId == 1 || layer == 0 || brIdx == 0 || brIdx == 15 || srIdx == 3) continue;
                        fmt = "MP3";
                        srHz = (verId == 3) ? Mp3SrV1[srIdx] : ((verId == 2) ? Mp3SrV2[srIdx] : Mp3SrV25[srIdx]);
                        if (layer == 1) brKbps = (verId == 3) ? Mp3BrV1L3[brIdx] : Mp3BrV2L3[brIdx];
                        break;
                    }
                }
            }
        }

        // Fallback average bitrate from actual file size & duration (always accurate for FLAC/VBR/M4A/OPUS)
        if ((brKbps <= 0 || fmt == "FLAC" || fmt == "ALAC" || fmt == "M4A" || fmt == "AAC" || fmt == "OPUS" || fmt == "OGG") && fileSize > 0 && durMs > 1000) {
            int avg = (int)Math.Round((fileSize * 8.0) / durMs);
            if (avg > 16 && avg < 20000) brKbps = avg;
        }
        return string.Format("{0}|{1}|{2}|{3}|{4}", fmt, brKbps, srHz, bits, durMs);
    }
}
'@
    try {
        if (-not (Test-Path $script:NativeDll)) {
            Add-Type -TypeDefinition $coreCs -OutputAssembly $script:NativeDll -OutputType Library -ErrorAction Stop
        }
        Add-Type -Path $script:NativeDll -ErrorAction Stop
    } catch {
        try { Add-Type -TypeDefinition $coreCs -ErrorAction Stop } catch {}
    }
}

# مسیر واقعی پوشه Downloads ویندوز (سازگار با انتقال به درایو دیگر یا OneDrive)
# جدا کردن کامل کنسول ارث‌بری‌شده تا هیچ پنجره CMD برای adb/scrcpy باز نشود
if (-not $global:SyncFrameTestMode) { try { [SyncFrameNative]::DetachConsole() } catch {} }
$script:SyncDir = Join-Path ([SyncFrameNative]::GetDownloadsPath()) "SyncFrameSync"
$script:RecDir  = Join-Path ([SyncFrameNative]::GetVideosPath()) "SyncFrameRecordings"
#--- [/SUB-01.2] ---

#--- [SUB-01.3: GLOBAL STATE, ZERO-LAG GLASS, 60FPS DRAG, VECTOR ICONS & DIAGNOSTICS] ---
if (-not (Test-Path $script:AdbPath) -or -not (Test-Path $script:ScrcpyPath)) {
    [System.Windows.MessageBox]::Show("adb.exe / scrcpy.exe not found in $global:BaseDir or system PATH", "SyncFrame Error", "OK", "Error") | Out-Null
    exit
}

$script:Cfg        = $null
$script:L          = $null
$script:Target     = ""
$script:ScProc     = $null
$script:NextAction = "Exit"
$script:AudioCtx   = $null
$script:SyncCtx    = $null
$script:MirrorCtx  = $null
$script:DeskCtx    = $null
$script:CallWin    = $null
$script:LastCallSt = 0
$script:AudioIndex = $null
$script:TrayOnShow = $null
$script:TrayOnExit = $null
$script:SeenNotifs = New-Object 'System.Collections.Generic.HashSet[string]'
$script:NotifSeeded = $false

$script:ScrcpyCaps = [PSCustomObject]@{
    Checked = $false; Version = ""; HasUhid = $true; HasNewDisplay = $true; HasNoWindow = $true
    HasFlexDisplay = $false; HasKeepActive = $false; HasNoVdDestroy = $false
    HasVdName = $false; HasNoVdSysDec = $false; HasH265 = $true; HasKillAdb = $false
}
$script:DeviceCaps = [PSCustomObject]@{
    Detected = $false; Target = ""; Model = "Android Device"; Brand = ""
    AndroidVer = ""; Sdk = 0
    HasDisplayPowerCmd = $true; HasUhid = $true; HasNewDisplay = $true
    HasNoWindow = $true; HasAudioForward = $true; HasMonet = $true; HasTaskResize = $true; HasNotifPost = $true
    IsHyperOS = $false; HyperOsVer = ""; AdbInputOk = $true
}

$script:EaseOutCubic = New-Object System.Windows.Media.Animation.CubicEase
$script:EaseOutCubic.EasingMode = [System.Windows.Media.Animation.EasingMode]::EaseOut
$script:EaseOutCubic.Freeze()

$script:EaseOutQuad = New-Object System.Windows.Media.Animation.QuadraticEase
$script:EaseOutQuad.EasingMode = [System.Windows.Media.Animation.EasingMode]::EaseOut
$script:EaseOutQuad.Freeze()

function Get-WindowsAccentHex {
    try {
        $reg = Get-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\DWM" -ErrorAction SilentlyContinue
        if ($null -ne $reg -and $null -ne $reg.AccentColor) {
            $v = [uint32]([int64]$reg.AccentColor -band 0xFFFFFFFF)
            $r = $v -band 0xFF
            $g = ($v -shr 8) -band 0xFF
            $b = ($v -shr 16) -band 0xFF
            return ("#{0:X2}{1:X2}{2:X2}" -f $r, $g, $b)
        }
    } catch {}
    return ""
}

function script:Update-GlassRoundedClip($win) {
    try {
        if ($null -eq $win -or $script:Cfg.Theme -ne "Glass") { return }
        $h = (New-Object System.Windows.Interop.WindowInteropHelper($win)).Handle
        if ($h -eq [IntPtr]::Zero -or $win.ActualWidth -lt 16 -or $win.ActualHeight -lt 16) { return }
        $src = [System.Windows.PresentationSource]::FromVisual($win)
        $sx  = if ($src -and $src.CompositionTarget) { $src.CompositionTarget.TransformToDevice.M11 } else { 1.0 }
        $sy  = if ($src -and $src.CompositionTarget) { $src.CompositionTarget.TransformToDevice.M22 } else { 1.0 }
        $wPx = [int][Math]::Round($win.ActualWidth  * $sx)
        $hPx = [int][Math]::Round($win.ActualHeight * $sy)
        $rad = 24.0
        if ($win.Content -is [System.Windows.Controls.Border]) {
            $rad = [double]$win.Content.CornerRadius.TopLeft
        }
        $rPx = [int][Math]::Round($rad * $sx)
        $sig = "${wPx}x${hPx}_${rPx}"
        if ([string]$win.Uid -eq $sig) { return }
        $win.Uid = $sig
        [SyncFrameGlass]::ClipRoundedGlass($h, $wPx, $hPx, $rPx)
    } catch {}
}

function script:Stop-SmoothWindowDrag {
    $ds = $script:DragState
    $script:DragState = $null
    if ($null -eq $ds) { return }
    try {
        if ($ds.Win -and $ds.Win.IsMouseCaptured) { $ds.Win.ReleaseMouseCapture() }
        if ($ds.Hwnd -ne [IntPtr]::Zero -and $ds.Win) {
            if ($ds.PausedBlur) {
                [SyncFrameGlass]::SetDwmBackdrop($ds.Hwnd, $true)
                $ds.Win.Uid = ""
                Update-GlassRoundedClip $ds.Win
            }
            $r = New-Object SyncFrameNative+RECT
            if ([SyncFrameNative]::GetWindowRect($ds.Hwnd, [ref]$r)) {
                $src = [System.Windows.PresentationSource]::FromVisual($ds.Win)
                $dx = if ($src -and $src.CompositionTarget) { $src.CompositionTarget.TransformFromDevice.M11 } else { 1.0 }
                $dy = if ($src -and $src.CompositionTarget) { $src.CompositionTarget.TransformFromDevice.M22 } else { 1.0 }
                $ds.Win.Left = $r.Left * $dx
                $ds.Win.Top  = $r.Top  * $dy
            }
            # ذخیره خودکار مختصات نهایی پس از پایان درگ (رفع باگ ذخیره قبل از درگ در v2.3)
            if ($ds.Win.WindowState -eq "Normal") {
                if ($script:AudioCtx -and $script:AudioCtx.Win -eq $ds.Win) {
                    $k = switch ($script:AudioCtx.ViewMode) { "Capsule" { "AudioCapsule" } "Cover" { "AudioCover" } default { "AudioPro" } }
                    Save-WinPos $k $ds.Win.Left $ds.Win.Top
                } elseif ($script:SyncCtx -and $script:SyncCtx.Win -eq $ds.Win) {
                    Save-WinPos "Sync" $ds.Win.Left $ds.Win.Top
                }
            }
        }
    } catch {}
}

function Safe-DragWindow($win, $origSrc) {
    try {
        if ([System.Windows.Input.Mouse]::LeftButton -ne [System.Windows.Input.MouseButtonState]::Pressed) { return }
        $cur = $origSrc
        while ($cur -ne $null) {
            if ($cur -is [System.Windows.Controls.Primitives.ButtonBase] -or
                $cur -is [System.Windows.Controls.Slider] -or
                $cur -is [System.Windows.Controls.Primitives.Thumb] -or
                $cur -is [System.Windows.Controls.Primitives.Track] -or
                $cur -is [System.Windows.Controls.TextBox] -or
                $cur -is [System.Windows.Controls.ListBox] -or
                $cur -is [System.Windows.Controls.ListBoxItem] -or
                $cur -is [System.Windows.Controls.ComboBox] -or
                $cur -is [System.Windows.Controls.Primitives.ScrollBar]) { return }
            if ($cur -is [System.Windows.Media.Visual] -or $cur -is [System.Windows.Media.Media3D.Visual3D]) {
                $cur = [System.Windows.Media.VisualTreeHelper]::GetParent($cur)
            } else {
                $cur = [System.Windows.LogicalTreeHelper]::GetParent($cur)
            }
        }

        $h = (New-Object System.Windows.Interop.WindowInteropHelper($win)).Handle
        if ($h -eq [IntPtr]::Zero) { $win.DragMove(); return }
        $pt = New-Object SyncFrameFastDrag+POINT
        $r  = New-Object SyncFrameNative+RECT
        if (-not [SyncFrameFastDrag]::GetCursorPos([ref]$pt) -or -not [SyncFrameNative]::GetWindowRect($h, [ref]$r)) {
            $win.DragMove(); return
        }

        # حفظ کامل افکت Frosty Glass در حین جابه‌جایی (توقف غیرفعال کردن DWM Blur حین درگ)
        $pausedBlur = $false

        $script:DragState = @{
            Win = $win; Hwnd = $h; PausedBlur = $pausedBlur
            StartCurX = $pt.X; StartCurY = $pt.Y; StartWinX = $r.Left; StartWinY = $r.Top
            Sw = [System.Diagnostics.Stopwatch]::StartNew(); LastMs = -100
        }
        [void]$win.CaptureMouse()
    } catch {}
}

function Invoke-WindowEntrance($win) {
    try {
        if ($null -eq $win) { return }
        $t = [string]$win.Title
        if ($t -match 'Desktop$|Mirror$|Aura$') { return }
        $root = $win.Content -as [System.Windows.UIElement]
        if ($null -eq $root) { return }
        $aOp = New-Object System.Windows.Media.Animation.DoubleAnimation(0.0, 1.0, (New-Object System.Windows.Duration([TimeSpan]::FromMilliseconds(110))))
        $aOp.EasingFunction = $script:EaseOutCubic
        $root.BeginAnimation([System.Windows.UIElement]::OpacityProperty, $aOp)
    } catch {}
}

function New-HiddenPsi([string]$filePath, [string]$argStr = "", [bool]$redOut = $false, [bool]$redErr = $false) {
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName        = $filePath
    $psi.Arguments       = $argStr
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow  = $true
    $psi.WindowStyle     = [System.Diagnostics.ProcessWindowStyle]::Hidden
    if ($redOut) { $psi.RedirectStandardOutput = $true; $psi.StandardOutputEncoding = [Text.Encoding]::UTF8 }
    if ($redErr) { $psi.RedirectStandardError  = $true; $psi.StandardErrorEncoding  = [Text.Encoding]::UTF8 }
    return $psi
}

function Restart-PhoneHubSilent {
    try {
        foreach ($exeCand in @((Join-Path $script:RootDir "SyncFrame.exe"), (Join-Path $global:BaseDir "SyncFrame.exe"))) {
            if ($exeCand -and (Test-Path $exeCand -PathType Leaf)) {
                $psi = New-HiddenPsi $exeCand ""
                $p = [System.Diagnostics.Process]::Start($psi)
                if ($p) { try { $p.Dispose() } catch {} }
                return
            }
        }
        foreach ($vbsCand in @((Join-Path $script:RootDir "SyncFrame.vbs"), (Join-Path $global:BaseDir "SyncFrame.vbs"))) {
            if ($vbsCand -and (Test-Path $vbsCand -PathType Leaf)) {
                $psi = New-HiddenPsi "wscript.exe" ("//nologo `"" + $vbsCand + "`"")
                $p = [System.Diagnostics.Process]::Start($psi)
                if ($p) { try { $p.Dispose() } catch {} }
                return
            }
        }
        $bd = $global:BaseDir.Replace("'", "''")
        $sf = $global:ScriptFile.Replace("'", "''")
        $psCmd = "`$global:BaseDir='$bd'; `$global:ScriptFile='$sf'; `$c=[IO.File]::ReadAllText('$sf',[Text.Encoding]::UTF8); `$m='#---'+'PS---'; Invoke-Expression `$c.Substring(`$c.IndexOf(`$m))"
        $psi = New-HiddenPsi "powershell.exe" "-NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -Command `"$psCmd`""
        $p = [System.Diagnostics.Process]::Start($psi)
        if ($p) { try { $p.Dispose() } catch {} }
    } catch {}
}

$script:BrandWinIcon = $null
function Get-BrandWindowIcon {
    if ($null -ne $script:BrandWinIcon) { return $script:BrandWinIcon }
    try {
        if ($script:BrandLogoIco -and (Test-Path $script:BrandLogoIco)) {
            $bi = New-Object System.Windows.Media.Imaging.BitmapImage
            $bi.BeginInit(); $bi.CacheOption = "OnLoad"
            $bi.UriSource = New-Object System.Uri($script:BrandLogoIco, [System.UriKind]::Absolute)
            $bi.EndInit(); $bi.Freeze()
            $script:BrandWinIcon = $bi
        }
    } catch {}
    return $script:BrandWinIcon
}

function Apply-WindowGlass($win) {
    try { $icB = Get-BrandWindowIcon; if ($icB) { $win.Icon = $icB } } catch {}
    $win.Add_SourceInitialized({
        param($s,$e)
        try {
            $h = (New-Object System.Windows.Interop.WindowInteropHelper($s)).Handle
            $isG = ($script:Cfg.Theme -eq "Glass")
            if ($isG -and $s.Content -is [System.Windows.Controls.Border]) {
                $s.Content.Effect = $null
            }
            [SyncFrameGlass]::SetDwmBackdrop($h, $isG)
            if ($isG) { Update-GlassRoundedClip $s }
        } catch {}
    })
    $win.Add_Loaded({
        param($s,$e)
        try {
            if ($script:Cfg.Theme -eq "Glass") { Update-GlassRoundedClip $s }
            Invoke-WindowEntrance $s
        } catch {}
    })
    $win.Add_SizeChanged({
        param($s,$e)
        try { if ($script:Cfg.Theme -eq "Glass") { Update-GlassRoundedClip $s } } catch {}
    })
    $win.Add_PreviewMouseMove({
        param($s,$e)
        $ds = $script:DragState
        if ($null -eq $ds -or $ds.Win -ne $s) { return }
        if ([System.Windows.Input.Mouse]::LeftButton -ne [System.Windows.Input.MouseButtonState]::Pressed) { Stop-SmoothWindowDrag; return }
        $ms = $ds.Sw.ElapsedMilliseconds
        if (($ms - $ds.LastMs) -lt 12) { return }
        $ds.LastMs = $ms
        $pt = New-Object SyncFrameFastDrag+POINT
        if ([SyncFrameFastDrag]::GetCursorPos([ref]$pt)) {
            [SyncFrameFastDrag]::MoveFast($ds.Hwnd, ($ds.StartWinX + ($pt.X - $ds.StartCurX)), ($ds.StartWinY + ($pt.Y - $ds.StartCurY)))
        }
    })
    $win.Add_PreviewMouseLeftButtonUp({
        param($s,$e)
        if ($null -ne $script:DragState -and $script:DragState.Win -eq $s) { Stop-SmoothWindowDrag }
    })
    $win.Add_LostMouseCapture({
        param($s,$e)
        if ($null -ne $script:DragState -and $script:DragState.Win -eq $s) { Stop-SmoothWindowDrag }
    })
}

# کتابخانه آیکون‌های برداری یک‌دست (24x24 Stroke-based)
$script:VectorIcons = @{
    Mirror    = "M7,2 H17 A2,2 0 0 1 19,4 V20 A2,2 0 0 1 17,22 H7 A2,2 0 0 1 5,20 V4 A2,2 0 0 1 7,2 Z M10.5,18.5 H13.5"
    Audio     = "M3,14 V12 A9,9 0 0 1 21,12 V14 M3,14 H6 A2,2 0 0 1 8,16 V19 A2,2 0 0 1 6,21 H5 A2,2 0 0 1 3,19 Z M21,14 H18 A2,2 0 0 0 16,16 V19 A2,2 0 0 0 18,21 H19 A2,2 0 0 0 21,19 Z"
    Sync      = "M17,2 L21,6 L17,10 M3,11 V9 A4,4 0 0 1 7,5 H21 M7,22 L3,18 L7,14 M21,13 V15 A4,4 0 0 1 17,19 H3"
    Desktop   = "M2,4 A2,2 0 0 1 4,2 H20 A2,2 0 0 1 22,4 V15 A2,2 0 0 1 20,17 H4 A2,2 0 0 1 2,15 Z M8,21 H16 M12,17 V21"
    Scan      = "M11,19 A8,8 0 1 0 11,3 A8,8 0 1 0 11,19 Z M21,21 L16.65,16.65"
    Wizard    = "M12,3 L14,9 L20,11 L14,13 L12,19 L10,13 L4,11 L10,9 Z M19,3 V7 M17,5 H21"
    Settings  = "M4,21 V14 M4,10 V3 M12,21 V12 M12,8 V3 M20,21 V16 M20,12 V3 M2,14 H6 M10,8 H14 M18,16 H22"
    Debug     = "M8,2 L10,5 M16,2 L14,5 M6,10 H18 V15 A6,6 0 0 1 6,15 Z M2,13 H6 M18,13 H22 M3,8 L6,10 M21,8 L18,10 M3,18 L6.5,16.5 M21,18 L17.5,16.5"
    Close     = "M6,6 L18,18 M18,6 L6,18"
    Pin       = "M12,17 V22 M5,17 H19 V15 L17,13 V7 L18.5,5.5 V4 H5.5 V5.5 L7,7 V13 L5,15 Z"
    Clipboard = "M9,3 H15 V6 H9 Z M6,5 H5 A2,2 0 0 0 3,7 V20 A2,2 0 0 0 5,22 H19 A2,2 0 0 0 21,20 V7 A2,2 0 0 0 19,5 H18"
    Folder    = "M3,6 A2,2 0 0 1 5,4 H9.5 L11.5,6.5 H19 A2,2 0 0 1 21,8.5 V18 A2,2 0 0 1 19,20 H5 A2,2 0 0 1 3,18 Z"
    Shot      = "M4,8 V6 A2,2 0 0 1 6,4 H8 M16,4 H18 A2,2 0 0 1 20,6 V8 M20,16 V18 A2,2 0 0 1 18,20 H16 M8,20 H6 A2,2 0 0 1 4,18 V16 M9,12 A3,3 0 1 0 15,12 A3,3 0 1 0 9,12"
    Camera    = "M3,8 A2,2 0 0 1 5,6 H7.5 L9,4 H15 L16.5,6 H19 A2,2 0 0 1 21,8 V18 A2,2 0 0 1 19,20 H5 A2,2 0 0 1 3,18 Z M12,16 A3.5,3.5 0 1 0 12,9 A3.5,3.5 0 1 0 12,16"
    Bell      = "M18,8 A6,6 0 0 0 6,8 C6,15 3,17 3,17 H21 C21,17 18,15 18,8 M13.73,21 A2,2 0 0 1 10.27,21"
    Phone     = "M22,16.92 V19.92 A2,2 0 0 1 19.82,21.92 A19.79,19.79 0 0 1 11.19,18.85 A19.5,19.5 0 0 1 5.19,12.85 A19.79,19.79 0 0 1 2.12,4.18 A2,2 0 0 1 4.11,2 H7.11 A2,2 0 0 1 9.11,3.72 L9.81,6.53 A2,2 0 0 1 9.36,8.64 L8.09,9.91 A16,16 0 0 0 14.09,15.91 L15.36,14.64 A2,2 0 0 1 17.47,14.19 L20.28,14.89 A2,2 0 0 1 22,16.92 Z"
    Glass     = "M12,2.5 C12,2.5 5,10 5,14.5 A7,7 0 0 0 19,14.5 C19,10 12,2.5 12,2.5 Z"
    Wallpaper = "M3,5 A2,2 0 0 1 5,3 H19 A2,2 0 0 1 21,5 V19 A2,2 0 0 1 19,21 H5 A2,2 0 0 1 3,19 Z M8.5,10 A1.5,1.5 0 1 0 8.5,7 A1.5,1.5 0 1 0 8.5,10 M21,15 L16,10 L5,21"
    Refresh   = "M21,12 A9,9 0 1 1 18.36,5.64 M21,3 V8 H16"
    Upload    = "M12,16 V4 M7,9 L12,4 L17,9 M4,20 H20"
    Keyboard  = "M3,6 A2,2 0 0 1 5,4 H19 A2,2 0 0 1 21,6 V18 A2,2 0 0 1 19,20 H5 A2,2 0 0 1 3,18 Z M7,9 H7.01 M10,9 H10.01 M14,9 H14.01 M17,9 H17.01 M7,13 H7.01 M17,13 H17.01 M8,16 H16"
    Lyrics    = "M4,6 H16 M4,11 H13 M4,16 H10 M16,17 V10 L21,9 V15.5 M14.5,17 A1.5,1.5 0 1 0 16,15.5 A1.5,1.5 0 1 0 14.5,17 M19.5,15.5 A1.5,1.5 0 1 0 21,14 A1.5,1.5 0 1 0 19.5,15.5"
    Snap      = "M4,5 A2,2 0 0 1 6,3 H18 A2,2 0 0 1 20,5 V19 A2,2 0 0 1 18,21 H6 A2,2 0 0 1 4,19 Z M12,3 V21"
    Expand    = "M15,3 H21 V9 M9,21 H3 V15 M21,3 L14,10 M3,21 L10,14"
    Compact   = "M4,14 H10 V20 M20,10 H14 V4 M14,10 L21,3 M10,14 L3,21"
    Volume    = "M11,5 L6,9 H2 V15 H6 L11,19 Z M15.5,8.5 A5,5 0 0 1 15.5,15.5 M18.5,5.5 A9,9 0 0 1 18.5,18.5"
    Record    = "M12,12 m-8,0 a8,8 0 1,0 16,0 a8,8 0 1,0 -16,0 M12,12 m-3.5,0 a3.5,3.5 0 1,0 7,0 a3.5,3.5 0 1,0 -7,0"
    SyncFrame = "M2,6.5 A1.5,1.5 0 0 1 3.5,5 H8 M20.5,5 A1.5,1.5 0 0 1 22,6.5 V17.5 A1.5,1.5 0 0 1 20.5,19 H16 M8,19 H3.5 A1.5,1.5 0 0 1 2,17.5 V6.5 M9.5,2.5 H14.5 A1.5,1.5 0 0 1 16,4 V20 A1.5,1.5 0 0 1 14.5,21.5 H9.5 A1.5,1.5 0 0 1 8,20 V4 A1.5,1.5 0 0 1 9.5,2.5 Z M4.5,12 Q7,9 9.5,12 T14.5,12 T19.5,12"
    Queue     = "M4,6 H16 M4,12 H16 M4,18 H11 M16,15 L20,17.5 L16,20 Z"
    Plus      = "M12,5 V19 M5,12 H19"
    Trash     = "M3,6 H21 M8,6 V4 H16 V6 M6,6 L7,20 H17 L18,6"
    External  = "M14,3 H21 V10 M10,14 L21,3 M19,14 V19 A2,2 0 0 1 17,21 H5 A2,2 0 0 1 3,19 V7 A2,2 0 0 1 5,5 H10"
    Capsule   = "M6,8 H18 A4,4 0 0 1 18,16 H6 A4,4 0 0 1 6,8 Z M8,12 H11 M15,12 H16.5"
    Usb       = "M12,3 V18 M12,3 L9.5,6 H14.5 Z M12,15 L7.5,11.5 V9 M12,13 L16.5,10 V8 M6,7.5 A1.5,1.5 0 1 0 9,7.5 A1.5,1.5 0 1 0 6,7.5 M15,6.5 H18 V9.5 H15 Z M10.5,19.5 A1.5,1.5 0 1 0 13.5,19.5 A1.5,1.5 0 1 0 10.5,19.5"
    Heart     = "M12,21 C12,21 4,15.3 4,9.5 A4.5,4.5 0 0 1 12,6.7 A4.5,4.5 0 0 1 20,9.5 C20,15.3 12,21 12,21 Z"
    Shuffle   = "M16,3 H21 V8 M4,20 L21,3 M21,16 V21 H16 M15,15 L21,21 M4,4 L9,9"
    Back      = "M19,12 H5 M11,18 L5,12 L11,6"
    Menu      = "M4,7 H20 M4,12 H20 M4,17 H20"
    CoverArt  = "M4,4 H20 V20 H4 Z M8,15 L11,12 L14,15 L17,11 L20,15 M9,9 A1.2,1.2 0 1 0 9.01,9"
}

function Get-ModernScrollBarStyleXaml($T) {
    $thumbBg = if ($T.IsGlass) { "#66FFFFFF" } else { $T.SurfaceHigh2 }
    $thumbHv = if ($T.IsGlass) { "#AAFFFFFF" } else { $T.Primary }
    return @"
<Style TargetType="ScrollBar">
    <Setter Property="Width" Value="7"/><Setter Property="MinWidth" Value="7"/>
    <Setter Property="Background" Value="Transparent"/><Setter Property="Margin" Value="2,3,1,3"/>
    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ScrollBar">
        <Grid Background="Transparent">
            <Track x:Name="PART_Track" IsDirectionReversed="True" Focusable="False">
                <Track.DecreaseRepeatButton><RepeatButton Command="ScrollBar.PageUpCommand" Opacity="0" Focusable="False"/></Track.DecreaseRepeatButton>
                <Track.Thumb>
                    <Thumb Focusable="False" Cursor="Hand">
                        <Thumb.Template><ControlTemplate TargetType="Thumb">
                            <Border x:Name="sbThumb" Background="$thumbBg" CornerRadius="3.5" Margin="1,0"/>
                            <ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="sbThumb" Property="Background" Value="$thumbHv"/></Trigger></ControlTemplate.Triggers>
                        </ControlTemplate></Thumb.Template>
                    </Thumb>
                </Track.Thumb>
                <Track.IncreaseRepeatButton><RepeatButton Command="ScrollBar.PageDownCommand" Opacity="0" Focusable="False"/></Track.IncreaseRepeatButton>
            </Track>
        </Grid>
    </ControlTemplate></Setter.Value></Setter>
</Style>
"@
}

function Get-PhoneHubIconXaml([string]$name, [double]$size = 16, [string]$strokeHex = "#FFFFFFFF", [double]$thickness = 1.8) {
    $d = if ($script:VectorIcons.ContainsKey($name)) { $script:VectorIcons[$name] } else { $script:VectorIcons["Wizard"] }
    return "<Viewbox Width=""$size"" Height=""$size"" Stretch=""Uniform""><Canvas Width=""24"" Height=""24""><Path Data=""$d"" Stroke=""$strokeHex"" StrokeThickness=""$thickness"" StrokeStartLineCap=""Round"" StrokeEndLineCap=""Round"" StrokeLineJoin=""Round""/></Canvas></Viewbox>"
}

function New-PhoneHubIcon([string]$name, [double]$size = 16, [string]$strokeHex = "#FFFFFFFF", [double]$thickness = 1.8) {
    $d = if ($script:VectorIcons.ContainsKey($name)) { $script:VectorIcons[$name] } else { $script:VectorIcons["Wizard"] }
    $bc = [Windows.Media.BrushConverter]::new()
    $vb = New-Object System.Windows.Controls.Viewbox
    $vb.Width = $size; $vb.Height = $size; $vb.Stretch = "Uniform"
    $cv = New-Object System.Windows.Controls.Canvas
    $cv.Width = 24; $cv.Height = 24
    $p  = New-Object System.Windows.Shapes.Path
    $p.Data = [System.Windows.Media.Geometry]::Parse($d)
    $p.Stroke = $bc.ConvertFrom($strokeHex)
    $p.StrokeThickness = $thickness
    $p.StrokeStartLineCap = "Round"; $p.StrokeEndLineCap = "Round"; $p.StrokeLineJoin = "Round"
    [void]$cv.Children.Add($p)
    $vb.Child = $cv
    return $vb
}

function Mask-SensitiveText([string]$txt) {
    if ([string]::IsNullOrEmpty($txt)) { return "" }
    $m = [regex]::Replace($txt, '\b(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3})\b', 'x.x.x.x')
    $m = [regex]::Replace($m, '([0-9A-Fa-f]{2}[:-]){5}([0-9A-Fa-f]{2})', 'XX:XX:XX:XX:XX:XX')
    $m = [regex]::Replace($m, '(?m)^([A-Za-z0-9]{6,20})(\s+device\b)', '<SERIAL>$2')
    if (-not [string]::IsNullOrWhiteSpace($env:USERPROFILE)) {
        $m = [regex]::Replace($m, [regex]::Escape($env:USERPROFILE), '<USERPROFILE>', 'IgnoreCase')
    }
    if (-not [string]::IsNullOrWhiteSpace($env:USERNAME) -and $env:USERNAME.Length -ge 3) {
        $m = [regex]::Replace($m, '\b' + [regex]::Escape($env:USERNAME) + '\b', '<USER>', 'IgnoreCase')
    }
    if (-not [string]::IsNullOrWhiteSpace($env:COMPUTERNAME) -and $env:COMPUTERNAME.Length -ge 3) {
        $m = [regex]::Replace($m, '\b' + [regex]::Escape($env:COMPUTERNAME) + '\b', '<PC>', 'IgnoreCase')
    }
    return $m
}

function Test-PhoneHubSelfCheck {
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.AppendLine("--- SELF-CHECK & INTEGRITY ---")
    [void]$sb.AppendLine("App: $($script:AppName) $($script:AppVersion) | File: $([IO.Path]::GetFileName($global:ScriptFile))")
    [void]$sb.AppendLine("PS: $($PSVersionTable.PSVersion) | OS: $([Environment]::OSVersion.VersionString)")
    $dllOk = (Test-Path $script:NativeDll)
    $t1 = [bool]([System.Management.Automation.PSTypeName]'SyncFrameNative').Type
    $t2 = [bool]([System.Management.Automation.PSTypeName]'SyncFrameGlass').Type
    $t3 = [bool]([System.Management.Automation.PSTypeName]'SyncFrameFastDrag').Type
    [void]$sb.AppendLine("ADB: $(Test-Path $script:AdbPath) | scrcpy: $(Test-Path $script:ScrcpyPath) | CoreDll: $dllOk | NativeTypes: Native=$t1, Glass=$t2, Drag=$t3")
    [void]$sb.AppendLine("ConfigExists: $(Test-Path $script:ConfigFile) | LogExists: $(Test-Path $script:LogFile) | JsonlDir: $(Test-Path $script:LogDir) | SilentLauncher: $((Test-Path (Join-Path $script:RootDir 'SyncFrame.exe')) -or (Test-Path (Join-Path $script:RootDir 'SyncFrame.vbs')) -or (Test-Path (Join-Path $global:BaseDir 'SyncFrame.vbs')))")

    try {
        $code   = [IO.File]::ReadAllText($global:ScriptFile, [Text.Encoding]::UTF8)
        $marker = '#---' + 'PS---'
        $psIdx  = $code.IndexOf($marker)
        if ($psIdx -ge 0) {
            $psBody = $code.Substring($psIdx)
            $tks = $null; $errs = $null
            [void][System.Management.Automation.Language.Parser]::ParseInput($psBody, [ref]$tks, [ref]$errs)
            if ($errs -and $errs.Count -gt 0) {
                [void]$sb.AppendLine("AST Syntax: FAILED ($($errs.Count) error(s))")
                foreach ($er in ($errs | Select-Object -First 5)) {
                    [void]$sb.AppendLine("  * Line $($er.Extent.StartLineNumber): $($er.Message) -> $($er.Extent.Text)")
                }
            } else {
                [void]$sb.AppendLine("AST Syntax: OK (0 errors)")
            }
            $fnCounts = @{}
            foreach ($fm in [regex]::Matches($psBody, '(?m)^function\s+(?:script:)?([A-Za-z0-9_-]+)')) {
                $fn = $fm.Groups[1].Value
                $fnCounts[$fn] = if ($fnCounts.ContainsKey($fn)) { $fnCounts[$fn] + 1 } else { 1 }
            }
            $dups = @($fnCounts.GetEnumerator() | Where-Object { $_.Value -gt 1 } | ForEach-Object { "$($_.Key)($($_.Value))" })
            if ($dups.Count -eq 0) { [void]$sb.AppendLine("DuplicateFuncs: 0 (OK - Clean Core)") }
            else { [void]$sb.AppendLine("DuplicateFuncs: $($dups.Count) -> $($dups -join ', ')") }
            $execOnly = (($psBody -split "`r?`n") | Where-Object { $_ -notmatch '^\s*#' -and $_ -notmatch 'unsafeHits|AppendLine|unsafeRx' }) -join "`n"
            $unsafeRx = '(?:enable_freeform_support|lineagesettings|CONFIGURATION_CHANGED|show_ime_with_hard_keyboard|wm\s+density\s+\$|SET_WALLPAPER|ATTACH_DATA)'
            $unsafeHits = [regex]::Matches($execOnly, $unsafeRx)
            if ($unsafeHits.Count -eq 0) { [void]$sb.AppendLine("PhoneSafety: OK (0 global phone mutations / zero-footprint exit)") }
            else { [void]$sb.AppendLine("PhoneSafety: WARN ($($unsafeHits.Count) potential global mutation(s))") }
        }
        $parts   = [regex]::Matches($code, '#===\s*\[(PART-\d{2})[^\]]*\]\s*===') | ForEach-Object { $_.Groups[1].Value }
        $subs    = [regex]::Matches($code, '#---\s*\[(SUB-\d{2}\.\d+)[^\]]*\]\s*---') | ForEach-Object { $_.Groups[1].Value }
        $hasSlot = ($code -match '(?m)^#===\s*\[EXTENSION-SLOT\]\s*===\s*$')
        [void]$sb.AppendLine("ExtensionSlot: $hasSlot")
        [void]$sb.AppendLine("Parts ($($parts.Count)): $($parts -join ', ')")
        [void]$sb.AppendLine("Subs  ($($subs.Count)): $($subs -join ', ')")
    } catch {
        [void]$sb.AppendLine("SelfCheck Error: $($_.Exception.Message)")
    }

    $sc = Detect-ScrcpyCapabilities
    [void]$sb.AppendLine("Scrcpy $($sc.Version): UHID=$($sc.HasUhid) | NewDisp=$($sc.HasNewDisplay) | Flex=$($sc.HasFlexDisplay) | KeepActive=$($sc.HasKeepActive) | NoVdDestroy=$($sc.HasNoVdDestroy) | NoVdSysDec=$($sc.HasNoVdSysDec) | VdName=$($sc.HasVdName) | H265=$($sc.HasH265)")
    [void]$sb.AppendLine((Get-DeviceCapsSummary))
    return $sb.ToString()
}

function Build-SafeDiagnosticReport([string]$curIp = "") {
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.AppendLine("==========================================")
    [void]$sb.AppendLine("  SyncFrame Diagnostic Report (Safe/Masked)")
    [void]$sb.AppendLine("  Generated: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')")
    [void]$sb.AppendLine("==========================================")
    [void]$sb.AppendLine((Test-PhoneHubSelfCheck).TrimEnd())
    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("--- SESSION FSM & ADB HEALTH ---")
    if ($script:Session) {
        [void]$sb.AppendLine("State=$($script:Session.State) | Mode=$($script:Session.Mode) | Recoveries=$($script:Session.RecoveryCount) | LastScExit=$($script:ScLastExitCode)")
        if ($script:Session.LastError) { [void]$sb.AppendLine("LastSessionErr: $($script:Session.LastError)") }
        if ($script:Session.History -and $script:Session.History.Count -gt 0) {
            [void]$sb.AppendLine("Transitions: $(($script:Session.History | Select-Object -Last 8) -join ' | ')")
        }
    }
    if ($script:AdbStats) {
        [void]$sb.AppendLine("ADB Calls: Total=$($script:AdbStats.Total) | Failed=$($script:AdbStats.Failed) | Timeouts=$($script:AdbStats.Timeouts)")
        if ($script:AdbStats.LastErr) { [void]$sb.AppendLine("LastAdbErr: $($script:AdbStats.LastErr)") }
    }
    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("--- CONFIG SUMMARY ---")
    if ($script:Cfg) {
        $pinCnt = if ($script:Cfg.PinnedApps) { $script:Cfg.PinnedApps.Count } else { 0 }
        [void]$sb.AppendLine("Schema=v$($script:Cfg.ConfigVersion) | Lang=$($script:Cfg.Lang) | Theme=$($script:Cfg.Theme) | Quality=$($script:Cfg.Quality) | H265=$($script:Cfg.UseH265) ($($script:ActiveQualityInfo))")
        [void]$sb.AppendLine("ScreenOff=$($script:Cfg.ScreenOff) | Borderless=$($script:Cfg.Borderless) | WinNotif=$($script:Cfg.WinNotif) | PhoneNotif=$($script:Cfg.PhoneNotif) | KillAdb=$($script:Cfg.KillAdbOnExit)")
        [void]$sb.AppendLine("DeskProfile=$($script:Cfg.DeskProfile) | DeskBarPos=$($script:Cfg.DeskBarPos) | DeskBg=$($script:Cfg.DeskBg) | Aura=$($script:Cfg.DeskAura) | Freeform=$($script:Cfg.DeskFreeform) | Tablet=$($script:Cfg.DeskTabletMode) | Flex=$($script:Cfg.DeskFlex) | KeepApps=$($script:Cfg.DeskKeepApps) | SavedDevices=$(if($script:Cfg.Devices){@($script:Cfg.Devices.PSObject.Properties).Count}else{0})")
    }

    if ($curIp -match '^\d{1,3}(?:\.\d{1,3}){3}(?::\d{1,5})?$') {
        $tgt = if ($curIp -match ':\d+$') { $curIp } else { "${curIp}:5555" }
        [void]$sb.AppendLine("")
        [void]$sb.AppendLine("--- LIVE ADB PROBE ---")
        try {
            $adbVer = ((Invoke-AdbSync "version" 1500) -split "`r?`n" | Select-Object -First 1)
            [void]$sb.AppendLine("ADB Version: $adbVer")
            [void]$sb.AppendLine("Devices: $((Invoke-AdbSync 'devices' 1500).Trim() -replace '\r?\n',' | ')")
            Detect-DeviceCapabilities $tgt $false | Out-Null
            [void]$sb.AppendLine((Get-DeviceCapsSummary))
            $disp = (Invoke-AdbSync "-s $tgt shell `"dumpsys display | grep -iE 'DisplayDeviceInfo|mDisplayId=' | head -n 6`"" 1800).Trim()
            if ($disp) { [void]$sb.AppendLine("Displays:`r`n$disp") }
        } catch {
            [void]$sb.AppendLine("Probe Error: $($_.Exception.Message)")
        }
    }

    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("--- SESSION TRACE (LAST 35) ---")
    if ($script:DiagEvents -and $script:DiagEvents.Count -gt 0) {
        $startIdx = [Math]::Max(0, $script:DiagEvents.Count - 35)
        for ($i = $startIdx; $i -lt $script:DiagEvents.Count; $i++) {
            [void]$sb.AppendLine($script:DiagEvents[$i])
        }
    } else { [void]$sb.AppendLine("(empty)") }

    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("--- ERROR LOG FILE (LAST 45 LINES) ---")
    if (Test-Path $script:LogFile) {
        $lines = Get-Content $script:LogFile -Tail 45 -Encoding UTF8
        if ($lines) { [void]$sb.AppendLine(($lines -join "`r`n")) } else { [void]$sb.AppendLine("(empty)") }
    } else { [void]$sb.AppendLine("(no log file yet)") }

    return (Mask-SensitiveText ($sb.ToString()))
}

function Export-SafeDiagnosticReport([string]$curIp = "") {
    $report = Build-SafeDiagnosticReport $curIp
    try { [IO.File]::WriteAllText($script:DiagFile, $report, [Text.Encoding]::UTF8) } catch {}
    try { [System.Windows.Clipboard]::SetText($report) } catch {}
    return @{ Path = $script:DiagFile; Text = $report }
}

# گزارشگر سریع باگ در همه حالت‌ها (Mirror / Desktop / Audio / Sync / Launcher) با جمع‌آوری خودکار کانتکست و ماسک حریم خصوصی
function Get-VisualScrollViewer($depObj) {
    if ($null -eq $depObj) { return $null }
    if ($depObj -is [System.Windows.Controls.ScrollViewer]) { return $depObj }
    try {
        $cnt = [System.Windows.Media.VisualTreeHelper]::GetChildrenCount($depObj)
        for ($i = 0; $i -lt $cnt; $i++) {
            $ch = [System.Windows.Media.VisualTreeHelper]::GetChild($depObj, $i)
            $res = Get-VisualScrollViewer $ch
            if ($null -ne $res) { return $res }
        }
    } catch {}
    return $null
}

function Build-ModeBugContext([string]$activeMode) {
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.AppendLine("ActiveMode: $activeMode | App: $($script:AppName) $($script:AppVersion)")
    if ($script:DeviceCaps -and $script:DeviceCaps.Detected) { [void]$sb.AppendLine((Get-DeviceCapsSummary)) }
    if ($script:Session) {
        [void]$sb.AppendLine("FSM: State=$($script:Session.State) | Mode=$($script:Session.Mode) | Recoveries=$($script:Session.RecoveryCount) | LastScExit=$($script:ScLastExitCode)")
        if ($script:ScLastStderr) { [void]$sb.AppendLine("LastScrcpyStderr: $($script:ScLastStderr)") }
    }
    if ($script:AdbStats) {
        [void]$sb.AppendLine("ADB: Total=$($script:AdbStats.Total) | Failed=$($script:AdbStats.Failed) | Timeouts=$($script:AdbStats.Timeouts) | LastErr=$($script:AdbStats.LastErr)")
    }
    if ($activeMode -eq "Audio" -and $script:AudioCtx) {
        $ac = $script:AudioCtx
        [void]$sb.AppendLine("AudioState: PlayMode=$($script:Cfg.AudioPlayMode) | View=$($ac.ViewMode) | LibOpen=$($script:Cfg.AudioLibOpen) | LyricsOpen=$($script:Cfg.AudioLyricsOpen) | CoverColor=$($script:Cfg.SyncCoverColor) | Shuffle=$($script:Cfg.AudioShuffle) | Playing=$($ac.IsPlaying) | PosMs=$($ac.PosMs)/$($ac.DurationMs) | LyricsCount=$($ac.Lyrics.Count) | LibRoot=$($script:Cfg.MusicRootDir)")
    } elseif ($activeMode -eq "Desktop" -and $script:DeskCtx) {
        $dc = $script:DeskCtx
        [void]$sb.AppendLine("DesktopState: Profile=$($script:Cfg.DeskProfile) | VirtDispId=$($dc.VirtDispId) | HasScHwnd=$($dc.ScHwnd -ne [IntPtr]::Zero) | Full=$($dc.IsFull) | H265=$($script:Cfg.UseH265)")
    } elseif ($activeMode -eq "Mirror" -and $script:MirrorCtx) {
        [void]$sb.AppendLine("MirrorState: HasScHwnd=$($script:MirrorCtx.ScHwnd -ne [IntPtr]::Zero) | Pinned=$($script:MirrorCtx.Pinned) | Quality=$($script:ActiveQualityInfo)")
    }
    return (Mask-SensitiveText ($sb.ToString().TrimEnd()))
}

function Show-QuickBugReporter([string]$activeMode = "General") {
    try {
        if ($script:BugWin -ne $null) { try { $script:BugWin.Close() } catch {}; $script:BugWin = $null }
        $T = Get-ThemeTokens; $fa = ($script:Cfg.Lang -eq "FA")
        $icoBug = Get-PhoneHubIconXaml "Debug"    15 $T.Primary 1.9
        $icoCl  = Get-PhoneHubIconXaml "Close"    11 $T.OnErrCont 2.0
        $icoExt = Get-PhoneHubIconXaml "External" 12 $T.OnSurface 1.85
        $sbStyle = Get-ModernScrollBarStyleXaml $T

        [xml]$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="SyncFrame Quick Bug Reporter" Width="500" SizeToContent="Height" WindowStartupLocation="CenterScreen" WindowStyle="None"
        AllowsTransparency="True" Background="Transparent" Topmost="True" ShowInTaskbar="False" FontFamily="Segoe UI, Tahoma">
<Border CornerRadius="$($T.CardRadius)" BorderThickness="1.3" Padding="17">
    <Border.Background><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBg)" Offset="0"/><GradientStop Color="$($T.WinBg2)" Offset="1"/></LinearGradientBrush></Border.Background>
    <Border.BorderBrush><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBorder)" Offset="0"/><GradientStop Color="$($T.WinBorder2)" Offset="1"/></LinearGradientBrush></Border.BorderBrush>
    <Border.Effect><DropShadowEffect BlurRadius="28" ShadowDepth="6" Opacity="0.6" Color="Black"/></Border.Effect>
    <Border.Resources>
        $sbStyle
        <Style x:Key="BBtn" TargetType="Button"><Setter Property="Height" Value="34"/><Setter Property="BorderThickness" Value="0"/><Setter Property="FontSize" Value="10.5"/><Setter Property="FontWeight" Value="SemiBold"/><Setter Property="Cursor" Value="Hand"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" CornerRadius="12" Padding="11,0"><Grid><Border x:Name="hov" Background="#22FFFFFF" CornerRadius="12" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
        <Style x:Key="CatChip" TargetType="Button"><Setter Property="Height" Value="25"/><Setter Property="Padding" Value="9,0"/><Setter Property="Margin" Value="0,0,5,5"/><Setter Property="Background" Value="$($T.SurfaceHigh)"/><Setter Property="Foreground" Value="$($T.OnSurface)"/><Setter Property="BorderThickness" Value="0"/><Setter Property="FontSize" Value="9.6"/><Setter Property="FontWeight" Value="SemiBold"/><Setter Property="Cursor" Value="Hand"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" CornerRadius="10" Padding="{TemplateBinding Padding}"><Grid><Border x:Name="hov" Background="#22FFFFFF" CornerRadius="10" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
    </Border.Resources>
    <StackPanel x:Name="BugRoot">
        <Grid Margin="0,0,0,10" Cursor="SizeAll">
            <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                <Border Width="30" Height="30" CornerRadius="10" Background="$($T.SurfaceHigh)" Margin="0,0,8,0"><Grid HorizontalAlignment="Center" VerticalAlignment="Center">$icoBug</Grid></Border>
                <StackPanel VerticalAlignment="Center">
                    <TextBlock x:Name="LblBugTitle" Foreground="$($T.OnSurface)" FontSize="13.8" FontWeight="Bold"/>
                    <TextBlock x:Name="TxtBugModeBadge" Foreground="$($T.Primary)" FontSize="9.2" FontWeight="SemiBold"/>
                </StackPanel>
            </StackPanel>
            <Button x:Name="BtnBugClose" HorizontalAlignment="Right" Width="26" Height="26" Background="$($T.ErrCont)" Style="{StaticResource BBtn}" Padding="0">$icoCl</Button>
        </Grid>

        <TextBlock x:Name="LblBugCat" Foreground="$($T.OnSurfaceVar)" FontSize="9.8" FontWeight="SemiBold" Margin="2,0,2,5"/>
        <WrapPanel x:Name="BugCatWrap" Margin="0,0,0,6">
            <Button x:Name="CatDesk"  Tag="Desktop / DeX"    Content="Desktop / DeX"  Style="{StaticResource CatChip}"/>
            <Button x:Name="CatMir"   Tag="Mirror / Input"   Content="Mirror / Input" Style="{StaticResource CatChip}"/>
            <Button x:Name="CatAud"   Tag="Audio / Lyrics"   Content="Audio / Lyrics" Style="{StaticResource CatChip}"/>
            <Button x:Name="CatFile"  Tag="File Transfer"    Content="File Transfer"  Style="{StaticResource CatChip}"/>
            <Button x:Name="CatPerf"  Tag="Lag / Startup"    Content="Lag / Startup"  Style="{StaticResource CatChip}"/>
            <Button x:Name="CatUi"    Tag="UI / Crash"       Content="UI / Crash"     Style="{StaticResource CatChip}"/>
        </WrapPanel>

        <TextBlock x:Name="LblBugDesc" Foreground="$($T.OnSurfaceVar)" FontSize="9.8" FontWeight="SemiBold" Margin="2,0,2,5"/>
        <TextBox x:Name="TxtBugDesc" Height="96" AcceptsReturn="True" TextWrapping="Wrap" VerticalScrollBarVisibility="Auto"
                 Background="$($T.SurfaceLow)" Foreground="$($T.OnSurface)" BorderBrush="$($T.WinBorder2)" BorderThickness="1"
                 Padding="10,8" FontSize="11.5" CaretBrush="$($T.Primary)" Margin="0,0,0,8">
            <TextBox.Resources><Style TargetType="Border"><Setter Property="CornerRadius" Value="12"/></Style></TextBox.Resources>
        </TextBox>

        <Border Background="$($T.SurfaceLow)" CornerRadius="10" Padding="9,6" Margin="0,0,0,10">
            <TextBlock x:Name="TxtBugCtxPreview" Foreground="$($T.OnSurfaceVar)" FontSize="9" TextWrapping="Wrap" Opacity="0.86"/>
        </Border>

        <Grid>
            <Grid.ColumnDefinitions><ColumnDefinition Width="1.2*"/><ColumnDefinition Width="7"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
            <Button x:Name="BtnBugCopy" Grid.Column="0" Background="$($T.Primary)" Foreground="$($T.OnPrimary)" Style="{StaticResource BBtn}"/>
            <Button x:Name="BtnBugGh"   Grid.Column="2" Background="$($T.SurfaceHigh)" Foreground="$($T.OnSurface)" Style="{StaticResource BBtn}">
                <StackPanel Orientation="Horizontal"><Grid Margin="0,0,5,0" VerticalAlignment="Center">$icoExt</Grid><TextBlock x:Name="TxtBugGh" VerticalAlignment="Center"/></StackPanel>
            </Button>
        </Grid>
        <TextBlock x:Name="TxtBugStatus" Foreground="$($T.Primary)" FontSize="9.8" TextWrapping="Wrap" Margin="2,7,2,0"/>
    </StackPanel>
</Border></Window>
"@
        $bw = [Windows.Markup.XamlReader]::Load((New-Object System.Xml.XmlNodeReader $xaml))
        Apply-WindowGlass $bw
        $script:BugWin = $bw
        $script:BugState = @{ Mode = $activeMode; Categories = (New-Object System.Collections.Generic.List[string]); Tokens = $T }
        $bw.Add_MouseLeftButtonDown({ Safe-DragWindow $script:BugWin $_.OriginalSource })

        $bw.FindName("BugRoot").FlowDirection = $script:L.Dir
        $bw.FindName("LblBugTitle").Text      = if ($fa) { "گزارش سریع مشکل و دیباگ زنده" } else { "Quick Bug & Live Log Reporter" }
        $bw.FindName("TxtBugModeBadge").Text  = if ($fa) { "حالت فعلی: $activeMode  •  اطلاعات حساس خودکار ماسک می‌شوند" } else { "Active Mode: $activeMode  •  IPs/Serials/Usernames auto-masked" }
        $bw.FindName("LblBugCat").Text        = if ($fa) { "دسته‌های مشکل (امکان انتخاب چند مورد هم‌زمان):" } else { "Issue Categories (select one or multiple):" }
        $bw.FindName("LblBugDesc").Text       = if ($fa) { "مشکلی که دیدی را کوتاه بنویس (در کنار لاگ‌ها کپی می‌شود):" } else { "Describe what happened (automatically bundled with masked logs):" }
        $bw.FindName("BtnBugCopy").Content    = if ($fa) { "کپی مشکل + لاگ امن" } else { "Copy Issue + Safe Logs" }
        $bw.FindName("TxtBugGh").Text         = if ($fa) { "کپی و باز کردن گیت‌هاب" } else { "Copy & Open GitHub" }
        $bw.FindName("TxtBugCtxPreview").Text = Build-ModeBugContext $activeMode

        function script:Refresh-BugCatChips {
            $bc = [Windows.Media.BrushConverter]::new(); $tk = $script:BugState.Tokens
            foreach ($bn in @("CatDesk","CatMir","CatAud","CatFile","CatPerf","CatUi")) {
                $b = $script:BugWin.FindName($bn)
                $tag = [string]$b.Tag
                $isOn = $script:BugState.Categories.Contains($tag)
                if ($isOn) {
                    $b.Background = $bc.ConvertFrom($tk.PrimaryCont); $b.Foreground = $bc.ConvertFrom($tk.OnPrimaryCont)
                    $b.Content = "✓ $tag"
                } else {
                    $b.Background = $bc.ConvertFrom($tk.SurfaceHigh); $b.Foreground = $bc.ConvertFrom($tk.OnSurface)
                    $b.Content = $tag
                }
            }
        }
        function script:Toggle-BugCat([string]$catTag) {
            if ($script:BugState.Categories.Contains($catTag)) {
                if ($script:BugState.Categories.Count -gt 1) { [void]$script:BugState.Categories.Remove($catTag) }
            } else {
                [void]$script:BugState.Categories.Add($catTag)
            }
            Refresh-BugCatChips
        }
        $defCat = switch ($activeMode) { "Desktop" { "Desktop / DeX" } "Mirror" { "Mirror / Input" } "Audio" { "Audio / Lyrics" } "Sync" { "File Transfer" } default { "UI / Crash" } }
        [void]$script:BugState.Categories.Add($defCat)
        Refresh-BugCatChips
        foreach ($bn in @("CatDesk","CatMir","CatAud","CatFile","CatPerf","CatUi")) {
            $bw.FindName($bn).Add_Click({ param($s,$e) Toggle-BugCat ([string]$s.Tag) })
        }


        function script:Export-QuickBugBundle([bool]$openGithub) {
            $desc = $script:BugWin.FindName("TxtBugDesc").Text.Trim()
            if ([string]::IsNullOrWhiteSpace($desc)) { $desc = "(No text description provided)" }
            $ctx  = Build-ModeBugContext $script:BugState.Mode
            $diag = Build-SafeDiagnosticReport $script:Target
            $sb = New-Object System.Text.StringBuilder
            [void]$sb.AppendLine("## SyncFrame Bug Report ($($script:AppVersion))")
            [void]$sb.AppendLine("- **Mode:** $($script:BugState.Mode)")
            [void]$sb.AppendLine("- **Categories:** $(($script:BugState.Categories) -join ', ')")
            [void]$sb.AppendLine("- **Reported At:** $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')")
            [void]$sb.AppendLine("")
            [void]$sb.AppendLine("### What Happened")
            [void]$sb.AppendLine($desc)
            [void]$sb.AppendLine("")
            [void]$sb.AppendLine("### Live Mode Context (Masked)")
            [void]$sb.AppendLine('```text')
            [void]$sb.AppendLine($ctx)
            [void]$sb.AppendLine('```')
            [void]$sb.AppendLine("")
            [void]$sb.AppendLine("<details><summary>Full Safe Diagnostic Report & Logs</summary>")
            [void]$sb.AppendLine("")
            [void]$sb.AppendLine('```text')
            [void]$sb.AppendLine($diag.TrimEnd())
            [void]$sb.AppendLine('```')
            [void]$sb.AppendLine("</details>")

            $finalTxt = Mask-SensitiveText ($sb.ToString())
            $outF = Join-Path $global:BaseDir ("SyncFrame_BugReport_" + (Get-Date -Format "yyyyMMdd_HHmmss") + ".md")
            try { [IO.File]::WriteAllText($outF, $finalTxt, [Text.Encoding]::UTF8) } catch {}
            try { [System.Windows.Clipboard]::SetText($finalTxt) } catch {}
            $script:BugWin.FindName("TxtBugStatus").Text = if ($script:Cfg.Lang -eq "FA") { "✓ مشکل به‌همراه لاگ‌های امن کپی و ذخیره شد: $([IO.Path]::GetFileName($outF))" } else { "✓ Bug + masked logs copied & saved: $([IO.Path]::GetFileName($outF))" }
            if ($openGithub) {
                try { Start-Process "https://github.com/syncframe-project/SyncFrame/issues/new?template=bug_report.yml" } catch {}
            }
        }

        $bw.FindName("BtnBugClose").Add_Click({ $script:BugWin.Close() })
        $bw.FindName("BtnBugCopy").Add_Click({  Export-QuickBugBundle $false })
        $bw.FindName("BtnBugGh").Add_Click({    Export-QuickBugBundle $true  })
        $bw.ShowDialog() | Out-Null
        $script:BugWin = $null
    } catch { Write-PhoneHubException "BugReporter" $_ $false }
}


# منوی کشویی یکپارچه و جمع‌وجور برای جابه‌جایی سریع بین حالت‌ها + سنجاق روی صفحه (جلوگیری از شلوغی نوار بالای پنجره‌ها)
function Show-ModeMenuPopup($ownerWin, [string]$currentMode, [bool]$isPinned, [scriptblock]$onPick, $extraItems = $null) {
    try {
        if ($script:ModeMenuWin -ne $null) { try { $script:ModeMenuWin.Close() } catch {}; $script:ModeMenuWin = $null }
        $T = Get-ThemeTokens; $fa = ($script:Cfg.Lang -eq "FA")

        [xml]$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="SyncFrame Menu" Width="228" SizeToContent="Height" WindowStyle="None" AllowsTransparency="True"
        Background="Transparent" Topmost="True" ShowInTaskbar="False" FontFamily="Segoe UI, Tahoma">
<Border CornerRadius="16" BorderThickness="1.2" Padding="8">
    <Border.Background><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBg)" Offset="0"/><GradientStop Color="$($T.WinBg2)" Offset="1"/></LinearGradientBrush></Border.Background>
    <Border.BorderBrush><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBorder)" Offset="0"/><GradientStop Color="$($T.WinBorder2)" Offset="1"/></LinearGradientBrush></Border.BorderBrush>
    <Border.Effect><DropShadowEffect BlurRadius="22" ShadowDepth="5" Opacity="0.58" Color="Black"/></Border.Effect>
    <Border.Resources>
        <Style x:Key="MmBtn" TargetType="Button">
            <Setter Property="Height" Value="30"/><Setter Property="Margin" Value="0,1.5"/><Setter Property="HorizontalContentAlignment" Value="Left"/>
            <Setter Property="Background" Value="Transparent"/><Setter Property="Foreground" Value="$($T.OnSurface)"/><Setter Property="BorderThickness" Value="0"/><Setter Property="FontSize" Value="10.2"/><Setter Property="FontWeight" Value="SemiBold"/><Setter Property="Cursor" Value="Hand"/>
            <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" CornerRadius="10" Padding="9,0"><Grid><Border x:Name="hov" Background="$($T.SurfaceHigh)" CornerRadius="10" Opacity="0"/><ContentPresenter VerticalAlignment="Center" HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
        </Style>
    </Border.Resources>
    <StackPanel x:Name="MmRoot">
        <TextBlock x:Name="LblMmHdr" Foreground="$($T.Primary)" FontSize="9.2" FontWeight="Bold" Margin="6,1,6,4"/>
        <StackPanel x:Name="MmItems"/>
    </StackPanel>
</Border></Window>
"@
        $mw = [Windows.Markup.XamlReader]::Load((New-Object System.Xml.XmlNodeReader $xaml))
        Apply-WindowGlass $mw
        $script:ModeMenuWin      = $mw
        $script:ModeMenuCallback = $onPick
        $mw.FindName("MmRoot").FlowDirection = $script:L.Dir
        $mw.FindName("LblMmHdr").Text = if ($fa) { "ابزارها و جابه‌جایی حالت‌ها:" } else { "Tools & Switch Modes:" }

        $sp = $mw.FindName("MmItems")
        $mStyle = $mw.Content.Resources["MmBtn"]
        $bc = [Windows.Media.BrushConverter]::new()

        function _AddMm([string]$actionTag, [string]$iconName, [string]$labelTxt, [string]$icoColor) {
            $b = New-Object System.Windows.Controls.Button
            $b.Tag = $actionTag; $b.Style = $mStyle
            $row = New-Object System.Windows.Controls.StackPanel
            $row.Orientation = "Horizontal"; $row.VerticalAlignment = "Center"
            $icHost = New-Object System.Windows.Controls.Grid
            $icHost.Width = 18; $icHost.Height = 18; $icHost.Margin = "0,0,8,0"
            [void]$icHost.Children.Add((New-PhoneHubIcon $iconName 13 $icoColor 1.85))
            $tb = New-Object System.Windows.Controls.TextBlock
            $tb.Text = $labelTxt; $tb.VerticalAlignment = "Center"
            [void]$row.Children.Add($icHost); [void]$row.Children.Add($tb)
            $b.Content = $row
            $b.Add_Click({
                param($s,$e)
                $act = [string]$s.Tag
                $cb  = $script:ModeMenuCallback
                try { if ($script:ModeMenuWin) { $script:ModeMenuWin.Close() } } catch {}
                if ($cb) { & $cb $act }
            })
            [void]$sp.Children.Add($b)
        }
        function _AddSep {
            $sep = New-Object System.Windows.Controls.Border
            $sep.Height = 1; $sep.Margin = "6,4"; $sep.Opacity = 0.35; $sep.Background = $bc.ConvertFrom($T.WinBorder2)
            [void]$sp.Children.Add($sep)
        }

        if ($null -ne $extraItems -and $extraItems.Count -gt 0) {
            foreach ($ex in $extraItems) {
                $col = if ($ex.Color) { $ex.Color } else { $T.Primary }
                _AddMm $ex.Tag $ex.Icon $ex.Label $col
            }
            _AddSep
        }

        if ($currentMode -ne "Mirror")  { _AddMm "Mirror"  "Mirror"  $(if($fa){"حالت آینه (Mirror)"}else{"Mirror Mode"})       $T.Primary }
        if ($currentMode -ne "Audio")   { _AddMm "Audio"   "Audio"   $(if($fa){"استودیوی صوتی (Audio)"}else{"Audio Studio"})   $T.Primary }
        if ($currentMode -ne "Sync")    { _AddMm "Sync"    "Sync"    $(if($fa){"سینک و فایل‌ها (Sync)"}else{"Sync & Files"})   $T.Primary }
        if ($currentMode -ne "Desktop") { _AddMm "Desktop" "Desktop" $(if($fa){"حالت دسکتاپ (DeX)"}else{"Desktop Mode (DeX)"}) $T.Primary }

        _AddSep

        $pinTxt = if ($fa) { if ($isPinned) { "سنجاق روی صفحه: روشن ✓" } else { "سنجاق روی صفحه: خاموش" } } else { if ($isPinned) { "Always on Top: ON ✓" } else { "Always on Top: OFF" } }
        _AddMm "Pin"       "Pin"     $pinTxt $(if($isPinned){$T.PinActive}else{$T.OnSurfaceVar})
        _AddMm "Reconnect" "Refresh" $(if($fa){"بازگشت به لانچر اصلی"}else{"Back to Launcher"}) $T.OnSurface

        $wa = [System.Windows.SystemParameters]::WorkArea
        $pt = [System.Windows.Forms.Cursor]::Position
        $src = if ($ownerWin) { [System.Windows.PresentationSource]::FromVisual($ownerWin) } else { $null }
        $dx = if ($src -and $src.CompositionTarget) { $src.CompositionTarget.TransformFromDevice.M11 } else { 1.0 }
        $dy = if ($src -and $src.CompositionTarget) { $src.CompositionTarget.TransformFromDevice.M22 } else { 1.0 }
        $cx = ($pt.X * $dx) - 185
        $cy = ($pt.Y * $dy) + 12
        $mw.Left = [Math]::Max($wa.Left + 8, [Math]::Min($wa.Right - $mw.Width - 8, $cx))
        $mw.Top  = [Math]::Max($wa.Top  + 8, [Math]::Min($wa.Bottom - 330, $cy))

        $mw.Add_Deactivated({ try { if ($script:ModeMenuWin) { $script:ModeMenuWin.Close() } } catch {} })
        $mw.Add_Closed({ $script:ModeMenuWin = $null; $script:ModeMenuCallback = $null })
        $mw.Show(); $mw.Activate() | Out-Null
    } catch { Write-PhoneHubException "ModeMenu" $_ $false }
}

#--- [/SUB-01.3] ---
#=== [/PART-01] ===

#=== [PART-02: CONFIG, LANG & HARMONIC THEME ENGINE] ===
#--- [SUB-02.1: BILINGUAL STRINGS] ---
$script:Strings = @{
    FA = @{
        Dir="RightToLeft"; IpLabel="آی‌پی گوشی (یا IP:Port بی‌سیم):"; SkinLabel="پوسته ظاهری:"
        SkinGlass="فراستی گلس"; SkinM3="متریال ۳ اکسپرسیو"; PaletteLabel="پالت رنگ متریال:"
        GetPhoneColor="دریافت رنگ از گوشی"; ScreenOff="خاموش شدن خودکار صفحه گوشی پس از اتصال"
        Borderless="پنجره بدون حاشیه در حالت آینه"; WinNotif="ارسال اعلان‌ها و تماس‌ها به نوتیفیکیشن ویندوز"
        PhoneNotifOpt="اعلان امنیتی روی گوشی (پاک کردن اعلان = قطع فوری اتصال)"
        KillAdbOpt="بستن کامل adb.exe و قطع اتصال گوشی هنگام خروج"
        H265Opt="H.265 (GPU)"
        QualLabel="پروفایل کیفیت تصویر:"
        QualAuto="خودکار"; QualLow="کم‌مصرف"; QualBal="متعادل"; QualHigh="بالا"
        QualAutoSub="سنجش خودکار سرعت شبکه هنگام اتصال"
        QualLowSub="3M / 30fps — مناسب شبکه ضعیف و پایدار"
        QualBalSub="6M / 60fps — تعادل سرعت و وضوح"
        QualHighSub="12M / 60fps — حداکثر وضوح در وای‌فای قوی"
        ModeMirror="حالت آینه"; ModeMirrorSub="تصویر + صدا + ابزار"; ModeAudio="فقط صدا"; ModeAudioSub="پلیر، کاور و لایریکس"
        ModeSync="حالت سینک"; ModeSyncSub="فایل، تماس و اعلان"; ModeDesk="دسکتاپ"; ModeDeskSub="نمایشگر مجزا شبیه DeX"
        BadIp="فرمت آدرس معتبر نیست (مثال: 192.168.1.50 یا 192.168.1.50:41235)"
        ToPhone="انتقال از سیستم به گوشی"; ToPC="انتقال از گوشی به سیستم"
        SendClip="ارسال کلیپ‌بورد"; SendFile="ارسال فایل به گوشی"
        AutoClip="کلیپ‌بورد گوشی به سیستم خودکار فعال است"; PullShot="آخرین اسکرین‌شات"
        PullCam="آخرین عکس دوربین"; OpenDir="پوشه دریافت‌ها"; BrowseFiles="فایل منیجر گوشی — درگ و دراپ دوطرفه"
        NotifTitle="اعلان‌ها و تماس‌های گوشی"; Refresh="بروزرسانی"; NoNotif="اعلان فعالی نیست"
        NoNotifSub="اعلان‌ها و تماس‌های جدید اینجا و در ویندوز نمایش داده می‌شوند."; Ready="آماده همگام‌سازی"
        NoSong="آهنگی در حال پخش نیست"; NoLyrics="لایریکس برای این آهنگ پیدا نشد"; Offline="موزیک آفلاین"
        TrayShow="نمایش / بازگردانی پنل"; TrayExit="خروج کامل"; TipMin="مینیمایز به تسک‌بار"
        TipToggleAudio="نمایش / مخفی کردن پنل موزیک"; TipToggleSync="نمایش / مخفی کردن پنل سینک"
        TipScreenOff="خاموش/روشن کردن صفحه فیزیکی گوشی (بدون قفل دسکتاپ)"; TipScreenOn="روشن کردن صفحه فیزیکی گوشی"
        TipBack="بازگشت (مستقیم روی دسکتاپ)"; TipHome="نمایش دسکتاپ (Home)"; TipRecents="مدیریت برنامه‌های باز و اخیر (Recents)"
        TipPin="پین همیشه در بالا"; TipFull="تمام‌صفحه (مخفی‌شدن خودکار نوار)"; TipAudioOut="سوئیچ خروجی صدا"
        TipReconnect="تغییر IP / منوی اصلی"; TipExit="خروج کامل"
        TipToMirror="حالت آینه"; TipToAudio="حالت فقط صدا"; TipToSync="حالت سینک"; TipToDesk="حالت دسکتاپ"
        TipLyrics="نمایش/مخفی کردن لایریکس"; TipCompact="حالت کامپکت / معمولی"; TipDebug="دیباگر داخلی، لاگ امن و پچ خودکار"
        TipHelp="راهنمای تعاملی اتصال و بررسی سازگاری"; TipScan="کشف خودکار گوشی در شبکه (USB / Wi-Fi / mDNS)"
        TipDeskRes="تغییر رزولوشن/DPI دسکتاپ"
        TipFreeform="حالت پنجره‌های آزاد (Freeform): روشن = پنجره شناور تبلتی | خاموش = افقی تمام‌عرض"
        TipWinSnap="اسکرین‌شات فوری (ذخیره + کپی در کلیپ‌بورد ویندوز)"
        TipBarPos="جابه‌جایی نوار دسکتاپ به بالا / پایین (تداخل صفر با تسک‌بار ویندوز و نوار اندروید)"
        TipFaType="تایپر سریع فارسی (ارسال مستقیم به فیلد گوشی)"; TipExplorer="فایل منیجر ویندوزی گوشی (Drag & Drop)"
        TipApps="منوی برنامه‌ها (دبل‌کلیک: اجرا | ستاره: پین روی دسکتاپ)"
        TipWidgets="برد ویجت‌ها و اپ‌های پین‌شده دسکتاپ"
        TipTasks="برنامه‌های باز و اخیر (تغییر سایز یا بستن کامل اپ)"
        TipRecoverDesk="بازیابی نمایشگر دسکتاپ (در صورت سیاه شدن)"; TipKbdCfg="تنظیم زبان فارسی برای کیبورد فیزیکی (UHID)"
        TipAppPill="چپ‌کلیک: نمایش اپ  |  راست‌کلیک: تنظیم به سایز تبلت افقی"
        FbTitle="فایل منیجر SyncFrame"; FbPull="دریافت به ویندوز"; FbPush="ارسال به این پوشه"
        FbUp="بالا"; FbSelectFirst="ابتدا یک یا چند فایل/پوشه انتخاب کنید."; FbBusy="در حال انتقال..."
        ExpQuick="دسترسی سریع"; ExpSearch="جستجو در این پوشه..."; ExpNewDir="پوشه جدید"; ExpDel="حذف"
        ExpDropHint="فایل‌ها را اینجا رها کنید تا به این پوشه گوشی منتقل شوند"
        ExpDragTip="نکته: فایل را از ویندوز بکشید اینجا، یا فایل گوشی را بکشید بیرون روی دسکتاپ"
        ExpNewDirHint="نام پوشه جدید:"; ExpConfirmDel="آیا از حذف موارد انتخاب‌شده روی گوشی مطمئن هستید؟"
        CallBoxTitle="رفتار هنگام تماس ورودی:"; CallModePhone="روی گوشی — قطع سیستم"; CallModePC="پاسخ روی سیستم"
        CallCurPhone="فعال: روی گوشی"; CallCurPC="فعال: روی سیستم"
        CallRinging="تماس ورودی روی گوشی"; CallActive="در حال مکالمه"
        CallDiscMsg="تماس ورودی تشخیص داده شد — اتصال سیستم قطع شد تا روی گوشی پاسخ دهید."
        CallAnsBtn="پاسخ با سیستم"; CallRejBtn="رد تماس"
        DbgTitle="دیباگر داخلی و پچر SyncFrame"; DbgHint="کد پچ ([PART-XX] یا [SUB-XX.Y]) را اینجا پیست کنید یا از ابزارهای دیباگر زیر برای گزارش‌گیری امن استفاده کنید:"
        DbgApply="اعمال پچ + بررسی سینتاکس"; DbgRollback="بازگردانی آخرین بکاپ"; DbgClearBox="پاک کردن کادر"
        DbgSelfCheck="تست سلامت کد"; DbgViewLog="نمایش لاگ خطا"; DbgExport="ذخیره و کپی گزارش امن"; DbgClearLog="پاک کردن لاگ"
        SyncPanelTitle="SyncFrame Sync"
        FreeformOnMsg="حالت پنجره آزاد (Freeform) روشن شد."
        FreeformOffMsg="حالت پنجره آزاد خاموش شد — اپ‌ها افقی تمام‌عرض باز می‌شوند."
        FaTitle="تایپر سریع فارسی ➔ گوشی"; FaHint="متن فارسی بنویس و Enter بزن..."
        FaAutoEnter="ارسال + Enter"; FaKeepFocus="ادامه تایپ"; FaSend="ارسال"
        DeskLockedMsg="گوشی قفل است — یک بار قفل را باز کن (برای خاموشی صفحه از دکمه 🌙 استفاده کن)."
        DeskRecoverMsg="صفحه دسکتاپ بازیابی شد."; DeskAppsTitle="برنامه‌های گوشی"
        DeskCleanLaunch="ریست اندازه به تبلت افقی"
        DeskTasksTitle="برنامه‌های باز و اخیر"; DeskNoTasks="برنامه‌ای پیدا نشد — از منوی Start یک اپ باز کن."
        DeskCloseAll="بستن همه"; DeskTagActive="باز"; DeskTagRecent="اخیر"
        DeskAppsHint="جستجوی برنامه..."; DeskBgTitle="استایل پس‌زمینه و نوار دسکتاپ:"
        SnapTablet="🗔 سایز تبلت افقی (۲ ستونه)"; SnapFull="🖥 تمام‌عرض افقی"
        SnapPhone="📱 سایز پیام‌رسان (عمودی)"; SnapLeft="◧ نیم‌صفحه چپ"; SnapRight="◨ نیم‌صفحه راست"
        SnapNoTask="پنجره بازی روی دسکتاپ پیدا نشد."
        QsWifi="وای‌فای"; QsBt="بلوتوث"; QsDnd="مزاحم نشوید"; QsPanel="تنظیمات گوشی"; QsNotif="اعلان‌های گوشی"
        QsTabletMode="حالت تبلت افقی (Tablet UI)"; QsShowStrip="نوار اپ‌ها در داک"
        QsBarPosTop="جایگاه نوار: بالا (ایمن)"; QsBarPosBot="جایگاه نوار: پایین (ایمن)"
        QsFlexDisp="نمایشگر منعطف (Flex)"; QsKeepApps="حفظ اپ‌ها هنگام خروج"; QsIsolate="ایزوله کامل (ضد ویجت/آنتن)"
        QsFixWidget="تعمیر ویجت گوشی"; QsKbdCfg="زبان کیبورد فیزیکی"; QsResBtn="رزولوشن:"
        QsBright="نور صفحه"; QsVol="صدای مدیا"; FixWidgetDone="تنظیمات صفحه اصلی گوشی به حالت استاندارد بازگردانی شد."
        WdgTitle="ویجت‌های دسکتاپ SyncFrame"; WdgPinned="اپ‌های پین‌شده (Favorites)"; WdgNoPinned="هنوز اپی پین نشده — از منوی Start روی ★ بزن."
        WdgAddPin="+ افزودن اپ"; WdgNote="یادداشت سریع دسکتاپ"; WdgCopyPhone="ارسال به گوشی"; WdgCopied="✓ در کلیپ‌بورد کپی شد"
        ScanBusy="در حال جستجوی گوشی در شبکه..."; ScanNone="دستگاهی پیدا نشد — ویزارد راهنما (?) را باز کن."
        ScanFound="✓ دستگاه پیدا شد:"
        WizTitle="راهنمای تعاملی اتصال SyncFrame"
        WizGuide="۱. در گوشی به Settings > About بروید و ۷ بار روی Build Number (یا OS Version) بزنید تا Developer Options باز شود.`n۲. وارد Developer Options شوید و USB Debugging یا Wireless Debugging را روشن کنید. (در برخی رام‌ها گزینه USB debugging - Security settings را نیز روشن کنید)."
        WizSecUsb="روش ۱: اتصال سریع با کابل USB و تبدیل خودکار به Wi-Fi"
        WizUsbBtn="تشخیص USB و فعال‌سازی بی‌سیم (5555)"
        WizSecPair="روش ۲: جفت‌سازی کاملاً بی‌سیم (بدون کابل — Android 11+)"
        WizPairAddr="آدرس جفت‌سازی (IP:Port)"
        WizPairCode="کد ۶ رقمی"
        WizPairBtn="جفت‌سازی (Pair)"
        WizConnLbl="آدرس اتصال نهایی (IP یا IP:Port):"
        WizConnBtn="تست اتصال و سازگاری"
        WizScanBtn="اسکن شبکه"
        WizUseBtn="استفاده از این آدرس و بستن"
        WizNoUsb="کابل USB مجاز پیدا نشد؛ اتصال کابل و پیام Allow روی گوشی را بررسی کنید."
        WizUsbOk="✓ حالت بی‌سیم روی پورت 5555 فعال شد؛ می‌توانید کابل را جدا کنید:"
        WizPairNeed="آدرس IP:Port جفت‌سازی و کد ۶ رقمی را هر دو وارد کنید."
        WizFoundList="دستگاه‌های کشف‌شده (برای انتخاب کلیک کنید):"
        PNotifTitle="SyncFrame متصل است"
        PNotifBody="سیستم: {0} | حالت: {1} — برای قطع اتصال، این اعلان را بکشید و پاک کنید (Swipe)"
        PNotifDisc="اتصال SyncFrame از سیستم {0} قطع شد."
        RemoteDiscMsg="اتصال با درخواست شما از روی گوشی قطع شد."
    }
    EN = @{
        Dir="LeftToRight"; IpLabel="Phone Local IP (or IP:Port):"; SkinLabel="UI Theme:"
        SkinGlass="Frosty Glass"; SkinM3="Material 3 Expressive"; PaletteLabel="Material Color Seed:"
        GetPhoneColor="Sync Phone Color"; ScreenOff="Turn off phone screen automatically on connect"
        Borderless="Borderless window in Mirror mode"; WinNotif="Forward notifications & calls to Windows"
        PhoneNotifOpt="Security notification on phone (Swipe away to Disconnect)"
        KillAdbOpt="Kill adb.exe & disconnect phone completely on exit"
        H265Opt="H.265 (GPU)"
        QualLabel="Stream Quality Profile:"
        QualAuto="Auto"; QualLow="Low"; QualBal="Balanced"; QualHigh="High"
        QualAutoSub="Measures LAN speed on connect and picks optimal profile"
        QualLowSub="3M / 30fps — Best for weak Wi-Fi & stability"
        QualBalSub="6M / 60fps — Balanced smoothness & sharpness"
        QualHighSub="12M / 60fps — Maximum clarity on strong Wi-Fi"
        ModeMirror="Mirror Mode"; ModeMirrorSub="Screen + Audio + Tools"; ModeAudio="Audio Only"; ModeAudioSub="Player, Cover & Lyrics"
        ModeSync="Sync Mode"; ModeSyncSub="Files, Calls & Notifs"; ModeDesk="Desktop"; ModeDeskSub="Virtual DeX Display"
        BadIp="Invalid address (e.g. 192.168.1.50 or 192.168.1.50:41235)"
        ToPhone="Send from PC to Phone"; ToPC="Receive from Phone to PC"
        SendClip="Send Clipboard"; SendFile="Send Files to Phone"
        AutoClip="Phone to PC clipboard auto-sync is active"; PullShot="Latest Screenshot"
        PullCam="Latest Camera Photo"; OpenDir="Received Folder"; BrowseFiles="Phone File Explorer — Two-Way Drag & Drop"
        NotifTitle="Notifications & Calls"; Refresh="Refresh"; NoNotif="No active notifications"
        NoNotifSub="New notifications & calls appear here and in Windows."; Ready="Ready to sync"
        NoSong="No track playing"; NoLyrics="No synced lyrics found"; Offline="Offline Music"
        TrayShow="Show / Restore Panel"; TrayExit="Exit SyncFrame"; TipMin="Minimize to Taskbar"
        TipToggleAudio="Show / Hide Music Panel"; TipToggleSync="Show / Hide Sync Panel"
        TipScreenOff="Toggle Physical Phone Screen (Keep Desktop Alive)"; TipScreenOn="Turn On Physical Phone Screen"
        TipBack="Back (Direct to Desktop)"; TipHome="Show Desktop (Home)"; TipRecents="Running & Recent Apps Manager"
        TipPin="Pin Always on Top"; TipFull="Fullscreen (Auto-Hide Bar)"; TipAudioOut="Switch Audio Output"
        TipReconnect="Change IP / Menu"; TipExit="Exit App"
        TipToMirror="Mirror Mode"; TipToAudio="Audio Only Mode"; TipToSync="Sync Mode"; TipToDesk="Desktop Mode"
        TipLyrics="Toggle Lyrics"; TipCompact="Compact / Normal View"; TipDebug="Built-in Debugger, Safe Logs & Auto-Patcher"
        TipHelp="Interactive Setup Wizard & Compatibility Check"; TipScan="Auto-Discover Device on LAN (USB / Wi-Fi / mDNS)"
        TipDeskRes="Cycle Desktop Resolution/DPI"
        TipFreeform="Freeform Floating Windows Toggle: ON = Tablet Floating | OFF = Full Landscape"
        TipWinSnap="Quick Screenshot (Save PNG + Copy to Windows Clipboard)"
        TipBarPos="Switch Desktop Bar Position: Top / Safe Bottom (No Taskbar Overlap)"
        TipFaType="Quick Persian / Unicode Typer"; TipExplorer="Windows-Style Phone File Explorer (Drag & Drop)"
        TipApps="Apps Launcher (Double-click: Open | Star: Pin to Desktop)"
        TipWidgets="Desktop Widgets & Pinned Apps Board"
        TipTasks="Running & Recent Apps (Resize or Close Apps)"
        TipRecoverDesk="Recover Desktop Display"; TipKbdCfg="Physical Keyboard Layout Settings (UHID)"
        TipAppPill="Left-click: Focus app  |  Right-click: Snap to Tablet Landscape"
        FbTitle="SyncFrame File Explorer"; FbPull="Pull to PC"; FbPush="Push Here"
        FbUp="Up"; FbSelectFirst="Select one or more items first."; FbBusy="Transferring..."
        ExpQuick="Quick Access"; ExpSearch="Filter folder..."; ExpNewDir="New Folder"; ExpDel="Delete"
        ExpDropHint="Drop files from Windows here to send to this folder"
        ExpDragTip="Tip: Drop Windows files here, or drag phone files out to your PC"
        ExpNewDirHint="New folder name:"; ExpConfirmDel="Delete selected item(s) from phone?"
        CallBoxTitle="Incoming Call Behavior:"; CallModePhone="On Phone — Disconnect"; CallModePC="Answer on PC"
        CallCurPhone="Active: On Phone"; CallCurPC="Active: On PC"
        CallRinging="Incoming Call"; CallActive="Ongoing Call"
        CallDiscMsg="Incoming call detected — PC disconnected so you can answer on your phone."
        CallAnsBtn="Answer on PC"; CallRejBtn="Decline"
        DbgTitle="SyncFrame Built-in Debugger & Patch Studio"; DbgHint="Paste [PART-XX] or [SUB-XX.Y] patch blocks below, or use the debugger tools to inspect/export safe logs:"
        DbgApply="Validate & Apply Patch"; DbgRollback="Restore Latest Backup"; DbgClearBox="Clear Box"
        DbgSelfCheck="Self-Check"; DbgViewLog="View Error Log"; DbgExport="Save & Copy Safe Report"; DbgClearLog="Clear Log"
        SyncPanelTitle="SyncFrame Sync"
        FreeformOnMsg="Freeform mode ON — Apps launch as tablet floating windows."
        FreeformOffMsg="Freeform mode OFF — Apps launch in full landscape."
        FaTitle="Quick Persian / Unicode Typer"; FaHint="Type text and press Enter to paste on phone..."
        FaAutoEnter="Send + Enter"; FaKeepFocus="Keep Focus"; FaSend="Send"
        DeskLockedMsg="Phone is locked — unlock once (use the 🌙 button to turn off screen without locking)."
        DeskRecoverMsg="Desktop display recovered."; DeskAppsTitle="Phone Apps"
        DeskCleanLaunch="Reset Window to Tablet Landscape"
        DeskTasksTitle="Running & Recent Apps"; DeskNoTasks="No apps found — launch one from the Start menu."
        DeskCloseAll="Close All"; DeskTagActive="Active"; DeskTagRecent="Recent"
        DeskAppsHint="Search apps..."; DeskBgTitle="Desktop Bar & Backdrop Style:"
        SnapTablet="🗔 Tablet Landscape (2-Pane)"; SnapFull="🖥 Full Landscape"
        SnapPhone="📱 Messenger Portrait"; SnapLeft="◧ Left Half"; SnapRight="◨ Right Half"
        SnapNoTask="No active desktop window found."
        QsWifi="Wi-Fi"; QsBt="Bluetooth"; QsDnd="DND"; QsPanel="Quick Settings"; QsNotif="Notifications"
        QsTabletMode="Tablet Landscape Mode"; QsShowStrip="Show App Strip"
        QsBarPosTop="Bar Position: Top (Safe)"; QsBarPosBot="Bar Position: Bottom (Safe)"
        QsFlexDisp="Flex Display (Auto-Resize)"; QsKeepApps="Keep Apps on Close"; QsIsolate="Isolated VD (No Widget/Bar Glitch)"
        QsFixWidget="Fix Phone Widgets"; QsKbdCfg="Physical Keyboard Layout"; QsResBtn="Resolution:"
        QsBright="Brightness"; QsVol="Media Volume"; FixWidgetDone="Phone display layout reset to standard."
        WdgTitle="SyncFrame Desktop Widgets"; WdgPinned="Pinned Apps (Favorites)"; WdgNoPinned="No pinned apps yet — click ★ in Start Menu."
        WdgAddPin="+ Add App"; WdgNote="Quick Desktop Note"; WdgCopyPhone="Send to Phone"; WdgCopied="✓ Copied"
        ScanBusy="Scanning for phone on network..."; ScanNone="No device found — open Setup Wizard (?)."
        ScanFound="✓ Found device:"
        WizTitle="SyncFrame Interactive Setup Wizard"
        WizGuide="1. On phone go to Settings > About and tap Build Number 7 times to unlock Developer Options.`n2. Enable USB Debugging or Wireless Debugging in Developer Options. (On some OEM ROMs also enable USB debugging - Security settings)."
        WizSecUsb="Method 1: One-Click USB Cable to Wireless (Wi-Fi)"
        WizUsbBtn="Detect USB & Enable Wi-Fi (5555)"
        WizSecPair="Method 2: Cable-Free Wireless Pairing (Android 11+)"
        WizPairAddr="Pairing IP:Port"
        WizPairCode="6-digit Code"
        WizPairBtn="Pair Device"
        WizConnLbl="Connect Address (IP or IP:Port):"
        WizConnBtn="Test & Check Compatibility"
        WizScanBtn="Scan LAN"
        WizUseBtn="Use This Address & Close"
        WizNoUsb="No authorized USB device found. Check cable, USB Debugging, and tap Allow on phone."
        WizUsbOk="✓ Wireless mode enabled on port 5555. You may unplug the cable:"
        WizPairNeed="Enter both Pairing IP:Port and the 6-digit code."
        WizFoundList="Discovered devices (click to select):"
        PNotifTitle="SyncFrame Connected"
        PNotifBody="PC: {0} | Mode: {1} — Swipe away this notification to Disconnect"
        PNotifDisc="SyncFrame disconnected from PC: {0}."
        RemoteDiscMsg="Disconnected remotely from your phone."
    }
}
#--- [/SUB-02.1] ---

#--- [SUB-02.2: CONFIG SCHEMA v3, CHAINED MIGRATIONS & DEBOUNCED POSITION MEMORY] ---
$script:CfgSaveTimer = $null

function Get-CfgProp([string]$name, $defaultVal) {
    if ($null -eq $script:Cfg) { return $defaultVal }
    $prop = $script:Cfg.PSObject.Properties[$name]
    if ($null -eq $prop -or $null -eq $prop.Value) { return $defaultVal }
    return $prop.Value
}

function Set-CfgProp([string]$name, $val) {
    if ($null -eq $script:Cfg) { return }
    $prop = $script:Cfg.PSObject.Properties[$name]
    if ($null -eq $prop) { $script:Cfg | Add-Member -NotePropertyName $name -NotePropertyValue $val -Force }
    else { $script:Cfg.$name = $val }
    Save-Config
}

function Save-ConfigDebounced {
    try {
        if ($null -eq $script:CfgSaveTimer) {
            $t = New-Object System.Windows.Threading.DispatcherTimer
            $t.Interval = [TimeSpan]::FromMilliseconds(650)
            $t.Add_Tick({ try { $script:CfgSaveTimer.Stop(); Save-Config } catch {} })
            $script:CfgSaveTimer = $t
        }
        $script:CfgSaveTimer.Stop()
        $script:CfgSaveTimer.Start()
    } catch { Save-Config }
}

function Load-Config {
    foreach ($oldName in @("phonehub_config.json")) {
        $legacyCfg = Join-Path $global:BaseDir $oldName
        if (-not (Test-Path $script:ConfigFile) -and (Test-Path $legacyCfg)) {
            try { Copy-Item $legacyCfg $script:ConfigFile -Force } catch {}
            break
        }
    }

    $def = [PSCustomObject]@{
        ConfigVersion = 11
        Lang = "EN"; Theme = "Glass"; SeedHex = "#6750A4"; History = @()
        ScreenOff = $true; Borderless = $false; WinNotif = $true; PhoneNotif = $true; KillAdbOnExit = $true; CallMode = "Phone"
        Quality = "Auto"; UseH265 = $true
        DeskProfile = "1920x1080/120"; DeskBg = "Aurora"; DeskAura = $true; DeskBackdropImg = ""; DeskBarPos = "Bottom"
        DeskFreeform = $true; DeskTabletMode = $true; DeskShowStrip = $true; DeskFlex = $false; DeskKeepApps = $false; DeskIsolate = $false; DeskShowLyrics = $false
        PinnedApps = @(); DeskNote = ""; MusicAppPkg = ""; DefaultPort = 5555; AudioPlayMode = "Phone"; AudioViewMode = "Pro"; AudioLibOpen = $true; AudioLyricsOpen = $true; AudioShuffle = $false; AudioLibTab = "All"; MusicRootDir = ""; SyncCoverColor = $false; DacPlayerPath = ""; DacPlayerName = ""; ActivePlaylistName = "Favorites"; AudioPlaylists = @([PSCustomObject]@{ Name = "Favorites"; Tracks = @() }); SessionPlaylist = @(); QuietLog = $false
        ScrcpyCapsCache = $null
        Devices = [PSCustomObject]@{}
        WinPos = [PSCustomObject]@{
            AudioPro     = [PSCustomObject]@{ X = -1; Y = -1 }
            AudioCapsule = [PSCustomObject]@{ X = -1; Y = -1 }
            AudioCover   = [PSCustomObject]@{ X = -1; Y = -1 }
            Sync         = [PSCustomObject]@{ X = -1; Y = -1 }
            Mirror       = [PSCustomObject]@{ X = -1; Y = -1 }
        }
    }
    $migrated = $false
    if (Test-Path $script:ConfigFile) {
        try {
            $j = Get-Content $script:ConfigFile -Raw -Encoding UTF8 | ConvertFrom-Json
            $oldVer = if ($null -ne $j.PSObject.Properties['ConfigVersion']) { [int]$j.ConfigVersion } else { 1 }
            if ($j.Lang  -in @("FA","EN"))          { $def.Lang  = $j.Lang }
            if ($j.Theme -in @("Glass","Material")) { $def.Theme = $j.Theme }
            if ($j.SeedHex -match '^#?[0-9A-Fa-f]{6}$') { $def.SeedHex = "#" + $j.SeedHex.Replace("#","") }
            if ($j.History) { $def.History = @($j.History | Where-Object { $_ -match '^\d{1,3}(?:\.\d{1,3}){3}(?::\d{1,5})?$' } | Select-Object -First 3) }
            if ($null -ne $j.ScreenOff)      { $def.ScreenOff      = [bool]$j.ScreenOff }
            if ($null -ne $j.Borderless)     { $def.Borderless     = [bool]$j.Borderless }
            if ($null -ne $j.WinNotif)       { $def.WinNotif       = [bool]$j.WinNotif }
            if ($null -ne $j.PhoneNotif)     { $def.PhoneNotif     = [bool]$j.PhoneNotif }
            if ($null -ne $j.KillAdbOnExit)  { $def.KillAdbOnExit  = [bool]$j.KillAdbOnExit }
            if ($j.CallMode -in @("Phone","PC")) { $def.CallMode = $j.CallMode }
            if ($j.Quality  -in @("Auto","Low","Balanced","High")) { $def.Quality = $j.Quality }
            if ($null -ne $j.UseH265)        { $def.UseH265        = [bool]$j.UseH265 }
            if ($j.DeskProfile -match '^\d+x\d+/\d+$') { $def.DeskProfile = if ($j.DeskProfile -in @("1920x1080/112","1920x1080/136","1920x1080/140")) { "1920x1080/120" } else { $j.DeskProfile } }
            if ($j.DeskBg -in @("Auto","Aurora","Nebula","Obsidian","Prism","Sunset","Tonal")) { $def.DeskBg = $j.DeskBg }
            if ($null -ne $j.DeskAura)       { $def.DeskAura       = [bool]$j.DeskAura }
            if ($null -ne $j.DeskBackdropImg){ $def.DeskBackdropImg = [string]$j.DeskBackdropImg }
            if ($j.DeskBarPos -in @("Bottom","Top")) { $def.DeskBarPos = $j.DeskBarPos }
            if ($null -ne $j.DeskFreeform)   { $def.DeskFreeform   = [bool]$j.DeskFreeform }
            if ($null -ne $j.DeskTabletMode) { $def.DeskTabletMode = [bool]$j.DeskTabletMode }
            if ($null -ne $j.DeskShowStrip)  { $def.DeskShowStrip  = [bool]$j.DeskShowStrip }
            if ($null -ne $j.DeskFlex)       { $def.DeskFlex       = [bool]$j.DeskFlex }
            if ($null -ne $j.DeskKeepApps)   { $def.DeskKeepApps   = [bool]$j.DeskKeepApps }
            if ($null -ne $j.DeskIsolate)    { $def.DeskIsolate    = [bool]$j.DeskIsolate }
            if ($null -ne $j.DeskShowLyrics) { $def.DeskShowLyrics = [bool]$j.DeskShowLyrics }
            if ($null -ne $j.PinnedApps)     { $def.PinnedApps     = @($j.PinnedApps | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -Unique) }
            if ($null -ne $j.DeskNote)       { $def.DeskNote       = [string]$j.DeskNote }
            if ($null -ne $j.MusicAppPkg)    { $def.MusicAppPkg    = [string]$j.MusicAppPkg }
            if ($j.AudioPlayMode -in @("Phone","LocalCache")) { $def.AudioPlayMode = $j.AudioPlayMode }
            if ($j.AudioViewMode -in @("Capsule","Cover","Pro")) { $def.AudioViewMode = $j.AudioViewMode }
            if ($null -ne $j.DacPlayerPath)  { $def.DacPlayerPath  = [string]$j.DacPlayerPath }
            if ($null -ne $j.DacPlayerName)  { $def.DacPlayerName  = [string]$j.DacPlayerName }
            if ($null -ne $j.AudioLyricsOpen){ $def.AudioLyricsOpen = [bool]$j.AudioLyricsOpen }
            if ($null -ne $j.AudioShuffle)   { $def.AudioShuffle    = [bool]$j.AudioShuffle }
            if ($j.AudioLibTab -in @("All","Folders","Playlist")) { $def.AudioLibTab = $j.AudioLibTab }
            if ($null -ne $j.MusicRootDir)   { $def.MusicRootDir    = [string]$j.MusicRootDir }
            if ($null -ne $j.AudioLibOpen)   { $def.AudioLibOpen    = [bool]$j.AudioLibOpen }
            if ($null -ne $j.SyncCoverColor) { $def.SyncCoverColor  = [bool]$j.SyncCoverColor }
            if (-not [string]::IsNullOrWhiteSpace($j.ActivePlaylistName)) { $def.ActivePlaylistName = [string]$j.ActivePlaylistName }
            if ($null -ne $j.AudioPlaylists) {
                $pls = @($j.AudioPlaylists | Where-Object { $_ -and -not [string]::IsNullOrWhiteSpace($_.Name) } | ForEach-Object {
                    [PSCustomObject]@{ Name = [string]$_.Name; Tracks = @($_.Tracks | Where-Object { $_ -and $_.Path } | Select-Object -First 200) }
                })
                if ($pls.Count -gt 0) { $def.AudioPlaylists = $pls }
            }
            if ($null -ne $j.QuietLog)       { $def.QuietLog       = [bool]$j.QuietLog }
            if ($null -ne $j.DefaultPort -and [int]$j.DefaultPort -ge 1024 -and [int]$j.DefaultPort -le 65535) { $def.DefaultPort = [int]$j.DefaultPort }
            if ($null -ne $j.SessionPlaylist){ $def.SessionPlaylist = @($j.SessionPlaylist | Where-Object { $_ -and $_.Path } | Select-Object -First 40) }
            if ($null -ne $j.ScrcpyCapsCache){ $def.ScrcpyCapsCache = $j.ScrcpyCapsCache }
            if ($null -ne $j.Devices)        { $def.Devices         = $j.Devices }
            if ($null -ne $j.WinPos) {
                foreach ($k in @("AudioPro","AudioCapsule","AudioCover","Sync","Mirror")) {
                    $p = $j.WinPos.$k
                    if ($null -ne $p -and $null -ne $p.X -and $null -ne $p.Y) {
                        $def.WinPos.$k.X = [int]$p.X
                        $def.WinPos.$k.Y = [int]$p.Y
                    }
                }
                if ($def.WinPos.AudioPro.X -lt 0 -and $j.WinPos.Audio -and $j.WinPos.Audio.X -ge 0) {
                    $def.WinPos.AudioPro.X = [int]$j.WinPos.Audio.X; $def.WinPos.AudioPro.Y = [int]$j.WinPos.Audio.Y
                }
                if ($def.WinPos.AudioCover.X -lt 0 -and $j.WinPos.AudioCompact -and $j.WinPos.AudioCompact.X -ge 0) {
                    $def.WinPos.AudioCover.X = [int]$j.WinPos.AudioCompact.X; $def.WinPos.AudioCover.Y = [int]$j.WinPos.AudioCompact.Y
                }
            }
            # مهاجرت زنجیره‌ای Schema
            if ($oldVer -lt 2) {
                if (-not $j.DeskScaleV23 -and $def.DeskProfile -in @("1920x1080/240","1920x1080/200","1600x900/200")) {
                    $def.DeskProfile = "1920x1080/120"
                }
                $migrated = $true
            }
            if ($oldVer -lt 3) {
                $def.ConfigVersion = 11
                $migrated = $true
            }
        } catch {}
    }
    if ($migrated) { try { ($def | ConvertTo-Json -Depth 6) | Set-Content $script:ConfigFile -Encoding UTF8 } catch {} }
    return $def
}

function Save-Config {
    try {
        $json = $script:Cfg | ConvertTo-Json -Depth 6
        $tmp  = "$($script:ConfigFile).tmp"
        [IO.File]::WriteAllText($tmp, $json, [Text.Encoding]::UTF8)
        if (Test-Path $script:ConfigFile) {
            try { [IO.File]::Replace($tmp, $script:ConfigFile, $null) } catch { Copy-Item $tmp $script:ConfigFile -Force; Remove-Item $tmp -Force -ErrorAction SilentlyContinue }
        } else {
            Move-Item $tmp $script:ConfigFile -Force
        }
    } catch {}
}

function Get-SavedWinPos([string]$key, [double]$winW, [double]$winH, [double]$defX, [double]$defY) {
    $wa = [System.Windows.SystemParameters]::WorkArea
    $x = $defX; $y = $defY
    try {
        $p = $script:Cfg.WinPos.$key
        if ($null -ne $p -and [int]$p.X -ge 0 -and [int]$p.Y -ge 0) {
            $x = [double]$p.X; $y = [double]$p.Y
        }
    } catch {}
    $maxX = [Math]::Max($wa.Left + 8, $wa.Right  - [Math]::Max(80, $winW) - 6)
    $maxY = [Math]::Max($wa.Top  + 8, $wa.Bottom - [Math]::Max(60, $winH) - 6)
    $x = [Math]::Max($wa.Left + 4, [Math]::Min($maxX, $x))
    $y = [Math]::Max($wa.Top  + 4, [Math]::Min($maxY, $y))
    return @{ X = $x; Y = $y }
}

function Save-WinPos([string]$key, [double]$x, [double]$y) {
    try {
        if ([double]::IsNaN($x) -or [double]::IsNaN($y) -or $x -lt -20 -or $y -lt -20) { return }
        $script:Cfg.WinPos.$key.X = [int][Math]::Max(0, [Math]::Round($x))
        $script:Cfg.WinPos.$key.Y = [int][Math]::Max(0, [Math]::Round($y))
        Save-ConfigDebounced
    } catch {}
}

# === مدیریت پروفایل اختصاصی هر گوشی (Multi-Device Profiles) ===
function Save-DeviceProfile([string]$addr, [string]$modelName = "") {
    if ([string]::IsNullOrWhiteSpace($addr) -or $null -eq $script:Cfg) { return }
    try {
        if ($null -eq $script:Cfg.Devices) { $script:Cfg | Add-Member -NotePropertyName "Devices" -NotePropertyValue ([PSCustomObject]@{}) -Force }
        $existing = $script:Cfg.Devices.PSObject.Properties[$addr]
        $mdl = if (-not [string]::IsNullOrWhiteSpace($modelName) -and $modelName -ne "Android Device") { $modelName }
               elseif ($existing -and $existing.Value -and $existing.Value.Model) { [string]$existing.Value.Model }
               else { "Phone" }
        $prof = [PSCustomObject]@{
            Model       = $mdl
            SeedHex     = $script:Cfg.SeedHex
            Quality     = $script:Cfg.Quality
            DeskProfile = $script:Cfg.DeskProfile
            DeskBg      = $script:Cfg.DeskBg
            ScreenOff   = [bool]$script:Cfg.ScreenOff
            CallMode    = $script:Cfg.CallMode
            LastUsed    = (Get-Date).ToString("yyyy-MM-dd HH:mm")
        }
        $script:Cfg.Devices | Add-Member -NotePropertyName $addr -NotePropertyValue $prof -Force
        Save-Config
    } catch {}
}

function Apply-DeviceProfile([string]$addr) {
    if ([string]::IsNullOrWhiteSpace($addr) -or $null -eq $script:Cfg -or $null -eq $script:Cfg.Devices) { return $false }
    try {
        $prop = $script:Cfg.Devices.PSObject.Properties[$addr]
        if ($null -eq $prop -or $null -eq $prop.Value) { return $false }
        $p = $prop.Value
        if ($p.Quality -in @("Auto","Low","Balanced","High")) { $script:Cfg.Quality = $p.Quality }
        if ($p.DeskProfile -match '^\d+x\d+/\d+$')          { $script:Cfg.DeskProfile = $p.DeskProfile }
        if ($p.DeskBg -in @("Auto","Aurora","Nebula","Obsidian","Prism","Sunset","Tonal")) { $script:Cfg.DeskBg = $p.DeskBg }
        if ($null -ne $p.ScreenOff)                            { $script:Cfg.ScreenOff = [bool]$p.ScreenOff }
        if ($p.CallMode -in @("Phone","PC"))                   { $script:Cfg.CallMode = $p.CallMode }
        return $true
    } catch { return $false }
}

function Get-DeviceChipLabel([string]$addr) {
    try {
        if ($script:Cfg -and $script:Cfg.Devices) {
            $prop = $script:Cfg.Devices.PSObject.Properties[$addr]
            if ($prop -and $prop.Value -and $prop.Value.Model -and $prop.Value.Model -ne "Phone") {
                return "$($prop.Value.Model) • $addr"
            }
        }
    } catch {}
    return $addr
}
#--- [/SUB-02.2] ---

#--- [SUB-02.3: HARMONIC THEME TOKEN ENGINE (FROSTY GLASS + MATERIAL 3)] ---
function Set-HexAlpha([string]$hex, [string]$alphaHex) {
    $clean = $hex.Replace("#", "").Trim()
    if ($clean.Length -eq 8) { $clean = $clean.Substring(2) }
    if ($clean.Length -ne 6) { $clean = "6750A4" }
    return "#$($alphaHex.ToUpper())$($clean.ToUpper())"
}

function Get-ThemeTokens([string]$overrideSeedHex = "") {
    $seed = if ($overrideSeedHex -match '^#?[0-9A-Fa-f]{6}$') { "#" + $overrideSeedHex.Replace("#","") } elseif ($script:Cfg -and $script:Cfg.SeedHex) { $script:Cfg.SeedHex } else { "#6750A4" }
    $hsl  = [SyncFrameNative]::HexToHsl($seed)
    $h = $hsl[0]
    $s = [Math]::Max(0.38, [Math]::Min(0.84, $hsl[1]))

    if ($script:Cfg.Theme -eq "Material") {
        $hSec  = ($h + 24) % 360
        $hTert = ($h + 64) % 360
        $hQuad = ($h + 152) % 360

        $surf       = [SyncFrameNative]::HslToHex($h, 0.14, 0.085)
        $surfLow    = [SyncFrameNative]::HslToHex($h, 0.15, 0.115)
        $surfCont   = [SyncFrameNative]::HslToHex($h, 0.16, 0.140)
        $surfHigh   = [SyncFrameNative]::HslToHex($h, 0.17, 0.185)
        $surfHigh2  = [SyncFrameNative]::HslToHex($h, 0.17, 0.245)
        $outline    = [SyncFrameNative]::HslToHex($h, 0.14, 0.285)
        $primary    = [SyncFrameNative]::HslToHex($h, $s,   0.82)
        $onPrimary  = [SyncFrameNative]::HslToHex($h, $s,   0.18)
        $primCont   = [SyncFrameNative]::HslToHex($h, $s * 0.78, 0.30)
        $onPrimCont = [SyncFrameNative]::HslToHex($h, $s,   0.94)
        $secCont    = [SyncFrameNative]::HslToHex($hSec,  0.28, 0.27)
        $onSecCont  = [SyncFrameNative]::HslToHex($hSec,  0.40, 0.92)
        $tertCont   = [SyncFrameNative]::HslToHex($hTert, 0.36, 0.28)
        $onTertCont = [SyncFrameNative]::HslToHex($hTert, 0.52, 0.92)
        $quadCont   = [SyncFrameNative]::HslToHex($hQuad, 0.34, 0.26)
        $onQuadCont = [SyncFrameNative]::HslToHex($hQuad, 0.48, 0.92)

        return @{
            IsGlass       = $false
            WinBg         = $surf;       WinBg2        = $surfLow
            WinBorder     = $outline;    WinBorder2    = (Set-HexAlpha $primary "48")
            DockBg        = $surfHigh;   DockBorder    = $outline
            DockRadius    = 20;          CardRadius    = 26;        BtnRadius = 16
            SheenVis      = "Collapsed"
            SurfaceLow    = $surfLow;    SurfaceCont   = $surfCont
            SurfaceHigh   = $surfHigh;   SurfaceHigh2  = $surfHigh2
            OnSurface     = "#FFEAE6F2"; OnSurfaceVar  = "#FFC8C2D4"
            Primary       = $primary;    OnPrimary     = $onPrimary
            PrimaryCont   = $primCont;   OnPrimaryCont = $onPrimCont
            SecCont       = $secCont;    OnSecCont     = $onSecCont
            TertCont      = $tertCont;   OnTertCont    = $onTertCont
            ErrCont       = "#FF8C1D18"; OnErrCont     = "#FFF9DEDC"
            SliderTrack   = $outline;    SliderFill    = $primary
            Lyric1Color   = $onPrimCont; Lyric2Color   = "#FFC8C2D4"
            PinActive     = $primary
            Mode1Bg       = $primCont;   Mode1Fg = $onPrimCont; Mode1Brd = (Set-HexAlpha $primary "44")
            Mode2Bg       = $secCont;    Mode2Fg = $onSecCont;  Mode2Brd = (Set-HexAlpha $onSecCont "2E")
            Mode3Bg       = $tertCont;   Mode3Fg = $onTertCont; Mode3Brd = (Set-HexAlpha $onTertCont "2E")
            Mode4Bg       = $quadCont;   Mode4Fg = $onQuadCont; Mode4Brd = (Set-HexAlpha $onQuadCont "2E")
            BoxCallBg     = $surfCont;   BoxCallBrd  = $outline
            BoxPhoneBg    = $surfCont;   BoxPhoneBrd = $outline
            BoxPCBg       = $surfCont;   BoxPCBrd    = $outline
            ListBg        = $surfLow
            AccentGlow    = (Set-HexAlpha $primary "40")
            GlassRimTop   = (Set-HexAlpha $primary "35")
            GlassRimBot   = $outline
            CardScrim     = $surfCont
        }
    }

    # Frosty Glass: شفافیت واقعی (آلفای کم) + هارمونی کامل رنگی برگرفته از SeedHex / رنگ گوشی / ویندوز
    $h2 = ($h + 26) % 360
    $h3 = ($h + 334) % 360
    $h4 = ($h + 56) % 360

    $gBg1      = Set-HexAlpha ([SyncFrameNative]::HslToHex($h,  0.26, 0.14)) "44"
    $gBg2      = Set-HexAlpha ([SyncFrameNative]::HslToHex($h2, 0.28, 0.10)) "54"
    $gDock     = Set-HexAlpha ([SyncFrameNative]::HslToHex($h,  0.24, 0.13)) "4E"
    $gRimBot   = Set-HexAlpha ([SyncFrameNative]::HslToHex($h,  0.62, 0.78)) "72"
    $gPrimary  = Set-HexAlpha ([SyncFrameNative]::HslToHex($h,  [Math]::Max(0.50, $s), 0.78)) "E8"
    $gOnPrim   = [SyncFrameNative]::HslToHex($h, 0.55, 0.12)
    $gPrimCont = Set-HexAlpha ([SyncFrameNative]::HslToHex($h,  0.62, 0.46)) "64"
    $gSecCont  = Set-HexAlpha ([SyncFrameNative]::HslToHex($h2, 0.42, 0.50)) "38"
    $gTertCont = Set-HexAlpha ([SyncFrameNative]::HslToHex($h4, 0.48, 0.52)) "38"

    $m1Bg  = Set-HexAlpha ([SyncFrameNative]::HslToHex($h,  0.62, 0.45)) "54"
    $m1Brd = Set-HexAlpha ([SyncFrameNative]::HslToHex($h,  0.72, 0.80)) "78"
    $m2Bg  = Set-HexAlpha ([SyncFrameNative]::HslToHex($h2, 0.56, 0.43)) "52"
    $m2Brd = Set-HexAlpha ([SyncFrameNative]::HslToHex($h2, 0.68, 0.80)) "72"
    $m3Bg  = Set-HexAlpha ([SyncFrameNative]::HslToHex($h3, 0.56, 0.44)) "52"
    $m3Brd = Set-HexAlpha ([SyncFrameNative]::HslToHex($h3, 0.68, 0.80)) "72"
    $m4Bg  = Set-HexAlpha ([SyncFrameNative]::HslToHex($h4, 0.54, 0.43)) "52"
    $m4Brd = Set-HexAlpha ([SyncFrameNative]::HslToHex($h4, 0.66, 0.80)) "72"

    return @{
        IsGlass       = $true
        WinBg         = $gBg1;        WinBg2        = $gBg2
        WinBorder     = "#B8FFFFFF";  WinBorder2    = $gRimBot
        DockBg        = $gDock;       DockBorder    = "#9EFFFFFF"
        DockRadius    = 20;           CardRadius    = 26;        BtnRadius = 16
        SheenVis      = "Visible"
        SurfaceLow    = "#36080C14";  SurfaceCont   = "#1CFFFFFF"
        SurfaceHigh   = "#2AFFFFFF";  SurfaceHigh2  = "#42FFFFFF"
        OnSurface     = "#FFFFFFFF";  OnSurfaceVar  = "#E6F1F5F9"
        Primary       = $gPrimary;    OnPrimary     = $gOnPrim
        PrimaryCont   = $gPrimCont;   OnPrimaryCont = "#FFFFFFFF"
        SecCont       = $gSecCont;    OnSecCont     = "#FFFFFFFF"
        TertCont      = $gTertCont;   OnTertCont    = "#FFFFFFFF"
        ErrCont       = "#58EF4444";  OnErrCont     = "#FFFEE2E2"
        SliderTrack   = "#40FFFFFF";  SliderFill    = "#F2FFFFFF"
        Lyric1Color   = "#FFFFFFFF";  Lyric2Color   = (Set-HexAlpha ([SyncFrameNative]::HslToHex($h, 0.65, 0.86)) "F0")
        PinActive     = $gPrimary
        Mode1Bg       = $m1Bg;        Mode1Fg = "#FFFFFFFF"; Mode1Brd = $m1Brd
        Mode2Bg       = $m2Bg;        Mode2Fg = "#FFFFFFFF"; Mode2Brd = $m2Brd
        Mode3Bg       = $m3Bg;        Mode3Fg = "#FFFFFFFF"; Mode3Brd = $m3Brd
        Mode4Bg       = $m4Bg;        Mode4Fg = "#FFFFFFFF"; Mode4Brd = $m4Brd
        BoxCallBg     = "#1EFFFFFF";  BoxCallBrd  = "#55FFFFFF"
        BoxPhoneBg    = (Set-HexAlpha ([SyncFrameNative]::HslToHex($h,  0.50, 0.50)) "26"); BoxPhoneBrd = (Set-HexAlpha ([SyncFrameNative]::HslToHex($h,  0.65, 0.80)) "62")
        BoxPCBg       = (Set-HexAlpha ([SyncFrameNative]::HslToHex($h2, 0.50, 0.50)) "26"); BoxPCBrd    = (Set-HexAlpha ([SyncFrameNative]::HslToHex($h2, 0.65, 0.80)) "62")
        ListBg        = "#30070B12"
        AccentGlow    = (Set-HexAlpha ([SyncFrameNative]::HslToHex($h, 0.72, 0.72)) "58")
        GlassRimTop   = "#C4FFFFFF"
        GlassRimBot   = $gRimBot
        CardScrim     = "#1CFFFFFF"
    }
}
#--- [/SUB-02.3] ---
#=== [/PART-02] ===

#=== [PART-03: ADB ENGINE, RUNSPACE POOL, CRASH-SAFE RESTORE, MEDIA & CALLS] ===
#--- [SUB-03.1: ADB RUNNERS, RUNSPACE POOL, CRASH-SAFE SETTINGS LEDGER & ASYNC WATCHDOG] ---
function Invoke-AdbAsync([string]$adbArgs) {
    $p = $null
    try {
        $psi = New-HiddenPsi $script:AdbPath $adbArgs
        $p = [System.Diagnostics.Process]::Start($psi)
    } catch {} finally {
        if ($p) { try { $p.Dispose() } catch {} }
    }
}

# اجرای ساختاریافته ADB با ثبت واقعی ExitCode، StandardError، TimedOut و DurationMs
function Invoke-AdbRaw([string]$adbArgs, [int]$timeoutMs = 3500, [bool]$logErrors = $true) {
    $p = $null
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $res = [PSCustomObject]@{ Success = $false; ExitCode = -1; Output = ""; Error = ""; TimedOut = $false; DurationMs = 0; Args = $adbArgs }
    if ($script:AdbStats) { $script:AdbStats.Total++ }
    try {
        $psi = New-HiddenPsi $script:AdbPath $adbArgs $true $true
        $p = [System.Diagnostics.Process]::Start($psi)
        if ($null -eq $p) { $res.Error = "Process failed to start"; return $res }

        $outTask = $p.StandardOutput.ReadToEndAsync()
        $errTask = $p.StandardError.ReadToEndAsync()
        if ($p.WaitForExit($timeoutMs)) {
            $outTask.Wait(450) | Out-Null
            $errTask.Wait(350) | Out-Null
            if ($outTask.IsCompleted -and -not $outTask.IsFaulted) { $res.Output = $outTask.Result }
            if ($errTask.IsCompleted -and -not $errTask.IsFaulted) { $res.Error  = $errTask.Result.Trim() }
            $res.ExitCode = $p.ExitCode
            $res.Success  = ($p.ExitCode -eq 0)
        } else {
            $res.TimedOut = $true
            $res.Error    = "Timed out after ${timeoutMs}ms"
            try { if (-not $p.HasExited) { $p.Kill() } } catch {}
            try { $p.WaitForExit(300) | Out-Null } catch {}
            if ($script:AdbStats) { $script:AdbStats.Timeouts++ }
        }
    } catch {
        $res.Error = $_.Exception.Message
    } finally {
        $sw.Stop()
        $res.DurationMs = [int]$sw.ElapsedMilliseconds
        if ($p) { try { $p.Dispose() } catch {} }
    }

    $script:LastAdbResult = $res
    if (-not $res.Success -and $script:AdbStats) {
        $script:AdbStats.Failed++
        $errLine = if ($res.Error) { (($res.Error -split "`r?`n") | Select-Object -First 1).Trim() } else { "exit=$($res.ExitCode)" }
        if ($errLine.Length -gt 140) { $errLine = $errLine.Substring(0, 140) + "..." }
        $script:AdbStats.LastErr   = "$errLine ($($res.DurationMs)ms)"
        $script:AdbStats.LastErrAt = [DateTime]::Now
        if ($logErrors -and (-not ($script:Cfg -and $script:Cfg.QuietLog)) -and ($res.TimedOut -or ($errLine -notmatch 'not found|No such file'))) {
            $now = [DateTime]::Now
            if (($now - $script:AdbStats.LastLogAt).TotalSeconds -ge 3.0) {
                $script:AdbStats.LastLogAt = $now
                $safeArg = if ($adbArgs.Length -gt 90) { $adbArgs.Substring(0, 90) + "..." } else { $adbArgs }
                Write-PhoneHubLog "WARN" "ADB" "Failed (code=$($res.ExitCode), timeout=$($res.TimedOut), $($res.DurationMs)ms): $errLine" (Mask-SensitiveText $safeArg)
            }
        }
    }
    return $res
}

function Invoke-AdbSync([string]$adbArgs, [int]$timeoutMs = 3500) {
    return (Invoke-AdbRaw $adbArgs $timeoutMs $true).Output
}

function Invoke-AdbBytes([string]$adbArgs, [int]$timeoutMs = 4500) {
    $p = $null; $ms = $null
    try {
        $psi = New-HiddenPsi $script:AdbPath $adbArgs $false $false
        $psi.RedirectStandardOutput = $true
        $p = [System.Diagnostics.Process]::Start($psi)
        if ($null -eq $p) { return $null }
        $ms = New-Object System.IO.MemoryStream
        $copyTask = $p.StandardOutput.BaseStream.CopyToAsync($ms)
        if ($p.WaitForExit($timeoutMs)) {
            $copyTask.Wait(500) | Out-Null
            return $ms.ToArray()
        } else {
            try { if (-not $p.HasExited) { $p.Kill() } } catch {}
            try { $p.WaitForExit(300) | Out-Null } catch {}
            return $null
        }
    } catch { return $null } finally {
        if ($ms) { try { $ms.Dispose() } catch {} }
        if ($p)  { try { $p.Dispose()  } catch {} }
    }
}

function Invoke-AdbShellScript([string]$tgt, [string]$shScript, [int]$timeoutMs = 2500) {
    if ([string]::IsNullOrWhiteSpace($tgt) -or [string]::IsNullOrWhiteSpace($shScript)) { return "" }
    $unixSh = $shScript -replace "`r`n", "`n"
    $b64    = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($unixSh))
    return (Invoke-AdbSync "-s $tgt shell `"S=`$(command -v sh 2>/dev/null || command -v mksh 2>/dev/null || echo /system/bin/sh); echo $b64 | base64 -d | `"`$S`"`"" $timeoutMs)
}

function Ensure-BgPool {
    try {
        if ($null -eq $script:BgPool -or $script:BgPool.RunspacePoolStateInfo.State -ne 'Opened') {
            $script:BgPool = [RunspaceFactory]::CreateRunspacePool(1, 4)
            $script:BgPool.Open()
        }
    } catch {}
    return $script:BgPool
}

function Close-BgPool {
    if ($script:BgPool) {
        try { $script:BgPool.Close() } catch {}
        try { $script:BgPool.Dispose() } catch {}
        $script:BgPool = $null
    }
}

function Start-BgAdbShell([string]$tgt, [string]$shScript, [int]$timeoutMs = 3000) {
    if ([string]::IsNullOrWhiteSpace($tgt) -or [string]::IsNullOrWhiteSpace($shScript)) { return $null }
    try {
        $pool   = Ensure-BgPool
        $unixSh = $shScript -replace "`r`n", "`n"
        $b64    = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($unixSh))
        $ps     = [powershell]::Create()
        if ($pool) { $ps.RunspacePool = $pool }
        [void]$ps.AddScript({
            param($adbExe, $target, $payloadB64, $tMs)
            $p = $null
            try {
                $psi = New-Object System.Diagnostics.ProcessStartInfo
                $psi.FileName = $adbExe
                $psi.Arguments = "-s $target shell `"S=`$(command -v sh 2>/dev/null || command -v mksh 2>/dev/null || echo /system/bin/sh); echo $payloadB64 | base64 -d | `"`$S`"`""
                $psi.UseShellExecute = $false; $psi.CreateNoWindow = $true; $psi.WindowStyle = [System.Diagnostics.ProcessWindowStyle]::Hidden
                $psi.RedirectStandardOutput = $true; $psi.StandardOutputEncoding = [Text.Encoding]::UTF8
                $p = [System.Diagnostics.Process]::Start($psi)
                if ($null -eq $p) { return "" }
                $rt = $p.StandardOutput.ReadToEndAsync()
                if ($p.WaitForExit($tMs)) {
                    $rt.Wait(450) | Out-Null
                    if ($rt.IsCompleted -and -not $rt.IsFaulted) { return $rt.Result }
                    return ""
                } else {
                    try { if (-not $p.HasExited) { $p.Kill() } } catch {}
                    try { $p.WaitForExit(300) | Out-Null } catch {}
                    return ""
                }
            } catch { return "" } finally {
                if ($p) { try { $p.Dispose() } catch {} }
            }
        }).AddArgument($script:AdbPath).AddArgument($tgt).AddArgument($b64).AddArgument($timeoutMs)
        $ar = $ps.BeginInvoke()
        return @{ PS = $ps; AR = $ar; Started = [DateTime]::Now }
    } catch { return $null }
}

function Try-CollectBgAdb($job) {
    if ($null -eq $job) { return @{ Done = $false; Output = "" } }
    if (-not $job.AR.IsCompleted) { return @{ Done = $false; Output = "" } }
    $out = ""
    try {
        $res = $job.PS.EndInvoke($job.AR)
        if ($res -and $res.Count -gt 0) { $out = [string]($res -join "`n") }
    } catch {} finally {
        try { $job.PS.Dispose() } catch {}
    }
    return @{ Done = $true; Output = $out }
}

# اجرای غیرمسدودکننده و قابل‌لغو (Cancellable) دستورات ADB (مثل pull/push/rm) روی RunspacePool
function Start-BgAdbCmd([string]$adbArgs, [int]$timeoutMs = 120000) {
    if ([string]::IsNullOrWhiteSpace($adbArgs)) { return $null }
    try {
        $pool = Ensure-BgPool
        $sync = [hashtable]::Synchronized(@{ Proc = $null; Cancelled = $false })
        $ps   = [powershell]::Create()
        if ($pool) { $ps.RunspacePool = $pool }
        [void]$ps.AddScript({
            param($adbExe, $argStr, $tMs, $box)
            $p = $null
            $res = @{ Success = $false; Output = ""; Error = ""; Cancelled = $false }
            try {
                $psi = New-Object System.Diagnostics.ProcessStartInfo
                $psi.FileName = $adbExe; $psi.Arguments = $argStr
                $psi.UseShellExecute = $false; $psi.CreateNoWindow = $true
                $psi.WindowStyle = [System.Diagnostics.ProcessWindowStyle]::Hidden
                $psi.RedirectStandardOutput = $true; $psi.StandardOutputEncoding = [Text.Encoding]::UTF8
                $psi.RedirectStandardError  = $true; $psi.StandardErrorEncoding  = [Text.Encoding]::UTF8
                $p = [System.Diagnostics.Process]::Start($psi)
                $box.Proc = $p
                if ($null -eq $p) { $res.Error = "Failed to start adb"; return $res }
                $ot = $p.StandardOutput.ReadToEndAsync()
                $et = $p.StandardError.ReadToEndAsync()
                if ($p.WaitForExit($tMs)) {
                    $ot.Wait(450) | Out-Null; $et.Wait(350) | Out-Null
                    if ($ot.IsCompleted -and -not $ot.IsFaulted) { $res.Output = $ot.Result }
                    if ($et.IsCompleted -and -not $et.IsFaulted) { $res.Error  = $et.Result.Trim() }
                    $res.Cancelled = [bool]$box.Cancelled
                    $res.Success   = ($p.ExitCode -eq 0 -and -not $res.Cancelled)
                } else {
                    try { if (-not $p.HasExited) { $p.Kill() } } catch {}
                    $res.Error = "Timed out"
                }
            } catch {
                $res.Error = $_.Exception.Message
                $res.Cancelled = [bool]$box.Cancelled
            } finally {
                $box.Proc = $null
                if ($p) { try { $p.Dispose() } catch {} }
            }
            return $res
        }).AddArgument($script:AdbPath).AddArgument($adbArgs).AddArgument($timeoutMs).AddArgument($sync)
        $ar = $ps.BeginInvoke()
        return @{ PS = $ps; AR = $ar; Sync = $sync; Started = [DateTime]::Now }
    } catch { return $null }
}

function Try-CollectBgAdbCmd($job) {
    if ($null -eq $job) { return @{ Done = $false; Result = $null } }
    if (-not $job.AR.IsCompleted) { return @{ Done = $false; Result = $null } }
    $r = @{ Success = $false; Output = ""; Error = ""; Cancelled = $false }
    try {
        $out = $job.PS.EndInvoke($job.AR)
        if ($out -and $out.Count -gt 0 -and $out[0] -is [hashtable]) { $r = $out[0] }
    } catch {} finally {
        try { $job.PS.Dispose() } catch {}
    }
    return @{ Done = $true; Result = $r }
}

function Cancel-BgAdbCmd($job) {
    if ($null -eq $job) { return }
    try {
        if ($job.Sync) {
            $job.Sync.Cancelled = $true
            $p = $job.Sync.Proc
            if ($p -and -not $p.HasExited) { try { $p.Kill() } catch {} }
        }
    } catch {}
    try { $job.PS.Stop() } catch {}
    try { $job.PS.Dispose() } catch {}
}

# اسکریپت هوشمند Diff/Hash برای اعلان‌ها: ابتدا با cmd notification list + cksum (~40ms) بررسی می‌کند؛ فقط در صورت تغییر، dumpsys کامل می‌گیرد
function Build-DiffNotifShellScript([string]$prevSig = "") {
    $safeSig = if ($prevSig -match '^[0-9]+_[0-9]+$') { $prevSig } else { "" }
    return @"
dumpsys telephony.registry 2>/dev/null | grep -E 'mCallState=|mCallIncomingNumber=' | head -n 8
echo '___PH_NSIG___'
nl=`$(cmd notification list 2>/dev/null)
rc=`$?
if [ `$rc -eq 0 ]; then
  sig=`$(printf '%s' "`$nl" | cksum | awk '{print `$1"_" `$2}')
  echo "`$sig"
  echo '___PH_NF___'
  if [ "`$sig" = "$safeSig" ] && [ -n "$safeSig" ]; then
    echo '___PH_NF_SAME___'
  else
    dumpsys notification --noredact 2>/dev/null
  fi
else
  echo ''
  echo '___PH_NF___'
  dumpsys notification --noredact 2>/dev/null
fi
"@
}

function Stop-BgAdbJob($job) {
    if ($null -eq $job) { return }
    try { $job.PS.Stop() } catch {}
    try { $job.PS.Dispose() } catch {}
}

# === ماشین وضعیت مرکزی سشن (Session FSM) + Watchdog هوشمند scrcpy ===
function Set-SessionState([string]$newState, [string]$reason = "", [string]$mode = "") {
    try {
        if ($null -eq $script:Session) {
            $script:Session = @{ State = "Idle"; Mode = "None"; Since = [DateTime]::Now; LastError = ""; RecoveryCount = 0; History = (New-Object System.Collections.Generic.List[string]) }
        }
        $oldState = $script:Session.State
        if (-not [string]::IsNullOrWhiteSpace($mode)) { $script:Session.Mode = $mode }
        if ($newState -eq "Idle") { $script:Session.Mode = "None" }
        if ($oldState -eq $newState -and $newState -ne "Recovering") { $script:Session.Since = [DateTime]::Now; return }

        $script:Session.State = $newState
        $script:Session.Since = [DateTime]::Now
        if ($newState -eq "Recovering" -and -not [string]::IsNullOrWhiteSpace($reason)) { $script:Session.LastError = $reason }
        $ts   = Get-Date -Format "HH:mm:ss"
        $item = if ($reason) { "$ts $oldState->$newState ($reason)" } else { "$ts $oldState->$newState" }
        if ($script:Session.History.Count -ge 30) { $script:Session.History.RemoveAt(0) }
        $script:Session.History.Add($item)
        Write-PhoneHubLog "INFO" "SessionFSM" "$oldState -> $newState [Mode=$($script:Session.Mode)]" $reason

        if ($script:TrayIcon) {
            $trayTxt = if ($newState -eq "Idle") { "SyncFrame ($($script:AppVersion))" }
                       else { "SyncFrame $($script:AppVersion) - $($script:Session.Mode) [$newState]" }
            if ($trayTxt.Length -gt 62) { $trayTxt = $trayTxt.Substring(0, 62) }
            try { $script:TrayIcon.Text = $trayTxt } catch {}
        }
    } catch {}
}

function Get-ScrcpyStderrSnapshot {
    try {
        if ($null -eq $script:ScErrTask) { return $script:ScLastStderr }
        if (-not $script:ScErrTask.IsCompleted) { $script:ScErrTask.Wait(180) | Out-Null }
        if ($script:ScErrTask.IsCompleted -and -not $script:ScErrTask.IsFaulted) {
            $raw = [string]$script:ScErrTask.Result
            $lines = @($raw -split "`r?`n" | ForEach-Object { $_.Trim() } | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
            if ($lines.Count -gt 0) {
                $tail = ($lines | Select-Object -Last 2) -join " | "
                if ($tail.Length -gt 220) { $tail = $tail.Substring(0, 220) + "..." }
                $script:ScLastStderr = $tail
            }
        }
    } catch {}
    return $script:ScLastStderr
}

function Start-ScrcpyTracked([string]$primaryArgs, [string]$fallbackArgs = "", [string]$mode = "Mirror", [int]$probeMs = 450, [bool]$hideWindow = $false, [bool]$resetAttempts = $true, [string]$fallbackArgs2 = "") {
    Stop-ScrcpySafe
    $script:ScIntentionalStop = $false
    $script:ScLastStderr      = ""
    $script:ScLastExitCode    = 0
    if ($resetAttempts) { $script:ScRecoverAttempts = 0 }
    $script:ScLaunchMeta = @{ PrimaryArgs = $primaryArgs; FallbackArgs = $fallbackArgs; FallbackArgs2 = $fallbackArgs2; Mode = $mode; Hidden = $hideWindow }

    if ($script:Session.State -ne "Recovering") { Set-SessionState "Starting" "Launching scrcpy ($mode)" $mode }

    function _SpawnSc([string]$argStr) {
        $psi = New-HiddenPsi $script:ScrcpyPath $argStr $false $true
        $pr = [System.Diagnostics.Process]::Start($psi)
        $script:ScErrTask = if ($pr) { $pr.StandardError.ReadToEndAsync() } else { $null }
        return $pr
    }

    $activeArgs = $primaryArgs
    $script:ScProc = _SpawnSc $primaryArgs
    if ($probeMs -gt 0) { Start-Sleep -Milliseconds $probeMs }

    if ($null -eq $script:ScProc -or $script:ScProc.HasExited) {
        $ec = if ($script:ScProc) { try { $script:ScProc.ExitCode } catch { -1 } } else { -1 }
        $se = Get-ScrcpyStderrSnapshot
        if (-not [string]::IsNullOrWhiteSpace($fallbackArgs) -and $fallbackArgs -ne $primaryArgs) {
            Write-PhoneHubLog "WARN" "ScrcpyRunner" "$mode primary exited early (code=$ec) -> fallback" $se
            if ($script:ScProc) { try { $script:ScProc.Dispose() } catch {} }
            $script:ScLastStderr = ""
            $activeArgs = $fallbackArgs
            $script:ScProc = _SpawnSc $fallbackArgs
            if ($probeMs -gt 0) { Start-Sleep -Milliseconds $probeMs }
        }
    }

    if ($null -ne $script:ScProc -and -not $script:ScProc.HasExited) {
        $script:ScHasWindow = ($activeArgs -notmatch '--no-window')
        if ($hideWindow -and $script:ScHasWindow) {
            for ($i = 0; $i -lt 12; $i++) {
                if ($script:ScProc.HasExited) { break }
                try { $script:ScProc.Refresh() } catch {}
                if ($script:ScProc.MainWindowHandle -ne [IntPtr]::Zero) { [SyncFrameNative]::HideCompletely($script:ScProc.MainWindowHandle); break }
                Start-Sleep -Milliseconds 80
            }
        }
        Set-SessionState "Active" "scrcpy running ($mode)" $mode
        return $true
    }

    $ec = if ($script:ScProc) { try { $script:ScProc.ExitCode } catch { -1 } } else { -1 }
    $se = Get-ScrcpyStderrSnapshot
    $script:ScLastExitCode    = $ec
    $script:ScHasWindow       = $false
    $script:Session.LastError = "scrcpy failed to start ($mode, code=$ec): $se"
    Write-PhoneHubLog "ERR" "ScrcpyRunner" "Failed to start $mode (code=$ec)" $se
    return $false
}

function Test-ScrcpyWatchdog {
    if ($script:ScIntentionalStop -or $script:Session.State -in @("Disconnecting","Cleanup","Idle")) { return "Intentional" }
    if ($null -ne $script:ScProc -and -not $script:ScProc.HasExited) { return "Running" }

    $ec = if ($null -ne $script:ScProc) { try { $script:ScProc.ExitCode } catch { -1 } } else { -1 }
    $se = Get-ScrcpyStderrSnapshot
    $script:ScLastExitCode = $ec
    $meta = $script:ScLaunchMeta

    if ($ec -eq 0 -and $meta.Mode -in @("Mirror","Desktop")) {
        Set-SessionState "Disconnecting" "User closed scrcpy window"
        return "UserClosed"
    }

    $reason = if ($se) { "code=$ec | $se" } else { "code=$ec" }
    Write-PhoneHubLog "WARN" "Watchdog" "Unexpected scrcpy exit in $($meta.Mode): $reason"

    if ($script:ScRecoverAttempts -lt 2 -and -not [string]::IsNullOrWhiteSpace($meta.PrimaryArgs)) {
        $script:ScRecoverAttempts++
        $script:Session.RecoveryCount++
        Set-SessionState "Recovering" "scrcpy exited ($reason)"

        # Escalate to clean compatibility args on retries instead of repeating the exact same failing flags!
        $nextPrimary  = $meta.PrimaryArgs
        $nextFallback = $meta.FallbackArgs
        if ($script:ScRecoverAttempts -eq 1 -and -not [string]::IsNullOrWhiteSpace($meta.FallbackArgs)) {
            $nextPrimary  = $meta.FallbackArgs
            $nextFallback = $meta.FallbackArgs2
        } elseif ($script:ScRecoverAttempts -eq 2) {
            Start-Sleep -Milliseconds 650
            if (-not [string]::IsNullOrWhiteSpace($meta.FallbackArgs2)) {
                $nextPrimary  = $meta.FallbackArgs2
                $nextFallback = ""
            } elseif (-not [string]::IsNullOrWhiteSpace($meta.FallbackArgs)) {
                $nextPrimary  = $meta.FallbackArgs
                $nextFallback = ""
            }
        }

        $recMsg = if ($script:Cfg.Lang -eq "FA") { "در حال تلاش با حالت سازگار (H.264) برای $($meta.Mode)..." } else { "Retrying $($meta.Mode) in safe compatibility mode (H.264)..." }
        try { $script:TrayIcon.ShowBalloonTip(3000, "SyncFrame ($($meta.Mode))", $recMsg, [System.Windows.Forms.ToolTipIcon]::Warning) } catch {}

        Ensure-AdbConnected $script:Target $true | Out-Null
        $ok = Start-ScrcpyTracked $nextPrimary $nextFallback $meta.Mode 420 ([bool]$meta.Hidden) $false $meta.FallbackArgs2
        if ($ok) {
            Write-PhoneHubLog "INFO" "Watchdog" "Auto-recovery succeeded for $($meta.Mode) (attempt $($script:ScRecoverAttempts))"
            return "Recovered"
        }
    }

    Set-SessionState "Disconnecting" "Unrecoverable exit ($reason)"
    $hint = ""
    if ($se -match 'INJECT_EVENTS|SecurityException|security') {
        $hint = if ($script:Cfg.Lang -eq "FA") { " — در Developer Options گوشی گزینه USB debugging (Security settings) را روشن کنید." } else { " — Enable 'USB debugging (Security settings)' in Developer Options." }
    } elseif ($meta.Mode -eq "Desktop") {
        $hint = if ($script:Cfg.Lang -eq "FA") { " — رام این گوشی ممکن است نمایشگر مجازی (Virtual Display) را محدود کرده باشد؛ از حالت آینه (Mirror) استفاده کنید." } else { " — This ROM may restrict Virtual Displays; try Mirror mode or disable H.265." }
    }
    $failMsg = if ($script:Cfg.Lang -eq "FA") { "اجرای $($meta.Mode) ناموفق بود ($reason)$hint" } else { "$($meta.Mode) failed ($reason)$hint" }
    try { $script:TrayIcon.ShowBalloonTip(6500, "SyncFrame Error", $failMsg, [System.Windows.Forms.ToolTipIcon]::Error) } catch {}
    return "Failed"
}

function Stop-ScrcpySafe {
    $script:ScIntentionalStop = $true
    $hadWin = [bool]$script:ScHasWindow
    $script:ScHasWindow = $false
    if ($null -eq $script:ScProc) { $script:ScErrTask = $null; return }
    $proc = $script:ScProc
    $script:ScProc = $null
    try {
        if (-not $proc.HasExited) {
            $closedClean = $false
            if ($hadWin) {
                for ($w = 0; $w -lt 6; $w++) {
                    try { $proc.Refresh() } catch {}
                    if ($proc.HasExited -or $proc.MainWindowHandle -ne [IntPtr]::Zero) { break }
                    Start-Sleep -Milliseconds 50
                }
                $closedClean = $proc.HasExited
                if (-not $closedClean -and $proc.MainWindowHandle -ne [IntPtr]::Zero) {
                    try { if ($proc.CloseMainWindow()) { $closedClean = $proc.WaitForExit(1500) } } catch {}
                }
            }
            if (-not $closedClean -and -not $proc.HasExited) {
                try { $proc.Kill() } catch {}
                try { $proc.WaitForExit(600) | Out-Null } catch {}
            }
        }
    } catch {} finally {
        try { $proc.Dispose() } catch {}
        $script:ScErrTask = $null
    }
}

function Restore-PhoneScreenSync {
    try {
        if ([string]::IsNullOrWhiteSpace($script:Target)) { return }
        if ($script:DeviceCaps -and $script:DeviceCaps.Detected -and $script:DeviceCaps.HasDisplayPowerCmd) {
            Invoke-AdbSync "-s $($script:Target) shell `"cmd display power-reset 0 2>/dev/null || cmd display power-on 0 2>/dev/null`"" 1600 | Out-Null
        }
    } catch {}
}

function Disconnect-AndCleanupAdb {
    try {
        if (-not [string]::IsNullOrWhiteSpace($script:Target)) {
            Invoke-AdbSync "disconnect $($script:Target)" 1500 | Out-Null
        }
        if ($script:Cfg -and $script:Cfg.KillAdbOnExit) {
            Write-PhoneHubLog "INFO" "Shutdown" "Killing adb server (KillAdbOnExit=True)"
            Invoke-AdbRaw "kill-server" 4000 $false | Out-Null
        }
    } catch {} finally {
        Close-BgPool
    }
}

function Ensure-AdbConnected([string]$tgt, [bool]$force = $false) {
    if ([string]::IsNullOrWhiteSpace($tgt)) { return $false }
    if (-not $force -and $script:AdbVerifiedTarget -eq $tgt -and ([DateTime]::Now - $script:AdbVerifiedAt).TotalSeconds -lt 10.0) {
        return $true
    }
    # اگر سرویس adb از قبل بالا است ابتدا get-state سریع بزن؛ در استارت سرد مستقیم connect بزن تا ۲ ثانیه تایم‌اوت بی‌دلیل نگیریم!
    $adbRunning = $false
    try { $adbRunning = ([System.Diagnostics.Process]::GetProcessesByName("adb").Count -gt 0) } catch {}
    if ($adbRunning) {
        $st0 = (Invoke-AdbRaw "-s $tgt get-state" 1500 $false).Output.Trim()
        if ($st0 -eq "device") {
            $script:AdbVerifiedTarget = $tgt; $script:AdbVerifiedAt = [DateTime]::Now
            return $true
        }
    }
    for ($try = 0; $try -lt 2; $try++) {
        $connTimeout = if ($try -eq 0 -and -not $adbRunning) { 4500 } else { 3200 }
        $cr = Invoke-AdbRaw "connect $tgt" $connTimeout $false
        if ($cr.Success -and ($cr.Output -match 'connected to|already connected')) {
            $script:AdbVerifiedTarget = $tgt; $script:AdbVerifiedAt = [DateTime]::Now
            return $true
        }
        $st = (Invoke-AdbRaw "-s $tgt get-state" 1200 $false).Output.Trim()
        if ($st -eq "device") {
            $script:AdbVerifiedTarget = $tgt; $script:AdbVerifiedAt = [DateTime]::Now
            return $true
        }
        Start-Sleep -Milliseconds 250
    }
    return $false
}

# === پاکسازی کامل و ردپای صفر روی گوشی هنگام خروج یا قطع اتصال ===
function Remove-PhoneTempFiles {
    try {
        if ([string]::IsNullOrWhiteSpace($script:Target)) { return }
        if ($script:PushedClipTmp) {
            Invoke-AdbRaw "-s $($script:Target) shell `"rm -f /data/local/tmp/clip /data/local/tmp/clip.jar /data/local/tmp/pc_clip.txt 2>/dev/null`"" 1500 $false | Out-Null
            $script:PushedClipTmp = $false
        }
    } catch {}
}

# === ضبط صفحه با کیفیت اصلی بدون افت فریم (scrcpy --record با فرمت امن MKV) ===
function Stop-PhoneHubRecorder([bool]$openFolder = $false) {
    if ($null -eq $script:RecProc) { return "" }
    $p = $script:RecProc; $f = $script:RecFile
    $script:RecProc = $null; $script:RecStartedAt = [DateTime]::MinValue
    try {
        if (-not $p.HasExited) {
            if (-not [string]::IsNullOrWhiteSpace($script:Target)) {
                Invoke-AdbRaw "-s $($script:Target) shell `"pkill -INT -f 'scrcpy.*record' 2>/dev/null || true`"" 800 $false | Out-Null
                [void]$p.WaitForExit(1200)
            }
            if (-not $p.HasExited) {
                try { $p.Kill() } catch {}
                try { $p.WaitForExit(800) | Out-Null } catch {}
            }
        }
    } catch {} finally {
        try { $p.Dispose() } catch {}
    }
    if ($f -and (Test-Path $f)) {
        $mb = [Math]::Round((Get-Item $f).Length / 1MB, 1)
        Write-PhoneHubLog "INFO" "Recorder" "Saved recording ($($mb) MB): $([IO.Path]::GetFileName($f))"
        $msg = if ($script:Cfg.Lang -eq "FA") { "✓ ضبط ذخیره شد ($([IO.Path]::GetFileName($f)) — $mb MB)" } else { "✓ Recording saved ($([IO.Path]::GetFileName($f)) — $mb MB)" }
        try { $script:TrayIcon.ShowBalloonTip(4000, "SyncFrame Recorder", $msg, [System.Windows.Forms.ToolTipIcon]::Info) } catch {}
        if ($openFolder) { Start-Process explorer.exe "/select,`"$f`"" }
        return $f
    }
    return ""
}

function Toggle-PhoneHubRecorder([string]$mode = "Desktop") {
    if ($null -ne $script:RecProc -and -not $script:RecProc.HasExited) {
        Stop-PhoneHubRecorder $true | Out-Null
        return $false
    }
    if ([string]::IsNullOrWhiteSpace($script:Target)) { return $false }
    try {
        if (-not (Test-Path $script:RecDir)) { New-Item -ItemType Directory -Path $script:RecDir -Force | Out-Null }
        $fname = "SyncFrame_${mode}_" + (Get-Date -Format "yyyyMMdd_HHmmss") + ".mkv"
        $outP  = Join-Path $script:RecDir $fname
        $dispArg = ""
        if ($mode -eq "Desktop") {
            $did = Get-VirtualDisplayId
            if ($did -gt 0) { $dispArg = " --display-id=$did" }
        }
        $recArgs = "--tcpip=$($script:Target)$dispArg --no-window --no-playback --record=`"$outP`" --record-format=mkv --video-bit-rate=8M --max-fps=60"
        $psi = New-HiddenPsi $script:ScrcpyPath $recArgs
        $script:RecProc      = [System.Diagnostics.Process]::Start($psi)
        $script:RecFile      = $outP
        $script:RecStartedAt = [DateTime]::Now
        Write-PhoneHubLog "INFO" "Recorder" "Started recording ($mode): $fname"
        $msg = if ($script:Cfg.Lang -eq "FA") { "● ضبط صفحه شروع شد ($fname)" } else { "● Recording started ($fname)" }
        try { $script:TrayIcon.ShowBalloonTip(2500, "SyncFrame Recorder", $msg, [System.Windows.Forms.ToolTipIcon]::Info) } catch {}
        return $true
    } catch {
        Write-PhoneHubException "Recorder" $_ $false
        $script:RecProc = $null
        return $false
    }
}

function Invoke-ZeroFootprintPhoneCleanup([bool]$disconnectAdb = $false) {
    try {
        try { [SyncFrameVirtualDrag]::CancelAll() } catch {}
        try { Stop-LocalAudioPlayback } catch {}
        Stop-PhoneHubRecorder $false | Out-Null
        Stop-PhoneNotifWatchdog
        Stop-ScrcpySafe
        if ($script:ScreenTurnedOff) {
            Restore-PhoneScreenSync
            $script:ScreenTurnedOff = $false
        }
        if (-not $script:RemoteDisconnected) { Clear-PhoneStatusNotification }
        Remove-PhoneTempFiles
        if (-not [string]::IsNullOrWhiteSpace($script:Target)) { Invoke-AdbRaw "-s $($script:Target) shell `"pkill -INT -f com.genymobile.scrcpy.Server 2>/dev/null || true`"" 1200 $false | Out-Null }
        if ($disconnectAdb) { Disconnect-AndCleanupAdb }
    } catch {}
}

function Detect-ScrcpyCapabilities {
    if ($script:ScrcpyCaps.Checked) { return $script:ScrcpyCaps }
    try {
        $fi  = Get-Item $script:ScrcpyPath -ErrorAction SilentlyContinue
        $sig = if ($fi) { "$($fi.Length)_$($fi.LastWriteTimeUtc.Ticks)" } else { "" }
        if ($sig -and $script:Cfg -and $script:Cfg.ScrcpyCapsCache -and $script:Cfg.ScrcpyCapsCache.Sig -eq $sig -and $script:Cfg.ScrcpyCapsCache.CacheVer -eq 2) {
            $c = $script:Cfg.ScrcpyCapsCache
            foreach ($k in @("Version","HasUhid","HasNewDisplay","HasNoWindow","HasFlexDisplay","HasKeepActive","HasNoVdDestroy","HasNoVdSysDec","HasVdName","HasH265","HasKillAdb")) {
                if ($null -ne $c.PSObject.Properties[$k]) { $script:ScrcpyCaps.$k = $c.$k }
            }
            $script:ScrcpyCaps.Checked = $true
            return $script:ScrcpyCaps
        }
    } catch {}

    $p1 = $null; $p2 = $null
    try {
        $psi = New-Object System.Diagnostics.ProcessStartInfo
        $psi.FileName = $script:ScrcpyPath; $psi.Arguments = "--help"
        $psi.UseShellExecute = $false; $psi.CreateNoWindow = $true; $psi.WindowStyle = [System.Diagnostics.ProcessWindowStyle]::Hidden
        $psi.RedirectStandardOutput = $true; $psi.StandardOutputEncoding = [Text.Encoding]::UTF8
        $p1 = [System.Diagnostics.Process]::Start($psi); $t1 = $p1.StandardOutput.ReadToEndAsync()
        $help = ""
        if ($p1.WaitForExit(2200)) { $t1.Wait(400) | Out-Null; if ($t1.IsCompleted -and -not $t1.IsFaulted) { $help = $t1.Result } } else { try { $p1.Kill() } catch {} }

        $psi.Arguments = "--version"
        $p2 = [System.Diagnostics.Process]::Start($psi); $t2 = $p2.StandardOutput.ReadToEndAsync()
        $verRaw = ""
        if ($p2.WaitForExit(1500)) { $t2.Wait(300) | Out-Null; if ($t2.IsCompleted -and -not $t2.IsFaulted) { $verRaw = $t2.Result } } else { try { $p2.Kill() } catch {} }

        $verStr = if ($verRaw -match 'scrcpy\s+([0-9]+(?:\.[0-9]+)+)') { $Matches[1] } else { "" }
        $script:ScrcpyCaps.Version        = $verStr
        $script:ScrcpyCaps.HasUhid        = ($help -match '--keyboard=.*uhid' -or $help -match '\buhid\b')
        $script:ScrcpyCaps.HasNewDisplay  = ($help -match '--new-display')
        $script:ScrcpyCaps.HasNoWindow    = ($help -match '--no-window')
        $script:ScrcpyCaps.HasFlexDisplay = ($help -match '--flex-display')
        $script:ScrcpyCaps.HasKeepActive  = ($help -match '--keep-active')
        $script:ScrcpyCaps.HasNoVdDestroy = ($help -match '--no-vd-destroy-content')
        $script:ScrcpyCaps.HasNoVdSysDec  = ($help -match '--no-vd-system-decorations')
        $script:ScrcpyCaps.HasVdName      = ($help -match '--vd-name')
        $script:ScrcpyCaps.HasH265        = ($help -match 'h265')
        $script:ScrcpyCaps.HasKillAdb     = ($help -match '--kill-adb-on-close')
        $script:ScrcpyCaps.Checked        = $true

        $fi = Get-Item $script:ScrcpyPath -ErrorAction SilentlyContinue
        if ($fi -and $script:Cfg) {
            $cacheObj = [PSCustomObject]@{
                CacheVer=2; Sig="$($fi.Length)_$($fi.LastWriteTimeUtc.Ticks)"; Version=$verStr
                HasUhid=$script:ScrcpyCaps.HasUhid; HasNewDisplay=$script:ScrcpyCaps.HasNewDisplay
                HasNoWindow=$script:ScrcpyCaps.HasNoWindow; HasFlexDisplay=$script:ScrcpyCaps.HasFlexDisplay
                HasKeepActive=$script:ScrcpyCaps.HasKeepActive; HasNoVdDestroy=$script:ScrcpyCaps.HasNoVdDestroy
                HasNoVdSysDec=$script:ScrcpyCaps.HasNoVdSysDec; HasVdName=$script:ScrcpyCaps.HasVdName; HasH265=$script:ScrcpyCaps.HasH265; HasKillAdb=$script:ScrcpyCaps.HasKillAdb
            }
            Set-CfgProp "ScrcpyCapsCache" $cacheObj
        }
    } catch {} finally {
        if ($p1) { try { $p1.Dispose() } catch {} }
        if ($p2) { try { $p2.Dispose() } catch {} }
    }
    return $script:ScrcpyCaps
}

function Resolve-StreamQuality([string]$mode = "Mirror") {
    $sc = Detect-ScrcpyCapabilities
    $q  = if ($script:Cfg -and $script:Cfg.Quality) { $script:Cfg.Quality } else { "Auto" }
    $picked = $q; $rttMs = -1

    if ($q -eq "Auto") {
        if ($script:LastProbeRttMs -gt 0 -and $script:LastProbeRttMs -lt 1500) {
            $rttMs = [int]$script:LastProbeRttMs
            $picked = if ($rttMs -le 220) { "High" } elseif ($rttMs -le 420) { "Balanced" } else { "Low" }
        } else {
            $sw = [System.Diagnostics.Stopwatch]::StartNew()
            $ok = (Invoke-AdbSync "-s $($script:Target) shell echo ok" 700).Trim()
            $sw.Stop()
            if ($ok -eq "ok") {
                $rttMs = [int]$sw.ElapsedMilliseconds
                $picked = if ($rttMs -le 110) { "High" } elseif ($rttMs -le 200) { "Balanced" } else { "Low" }
            } else { $picked = "Balanced" }
        }
    }

    $baseArgs = switch ($picked) {
        "Low"      { if ($mode -eq "Mirror") { "--video-bit-rate=3M --max-fps=30 --max-size=1280" } else { "--video-bit-rate=3M --max-fps=30" } }
        "Balanced" { "--video-bit-rate=6M --max-fps=60" }
        "High"     { if ($mode -eq "Desktop") { "--video-bit-rate=10M --max-fps=60" } else { "--video-bit-rate=12M --max-fps=60" } }
        default    { "--video-bit-rate=6M --max-fps=60" }
    }
    $useH265  = ($script:Cfg -and $script:Cfg.UseH265 -and $sc.HasH265)
    $argsStr  = if ($useH265) { "$baseArgs --video-codec=h265" } else { $baseArgs }
    $codecTag = if ($useH265) { "H.265" } else { "H.264" }
    $label    = if ($q -eq "Auto" -and $rttMs -ge 0) { "Auto -> $picked ($($rttMs)ms, $codecTag)" } else { "$picked ($codecTag)" }
    $script:ActiveQualityInfo = "$label | $argsStr"
    Write-PhoneHubLog "INFO" "Quality" "Mode=$mode | $($script:ActiveQualityInfo)"
    return @{ Preset = $picked; RttMs = $rttMs; Args = $argsStr; FallbackArgs = $baseArgs; Label = $label }
}

function Detect-DeviceCapabilities([string]$tgt, [bool]$force = $false) {
    $sc = Detect-ScrcpyCapabilities
    if ([string]::IsNullOrWhiteSpace($tgt)) { return $script:DeviceCaps }
    if (-not $force -and $script:DeviceCaps.Detected -and $script:DeviceCaps.Target -eq $tgt) { return $script:DeviceCaps }

    Ensure-AdbConnected $tgt | Out-Null
    $swProbe = [System.Diagnostics.Stopwatch]::StartNew()
    $cmd = "echo M=`$(getprop ro.product.marketname); echo D=`$(getprop ro.product.model); echo B=`$(getprop ro.product.brand); echo S=`$(getprop ro.build.version.sdk); echo R=`$(getprop ro.build.version.release); echo OS=`$(getprop ro.mi.os.version.name 2>/dev/null || getprop ro.miui.ui.version.name 2>/dev/null); echo INP=`$(getprop persist.security.adbinput 2>/dev/null); echo DP=`$(cmd display help 2>&1 | grep -c 'power-off'); echo MN=`$(settings get secure theme_customization_overlay_packages 2>/dev/null | head -c 140); echo AM=`$(am help 2>&1 | grep -c 'resize'); echo NP=`$(cmd notification help 2>&1 | grep -c 'post')"
    $raw = Invoke-AdbSync "-s $tgt shell `"$cmd`"" 2500
    $swProbe.Stop()
    if (-not [string]::IsNullOrWhiteSpace($raw)) { $script:LastProbeRttMs = [int]$swProbe.ElapsedMilliseconds }

    $mkt = ""; $mod = ""; $brand = ""; $sdk = 0; $rel = ""; $osTag = ""; $inp = ""; $dp = 0; $mn = ""; $am = 0; $np = 0
    if ($raw -match '(?m)^M=(.*)$')   { $mkt   = $Matches[1].Trim() }
    if ($raw -match '(?m)^D=(.*)$')   { $mod   = $Matches[1].Trim() }
    if ($raw -match '(?m)^B=(.*)$')   { $brand = $Matches[1].Trim() }
    if ($raw -match '(?m)^S=(\d+)')   { $sdk   = [int]$Matches[1] }
    if ($raw -match '(?m)^R=(.*)$')   { $rel   = $Matches[1].Trim() }
    if ($raw -match '(?m)^OS=(.*)$')  { $osTag = $Matches[1].Trim() }
    if ($raw -match '(?m)^INP=(.*)$') { $inp   = $Matches[1].Trim() }
    if ($raw -match '(?m)^DP=(\d+)')  { $dp    = [int]$Matches[1] }
    if ($raw -match '(?m)^MN=(.*)$')  { $mn    = $Matches[1].Trim() }
    if ($raw -match '(?m)^AM=(\d+)')  { $am    = [int]$Matches[1] }
    if ($raw -match '(?m)^NP=(\d+)')  { $np    = [int]$Matches[1] }

    $dispName      = if ($mkt) { $mkt } elseif ($mod) { $mod } else { "Android Device" }
    $isHyperOS     = (-not [string]::IsNullOrWhiteSpace($osTag))
    $adbInputOk    = if ($isHyperOS) { ($inp -eq "1") } else { $true }
    $hasDisplayOff = ($dp -gt 0 -or $sdk -ge 35)
    $hasAudio      = ($sdk -eq 0 -or $sdk -ge 30)
    $hasMonet      = ($sdk -ge 31 -and -not [string]::IsNullOrWhiteSpace($mn) -and $mn -ne "null")
    $hasTaskResize = ($am -gt 0 -or $sdk -eq 0 -or $sdk -ge 29)
    $hasDesktop    = ($sc.HasNewDisplay -and ($sdk -eq 0 -or $sdk -ge 29))
    $hasUhid       = ($sc.HasUhid -and ($sdk -eq 0 -or $sdk -ge 28) -and $adbInputOk)
    $hasNotifPost  = ($np -gt 0 -or $sdk -eq 0 -or $sdk -ge 29)

    $script:DeviceCaps = [PSCustomObject]@{
        Detected           = ($sdk -gt 0 -or -not [string]::IsNullOrWhiteSpace($mod))
        Target             = $tgt
        Model              = $dispName
        Brand              = $brand
        AndroidVer         = $rel
        Sdk                = $sdk
        IsHyperOS          = $isHyperOS
        HyperOsVer         = $osTag
        AdbInputOk         = $adbInputOk
        HasDisplayPowerCmd = $hasDisplayOff
        HasUhid            = $hasUhid
        HasNewDisplay      = $hasDesktop
        HasNoWindow        = $sc.HasNoWindow
        HasAudioForward    = $hasAudio
        HasMonet           = $hasMonet
        HasTaskResize      = $hasTaskResize
        HasNotifPost       = $hasNotifPost
    }
    return $script:DeviceCaps
}

function Get-DeviceCapsSummary {
    $c = $script:DeviceCaps
    if (-not $c -or -not $c.Detected) { return "Device: Not detected yet" }
    $osTxt = if ($c.IsHyperOS) { " | OS=$($c.HyperOsVer) | AdbInput=$($c.AdbInputOk)" } else { "" }
    $npTxt = if ($null -ne $c.PSObject.Properties['HasNotifPost']) { " | Notif=$($c.HasNotifPost)" } else { "" }
    return "Device: $($c.Model) | Android $($c.AndroidVer) (SDK $($c.Sdk))$osTxt | DisplayOff=$($c.HasDisplayPowerCmd) | UHID=$($c.HasUhid) | Desktop=$($c.HasNewDisplay) | Audio=$($c.HasAudioForward) | Monet=$($c.HasMonet) | Resize=$($c.HasTaskResize)$npTxt"
}

function Find-LanDevices {
    $results = New-Object System.Collections.Generic.List[object]
    $seen    = @{}

    $devs = Invoke-AdbSync "devices" 1400
    foreach ($line in ($devs -split "`r?`n")) {
        $l = $line.Trim()
        if ($l -match '^(\d{1,3}(?:\.\d{1,3}){3}):(\d+)\s+device$') {
            $ip = $Matches[1]; $port = $Matches[2]
            $addr = if ($port -eq "5555") { $ip } else { "${ip}:${port}" }
            if (-not $seen.ContainsKey($addr)) {
                $seen[$addr] = $true
                $results.Add([PSCustomObject]@{ Addr = $addr; Source = "Wi-Fi"; Serial = "${ip}:${port}"; Display = "[Wi-Fi] $addr" })
            }
        } elseif ($l -match '^([A-Za-z0-9._-]+)\s+device$' -and $l -notmatch 'emulator-') {
            $ser = $Matches[1]
            $ipOut = Invoke-AdbSync "-s $ser shell `"ip route 2>/dev/null || ip addr show wlan0 2>/dev/null`"" 1400
            $foundIp = ""
            if ($ipOut -match 'src\s+(\d{1,3}(?:\.\d{1,3}){3})')      { $foundIp = $Matches[1] }
            elseif ($ipOut -match 'inet\s+(\d{1,3}(?:\.\d{1,3}){3})/') { $foundIp = $Matches[1] }
            if ($foundIp -and -not $seen.ContainsKey($foundIp)) {
                $seen[$foundIp] = $true
                $results.Add([PSCustomObject]@{ Addr = $foundIp; Source = "USB"; Serial = $ser; Display = "[USB] $foundIp ($ser)" })
            }
        }
    }

    $mdns = Invoke-AdbSync "mdns services" 1400
    foreach ($line in ($mdns -split "`r?`n")) {
        if ($line -match '(_adb-tls-connect|_adb\._tcp)[^\r\n]*?(\d{1,3}(?:\.\d{1,3}){3}):(\d+)') {
            $ip = $Matches[2]; $port = $Matches[3]
            $addr = if ($port -eq "5555") { $ip } else { "${ip}:${port}" }
            if (-not $seen.ContainsKey($addr)) {
                $seen[$addr] = $true
                $results.Add([PSCustomObject]@{ Addr = $addr; Source = "mDNS"; Serial = "${ip}:${port}"; Display = "[Wireless] $addr" })
            }
        }
    }

    if ($results.Count -eq 0 -and $script:Cfg -and $script:Cfg.History) {
        foreach ($hItem in $script:Cfg.History) {
            if ($hItem -match '^(\d{1,3}(?:\.\d{1,3}){3})(?::(\d+))?$') {
                $hip = $Matches[1]; $hport = if ($Matches[2]) { [int]$Matches[2] } else { 5555 }
                try {
                    $tcp = New-Object System.Net.Sockets.TcpClient
                    $iar = $tcp.BeginConnect($hip, $hport, $null, $null)
                    if ($iar.AsyncWaitHandle.WaitOne(180, $false) -and $tcp.Connected) {
                        $addr = if ($hport -eq 5555) { $hip } else { "${hip}:${hport}" }
                        if (-not $seen.ContainsKey($addr)) {
                            $seen[$addr] = $true
                            $results.Add([PSCustomObject]@{ Addr = $addr; Source = "LAN"; Serial = "${hip}:${hport}"; Display = "[LAN] $addr" })
                        }
                    }
                    $tcp.Close()
                } catch {}
            }
        }
    }
    return ,$results
}

function Get-PhoneNotifCheckScript {
    return @'
out=$(cmd notification list 2>/dev/null)
rc=$?
if [ $rc -eq 0 ]; then
  if printf '%s\n' "$out" | grep -q 'syncframe_status'; then echo "ACTIVE"; else echo "GONE"; fi
else
  dumpsys notification --noredact 2>/dev/null | awk '/^[[:space:]]*Notification List:/{a=1;h=1;next} a && /^[[:space:]]*(Archive|Notification History|mSnoozedNotifications|Snoozed|Zen Mode|Event log|mArchive)/{exit} a && /syncframe_status/{f=1;exit} END{if(f)print "ACTIVE"; else if(h)print "GONE"; else print "UNK"}'
fi
'@
}

function Set-PhoneStatusNotification([string]$mode) {
    try {
        $script:PhoneNotifArmed    = $false
        $script:NotifMissCount     = 0
        $script:RemoteDisconnected = $false
        if (-not $script:Cfg.PhoneNotif -or [string]::IsNullOrWhiteSpace($script:Target)) { return }
        if ($script:DeviceCaps -and $script:DeviceCaps.Detected -and $null -ne $script:DeviceCaps.PSObject.Properties['HasNotifPost'] -and -not $script:DeviceCaps.HasNotifPost) { return }

        $modeLbl = switch ($mode) { "Mirror" { $script:L.ModeMirror } "Audio" { $script:L.ModeAudio } "Sync" { $script:L.ModeSync } "Desktop" { $script:L.ModeDesk } default { $mode } }
        $b64T = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($script:L.PNotifTitle))
        $b64B = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes(($script:L.PNotifBody -f $env:COMPUTERNAME, $modeLbl)))
        $sh = "T=`$(printf '%s' '$b64T' | base64 -d); B=`$(printf '%s' '$b64B' | base64 -d); cmd notification post -t `"`$T`" syncframe_status `"`$B`" 2>/dev/null"
        $b64Sh = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($sh))
        Invoke-AdbAsync "-s $($script:Target) shell `"echo $b64Sh | base64 -d | sh`""
    } catch {}
}

function Clear-PhoneStatusNotification {
    try {
        $script:PhoneNotifArmed = $false
        if (-not $script:Cfg.PhoneNotif -or [string]::IsNullOrWhiteSpace($script:Target)) { return }
        Invoke-AdbRaw "-s $($script:Target) shell `"cmd notification cancel syncframe_status 2>/dev/null`"" 1500 $false | Out-Null
    } catch {}
}

function Invoke-RemoteDisconnect {
    try {
        Stop-PhoneNotifWatchdog
        $script:RemoteDisconnected = $true
        $script:NextAction = "Reconnect"
        Write-PhoneHubLog "INFO" "PhoneNotif" "User dismissed notification on phone -> disconnecting session"
        Stop-ScrcpySafe
        try { $script:TrayIcon.ShowBalloonTip(4000, "SyncFrame", $script:L.RemoteDiscMsg, [System.Windows.Forms.ToolTipIcon]::Warning) } catch {}
        if ($script:DeskCtx   -and $script:DeskCtx.Bar)   { try { $script:DeskCtx.Bar.Close()   } catch {} }
        if ($script:MirrorCtx -and $script:MirrorCtx.Bar) { try { $script:MirrorCtx.Bar.Close() } catch {} }
        if ($script:AudioCtx  -and $script:AudioCtx.Win -and $script:AudioCtx.Standalone) { try { $script:AudioCtx.Win.Close() } catch {} }
        if ($script:SyncCtx   -and $script:SyncCtx.Win  -and $script:SyncCtx.Standalone)  { try { $script:SyncCtx.Win.Close()  } catch {} }
    } catch { Write-PhoneHubException "RemoteDisconnect" $_ $false }
}

function Start-PhoneNotifWatchdog {
    $wasArmed = $script:PhoneNotifArmed
    Stop-PhoneNotifWatchdog
    $script:PhoneNotifArmed = $wasArmed
    $script:NotifMissCount  = 0
    $script:LastNotifPollAt = [DateTime]::MinValue
    if (-not $script:Cfg.PhoneNotif -or [string]::IsNullOrWhiteSpace($script:Target)) { return }

    $wt = New-Object System.Windows.Threading.DispatcherTimer
    $wt.Interval = [TimeSpan]::FromMilliseconds(750)
    $wt.Add_Tick({
        try {
            if (-not $script:Cfg.PhoneNotif -or [string]::IsNullOrWhiteSpace($script:Target)) { return }
            if ($null -ne $script:NotifBgJob) {
                $col = Try-CollectBgAdb $script:NotifBgJob
                if (-not $col.Done) { return }
                $script:NotifBgJob = $null
                $res = $col.Output.Trim()
                if ($res -match 'ACTIVE') {
                    $script:NotifMissCount = 0
                    if (-not $script:PhoneNotifArmed) {
                        $script:PhoneNotifArmed = $true
                        Write-PhoneHubLog "INFO" "PhoneNotif" "Watchdog armed (active notification confirmed)"
                    }
                } elseif ($res -match 'GONE' -and $script:PhoneNotifArmed) {
                    $script:NotifMissCount++
                    if ($script:NotifMissCount -ge 2) {
                        Invoke-RemoteDisconnect
                        return
                    }
                }
            }
            if ($null -eq $script:NotifBgJob -and ([DateTime]::Now - $script:LastNotifPollAt).TotalMilliseconds -ge 1800) {
                $script:LastNotifPollAt = [DateTime]::Now
                $script:NotifBgJob = Start-BgAdbShell $script:Target (Get-PhoneNotifCheckScript) 1800
            }
        } catch {}
    })
    $script:PhoneNotifTimer = $wt
    $wt.Start()
}

function Stop-PhoneNotifWatchdog {
    $script:PhoneNotifArmed = $false
    $script:NotifMissCount  = 0
    if ($script:PhoneNotifTimer) {
        try { $script:PhoneNotifTimer.Stop() } catch {}
        $script:PhoneNotifTimer = $null
    }
    if ($script:NotifBgJob) {
        Stop-BgAdbJob $script:NotifBgJob
        $script:NotifBgJob = $null
    }
}

function Get-PhoneMonetSeed([string]$ip) {
    if ($ip -notmatch '^\d{1,3}(?:\.\d{1,3}){3}(?::\d{1,5})?$') { return "" }
    $tgt = if ($ip -match ':\d+$') { $ip } else { "${ip}:5555" }
    Invoke-AdbSync "connect $tgt" 2500 | Out-Null
    $raw = Invoke-AdbSync "-s $tgt shell settings get secure theme_customization_overlay_packages" 2000
    if ($raw -match '"android\.theme\.customization\.system_palette"\s*:\s*"#?([0-9A-Fa-f]{6})"') { return "#" + $Matches[1].ToUpper() }
    if ($raw -match '"android\.theme\.customization\.accent_color"\s*:\s*"#?([0-9A-Fa-f]{6})"')   { return "#" + $Matches[1].ToUpper() }
    return ""
}
#--- [/SUB-03.1] ---

#--- [SUB-03.2: VOLUME & MEDIA STATE (SINGLE-CALL OPTIMIZED)] ---
function Get-PhoneVolume {
    $out = Invoke-AdbSync "-s $($script:Target) shell cmd media_session volume --stream 3 --get" 1500
    if ($out -match 'volume is (\d+) in range \[\d+\.\.(\d+)\]') { return @{ Current = [int]$Matches[1]; Max = [int]$Matches[2] } }
    $aud = Invoke-AdbSync "-s $($script:Target) shell dumpsys audio" 1800
    if ($aud -match '(?s)STREAM_MUSIC:.*?Max:\s*(\d+).*?Current:.*?:\s*(\d+)') { return @{ Current = [int]$Matches[2]; Max = [int]$Matches[1] } }
    return @{ Current = 10; Max = 15 }
}

function Set-PhoneVolume([int]$val) {
    $sh = "t=$val; cmd media_session volume --stream 3 --set `$t 2>/dev/null; c=`$(cmd media_session volume --stream 3 --get 2>/dev/null | sed -n 's/.*volume is \([0-9]*\).*/\1/p'); if [ x`$c != x ] && [ `$c -ne `$t ]; then if [ `$c -lt `$t ]; then k=24; d=`$((t-c)); else k=25; d=`$((c-t)); fi; while [ `$d -gt 0 ]; do input keyevent `$k; d=`$((d-1)); done; fi"
    Invoke-AdbAsync "-s $($script:Target) shell `"$sh`""
}

function Parse-MediaStateRaw([string]$raw) {
    $res = @{ Title = ""; Artist = ""; Album = ""; PositionMs = 0L; DurationMs = 0L; IsPlaying = $false; Pkg = "" }
    if ([string]::IsNullOrWhiteSpace($raw)) { return $res }

    $uptimeMs = 0L
    $msText   = $raw
    $idx = $raw.IndexOf("___SF_MS___")
    if ($idx -gt 0) {
        $upPart = $raw.Substring(0, $idx).Trim()
        $msText = $raw.Substring($idx + 11)
        if ($upPart -match '^(\d+(?:\.\d+)?)') {
            try { $uptimeMs = [long]([double]::Parse($Matches[1], [Globalization.CultureInfo]::InvariantCulture) * 1000.0) } catch {}
        }
    }

    $entries = New-Object System.Collections.ArrayList
    $curPkg = ""; $curState = 0; $curPos = 0L; $curSpeed = 1.0; $curUpd = 0L; $curDur = 0L
    foreach ($line in ($msText -split "`r?`n")) {
        if ($line -match "package=([a-zA-Z0-9._]+)") {
            $curPkg = $Matches[1].Trim()
        }
        elseif ($line -match "state=PlaybackState\s*\{state=(?:[A-Z_]+\((\d+)\)|(\d+))") {
            $curState = if ($Matches[1]) { [int]$Matches[1] } else { [int]$Matches[2] }
            $curPos   = if ($line -match "position=(\d+)") { [long]$Matches[1] } else { 0L }
            $curSpeed = if ($line -match "speed=(\d+(?:\.\d+)?)") { [double]::Parse($Matches[1], [Globalization.CultureInfo]::InvariantCulture) } else { 1.0 }
            $curUpd   = if ($line -match "updated=(\d+)") { [long]$Matches[1] } else { 0L }
        }
        elseif ($line -match "metadata:.*?(?:length|duration)=(\d+)") {
            $curDur = [long]$Matches[1]
        }
        elseif ($line -match "description=([^\r\n]+)") {
            $desc = $Matches[1].Trim()
            if ($desc -and $desc -ne "null") {
                $parts = $desc -split ",\s*"
                $t = if ($parts.Count -ge 1 -and $parts[0] -ne "null") { $parts[0].Trim() } else { "" }
                $a = if ($parts.Count -ge 2 -and $parts[1] -ne "null") { $parts[1].Trim() } else { "" }
                $al = if ($parts.Count -ge 3 -and $parts[2] -ne "null") { $parts[2].Trim() } else { "" }
                if ($t) {
                    $realPos = $curPos
                    if ($curState -eq 3 -and $uptimeMs -gt 0 -and $curUpd -gt 0 -and $uptimeMs -ge $curUpd) {
                        $delta = $uptimeMs - $curUpd
                        if ($delta -lt 36000000) { $realPos = $curPos + [long]($delta * $curSpeed) }
                    }
                    [void]$entries.Add([PSCustomObject]@{ State = $curState; Pos = $realPos; Dur = $curDur; Title = $t; Artist = $a; Album = $al; Pkg = $curPkg })
                }
            }
            $curState = 0; $curPos = 0L; $curSpeed = 1.0; $curUpd = 0L; $curDur = 0L
        }
    }
    $pick = $entries | Where-Object { $_.State -eq 3 } | Select-Object -First 1
    if (-not $pick) { $pick = $entries | Where-Object { $_.State -eq 2 } | Select-Object -First 1 }
    if (-not $pick) { $pick = $entries | Select-Object -First 1 }
    if ($pick) {
        $res.Title = $pick.Title; $res.Artist = $pick.Artist; $res.Album = $pick.Album; $res.PositionMs = $pick.Pos; $res.DurationMs = $pick.Dur; $res.IsPlaying = ($pick.State -eq 3); $res.Pkg = $pick.Pkg
        if ($pick.Pkg -and $pick.Pkg -notmatch 'systemui|telecom|android$' -and $script:Cfg -and $script:Cfg.MusicAppPkg -ne $pick.Pkg) {
            $script:Cfg.MusicAppPkg = $pick.Pkg
            Save-ConfigDebounced
        }
    }
    return $res
}

# پخش هوشمند موسیقی: اگر نوتیف پخش روی گوشی بسته یا اپ خوابیده باشد، به‌صورت خودکار پلیر موزیک گوشی را بیدار و پخش را شروع می‌کند (کاملاً غیرمسدودکننده)
function Invoke-SmartMediaToggle([bool]$currentlyPlaying) {
    if ([string]::IsNullOrWhiteSpace($script:Target)) { return }
    if ($currentlyPlaying) {
        Invoke-AdbAsync "-s $($script:Target) shell `"cmd media_session dispatch pause 2>/dev/null || input keyevent 127`""
        return
    }
    $prefPkg = if ($script:Cfg -and $script:Cfg.MusicAppPkg -match '^[a-zA-Z0-9._]+$') { $script:Cfg.MusicAppPkg } else { "" }
    $dispArg = ""
    if ($script:DeskCtx -and $script:DeskCtx.VirtDispId -gt 0) { $dispArg = "--display $($script:DeskCtx.VirtDispId)" }

    $sh = @"
cmd media_session dispatch play 2>/dev/null
input keyevent 126 2>/dev/null
sleep 0.45
if dumpsys media_session 2>/dev/null | grep -q 'state=PLAYING(3)'; then
  exit 0
fi
P="$prefPkg"
if [ -n "`$P" ]; then
  if ! pm path "`$P" >/dev/null 2>&1; then P=""; fi
fi
if [ -z "`$P" ]; then
  for c in com.maxmpz.audioplayer in.krosbits.musicolet com.piyush.music com.aimp.player com.hiby.music com.fiio.music com.extreamsd.usbaudioplayerpro com.rhmsoft.pulsar code.name.monkey.retromusic com.miui.player com.sec.android.app.music com.spotify.music com.google.android.apps.youtube.music org.videolan.vlc com.apple.android.music com.soundcloud.android; do
    if pm path "`$c" >/dev/null 2>&1; then P="`$c"; break; fi
  done
fi
if [ -n "`$P" ]; then
  comp=`$(cmd package resolve-activity --brief "`$P" 2>/dev/null | tail -n 1)
  if [ -n "`$comp" ] && echo "`$comp" | grep -q '/'; then
    am start $dispArg -n "`$comp" >/dev/null 2>&1 || am start -n "`$comp" >/dev/null 2>&1
  else
    monkey -p "`$P" -c android.intent.category.LAUNCHER 1 >/dev/null 2>&1
  fi
else
  am start $dispArg -a android.intent.action.MAIN -c android.intent.category.APP_MUSIC >/dev/null 2>&1 || am start -a android.intent.action.MAIN -c android.intent.category.APP_MUSIC >/dev/null 2>&1
fi
sleep 0.95
cmd media_session dispatch play 2>/dev/null
input keyevent 126 2>/dev/null
"@
    $unixSh = $sh -replace "`r`n", "`n"
    $b64 = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($unixSh))
    Invoke-AdbAsync "-s $($script:Target) shell `"S=`$(command -v sh 2>/dev/null || command -v mksh 2>/dev/null || echo /system/bin/sh); echo $b64 | base64 -d | `"`$S`"`""
}

function Get-MediaState {
    $raw = Invoke-AdbSync "-s $($script:Target) shell `"cat /proc/uptime; echo ___SF_MS___; dumpsys media_session`"" 2000
    return (Parse-MediaStateRaw $raw)
}

# جابه‌جایی زمان آهنگ روی گوشی: ابتدا dispatch seek را تست می‌کند؛ در اندرویدهای بدون timestamp-seek، خودکار گام‌های سریع fast-forward / rewind را در یک دستور یکپارچه ارسال می‌کند
function Invoke-PhoneMediaSeek([long]$targetMs, [long]$curMs = -1L) {
    if ([string]::IsNullOrWhiteSpace($script:Target) -or $targetMs -lt 0) { return }
    $deltaSec = if ($curMs -ge 0) { [int][Math]::Round(($targetMs - $curMs) / 1000.0) } else { 10 }
    $steps = [Math]::Max(1, [Math]::Min(6, [int][Math]::Ceiling([Math]::Abs($deltaSec) / 10.0)))
    $dirCmd  = if ($deltaSec -ge 0) { "fast-forward" } else { "rewind" }
    $skipKey = if ($deltaSec -ge 0) { 272 } else { 273 }
    $ffKey   = if ($deltaSec -ge 0) { 90  } else { 89  }

    $sh = @"
if cmd media_session dispatch seek $targetMs >/dev/null 2>&1; then
  exit 0
fi
i=0
while [ `$i -lt $steps ]; do
  input keyevent $skipKey >/dev/null 2>&1
  cmd media_session dispatch $dirCmd >/dev/null 2>&1 || input keyevent $ffKey >/dev/null 2>&1
  i=`$((i + 1))
  if [ `$i -lt $steps ]; then sleep 0.16; fi
done
"@
    $unixSh = $sh -replace "`r`n", "`n"
    $b64 = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($unixSh))
    Invoke-AdbAsync "-s $($script:Target) shell `"S=`$(command -v sh 2>/dev/null || command -v mksh 2>/dev/null || echo /system/bin/sh); echo $b64 | base64 -d | `"`$S`"`""
}
#--- [/SUB-03.2] ---

#--- [SUB-03.3: COVER ART, BILINGUAL LYRICS, AUDIO SPECS ENGINE, LIBRARY INDEX & LOCAL CACHE] ---
function Parse-LrcText([string]$lrcRaw) {
    $rawItems = New-Object System.Collections.ArrayList
    if ([string]::IsNullOrWhiteSpace($lrcRaw)) { return @() }
    foreach ($line in ($lrcRaw -split "`r?`n")) {
        $trimmed = $line.Trim()
        if ($trimmed -notmatch '^((?:\[\d{1,2}:\d{2}(?:[.:]\d{1,3})?\])+)(.+)$') { continue }
        $leadBlock = $Matches[1]; $body = $Matches[2]
        $body = [regex]::Replace($body, '[<\[]\d{1,2}:\d{2}(?:[.:]\d{1,3})?[>\]]', '')
        $body = ([regex]::Replace($body, '\s+', ' ')).Trim()
        if ([string]::IsNullOrWhiteSpace($body)) { continue }
        foreach ($m in [regex]::Matches($leadBlock, '\[(\d{1,2}):(\d{2})(?:[.:](\d{1,3}))?\]')) {
            $min = [int]$m.Groups[1].Value; $sec = [int]$m.Groups[2].Value
            $msStr = $m.Groups[3].Value
            $ms = if ($msStr.Length -eq 1) { [int]$msStr * 100 } elseif ($msStr.Length -eq 2) { [int]$msStr * 10 } elseif ($msStr.Length -eq 3) { [int]$msStr } else { 0 }
            [void]$rawItems.Add([PSCustomObject]@{ Ms = ($min * 60000) + ($sec * 1000) + $ms; Text = $body })
        }
    }
    $sorted = @($rawItems | Sort-Object Ms)
    $grouped = New-Object System.Collections.ArrayList
    foreach ($it in $sorted) {
        if ($grouped.Count -gt 0 -and ([Math]::Abs($it.Ms - $grouped[$grouped.Count - 1].Ms) -le 350)) {
            $prev = $grouped[$grouped.Count - 1]
            if ([string]::IsNullOrEmpty($prev.Line2) -and $prev.Line1 -ne $it.Text) {
                $isL1Fa = ($prev.Line1 -match '[\u0600-\u06FF]'); $isNewFa = ($it.Text -match '[\u0600-\u06FF]')
                if ($isNewFa -and -not $isL1Fa) { $prev.Line2 = $prev.Line1; $prev.Line1 = $it.Text }
                else { $prev.Line2 = $it.Text }
            }
        } else { [void]$grouped.Add([PSCustomObject]@{ Ms = $it.Ms; Line1 = $it.Text; Line2 = "" }) }
    }
    return @($grouped)
}

function Format-TimeMs([long]$ms) {
    if ($ms -lt 0) { $ms = 0 }
    $totSec = [int][Math]::Floor($ms / 1000.0)
    $m = [int][Math]::Floor($totSec / 60)
    $s = $totSec % 60
    return ("{0:D2}:{1:D2}" -f $m, $s)
}

function Format-AudioSpecsString([string]$rawSpec) {
    if ([string]::IsNullOrWhiteSpace($rawSpec)) { return @{ Format="STREAM"; BitrateKbps=0; SampleRateHz=0; BitDepth=0; DurationMs=0L; Display="STREAM • Auto" } }
    $p = $rawSpec -split '\|'
    $fmt = if ($p.Count -ge 1 -and $p[0]) { $p[0] } else { "AUDIO" }
    $br  = if ($p.Count -ge 2 -and $p[1] -match '^\d+$') { [int]$p[1] } else { 0 }
    $sr  = if ($p.Count -ge 3 -and $p[2] -match '^\d+$') { [int]$p[2] } else { 0 }
    $bd  = if ($p.Count -ge 4 -and $p[3] -match '^\d+$') { [int]$p[3] } else { 0 }
    $dur = if ($p.Count -ge 5 -and $p[4] -match '^\d+$') { [long]$p[4] } else { 0L }

    $parts = New-Object System.Collections.Generic.List[string]
    $parts.Add($fmt)
    if ($br -gt 0) { $parts.Add("$br kbps") }
    if ($sr -gt 0) { $parts.Add("$([Math]::Round($sr / 1000.0, 1)) kHz") }
    if ($bd -gt 0) { $parts.Add("${bd}-bit") }
    return @{ Format=$fmt; BitrateKbps=$br; SampleRateHz=$sr; BitDepth=$bd; DurationMs=$dur; Display=($parts -join " • ") }
}

function Parse-AudioIndexRaw([string]$raw) {
    $list = New-Object System.Collections.ArrayList
    if ([string]::IsNullOrWhiteSpace($raw)) { return ,$list }
    foreach ($line in ($raw -split "`r?`n")) {
        if (-not $line.Contains("_data=")) { continue }
        # استفاده از [regex]::Match به جای -match تا متغیر $Matches هرگز در بررسی‌های بعدی بازنویسی نشود!
        $rm = [regex]::Match($line, '_id=(\d+),\s*_data=(.+?),\s*title=(.*?),\s*artist=(.*?),\s*album=(.*?),\s*duration=([^,]+),\s*_size=([^,]+),\s*_display_name=(.+)$')
        if (-not $rm.Success) { continue }

        $mid    = $rm.Groups[1].Value.Trim()
        $p      = $rm.Groups[2].Value.Trim()
        $tit    = $rm.Groups[3].Value.Trim()
        $art    = $rm.Groups[4].Value.Trim()
        $alb    = $rm.Groups[5].Value.Trim()
        $durRaw = $rm.Groups[6].Value.Trim()
        $szRaw  = $rm.Groups[7].Value.Trim()
        $disp   = $rm.Groups[8].Value.Trim()

        $dur = if ($durRaw -match '^\d+$') { [long]$durRaw } else { 0L }
        $sz  = if ($szRaw  -match '^\d+$') { [long]$szRaw  } else { 0L }
        $dir = if ($p.Contains('/')) { $p.Substring(0, $p.LastIndexOf('/')) } else { "" }
        $ext = [IO.Path]::GetExtension($disp).TrimStart('.').ToUpperInvariant()
        if ([string]::IsNullOrWhiteSpace($ext)) { $ext = "AUDIO" }
        if ($tit -eq "NULL" -or [string]::IsNullOrWhiteSpace($tit)) { $tit = [IO.Path]::GetFileNameWithoutExtension($disp) }
        if ($art -eq "NULL" -or $art -eq "<unknown>") { $art = "" }
        if ($alb -eq "NULL") { $alb = "" }
        if ($dur -gt 0 -and $dur -lt 8000) { continue }
        [void]$list.Add([PSCustomObject]@{
            MediaId=$mid; Path=$p; Dir=$dir; Format=$ext
            TitleRaw=$tit; ArtistRaw=$art; AlbumRaw=$alb
            DurationMs=$dur; Size=$sz
            Title=$tit.ToLowerInvariant(); Artist=$art.ToLowerInvariant()
            Disp=$disp.ToLowerInvariant(); Base=[IO.Path]::GetFileNameWithoutExtension($disp).ToLowerInvariant()
        })
    }
    return ,$list
}

function Ensure-AudioIndex([bool]$forceRefresh = $false) {
    if (-not $forceRefresh -and $null -ne $script:AudioIndex) { return $script:AudioIndex }
    if ([string]::IsNullOrWhiteSpace($script:Target)) { $script:AudioIndex = (New-Object System.Collections.ArrayList); return $script:AudioIndex }
    $q = Invoke-AdbSync "-s $($script:Target) shell content query --uri content://media/external/audio/media --projection _id:_data:title:artist:album:duration:_size:_display_name" 9000
    $script:AudioIndex = Parse-AudioIndexRaw $q
    return $script:AudioIndex
}

# اسکن مستقیم فایل‌های صوتی داخل یک پوشه و زیرپوشه‌های آن با find (پشتیبان قطعی برای پوشه‌های دارای .nomedia یا ایندکس‌نشده)
function Get-FolderAudioFilesDirect([string]$folderPath) {
    $res = New-Object System.Collections.Generic.List[object]
    $norm = Normalize-PhoneMusicPath $folderPath
    if ([string]::IsNullOrWhiteSpace($norm) -or -not (Test-SafePhonePath $norm) -or [string]::IsNullOrWhiteSpace($script:Target)) { return ,$res }
    $esc = $norm.Replace("'", "'\''")
    $sh  = "find '$esc' -type f \( -iname '*.mp3' -o -iname '*.flac' -o -iname '*.wav' -o -iname '*.m4a' -o -iname '*.ogg' -o -iname '*.opus' -o -iname '*.aac' \) 2>/dev/null | head -n 400"
    $raw = Invoke-AdbShellScript $script:Target $sh 5000
    foreach ($ln in ($raw -split "`r?`n")) {
        $p = $ln.Trim()
        if ([string]::IsNullOrWhiteSpace($p) -or -not $p.StartsWith("/")) { continue }
        $disp = [IO.Path]::GetFileName($p)
        $base = [IO.Path]::GetFileNameWithoutExtension($disp)
        $ext  = [IO.Path]::GetExtension($disp).TrimStart('.').ToUpperInvariant()
        $dir  = if ($p.Contains('/')) { $p.Substring(0, $p.LastIndexOf('/')) } else { $norm }
        $res.Add([PSCustomObject]@{
            MediaId=""; Path=$p; Dir=$dir; Format=$ext
            TitleRaw=$base; ArtistRaw=""; AlbumRaw=""
            DurationMs=0L; Size=0L
            Title=$base.ToLowerInvariant(); Artist=""
            Disp=$disp.ToLowerInvariant(); Base=$base.ToLowerInvariant()
        })
    }
    return ,$res
}

function Find-AudioTrackInfo([string]$songTitle, [string]$songArtist) {
    if ([string]::IsNullOrWhiteSpace($songTitle)) { return $null }
    $idxList = Ensure-AudioIndex
    $tNeed = $songTitle.Trim().ToLowerInvariant(); $aNeed = if ($songArtist) { $songArtist.Trim().ToLowerInvariant() } else { "" }
    if ($aNeed) { foreach ($it in $idxList) { if ($it.Title -eq $tNeed -and ($it.Artist -eq $aNeed -or $it.Artist.Contains($aNeed) -or $aNeed.Contains($it.Artist))) { return $it } } }
    foreach ($it in $idxList) { if ($it.Title -eq $tNeed) { return $it } }
    foreach ($it in $idxList) { if ($it.Base  -eq $tNeed) { return $it } }
    if ($aNeed) { foreach ($it in $idxList) { if ($it.Disp.Contains($tNeed) -and ($it.Artist.Contains($aNeed) -or $it.Disp.Contains($aNeed))) { return $it } } }
    if ($tNeed.Length -ge 5) { foreach ($it in $idxList) { if ($it.Base.StartsWith($tNeed) -or $it.Title.Contains($tNeed)) { return $it } } }
    return $null
}

function Get-ThumbCacheFile([string]$remotePath) {
    if (-not (Test-Path $script:AudioThumbDir)) { New-Item -ItemType Directory -Path $script:AudioThumbDir -Force | Out-Null }
    $sha = [System.Security.Cryptography.SHA1]::Create()
    try {
        $hashBytes = $sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($remotePath))
        $hex = ([BitConverter]::ToString($hashBytes)).Replace("-", "").ToLowerInvariant().Substring(0, 16)
        return (Join-Path $script:AudioThumbDir "$hex.img")
    } finally { $sha.Dispose() }
}

function Load-CachedCoverImage([string]$filePath, [int]$decodeW = 96) {
    if ([string]::IsNullOrWhiteSpace($filePath) -or -not (Test-Path $filePath -PathType Leaf)) { return $null }
    try {
        $bmp = New-Object System.Windows.Media.Imaging.BitmapImage
        $bmp.BeginInit(); $bmp.CacheOption = "OnLoad"; $bmp.DecodePixelWidth = $decodeW
        $bmp.UriSource = New-Object System.Uri($filePath, [System.UriKind]::Absolute)
        $bmp.EndInit(); $bmp.Freeze()
        return $bmp
    } catch { return $null }
}

function Normalize-PhoneMusicPath([string]$p) {
    if ([string]::IsNullOrWhiteSpace($p)) { return "" }
    $n = $p.Trim().TrimEnd('/')
    if ($n.StartsWith("/sdcard/", [System.StringComparison]::OrdinalIgnoreCase)) {
        $n = "/storage/emulated/0/" + $n.Substring(8)
    } elseif ($n -ieq "/sdcard") {
        $n = "/storage/emulated/0"
    }
    return $n
}

function Test-TrackUnderDir([string]$trackDir, [string]$rootDir) {
    if ([string]::IsNullOrWhiteSpace($rootDir)) { return $true }
    $td = Normalize-PhoneMusicPath $trackDir
    $rd = Normalize-PhoneMusicPath $rootDir
    if ([string]::IsNullOrWhiteSpace($rd)) { return $true }
    return ($td.Equals($rd, [System.StringComparison]::OrdinalIgnoreCase) -or $td.StartsWith("$rd/", [System.StringComparison]::OrdinalIgnoreCase))
}

function Get-LocalCachePathForRemote([string]$remotePath) {
    if (-not (Test-Path $script:AudioCacheDir)) { New-Item -ItemType Directory -Path $script:AudioCacheDir -Force | Out-Null }
    $fn = [IO.Path]::GetFileName($remotePath)
    $safeFn = [regex]::Replace($fn, '[\\/:*?"<>|]', '_')
    return (Join-Path $script:AudioCacheDir $safeFn)
}

function Test-TrackIsCached([string]$remotePath) {
    if ([string]::IsNullOrWhiteSpace($remotePath)) { return $false }
    try { return (Test-Path (Get-LocalCachePathForRemote $remotePath) -PathType Leaf) } catch { return $false }
}

function Convert-IndexItemToTrackView($t) {
    $estBr = if ($t.Size -gt 0 -and $t.DurationMs -gt 1000) { "$([int][Math]::Round(($t.Size * 8.0) / $t.DurationMs))k" } else { "" }
    $cached = Test-TrackIsCached $t.Path
    $tagTxt = if ($estBr) { "$($t.Format) • $estBr" } else { $t.Format }
    if ($cached) { $tagTxt = "✓ $tagTxt" }
    $tf = Get-ThumbCacheFile $t.Path
    return [PSCustomObject]@{
        MediaId=$t.MediaId; Path=$t.Path; Dir=$t.Dir
        Title=$t.TitleRaw; Artist=$t.ArtistRaw; Album=$t.AlbumRaw
        DurationMs=$t.DurationMs; Size=$t.Size; Format=$t.Format; Tag=$tagTxt
        DurStr=(Format-TimeMs $t.DurationMs); IsCached=$cached
        Cover=(Load-CachedCoverImage $tf 72)
    }
}

# لیست تمام آهنگ‌های پوشه انتخابی و تمام زیرپوشه‌های آن (با پشتیبانی جستجو)
function Get-LibraryTracks([string]$rootDir = "", [string]$searchQuery = "") {
    $res = New-Object System.Collections.Generic.List[object]
    $idxList = Ensure-AudioIndex
    $q = if ($searchQuery) { $searchQuery.Trim().ToLowerInvariant() } else { "" }

    $matched = New-Object System.Collections.Generic.List[object]
    if ($idxList -and $idxList.Count -gt 0) {
        foreach ($t in $idxList) {
            if (-not (Test-TrackUnderDir $t.Dir $rootDir)) { continue }
            if ($q -and (-not $t.Title.Contains($q)) -and (-not $t.Artist.Contains($q)) -and (-not $t.Disp.Contains($q))) { continue }
            $matched.Add($t)
        }
    }
    # اگر MediaStore برای این پوشه موردی نداشت، مستقیم با find از فایل‌سیستم گوشی بخوان!
    if ($matched.Count -eq 0 -and -not [string]::IsNullOrWhiteSpace($rootDir) -and [string]::IsNullOrWhiteSpace($q)) {
        $direct = Get-FolderAudioFilesDirect $rootDir
        foreach ($dt in $direct) { $matched.Add($dt) }
    }
    foreach ($t in ($matched | Sort-Object TitleRaw)) {
        $res.Add((Convert-IndexItemToTrackView $t))
    }
    return ,$res
}

# استخراج پوشه‌ها و زیرپوشه‌های دارای موسیقی زیر مسیر انتخابی (با شمارش بازگشتی آهنگ‌ها)
function Get-LibrarySubfolders([string]$rootDir = "") {
    $res = New-Object System.Collections.Generic.List[object]
    $idxList = Ensure-AudioIndex
    if ($null -eq $idxList -or $idxList.Count -eq 0) { return ,$res }

    $normRoot = Normalize-PhoneMusicPath $rootDir
    $dirMap = @{}
    foreach ($t in $idxList) {
        if (-not (Test-TrackUnderDir $t.Dir $normRoot)) { continue }
        $td = Normalize-PhoneMusicPath $t.Dir
        if ([string]::IsNullOrWhiteSpace($td)) { continue }

        # ثبت خود پوشه و والدهای میانی تا ریشه انتخابی برای پیمایش دقیق زیرپوشه‌ها
        $cur = $td
        $seenChain = @{}
        while (-not [string]::IsNullOrWhiteSpace($cur)) {
            if (-not $seenChain.ContainsKey($cur)) {
                $seenChain[$cur] = $true
                if (-not $dirMap.ContainsKey($cur)) { $dirMap[$cur] = 0 }
                $dirMap[$cur] = [int]$dirMap[$cur] + 1
            }
            if ($cur.Equals($normRoot, [System.StringComparison]::OrdinalIgnoreCase) -or $cur -eq "/storage/emulated/0") { break }
            $slash = $cur.LastIndexOf('/')
            if ($slash -le 0) { break }
            $cur = $cur.Substring(0, $slash)
            if (-not (Test-TrackUnderDir $cur $normRoot)) { break }
        }
    }

    foreach ($kv in ($dirMap.GetEnumerator() | Sort-Object { $_.Value } -Descending)) {
        $p = [string]$kv.Key
        if ($p -eq "/storage/emulated/0" -and [string]::IsNullOrWhiteSpace($normRoot)) { continue }
        $shortName = if ($p.Contains('/')) { $p.Substring($p.LastIndexOf('/') + 1) } else { $p }
        $relPath   = $p.Replace("/storage/emulated/0/", "")
        $res.Add([PSCustomObject]@{ Path = $p; Name = $shortName; RelPath = $relPath; Count = [int]$kv.Value; CountLabel = "$($kv.Value)" })
    }
    return ,$res
}

# خواندن امن فایل متنی/باینری از گوشی حتی با فاصله، خط‌تیره و کاراکترهای فارسی
# خواندن امن و بی‌صدا از گوشی با Base64 (صفر خطای stat برای فایل‌های اختیاری مثل .lrc ناموجود)
function Read-PhoneFileBytesSafe([string]$remotePath, [int]$timeoutMs = 3000) {
    if ([string]::IsNullOrWhiteSpace($remotePath) -or [string]::IsNullOrWhiteSpace($script:Target)) { return $null }
    try {
        $esc = $remotePath.Replace("'", "'\''")
        $sh  = "if [ -f '$esc' ]; then cat '$esc' 2>/dev/null; fi"
        $b64 = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($sh))
        $b   = Invoke-AdbBytes "-s $($script:Target) exec-out `"echo $b64 | base64 -d | sh`"" $timeoutMs
        if ($b -and $b.Length -gt 0) { return $b }
    } catch {}
    return $null
}

# استخراج رنگ غالب و زنده از کاور آلبوم برای هماهنگی پویا با رنگ پوسته (16x16 downsample < 2ms)
function Get-CoverDominantHex([byte[]]$imgBytes) {
    if ($null -eq $imgBytes -or $imgBytes.Length -lt 128) { return "" }
    $ms = $null; $bmp = $null; $small = $null
    try {
        $ms    = New-Object System.IO.MemoryStream(,$imgBytes)
        $bmp   = [System.Drawing.Bitmap]::FromStream($ms)
        $small = New-Object System.Drawing.Bitmap($bmp, 16, 16)
        $bestHex = ""; $bestScore = -1.0
        for ($y = 0; $y -lt 16; $y++) {
            for ($x = 0; $x -lt 16; $x++) {
                $px = $small.GetPixel($x, $y)
                if ($px.A -lt 180) { continue }
                $hx  = "#{0:X2}{1:X2}{2:X2}" -f $px.R, $px.G, $px.B
                $hsl = [SyncFrameNative]::HexToHsl($hx)
                $sat = $hsl[1]; $lig = $hsl[2]
                if ($lig -lt 0.16 -or $lig -gt 0.84) { continue }
                $score = ($sat * 2.2) + (1.0 - [Math]::Abs($lig - 0.50))
                if ($score -gt $bestScore) { $bestScore = $score; $bestHex = $hx }
            }
        }
        return $bestHex
    } catch { return "" } finally {
        if ($small) { try { $small.Dispose() } catch {} }
        if ($bmp)   { try { $bmp.Dispose()   } catch {} }
        if ($ms)    { try { $ms.Dispose()    } catch {} }
    }
}

function Get-AudioCacheSizeMB {
    if (-not (Test-Path $script:AudioCacheDir)) { return 0.0 }
    try {
        $sum = (Get-ChildItem $script:AudioCacheDir -File -ErrorAction SilentlyContinue | Measure-Object -Property Length -Sum).Sum
        if ($null -eq $sum) { return 0.0 }
        return [Math]::Round($sum / 1MB, 1)
    } catch { return 0.0 }
}

function Clear-AudioCache {
    try {
        if ($script:MetaCache) { $script:MetaCache.Clear() }
        Stop-LocalAudioPlayback
        if (Test-Path $script:AudioCacheDir) {
            Get-ChildItem $script:AudioCacheDir -File -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue
            if (Test-Path $script:AudioThumbDir) { Get-ChildItem $script:AudioThumbDir -File -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue }
        }
    } catch {}
}

# خواندن هم‌زمان .lrc یا .LRC در یک تماس واحد ADB (به‌جای ۲ تماس پشت‌سرهم)
function Read-PhoneLrcBytesSafe([string]$basePath, [int]$timeoutMs = 2200) {
    if ([string]::IsNullOrWhiteSpace($basePath) -or [string]::IsNullOrWhiteSpace($script:Target)) { return $null }
    try {
        $esc = $basePath.Replace("'", "'\''")
        $sh  = "if [ -f '$esc.lrc' ]; then cat '$esc.lrc' 2>/dev/null; elif [ -f '$esc.LRC' ]; then cat '$esc.LRC' 2>/dev/null; fi"
        $b64 = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($sh))
        $b   = Invoke-AdbBytes "-s $($script:Target) exec-out `"echo $b64 | base64 -d | sh`"" $timeoutMs
        if ($b -and $b.Length -gt 8) { return $b }
    } catch {}
    return $null
}

function Get-OfflineCoverAndLyrics([string]$songTitle, [string]$songArtist, [string]$directPath = "") {
    $out = @{ Cover = $null; CoverHex = ""; Lyrics = @(); Track = $null; Specs = (Format-AudioSpecsString ""); Album = ""; DurationMs = 0L }
    $trk = $null
    if (-not [string]::IsNullOrWhiteSpace($directPath)) {
        $idxList = Ensure-AudioIndex
        foreach ($it in $idxList) { if ($it.Path -eq $directPath) { $trk = $it; break } }
    }
    if ($null -eq $trk) { $trk = Find-AudioTrackInfo $songTitle $songArtist }
    $audioPath = if ($trk) { $trk.Path } else { $directPath }
    if ([string]::IsNullOrWhiteSpace($audioPath)) { return $out }

    # بازگردانی فوری از کش حافظه رم (0ms برای آهنگ‌هایی که در همین سشن قبلاً خوانده شده‌اند!)
    if ($null -eq $script:MetaCache) { $script:MetaCache = @{} }
    if ($script:MetaCache.ContainsKey($audioPath)) { return $script:MetaCache[$audioPath] }

    $out.Track = $trk
    if ($trk) { $out.Album = $trk.AlbumRaw; $out.DurationMs = $trk.DurationMs }

    $cachedLocal = Get-LocalCachePathForRemote $audioPath
    $bytes = $null
    $fSize = if ($trk -and $trk.Size -gt 0) { $trk.Size } elseif (Test-Path $cachedLocal) { (Get-Item $cachedLocal).Length } else { 0L }

    if (Test-Path $cachedLocal -PathType Leaf) {
        try {
            $fs = [IO.File]::OpenRead($cachedLocal)
            try {
                $take = [int][Math]::Min(1572864, $fs.Length)
                $buf = New-Object byte[] $take
                [void]$fs.Read($buf, 0, $take)
                $bytes = $buf
            } finally { $fs.Dispose() }
        } catch {}
    } else {
        # خواندن سریع ۵۱۲ کیلوبایت اول (۳ برابر سریع‌تر روی Wi-Fi)
        $esc = $audioPath.Replace("'", "'\''")
        $bytes = Invoke-AdbBytes "-s $($script:Target) exec-out `"dd if='$esc' bs=1024 count=512 2>/dev/null`"" 3500
    }

    $hDur    = if ($trk -and $trk.DurationMs -gt 0) { $trk.DurationMs } else { 0L }
    $rawSpec = [SyncFrameAudioMeta]::Inspect($bytes, [IO.Path]::GetFileName($audioPath), $fSize, $hDur)
    $spObj   = Format-AudioSpecsString $rawSpec
    $out.Specs = $spObj
    if ($spObj.DurationMs -gt 0) { $out.DurationMs = $spObj.DurationMs }

    $imgBytes = $null
    if ($bytes -and $bytes.Length -gt 512) { $imgBytes = [SyncFrameNative]::ExtractCoverArt($bytes) }
    # اگر کاور بزرگ‌تر از ۵۱۲ کیلوبایت بود و فایل لوکال نبود، تا ۱.۵ مگابایت ادامه بده
    if (($null -eq $imgBytes -or $imgBytes.Length -le 512) -and (-not (Test-Path $cachedLocal -PathType Leaf)) -and ($fSize -eq 0 -or $fSize -gt 524288)) {
        $esc = $audioPath.Replace("'", "'\''")
        $bigBytes = Invoke-AdbBytes "-s $($script:Target) exec-out `"dd if='$esc' bs=1024 count=1536 2>/dev/null`"" 4200
        if ($bigBytes -and $bigBytes.Length -gt 512) {
            $bytes = $bigBytes
            $imgBytes = [SyncFrameNative]::ExtractCoverArt($bytes)
        }
    }

    if ($imgBytes -and $imgBytes.Length -gt 512) {
        try {
            $ms = New-Object System.IO.MemoryStream(,$imgBytes)
            $bmp = New-Object System.Windows.Media.Imaging.BitmapImage
            $bmp.BeginInit(); $bmp.CacheOption = "OnLoad"; $bmp.DecodePixelWidth = 320; $bmp.StreamSource = $ms; $bmp.EndInit(); $bmp.Freeze()
            $ms.Dispose(); $out.Cover = $bmp; $out.CoverHex = Get-CoverDominantHex $imgBytes
            try { $tf = Get-ThumbCacheFile $audioPath; if (-not (Test-Path $tf)) { [IO.File]::WriteAllBytes($tf, $imgBytes) } } catch {}
        } catch {}
    }

    if ($null -eq $out.Cover -and $audioPath.Contains('/')) {
        $dir = $audioPath.Substring(0, $audioPath.LastIndexOf('/'))
        if ($dir.ToLowerInvariant() -notmatch '/(music|download|downloads|telegram|audio)$') {
            $escDir = $dir.Replace("'", "'\''")
            $covFile = (Invoke-AdbSync "-s $($script:Target) shell `"ls '$escDir'/cover.jpg '$escDir'/folder.jpg '$escDir'/album.jpg '$escDir'/cover.png 2>/dev/null | head -n 1`"" 1800).Trim()
            if ($covFile) {
                $cBytes = Read-PhoneFileBytesSafe $covFile 3000
                if ($cBytes -and $cBytes.Length -gt 512) {
                    try {
                        $ms = New-Object System.IO.MemoryStream(,$cBytes)
                        $bmp = New-Object System.Windows.Media.Imaging.BitmapImage
                        $bmp.BeginInit(); $bmp.CacheOption = "OnLoad"; $bmp.DecodePixelWidth = 320; $bmp.StreamSource = $ms; $bmp.EndInit(); $bmp.Freeze()
                        $ms.Dispose(); $out.Cover = $bmp; $out.CoverHex = Get-CoverDominantHex $cBytes
                        try { $tf = Get-ThumbCacheFile $audioPath; if (-not (Test-Path $tf)) { [IO.File]::WriteAllBytes($tf, $cBytes) } } catch {}
                    } catch {}
                }
            }
        }
    }

    $dotIdx = $audioPath.LastIndexOf('.')
    if ($dotIdx -gt 0) {
        $base = $audioPath.Substring(0, $dotIdx)
        $lrcBytes = Read-PhoneLrcBytesSafe $base 2200
        if ($lrcBytes -and $lrcBytes.Length -gt 8) {
            $lrcText = [Text.Encoding]::UTF8.GetString($lrcBytes)
            if ($lrcText -match '\[\d{1,2}:\d{2}') { $out.Lyrics = Parse-LrcText $lrcText }
        }
    }
    if ($out.Lyrics.Count -eq 0 -and $bytes -and $bytes.Length -gt 256) {
        $utf8Str = [Text.Encoding]::UTF8.GetString($bytes)
        if ($utf8Str -match '\[\d{1,2}:\d{2}[.:]\d{1,3}\]') { $out.Lyrics = Parse-LrcText $utf8Str }
        else {
            $u16Str = [Text.Encoding]::Unicode.GetString($bytes)
            if ($u16Str -match '\[\d{1,2}:\d{2}[.:]\d{1,3}\]') { $out.Lyrics = Parse-LrcText $u16Str }
        }
    }

    # نگهداری تا ۳۰ آهنگ در کش سریع رم
    if ($script:MetaCache.Count -ge 30) { $script:MetaCache.Clear() }
    $script:MetaCache[$audioPath] = $out
    return $out
}
#--- [/SUB-03.3] ---

#--- [SUB-03.4: NOTIFICATIONS, CALLS, CLIPBOARD & SAFE FILE OPS] ---
# اعتبارسنجی امنیتی مسیرهای گوشی (جلوگیری از Path Traversal و حذف تصادفی ریشه)
function Test-SafePhonePath([string]$p) {
    if ([string]::IsNullOrWhiteSpace($p)) { return $false }
    if ($p -match '[\x00-\x1F]' -or $p -match '(?:^|/)\.\.(?:/|$)') { return $false }
    $norm = $p.TrimEnd('/')
    if ($norm -eq '/sdcard' -or $norm -eq '/storage/emulated/0') { return $true }
    return ($norm.StartsWith('/sdcard/') -or $norm.StartsWith('/storage/emulated/0/'))
}

function Test-SafeDeletePath([string]$p) {
    if (-not (Test-SafePhonePath $p)) { return $false }
    $norm = ($p -replace '/+', '/').TrimEnd('/')
    $protected = @('/sdcard', '/storage/emulated/0', '/sdcard/Android', '/storage/emulated/0/Android', '/sdcard/Android/data', '/sdcard/Android/obb')
    if ($protected -contains $norm) { return $false }
    if ($norm -match '[`$;|&<>]') { return $false }
    return $true
}

function Show-IncomingCallPopup([string]$callerNum) {
    if ($script:CallWin -ne $null) { try { $script:CallWin.Close() } catch {} }
    $T = Get-ThemeTokens
    [xml]$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Width="335" SizeToContent="Height" WindowStyle="None"
        AllowsTransparency="True" Background="Transparent" Topmost="True" ShowInTaskbar="False"
        FontFamily="Segoe UI, Tahoma">
    <Border CornerRadius="$($T.CardRadius)" BorderThickness="1.2" Padding="15" Background="$($T.WinBg)" BorderBrush="$($T.WinBorder)">
        <Border.Effect><DropShadowEffect BlurRadius="24" ShadowDepth="5" Opacity="0.55" Color="Black"/></Border.Effect>
        <Border.Resources>
            <Style TargetType="Button">
                <Setter Property="Height" Value="38"/><Setter Property="BorderThickness" Value="0"/><Setter Property="FontWeight" Value="SemiBold"/><Setter Property="Cursor" Value="Hand"/>
                <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button">
                    <Border Background="{TemplateBinding Background}" CornerRadius="$($T.BtnRadius)">
                        <Grid><Border x:Name="hov" Background="#22FFFFFF" CornerRadius="$($T.BtnRadius)" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid>
                    </Border>
                    <ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers>
                </ControlTemplate></Setter.Value></Setter>
            </Style>
        </Border.Resources>
        <StackPanel>
            <TextBlock x:Name="TxtCallTitle" Foreground="$($T.OnSurface)" FontSize="13.5" FontWeight="SemiBold" HorizontalAlignment="Center"/>
            <TextBlock x:Name="TxtCaller" Foreground="$($T.Primary)" FontSize="15" FontWeight="Bold" HorizontalAlignment="Center" Margin="0,4,0,12"/>
            <Grid>
                <Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="8"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
                <Button x:Name="BtnAns" Grid.Column="0" Background="$($T.Primary)" Foreground="$($T.OnPrimary)"/>
                <Button x:Name="BtnRej" Grid.Column="2" Background="$($T.ErrCont)" Foreground="$($T.OnErrCont)"/>
            </Grid>
        </StackPanel>
    </Border>
</Window>
"@
    $cw = [Windows.Markup.XamlReader]::Load((New-Object System.Xml.XmlNodeReader $xaml))
    Apply-WindowGlass $cw
    $wa = [System.Windows.SystemParameters]::WorkArea
    $cw.Left = $wa.Right - $cw.Width - 16; $cw.Top = $wa.Top + 18
    $cw.FindName("TxtCallTitle").Text = $script:L.CallRinging
    $cw.FindName("TxtCaller").Text    = if ($callerNum) { $callerNum } else { $script:DeviceCaps.Model }
    $cw.FindName("BtnAns").Content    = $script:L.CallAnsBtn
    $cw.FindName("BtnRej").Content    = $script:L.CallRejBtn

    $cw.FindName("BtnAns").Add_Click({
        Invoke-AdbAsync "-s $($script:Target) shell cmd telecom accept-ringing-call"
        Invoke-AdbAsync "-s $($script:Target) shell input keyevent 5"
        if ($null -eq $script:ScProc -or $script:ScProc.HasExited) {
            $psi = New-HiddenPsi $script:ScrcpyPath "--tcpip=$($script:Target) --no-video --no-window --audio-buffer=80"
            try { $script:ScProc = [System.Diagnostics.Process]::Start($psi) } catch {}
        }
        try { $script:CallWin.Close(); $script:CallWin = $null } catch {}
    })
    $cw.FindName("BtnRej").Add_Click({
        Invoke-AdbAsync "-s $($script:Target) shell cmd telecom end-call"
        Invoke-AdbAsync "-s $($script:Target) shell input keyevent 6"
        try { $script:CallWin.Close(); $script:CallWin = $null } catch {}
    })
    $script:CallWin = $cw; $cw.Show()
}

function Check-IncomingCall([string]$telRaw) {
    $state = 0
    if ($telRaw -match "mCallState=1") { $state = 1 } elseif ($telRaw -match "mCallState=2") { $state = 2 }
    if ($state -eq 1 -and $script:LastCallSt -ne 1) {
        $num = if ($telRaw -match "mCallIncomingNumber=([^\r\n\s]+)") { $Matches[1] } else { "" }
        if ($script:Cfg.CallMode -eq "Phone") {
            Stop-ScrcpySafe
            try { $script:TrayIcon.ShowBalloonTip(5000, $script:L.CallRinging, $script:L.CallDiscMsg, [System.Windows.Forms.ToolTipIcon]::Warning) } catch {}
        } else { Show-IncomingCallPopup $num }
    } elseif ($state -eq 0 -and $script:CallWin -ne $null) {
        try { $script:CallWin.Close(); $script:CallWin = $null } catch {}
    }
    $script:LastCallSt = $state
}

function Parse-PhoneNotificationsRaw([string]$tel, [string]$raw) {
    $list = New-Object System.Collections.Generic.List[object]; $seen = @{}
    if (-not [string]::IsNullOrWhiteSpace($tel)) {
        Check-IncomingCall $tel
        if ($tel -match "mCallState=1") {
            $num = if ($tel -match "mCallIncomingNumber=([^\r\n\s]+)") { $Matches[1] } else { "" }
            $key = "CALL|RING|$num"; $seen[$key] = $true
            $list.Add([PSCustomObject]@{ Key = $key; App = "Phone"; Title = $script:L.CallRinging; Text = $num })
        } elseif ($tel -match "mCallState=2") {
            $key = "CALL|ACTIVE"; $seen[$key] = $true
            $list.Add([PSCustomObject]@{ Key = $key; App = "Phone"; Title = $script:L.CallActive; Text = $script:DeviceCaps.Model })
        }
    }
    if ([string]::IsNullOrWhiteSpace($raw)) { return ,$list }
    $ignore = @("android","com.android.systemui","com.google.android.gms","com.android.providers.downloads","com.android.vending","com.android.shell")
    foreach ($rec in ($raw -split "NotificationRecord\(")) {
        if ($rec -match "syncframe_status") { continue }
        if ($rec -notmatch "pkg=([a-zA-Z0-9._]+)") { continue }
        $pkg = $Matches[1]; $isDialer = ($pkg -match "dialer|telecom|incallui|phone")
        if (($ignore -contains $pkg) -and -not $isDialer) { continue }
        if (($rec -match "ONGOING_EVENT") -and -not $isDialer) { continue }
        $title = ""; $text = ""
        if ($rec -match 'android\.title=[^(\r\n]*\(((?:(?!\s+android\.)[^\r\n])+)\)') {
            $title = $Matches[1].Trim()
            while ($title.EndsWith(')') -and (($title.Split(')').Count) -gt ($title.Split('(').Count))) { $title = $title.Substring(0, $title.Length - 1).Trim() }
        }
        if ($rec -match 'android\.text=[^(\r\n]*\(((?:(?!\s+android\.)[^\r\n])+)\)') {
            $text = $Matches[1].Trim()
            while ($text.EndsWith(')') -and (($text.Split(')').Count) -gt ($text.Split('(').Count))) { $text = $text.Substring(0, $text.Length - 1).Trim() }
        }
        if ([string]::IsNullOrWhiteSpace($title) -and $rec -match "tickerText=([^\r\n]+)") { $tk = $Matches[1].Trim(); if ($tk -ne "null") { $title = $tk } }
        if ([string]::IsNullOrWhiteSpace($title) -and [string]::IsNullOrWhiteSpace($text)) { continue }
        $app = ($pkg -split '\.')[-1]; $key = "$app|$title|$text"
        if ($seen.ContainsKey($key)) { continue }
        $seen[$key] = $true
        $list.Add([PSCustomObject]@{ Key = $key; App = $app; Title = if ($title) { $title } else { $app }; Text = $text })
        if ($list.Count -ge 14) { break }
    }
    return ,$list
}

function Get-PhoneNotifications {
    $sh = "dumpsys telephony.registry 2>/dev/null | grep -E 'mCallState=|mCallIncomingNumber=' | head -n 8; echo '___PH_NF___'; dumpsys notification --noredact 2>/dev/null"
    $all = Invoke-AdbShellScript $script:Target $sh 2800
    $tel = ""; $raw = ""
    $idx = $all.IndexOf("___PH_NF___")
    if ($idx -ge 0) { $tel = $all.Substring(0, $idx); $raw = $all.Substring($idx + 11) } else { $raw = $all }
    return ,(Parse-PhoneNotificationsRaw $tel $raw)
}

function Apply-DiffNotifRawResult([string]$raw) {
    if ([string]::IsNullOrWhiteSpace($raw)) { return }
    $pSig = $raw.IndexOf("___PH_NSIG___")
    $pNf  = $raw.IndexOf("___PH_NF___")
    $tel  = if ($pSig -gt 0) { $raw.Substring(0, $pSig) } else { "" }
    $sig  = if ($pSig -ge 0 -and $pNf -gt $pSig) { $raw.Substring($pSig + 13, $pNf - $pSig - 13).Trim() } else { "" }
    $nf   = if ($pNf  -ge 0) { $raw.Substring($pNf + 11) } else { "" }

    if (-not [string]::IsNullOrWhiteSpace($tel)) { Check-IncomingCall $tel }
    if ($nf.Trim() -eq "___PH_NF_SAME___") { return }

    if (-not [string]::IsNullOrWhiteSpace($sig)) { $script:LastNotifSig = $sig }
    $items = Parse-PhoneNotificationsRaw $tel $nf
    Apply-SyncNotifsItems $items
}

function Apply-SyncNotifsItems($items) {
    try {
        Push-WinNotifs $items
        if ($script:SyncCtx -ne $null -and $script:SyncCtx.Win.IsVisible) {
            $nl = $script:SyncCtx.Win.FindName("NotifList")
            $nl.Items.Clear()
            if ($null -eq $items -or $items.Count -eq 0) {
                [void]$nl.Items.Add([PSCustomObject]@{ App = "System"; Title = $script:L.NoNotif; Text = $script:L.NoNotifSub })
            } else {
                foreach ($it in $items) { [void]$nl.Items.Add($it) }
            }
        }
    } catch {}
}

function Push-WinNotifs($items) {
    if (-not $script:NotifSeeded) {
        foreach ($n in $items) { [void]$script:SeenNotifs.Add($n.Key) }
        $script:NotifSeeded = $true; return
    }
    foreach ($n in $items) {
        if ($script:SeenNotifs.Add($n.Key)) {
            if ($script:DeskCtx -and $script:DeskCtx.Bar -and $script:DeskCtx.Bar.IsVisible) {
                try { Show-DynBarNotification $n.App $n.Title $n.Text } catch {}
            }
            if ($script:Cfg.WinNotif) {
                try {
                    $body = if ([string]::IsNullOrWhiteSpace($n.Text)) { $n.Title } else { $n.Text }
                    $script:TrayIcon.ShowBalloonTip(4000, "$($n.App) - $($n.Title)", $body, [System.Windows.Forms.ToolTipIcon]::Info)
                } catch {}
            }
        }
    }
}

function Ensure-AdbClip {
    $jar = Join-Path $global:BaseDir "clip.jar"; $bin = Join-Path $global:BaseDir "clip"
    $chk = Invoke-AdbSync "-s $($script:Target) shell ls /data/local/tmp/clip 2>/dev/null" 1500
    if ($chk -match "/data/local/tmp/clip") { return $true }
    if ((Test-Path $jar) -and (Test-Path $bin)) {
        Invoke-AdbSync "-s $($script:Target) push `"$jar`" /data/local/tmp/clip.jar" 3500 | Out-Null
        Invoke-AdbSync "-s $($script:Target) push `"$bin`" /data/local/tmp/clip" 3500 | Out-Null
        Invoke-AdbSync "-s $($script:Target) shell chmod 755 /data/local/tmp/clip" 2000 | Out-Null
        $script:PushedClipTmp = $true
        return $true
    }
    return $false
}

function Add-ClipHistoryItem([string]$txt) {
    if ([string]::IsNullOrWhiteSpace($txt) -or $null -eq $script:ClipHistory) { return }
    $clean = $txt.Trim()
    if ($clean.Length -gt 4000) { return }
    [void]$script:ClipHistory.Remove($clean)
    $script:ClipHistory.Insert(0, $clean)
    while ($script:ClipHistory.Count -gt 6) { $script:ClipHistory.RemoveAt($script:ClipHistory.Count - 1) }
}

function Push-TextToPhone([string]$text) {
    if ([string]::IsNullOrWhiteSpace($text)) { return $(if ($script:Cfg.Lang -eq "FA") { "متنی برای ارسال نیست" } else { "Nothing to send" }) }
    Add-ClipHistoryItem $text
    if (Ensure-AdbClip) {
        $b64 = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($text))
        $script:PushedClipTmp = $true
        Invoke-AdbSync "-s $($script:Target) shell `"echo '$b64' | base64 -d > /data/local/tmp/pc_clip.txt && /data/local/tmp/clip `"`$(cat /data/local/tmp/pc_clip.txt)`"`"" 2500 | Out-Null
        return $(if ($script:Cfg.Lang -eq "FA") { "✓ کلیپ‌بورد به گوشی ارسال شد" } else { "✓ Clipboard sent to phone" })
    }
    if ($script:ScProc -ne $null -and -not $script:ScProc.HasExited -and $script:ScProc.MainWindowHandle -ne [IntPtr]::Zero) {
        try { [System.Windows.Clipboard]::SetText($text) } catch {}
        [SyncFrameNative]::SendAltKey($script:ScProc.MainWindowHandle, 0x56, $false)
        return $(if ($script:Cfg.Lang -eq "FA") { "✓ از طریق scrcpy ارسال شد" } else { "✓ Sent via scrcpy" })
    }
    return $(if ($script:Cfg.Lang -eq "FA") { "برای ارسال در حالت سینک، clip و clip.jar را کنار برنامه بگذارید" } else { "Put clip & clip.jar in folder for Sync mode" })
}

function Push-ClipboardToPhone {
    if (-not [System.Windows.Clipboard]::ContainsText()) { return $(if ($script:Cfg.Lang -eq "FA") { "کلیپ‌بورد متنی ندارد" } else { "Clipboard is empty" }) }
    return (Push-TextToPhone ([System.Windows.Clipboard]::GetText()))
}

function Pull-LatestMedia([string]$kind) {
    if (-not (Test-Path $script:SyncDir)) { New-Item -ItemType Directory -Path $script:SyncDir -Force | Out-Null }
    $cmd = if ($kind -eq "shot") { "ls -t /sdcard/Pictures/Screenshots/* /sdcard/DCIM/Screenshots/* 2>/dev/null | head -n 1" }
           else { "ls -t /sdcard/DCIM/Camera/* 2>/dev/null | head -n 1" }
    $remote = (Invoke-AdbSync "-s $($script:Target) shell `"$cmd`"" 2500).Trim()
    if ([string]::IsNullOrWhiteSpace($remote) -or $remote -match "No such file") { return $(if ($script:Cfg.Lang -eq "FA") { "فایلی پیدا نشد" } else { "No file found" }) }
    $fname = [System.IO.Path]::GetFileName($remote); $local = Join-Path $script:SyncDir $fname
    Invoke-AdbSync "-s $($script:Target) pull `"$remote`" `"$local`"" 15000 | Out-Null
    if (Test-Path $local) { return "✓ $fname" }
    return $(if ($script:Cfg.Lang -eq "FA") { "خطا در دریافت فایل" } else { "Pull failed" })
}

function Push-FilesToPhone([string]$remoteDir = "/sdcard/Download") {
    $cleanDir = $remoteDir.TrimEnd('/')
    if (-not (Test-SafePhonePath $cleanDir)) { return $(if ($script:Cfg.Lang -eq "FA") { "مسیر مقصد مجاز نیست." } else { "Blocked unsafe target path." }) }
    $dlg = New-Object Microsoft.Win32.OpenFileDialog
    $dlg.Title = if ($script:Cfg.Lang -eq "FA") { "انتخاب فایل برای ارسال به $cleanDir" } else { "Select files to send to $cleanDir" }
    $dlg.Multiselect = $true
    if ($dlg.ShowDialog() -ne $true) { return "" }
    $c = 0
    foreach ($f in $dlg.FileNames) {
        $fn = [System.IO.Path]::GetFileName($f)
        Invoke-AdbSync "-s $($script:Target) push `"$f`" `"$cleanDir/$fn`"" 60000 | Out-Null
        Invoke-AdbAsync "-s $($script:Target) shell am broadcast -a android.intent.action.MEDIA_SCANNER_SCAN_FILE -d `"file://$cleanDir/$fn`""
        $c++
    }
    return $(if ($script:Cfg.Lang -eq "FA") { "✓ $c فایل به $cleanDir ارسال شد" } else { "✓ Sent $c file(s) to $cleanDir" })
}
#--- [/SUB-03.4] ---
#=== [/PART-03] ===

#=== [PART-04: WINDOWS-STYLE PHONE FILE EXPLORER] ===
#--- [SUB-04.1: DIRECTORY LISTING & ICONS] ---
function Get-FluentIcon([bool]$isDir, [string]$name) {
    if ($isDir) { return [char]0xE8B7 }
    $ext = [System.IO.Path]::GetExtension($name).ToLowerInvariant()
    if ($ext -in @(".jpg",".jpeg",".png",".webp",".gif")) { return [char]0xEB9F }
    if ($ext -in @(".mp3",".flac",".wav",".m4a",".ogg"))  { return [char]0xE8D6 }
    if ($ext -in @(".mp4",".mkv",".mov",".avi"))         { return [char]0xE714 }
    if ($ext -in @(".zip",".rar",".7z",".apk"))          { return [char]0xE7B8 }
    return [char]0xE8A5
}

function Get-FileTypeLabel([bool]$isDir, [string]$name) {
    if ($isDir) { return $(if ($script:Cfg.Lang -eq "FA") { "پوشه" } else { "Folder" }) }
    $ext = [System.IO.Path]::GetExtension($name).TrimStart('.').ToUpperInvariant()
    if ([string]::IsNullOrWhiteSpace($ext)) { return "FILE" }
    return $ext
}

function Parse-PhoneDirectoryRaw([string]$clean, [string]$raw) {
    $T = Get-ThemeTokens
    $dirs  = New-Object System.Collections.Generic.List[object]
    $files = New-Object System.Collections.Generic.List[object]
    $dirColor  = if ($T.IsGlass) { "#FF7DD3FC" } else { $T.Primary }
    $fileColor = $T.OnSurfaceVar

    foreach ($line in ($raw -split "`r?`n")) {
        $n = $line.Trim()
        if ([string]::IsNullOrWhiteSpace($n) -or $n -eq "./" -or $n -eq "../" -or $n -match '^ls:') { continue }
        $isDir = $n.EndsWith("/"); $name = $n.TrimEnd("/")
        if ([string]::IsNullOrWhiteSpace($name)) { continue }
        $obj = [PSCustomObject]@{
            IsDir    = $isDir
            Glyph    = (Get-FluentIcon $isDir $name)
            Color    = $(if($isDir){$dirColor}else{$fileColor})
            Name     = $name
            TypeTag  = (Get-FileTypeLabel $isDir $name)
            FullPath = "$clean/$name"
        }
        if ($isDir) { $dirs.Add($obj) } else { $files.Add($obj) }
    }

    $all = New-Object System.Collections.Generic.List[object]
    foreach ($d in ($dirs  | Sort-Object Name)) { $all.Add($d) }
    foreach ($f in ($files | Sort-Object Name)) { $all.Add($f) }
    return ,$all
}
#--- [/SUB-04.1] ---

#--- [SUB-04.2: WINDOWS-STYLE EXPLORER UI + TWO-WAY DRAG & DROP] ---
function script:Apply-FbFilter {
    $lst = $script:FbWin.FindName("LstFiles")
    $q   = $script:FbWin.FindName("TxtSearch").Text.Trim().ToLowerInvariant()
    $lst.Items.Clear()
    foreach ($it in $script:FbAllItems) {
        if ([string]::IsNullOrEmpty($q) -or $it.Name.ToLowerInvariant().Contains($q)) {
            [void]$lst.Items.Add($it)
        }
    }
    $script:FbWin.FindName("TxtFbStatus").Text = "$($lst.Items.Count) / $($script:FbAllItems.Count)  |  $($script:L.ExpDragTip)"
}

function script:Stop-FbJobs {
    if ($script:FbListJob) { Stop-BgAdbJob $script:FbListJob; $script:FbListJob = $null }
    if ($script:FbOpJob)   { Cancel-BgAdbCmd $script:FbOpJob; $script:FbOpJob   = $null }
    if ($script:FbSizeJob) { Stop-BgAdbJob $script:FbSizeJob; $script:FbSizeJob = $null; $script:FbVDragShown = $false }
    try { [SyncFrameVirtualDrag]::CancelAll() } catch {}
    $script:FbQueue = $null
    if ($script:FbWin) {
        try {
            $script:FbWin.FindName("TransferBar").Visibility = "Collapsed"
            $script:FbWin.FindName("PrgTransfer").IsIndeterminate = $false
            $script:FbWin.FindName("PrgTransfer").Value = 0
        } catch {}
    }
}

function script:Load-FbDir([string]$p) {
    $script:FbPath = if ([string]::IsNullOrWhiteSpace($p)) { "/sdcard" } else { $p.TrimEnd('/') }
    if (-not (Test-SafePhonePath $script:FbPath)) { $script:FbPath = "/sdcard" }
    $script:FbWin.FindName("TxtPath").Text = $script:FbPath
    $script:FbWin.FindName("TxtFbStatus").Text = if ($script:Cfg.Lang -eq "FA") { "در حال بارگذاری پوشه..." } else { "Loading folder..." }
    if ($script:FbListJob) { Stop-BgAdbJob $script:FbListJob; $script:FbListJob = $null }
    $esc = $script:FbPath.Replace("'", "'\''")
    $script:FbListTarget = $script:FbPath
    $script:FbListJob = Start-BgAdbShell $script:Target "ls -1p '$esc/' 2>/dev/null" 12000
}

function script:Start-FbAsyncQueue([object[]]$ops, [string]$doneMsg = "", [string]$openFolderAfter = "", [bool]$reloadAfter = $false) {
    if ($null -eq $ops -or $ops.Count -eq 0) { return }
    if ($script:FbOpJob -or $script:FbQueue) {
        $script:FbWin.FindName("TxtFbStatus").Text = if ($script:Cfg.Lang -eq "FA") { "یک انتقال در حال انجام است — ابتدا صبر کنید یا لغو بزنید." } else { "Transfer in progress — wait or click Cancel." }
        return
    }
    $script:FbQueue = @{
        Items = @($ops); Index = 0; Total = $ops.Count; Done = 0; Failed = 0
        DoneMsg = $doneMsg; OpenDir = $openFolderAfter; Reload = $reloadAfter
        CurBytesTotal = 0L; CurStartAt = [DateTime]::Now; LastProbeAt = [DateTime]::MinValue
    }
    $script:FbWin.FindName("TransferBar").Visibility = "Visible"
    $script:FbWin.FindName("PrgTransfer").Maximum    = 100
    $script:FbWin.FindName("PrgTransfer").Value      = 0
    Step-FbAsyncQueue
}

function script:Step-FbAsyncQueue {
    $q = $script:FbQueue
    if ($null -eq $q) { return }
    if ($script:FbSizeJob) { Stop-BgAdbJob $script:FbSizeJob; $script:FbSizeJob = $null; $script:FbVDragShown = $false }
    try { [SyncFrameVirtualDrag]::CancelAll() } catch {}
    if ($q.Index -ge $q.Total) {
        $doneCnt = $q.Done; $failCnt = $q.Failed; $openD = $q.OpenDir; $reld = $q.Reload; $dMsg = $q.DoneMsg
        $script:FbQueue = $null
        $script:FbWin.FindName("PrgTransfer").IsIndeterminate = $false
        $script:FbWin.FindName("PrgTransfer").Value = 100
        $script:FbWin.FindName("TransferBar").Visibility = "Collapsed"
        if ($reld) { Load-FbDir $script:FbPath }
        $finTxt = if ($dMsg) { $dMsg -f $doneCnt } else { "✓ $doneCnt" }
        if ($failCnt -gt 0) { $finTxt += " (⚠ $failCnt failed)" }
        $script:FbWin.FindName("TxtFbStatus").Text = $finTxt
        if ($openD -and (Test-Path $openD)) { Start-Process explorer.exe $openD }
        return
    }
    $it = $q.Items[$q.Index]
    $totBytes = 0L
    if ($it.Kind -eq "Push" -and $it.LocalPath -and (Test-Path $it.LocalPath -PathType Leaf)) {
        try { $totBytes = (Get-Item $it.LocalPath).Length } catch {}
    } elseif ($it.Kind -eq "Pull" -and -not $it.IsDir -and $it.RemotePath) {
        try {
            $escR = $it.RemotePath.Replace("'", "'\''")
            $sOut = (Invoke-AdbSync "-s $($script:Target) shell `"stat -c %s '$escR' 2>/dev/null`"" 1200).Trim()
            if ($sOut -match '^(\d+)$') { $totBytes = [long]$Matches[1] }
        } catch {}
    }
    $q.CurBytesTotal = $totBytes
    $q.CurStartAt    = [DateTime]::Now
    $q.LastProbeAt   = [DateTime]::MinValue

    $prg = $script:FbWin.FindName("PrgTransfer")
    $prg.Maximum = 100
    if ($totBytes -gt 0) { $prg.IsIndeterminate = $false; $prg.Value = 2 }
    else                 { $prg.IsIndeterminate = $true;  $prg.Value = 0 }

    $mbStr = if ($totBytes -ge 1048576) { " ($([Math]::Round($totBytes / 1MB, 1)) MB)" } elseif ($totBytes -gt 0) { " ($([Math]::Round($totBytes / 1KB, 0)) KB)" } else { "" }
    $script:FbWin.FindName("TxtTransferInfo").Text = "$($q.Index + 1)/$($q.Total)  —  $($it.Label)$mbStr"
    $script:FbOpJob = Start-BgAdbCmd $it.AdbArgs 300000
}

function Show-PhoneFileBrowser {
    $T = Get-ThemeTokens
    $icoFbFld = Get-PhoneHubIconXaml "Folder"  16 $T.Primary 1.9
    $icoFbRef = Get-PhoneHubIconXaml "Refresh" 13 $T.OnSurface 1.85
    $icoFbCl  = Get-PhoneHubIconXaml "Close"   11 $T.OnErrCont 2.0
    $sbStyle  = Get-ModernScrollBarStyleXaml $T
    [xml]$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="SyncFrame File Explorer" Width="780" Height="535"
        WindowStartupLocation="CenterScreen" WindowStyle="None"
        AllowsTransparency="True" Background="Transparent" ShowInTaskbar="True" Topmost="True"
        FontFamily="Segoe UI, Tahoma">
    <Border x:Name="RootDrop" AllowDrop="True" CornerRadius="$($T.CardRadius)" BorderThickness="1.3" Padding="15">
        <Border.Background>
            <LinearGradientBrush StartPoint="0,0" EndPoint="1,1">
                <GradientStop Color="$($T.WinBg)" Offset="0"/><GradientStop Color="$($T.WinBg2)" Offset="1"/>
            </LinearGradientBrush>
        </Border.Background>
        <Border.BorderBrush>
            <LinearGradientBrush StartPoint="0,0" EndPoint="1,1">
                <GradientStop Color="$($T.WinBorder)" Offset="0"/><GradientStop Color="$($T.WinBorder2)" Offset="1"/>
            </LinearGradientBrush>
        </Border.BorderBrush>
        <Border.Effect><DropShadowEffect BlurRadius="28" ShadowDepth="6" Opacity="0.58" Color="Black"/></Border.Effect>
        <Border.Resources>
            $sbStyle
            <Style x:Key="TBtn" TargetType="Button">
                <Setter Property="Height" Value="30"/><Setter Property="Padding" Value="10,0"/><Setter Property="Margin" Value="0,0,5,0"/>
                <Setter Property="Background" Value="$($T.SurfaceHigh)"/><Setter Property="Foreground" Value="$($T.OnSurface)"/>
                <Setter Property="BorderThickness" Value="0.8"/><Setter Property="BorderBrush" Value="$($T.WinBorder)"/>
                <Setter Property="FontSize" Value="11"/><Setter Property="Cursor" Value="Hand"/>
                <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button">
                    <Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="12" Padding="{TemplateBinding Padding}">
                        <Grid><Border x:Name="hov" Background="#22FFFFFF" CornerRadius="12" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid>
                    </Border>
                    <ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers>
                </ControlTemplate></Setter.Value></Setter>
            </Style>
            <Style x:Key="NavBtn" TargetType="Button">
                <Setter Property="Height" Value="32"/><Setter Property="Margin" Value="0,1.5"/><Setter Property="HorizontalContentAlignment" Value="Left"/>
                <Setter Property="Background" Value="Transparent"/><Setter Property="Foreground" Value="$($T.OnSurface)"/>
                <Setter Property="BorderThickness" Value="0"/><Setter Property="FontSize" Value="11.5"/><Setter Property="Cursor" Value="Hand"/>
                <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button">
                    <Border x:Name="bd" Background="{TemplateBinding Background}" CornerRadius="10" Padding="9,0">
                        <ContentPresenter VerticalAlignment="Center" HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}"/>
                    </Border>
                    <ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="bd" Property="Background" Value="$($T.SurfaceHigh)"/></Trigger></ControlTemplate.Triggers>
                </ControlTemplate></Setter.Value></Setter>
            </Style>
        </Border.Resources>
        <Grid>
            <Grid.RowDefinitions>
                <RowDefinition Height="Auto"/><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/>
                <RowDefinition Height="*"/><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/>
            </Grid.RowDefinitions>

            <Grid Grid.Row="0" Margin="0,0,0,10" Cursor="SizeAll">
                <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                    <Grid Margin="0,0,8,0" VerticalAlignment="Center">$icoFbFld</Grid>
                    <TextBlock x:Name="LblTitle" Foreground="$($T.OnSurface)" FontSize="15" FontWeight="Bold" VerticalAlignment="Center"/>
                </StackPanel>
                <Button x:Name="BtnClose" HorizontalAlignment="Right" Width="30" Height="30" Background="$($T.ErrCont)" Style="{StaticResource TBtn}" Padding="0" Margin="0">$icoFbCl</Button>
            </Grid>

            <Grid Grid.Row="1" Margin="0,0,0,8">
                <Grid.ColumnDefinitions><ColumnDefinition Width="Auto"/><ColumnDefinition Width="*"/><ColumnDefinition Width="175"/></Grid.ColumnDefinitions>
                <StackPanel Grid.Column="0" Orientation="Horizontal">
                    <Button x:Name="BtnUp"      Style="{StaticResource TBtn}" Background="$($T.PrimaryCont)" Foreground="$($T.OnPrimaryCont)"/>
                    <Button x:Name="BtnRef" Width="32" Padding="0" Style="{StaticResource TBtn}">$icoFbRef</Button>
                    <Button x:Name="BtnNewDir"  Style="{StaticResource TBtn}"/>
                    <Button x:Name="BtnDel"     Style="{StaticResource TBtn}" Background="$($T.ErrCont)" Foreground="$($T.OnErrCont)" BorderThickness="0"/>
                    <Button x:Name="BtnPullSel" Style="{StaticResource TBtn}" Background="$($T.Primary)" Foreground="$($T.OnPrimary)" BorderThickness="0" FontWeight="SemiBold"/>
                    <Button x:Name="BtnPushCur" Style="{StaticResource TBtn}" Background="$($T.PrimaryCont)" Foreground="$($T.OnPrimaryCont)" BorderThickness="0" FontWeight="SemiBold"/>
                </StackPanel>
                <TextBox x:Name="TxtPath" Grid.Column="1" Height="30" Background="$($T.SurfaceLow)" Foreground="$($T.Primary)" BorderBrush="$($T.WinBorder)" BorderThickness="0.9" Padding="9,5" Margin="4,0,6,0" FontSize="11.5" VerticalContentAlignment="Center">
                    <TextBox.Resources><Style TargetType="Border"><Setter Property="CornerRadius" Value="10"/></Style></TextBox.Resources>
                </TextBox>
                <Grid Grid.Column="2">
                    <TextBox x:Name="TxtSearch" Height="30" Background="$($T.SurfaceLow)" Foreground="$($T.OnSurface)" BorderBrush="$($T.WinBorder)" BorderThickness="0.9" Padding="9,5" FontSize="11" VerticalContentAlignment="Center">
                        <TextBox.Resources><Style TargetType="Border"><Setter Property="CornerRadius" Value="10"/></Style></TextBox.Resources>
                    </TextBox>
                    <TextBlock x:Name="LblSearchPh" Foreground="$($T.OnSurfaceVar)" Opacity="0.6" FontSize="10.5" Margin="11,0" VerticalAlignment="Center" IsHitTestVisible="False"/>
                </Grid>
            </Grid>

            <Border x:Name="NewDirBar" Grid.Row="2" Visibility="Collapsed" Background="$($T.SurfaceCont)" BorderBrush="$($T.WinBorder)" BorderThickness="0.8" CornerRadius="12" Padding="8,6" Margin="0,0,0,8">
                <Grid>
                    <Grid.ColumnDefinitions><ColumnDefinition Width="Auto"/><ColumnDefinition Width="*"/><ColumnDefinition Width="Auto"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
                    <TextBlock x:Name="LblNewDir" Grid.Column="0" Foreground="$($T.OnSurface)" FontSize="11" VerticalAlignment="Center" Margin="4,0,8,0"/>
                    <TextBox x:Name="TxtNewDir" Grid.Column="1" Height="28" Background="$($T.SurfaceLow)" Foreground="$($T.OnSurface)" BorderBrush="$($T.WinBorder)" Padding="8,4" FontSize="11.5"/>
                    <Button x:Name="BtnCreateDirOk" Grid.Column="2" Content="✓" Width="32" Height="28" Margin="6,0,0,0" Background="$($T.Primary)" Foreground="$($T.OnPrimary)" Style="{StaticResource TBtn}" Padding="0"/>
                    <Button x:Name="BtnCreateDirNo" Grid.Column="3" Content="✕" Width="32" Height="28" Margin="4,0,0,0" Style="{StaticResource TBtn}" Padding="0"/>
                </Grid>
            </Border>

            <Grid Grid.Row="3" Margin="0,0,0,8">
                <Grid.ColumnDefinitions><ColumnDefinition Width="165"/><ColumnDefinition Width="10"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>

                <Border Grid.Column="0" Background="$($T.SurfaceCont)" CornerRadius="16" BorderBrush="$($T.WinBorder)" BorderThickness="0.8" Padding="8">
                    <StackPanel>
                        <TextBlock x:Name="LblQuick" Foreground="$($T.OnSurfaceVar)" FontSize="10.5" FontWeight="SemiBold" Margin="6,2,6,6"/>
                        <Button x:Name="NavSdcard" Style="{StaticResource NavBtn}"><StackPanel Orientation="Horizontal"><TextBlock Text="&#xE8EA;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" Foreground="$($T.Primary)" Margin="0,0,8,0" VerticalAlignment="Center"/><TextBlock Text="Internal Storage"/></StackPanel></Button>
                        <Button x:Name="NavDl"     Style="{StaticResource NavBtn}"><StackPanel Orientation="Horizontal"><TextBlock Text="&#xE896;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" Foreground="$($T.Primary)" Margin="0,0,8,0" VerticalAlignment="Center"/><TextBlock Text="Download"/></StackPanel></Button>
                        <Button x:Name="NavCam"    Style="{StaticResource NavBtn}"><StackPanel Orientation="Horizontal"><TextBlock Text="&#xE722;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" Foreground="$($T.Primary)" Margin="0,0,8,0" VerticalAlignment="Center"/><TextBlock Text="Camera"/></StackPanel></Button>
                        <Button x:Name="NavShot"   Style="{StaticResource NavBtn}"><StackPanel Orientation="Horizontal"><TextBlock Text="&#xEB9F;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" Foreground="$($T.Primary)" Margin="0,0,8,0" VerticalAlignment="Center"/><TextBlock Text="Screenshots"/></StackPanel></Button>
                        <Button x:Name="NavMus"    Style="{StaticResource NavBtn}"><StackPanel Orientation="Horizontal"><TextBlock Text="&#xE8D6;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" Foreground="$($T.Primary)" Margin="0,0,8,0" VerticalAlignment="Center"/><TextBlock Text="Music"/></StackPanel></Button>
                        <Button x:Name="NavDocs"   Style="{StaticResource NavBtn}"><StackPanel Orientation="Horizontal"><TextBlock Text="&#xE8A5;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" Foreground="$($T.Primary)" Margin="0,0,8,0" VerticalAlignment="Center"/><TextBlock Text="Documents"/></StackPanel></Button>
                        <Button x:Name="NavMov"    Style="{StaticResource NavBtn}"><StackPanel Orientation="Horizontal"><TextBlock Text="&#xE714;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" Foreground="$($T.Primary)" Margin="0,0,8,0" VerticalAlignment="Center"/><TextBlock Text="Movies"/></StackPanel></Button>
                        <Button x:Name="NavPic"    Style="{StaticResource NavBtn}"><StackPanel Orientation="Horizontal"><TextBlock Text="&#xE91B;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" Foreground="$($T.Primary)" Margin="0,0,8,0" VerticalAlignment="Center"/><TextBlock Text="Pictures"/></StackPanel></Button>
                    </StackPanel>
                </Border>

                <Border Grid.Column="2" Background="$($T.ListBg)" CornerRadius="16" BorderBrush="$($T.WinBorder)" BorderThickness="0.8" Padding="5">
                    <Grid>
                        <ListBox x:Name="LstFiles" Background="Transparent" BorderThickness="0" SelectionMode="Extended" Foreground="$($T.OnSurface)" ScrollViewer.HorizontalScrollBarVisibility="Disabled">
                            <ListBox.ItemContainerStyle>
                                <Style TargetType="ListBoxItem">
                                    <Setter Property="HorizontalContentAlignment" Value="Stretch"/><Setter Property="Padding" Value="9,6"/><Setter Property="Margin" Value="0,1"/><Setter Property="Background" Value="Transparent"/>
                                    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ListBoxItem">
                                        <Border x:Name="bd" Background="{TemplateBinding Background}" CornerRadius="10" Padding="{TemplateBinding Padding}"><ContentPresenter/></Border>
                                        <ControlTemplate.Triggers>
                                            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="bd" Property="Background" Value="$($T.SurfaceHigh)"/></Trigger>
                                            <Trigger Property="IsSelected" Value="True"><Setter TargetName="bd" Property="Background" Value="$($T.PrimaryCont)"/></Trigger>
                                        </ControlTemplate.Triggers>
                                    </ControlTemplate></Setter.Value></Setter>
                                </Style>
                            </ListBox.ItemContainerStyle>
                            <ListBox.ItemTemplate>
                                <DataTemplate>
                                    <Grid>
                                        <Grid.ColumnDefinitions><ColumnDefinition Width="26"/><ColumnDefinition Width="*"/><ColumnDefinition Width="64"/></Grid.ColumnDefinitions>
                                        <TextBlock Grid.Column="0" Text="{Binding Glyph}" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" Foreground="{Binding Color}" FontSize="14.5" VerticalAlignment="Center"/>
                                        <TextBlock Grid.Column="1" Text="{Binding Name}" Foreground="$($T.OnSurface)" FontSize="12" VerticalAlignment="Center" TextTrimming="CharacterEllipsis"/>
                                        <TextBlock Grid.Column="2" Text="{Binding TypeTag}" Foreground="$($T.OnSurfaceVar)" FontSize="10" HorizontalAlignment="Right" VerticalAlignment="Center" Opacity="0.78"/>
                                    </Grid>
                                </DataTemplate>
                            </ListBox.ItemTemplate>
                        </ListBox>

                        <Border x:Name="DropOverlay" Visibility="Collapsed" Background="#D8101828" CornerRadius="14" BorderBrush="$($T.Primary)" BorderThickness="2" IsHitTestVisible="False">
                            <StackPanel VerticalAlignment="Center" HorizontalAlignment="Center">
                                <TextBlock Text="&#xE898;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" Foreground="$($T.Primary)" FontSize="36" HorizontalAlignment="Center" Margin="0,0,0,8"/>
                                <TextBlock x:Name="LblDropHint" Foreground="White" FontSize="13" FontWeight="SemiBold" HorizontalAlignment="Center"/>
                            </StackPanel>
                        </Border>
                    </Grid>
                </Border>
            </Grid>

            <Border x:Name="TransferBar" Grid.Row="4" Visibility="Collapsed" Background="$($T.SurfaceCont)" BorderBrush="$($T.WinBorder2)" BorderThickness="0.8" CornerRadius="12" Padding="10,6" Margin="0,0,0,6">
                <Grid>
                    <Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="10"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
                    <StackPanel Grid.Column="0" VerticalAlignment="Center">
                        <TextBlock x:Name="TxtTransferInfo" Text="..." Foreground="$($T.OnSurface)" FontSize="10.5" FontWeight="SemiBold" TextTrimming="CharacterEllipsis" Margin="0,0,0,4"/>
                        <ProgressBar x:Name="PrgTransfer" Minimum="0" Maximum="1" Value="0" Height="6" Background="$($T.SurfaceLow)" Foreground="$($T.Primary)" BorderThickness="0"/>
                    </StackPanel>
                    <Button x:Name="BtnCancelTransfer" Grid.Column="2" Height="28" Padding="12,0" Margin="0" Background="$($T.ErrCont)" Foreground="$($T.OnErrCont)" BorderThickness="0" FontWeight="SemiBold" Style="{StaticResource TBtn}"/>
                </Grid>
            </Border>
            <TextBlock x:Name="TxtFbStatus" Grid.Row="5" Foreground="$($T.OnSurfaceVar)" FontSize="10.5" TextTrimming="CharacterEllipsis"/>
        </Grid>
    </Border>
</Window>
"@
    $script:FbWin       = [Windows.Markup.XamlReader]::Load((New-Object System.Xml.XmlNodeReader $xaml))
    $script:FbPath      = "/sdcard"
    $script:FbAllItems  = New-Object System.Collections.Generic.List[object]
    $script:FbDragReady = $false
    $script:FbDragPt    = New-Object System.Windows.Point(0,0)
    $script:FbListJob   = $null; $script:FbListTarget = "/sdcard"
    $script:FbOpJob     = $null; $script:FbQueue      = $null; $script:FbSizeJob = $null; $script:FbVDragShown = $false

    Apply-WindowGlass $script:FbWin
    $script:FbWin.Add_MouseLeftButtonDown({ Safe-DragWindow $script:FbWin $_.OriginalSource })

    $script:FbWin.FindName("LblTitle").Text      = $script:L.FbTitle
    $script:FbWin.FindName("BtnUp").Content      = $script:L.FbUp
    $script:FbWin.FindName("BtnNewDir").Content  = $script:L.ExpNewDir
    $script:FbWin.FindName("BtnDel").Content     = $script:L.ExpDel
    $script:FbWin.FindName("BtnPullSel").Content = $script:L.FbPull
    $script:FbWin.FindName("BtnPushCur").Content = $script:L.FbPush
    $script:FbWin.FindName("LblQuick").Text      = $script:L.ExpQuick
    $script:FbWin.FindName("LblSearchPh").Text   = $script:L.ExpSearch
    $script:FbWin.FindName("LblNewDir").Text     = $script:L.ExpNewDirHint
    $script:FbWin.FindName("LblDropHint").Text   = $script:L.ExpDropHint
    $script:FbWin.FindName("BtnCancelTransfer").Content = if ($script:Cfg.Lang -eq "FA") { "لغو" } else { "Cancel" }
    $script:FbWin.FindName("BtnCancelTransfer").Add_Click({ Stop-FbJobs; $script:FbWin.FindName("TxtFbStatus").Text = if ($script:Cfg.Lang -eq "FA") { "عملیات لغو شد." } else { "Transfer cancelled." } })
    $script:FbWin.FindName("TxtFbStatus").FlowDirection = $script:L.Dir

    $script:FbWin.FindName("BtnClose").Add_Click({  $script:FbWin.Close() })
    $script:FbWin.FindName("NavSdcard").Add_Click({ Load-FbDir "/sdcard" })
    $script:FbWin.FindName("NavDl").Add_Click({     Load-FbDir "/sdcard/Download" })
    $script:FbWin.FindName("NavCam").Add_Click({    Load-FbDir "/sdcard/DCIM/Camera" })
    $script:FbWin.FindName("NavShot").Add_Click({   Load-FbDir "/sdcard/Pictures/Screenshots" })
    $script:FbWin.FindName("NavMus").Add_Click({    Load-FbDir "/sdcard/Music" })
    $script:FbWin.FindName("NavDocs").Add_Click({   Load-FbDir "/sdcard/Documents" })
    $script:FbWin.FindName("NavMov").Add_Click({    Load-FbDir "/sdcard/Movies" })
    $script:FbWin.FindName("NavPic").Add_Click({    Load-FbDir "/sdcard/Pictures" })
    $script:FbWin.FindName("BtnRef").Add_Click({    Load-FbDir $script:FbPath })
    $script:FbWin.FindName("BtnUp").Add_Click({
        if ($script:FbPath -ne "/sdcard" -and $script:FbPath.Contains("/")) {
            $parent = $script:FbPath.Substring(0, $script:FbPath.LastIndexOf('/'))
            if ([string]::IsNullOrWhiteSpace($parent)) { $parent = "/sdcard" }
            Load-FbDir $parent
        }
    })

    $script:FbWin.FindName("TxtPath").Add_KeyDown({
        param($s,$e)
        if ($e.Key -eq [System.Windows.Input.Key]::Enter) { Load-FbDir $s.Text.Trim() }
    })

    $script:FbWin.FindName("TxtSearch").Add_TextChanged({
        $script:FbWin.FindName("LblSearchPh").Visibility = if ([string]::IsNullOrEmpty($script:FbWin.FindName("TxtSearch").Text)) { "Visible" } else { "Collapsed" }
        Apply-FbFilter
    })

    $script:FbWin.FindName("BtnNewDir").Add_Click({
        $script:FbWin.FindName("NewDirBar").Visibility = "Visible"
        $script:FbWin.FindName("TxtNewDir").Text = ""
        $script:FbWin.FindName("TxtNewDir").Focus() | Out-Null
    })
    $script:FbWin.FindName("BtnCreateDirNo").Add_Click({ $script:FbWin.FindName("NewDirBar").Visibility = "Collapsed" })
    $script:FbWin.FindName("BtnCreateDirOk").Add_Click({
        $dn = $script:FbWin.FindName("TxtNewDir").Text.Trim()
        if ([string]::IsNullOrWhiteSpace($dn) -or $dn -match '[/\\:*?"<>|`$]' -or $dn -eq '.' -or $dn -eq '..') {
            $script:FbWin.FindName("TxtFbStatus").Text = if ($script:Cfg.Lang -eq "FA") { "نام پوشه نامعتبر است." } else { "Invalid folder name." }
            return
        }
        $targetDir = $script:FbPath.TrimEnd('/') + "/" + $dn
        if (-not (Test-SafePhonePath $targetDir)) {
            $script:FbWin.FindName("TxtFbStatus").Text = if ($script:Cfg.Lang -eq "FA") { "مسیر مجاز نیست." } else { "Path blocked by safety guard." }
            return
        }
        $escP = $targetDir.Replace("'", "'\''")
        Invoke-AdbSync "-s $($script:Target) shell mkdir -p '$escP'" 3000 | Out-Null
        $script:FbWin.FindName("NewDirBar").Visibility = "Collapsed"
        Load-FbDir $script:FbPath
    })

    $script:FbWin.FindName("BtnDel").Add_Click({
        $lst = $script:FbWin.FindName("LstFiles")
        if ($lst.SelectedItems.Count -eq 0) { $script:FbWin.FindName("TxtFbStatus").Text = $script:L.FbSelectFirst; return }
        $ans = [System.Windows.MessageBox]::Show($script:L.ExpConfirmDel, $script:L.FbTitle, "YesNo", "Warning")
        if ($ans -ne "Yes") { return }
        $ops = New-Object System.Collections.Generic.List[object]; $blocked = 0
        foreach ($it in @($lst.SelectedItems)) {
            if (-not (Test-SafeDeletePath $it.FullPath)) { $blocked++; Write-PhoneHubLog "WARN" "FileSafety" "Blocked unsafe delete path" $it.FullPath; continue }
            $escP = $it.FullPath.Replace("'", "'\''")
            $ops.Add([PSCustomObject]@{ Kind="Del"; IsDir=$false; LocalPath=""; RemotePath=$it.FullPath; Label = "Delete: $($it.Name)"; AdbArgs = "-s $($script:Target) shell rm -rf '$escP'"; PostScan = "" })
        }
        if ($ops.Count -gt 0) {
            $msg = if ($script:Cfg.Lang -eq "FA") { "✓ {0} مورد حذف شد" } else { "✓ Deleted {0} item(s)" }
            Start-FbAsyncQueue ($ops.ToArray()) $msg "" $true
        } elseif ($blocked -gt 0) {
            $script:FbWin.FindName("TxtFbStatus").Text = if ($script:Cfg.Lang -eq "FA") { "⚠ حذف مسیر محافظت‌شده مسدود شد." } else { "⚠ Blocked protected path." }
        }
    })

    $lst = $script:FbWin.FindName("LstFiles")
    $lst.Add_MouseDoubleClick({
        $sel = $script:FbWin.FindName("LstFiles").SelectedItem
        if ($sel -and $sel.IsDir) { $script:FbWin.FindName("TxtSearch").Text = ""; Load-FbDir $sel.FullPath }
    })

    $lst.Add_PreviewMouseLeftButtonDown({
        param($s,$e)
        $cur = $e.OriginalSource
        $inItem = $false
        while ($cur -ne $null) {
            if ($cur -is [System.Windows.Controls.Primitives.ScrollBar] -or $cur -is [System.Windows.Controls.Primitives.Thumb]) { $script:FbDragReady = $false; return }
            if ($cur -is [System.Windows.Controls.ListBoxItem]) { $inItem = $true; break }
            if ($cur -is [System.Windows.Media.Visual] -or $cur -is [System.Windows.Media.Media3D.Visual3D]) { $cur = [System.Windows.Media.VisualTreeHelper]::GetParent($cur) }
            else { $cur = [System.Windows.LogicalTreeHelper]::GetParent($cur) }
        }
        if ($inItem) { $script:FbDragPt = $e.GetPosition($s); $script:FbDragReady = $true } else { $script:FbDragReady = $false }
    })
    $lst.Add_PreviewMouseLeftButtonUp({ $script:FbDragReady = $false })
    $lst.Add_PreviewMouseMove({
        param($s,$e)
        if (-not $script:FbDragReady -or $e.LeftButton -ne [System.Windows.Input.MouseButtonState]::Pressed) { return }
        $pt = $e.GetPosition($s)
        if ([Math]::Abs($pt.X - $script:FbDragPt.X) -lt 14 -and [Math]::Abs($pt.Y - $script:FbDragPt.Y) -lt 14) { return }
        $script:FbDragReady = $false
        $selItems = @($s.SelectedItems)
        if ($selItems.Count -eq 0) { return }

        # اگر پوشه انتخاب شده، به‌جای فریز کردن موس، فوراً با صف غیرمسدودکننده و نوار پیشرفت به دسکتاپ دریافت کن
        $hasDir = (@($selItems | Where-Object { $_.IsDir })).Count -gt 0
        if ($hasDir) {
            $deskDir = [Environment]::GetFolderPath("Desktop")
            $ops = New-Object System.Collections.Generic.List[object]
            foreach ($item in $selItems) {
                $ops.Add([PSCustomObject]@{ Kind="Pull"; IsDir=[bool]$item.IsDir; LocalPath=(Join-Path $deskDir $item.Name); RemotePath=$item.FullPath; Label="Pull -> Desktop: $($item.Name)"; AdbArgs="-s $($script:Target) pull `"$($item.FullPath)`" `"$deskDir`""; PostScan="" })
            }
            $msg = if ($script:Cfg.Lang -eq "FA") { "✓ {0} مورد روی دسکتاپ ذخیره شد" } else { "✓ Pulled {0} item(s) to Desktop" }
            Start-FbAsyncQueue ($ops.ToArray()) $msg "" $false
            return
        }

        # برای فایل‌ها: درگ مجازی فوری (0ms بدون نگه داشتن کلیک موس!) با استریم مستقیم به Explorer و نوار پیشرفت خود ویندوز
        try {
            $names = New-Object 'string[]' $selItems.Count
            $paths = New-Object 'string[]' $selItems.Count
            $sizes = New-Object 'long[]'   $selItems.Count
            $statCmdParts = New-Object System.Collections.Generic.List[string]
            for ($i = 0; $i -lt $selItems.Count; $i++) {
                $names[$i] = $selItems[$i].Name
                $paths[$i] = $selItems[$i].FullPath
                $escR = $selItems[$i].FullPath.Replace("'", "'\''")
                $statCmdParts.Add("stat -c %s '$escR' 2>/dev/null || echo 0")
            }
            $szRaw = (Invoke-AdbSync "-s $($script:Target) shell `"$($statCmdParts -join '; ')`"" 1200) -split "`r?`n"
            for ($i = 0; $i -lt $selItems.Count; $i++) {
                if ($i -lt $szRaw.Count -and $szRaw[$i].Trim() -match '^(\d+)$') { $sizes[$i] = [long]$Matches[1] }
            }
            $script:FbWin.FindName("TxtFbStatus").Text = if ($script:Cfg.Lang -eq "FA") { "فایل را روی دسکتاپ یا پوشه ویندوز رها کن (غیرمسدودکننده و پرسرعت)..." } else { "Drop on Desktop or any Windows folder (async & fast)..." }
            $dr = [SyncFrameVirtualDrag]::StartAsyncDrag($script:AdbPath, $script:Target, $names, $paths, $sizes)
            if ($dr -eq 0x00040100) {
                $script:FbWin.FindName("TxtFbStatus").Text = if ($script:Cfg.Lang -eq "FA") { "انتقال پس‌زمینه آغاز شد — برنامه کاملاً آزاد است." } else { "Background transfer started — UI stays responsive." }
            } else {
                $script:FbWin.FindName("TxtFbStatus").Text = if ($script:Cfg.Lang -eq "FA") { "انتقال لغو شد." } else { "Drag cancelled." }
            }
        } catch {
            Write-PhoneHubException "VirtualDrag" $_ $false
        }
    })

    $rootDrop = $script:FbWin.FindName("RootDrop")
    $rootDrop.Add_PreviewDragOver({
        param($s,$e)
        if ($e.Data.GetDataPresent([System.Windows.DataFormats]::FileDrop)) {
            $e.Effects = [System.Windows.DragDropEffects]::Copy
            $script:FbWin.FindName("DropOverlay").Visibility = "Visible"
            $e.Handled = $true
        }
    })
    $rootDrop.Add_PreviewDragLeave({ $script:FbWin.FindName("DropOverlay").Visibility = "Collapsed" })
    $rootDrop.Add_Drop({
        param($s,$e)
        $script:FbWin.FindName("DropOverlay").Visibility = "Collapsed"
        if (-not $e.Data.GetDataPresent([System.Windows.DataFormats]::FileDrop)) { return }
        $paths = $e.Data.GetData([System.Windows.DataFormats]::FileDrop)
        if (-not $paths -or $paths.Length -eq 0) { return }
        $cleanDir = $script:FbPath.TrimEnd('/')
        if (-not (Test-SafePhonePath $cleanDir)) { return }
        $ops = New-Object System.Collections.Generic.List[object]
        foreach ($p in $paths) {
            $fn = [System.IO.Path]::GetFileName($p)
            $ops.Add([PSCustomObject]@{ Kind="Push"; IsDir=(Test-Path $p -PathType Container); LocalPath=$p; RemotePath="$cleanDir/$fn"; Label = "Push: $fn"; AdbArgs = "-s $($script:Target) push `"$p`" `"$cleanDir/$fn`""; PostScan = "$cleanDir/$fn" })
        }
        $msg = if ($script:Cfg.Lang -eq "FA") { "✓ {0} مورد به گوشی منتقل شد" } else { "✓ Pushed {0} item(s) to phone" }
        Start-FbAsyncQueue ($ops.ToArray()) $msg "" $true
    })

    $script:FbWin.FindName("BtnPullSel").Add_Click({
        $l = $script:FbWin.FindName("LstFiles")
        if ($l.SelectedItems.Count -eq 0) { $script:FbWin.FindName("TxtFbStatus").Text = $script:L.FbSelectFirst; return }
        if (-not (Test-Path $script:SyncDir)) { New-Item -ItemType Directory -Path $script:SyncDir -Force | Out-Null }
        $fbd = New-Object System.Windows.Forms.FolderBrowserDialog
        $fbd.Description = $script:L.FbPull; $fbd.SelectedPath = $script:SyncDir
        if ($fbd.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK) { return }
        $dest = $fbd.SelectedPath
        $ops = New-Object System.Collections.Generic.List[object]
        foreach ($item in @($l.SelectedItems)) {
            $ops.Add([PSCustomObject]@{ Kind="Pull"; IsDir=[bool]$item.IsDir; LocalPath=(Join-Path $dest $item.Name); RemotePath=$item.FullPath; Label = "Pull: $($item.Name)"; AdbArgs = "-s $($script:Target) pull `"$($item.FullPath)`" `"$dest`""; PostScan = "" })
        }
        $msg = if ($script:Cfg.Lang -eq "FA") { "✓ {0} مورد به $dest منتقل شد" } else { "✓ Pulled {0} item(s) to $dest" }
        Start-FbAsyncQueue ($ops.ToArray()) $msg $dest $false
    })

    $script:FbWin.FindName("BtnPushCur").Add_Click({
        $cleanDir = $script:FbPath.TrimEnd('/')
        if (-not (Test-SafePhonePath $cleanDir)) { return }
        $dlg = New-Object Microsoft.Win32.OpenFileDialog
        $dlg.Title = if ($script:Cfg.Lang -eq "FA") { "انتخاب فایل برای ارسال به $cleanDir" } else { "Select files to send to $cleanDir" }
        $dlg.Multiselect = $true
        if ($dlg.ShowDialog() -ne $true) { return }
        $ops = New-Object System.Collections.Generic.List[object]
        foreach ($f in $dlg.FileNames) {
            $fn = [System.IO.Path]::GetFileName($f)
            $ops.Add([PSCustomObject]@{ Kind="Push"; IsDir=$false; LocalPath=$f; RemotePath="$cleanDir/$fn"; Label = "Push: $fn"; AdbArgs = "-s $($script:Target) push `"$f`" `"$cleanDir/$fn`""; PostScan = "$cleanDir/$fn" })
        }
        $msg = if ($script:Cfg.Lang -eq "FA") { "✓ {0} فایل به $cleanDir ارسال شد" } else { "✓ Sent {0} file(s) to $cleanDir" }
        Start-FbAsyncQueue ($ops.ToArray()) $msg "" $true
    })

    $script:FbAsyncTimer = New-Object System.Windows.Threading.DispatcherTimer
    $script:FbAsyncTimer.Interval = [TimeSpan]::FromMilliseconds(120)
    $script:FbAsyncTimer.Add_Tick({
        try {
            if ($null -ne $script:FbListJob) {
                $c = Try-CollectBgAdb $script:FbListJob
                if ($c.Done) {
                    $script:FbListJob = $null
                    $script:FbAllItems = Parse-PhoneDirectoryRaw $script:FbListTarget $c.Output
                    Apply-FbFilter
                }
            }
            if ($null -ne $script:FbSizeJob) {
                $sc = Try-CollectBgAdb $script:FbSizeJob
                if ($sc.Done) {
                    $script:FbSizeJob = $null; $script:FbVDragShown = $false
                    if ($script:FbQueue -and $script:FbQueue.CurBytesTotal -gt 0 -and $sc.Output.Trim() -match '^(\d+)$') {
                        $curB = [long]$Matches[1]
                        $totB = $script:FbQueue.CurBytesTotal
                        $pct  = [Math]::Max(2, [Math]::Min(99, [int][Math]::Round(($curB / [double]$totB) * 100.0)))
                        $sec  = [Math]::Max(0.2, ([DateTime]::Now - $script:FbQueue.CurStartAt).TotalSeconds)
                        $spd  = [Math]::Round(($curB / 1MB) / $sec, 1)
                        $curIt = $script:FbQueue.Items[$script:FbQueue.Index]
                        $script:FbWin.FindName("PrgTransfer").IsIndeterminate = $false
                        $script:FbWin.FindName("PrgTransfer").Value = $pct
                        $script:FbWin.FindName("TxtTransferInfo").Text = "$($script:FbQueue.Index + 1)/$($script:FbQueue.Total)  —  $($curIt.Label)  •  $pct%  ($spd MB/s)"
                    }
                }
            }
            if ($null -ne $script:FbOpJob) {
                $c2 = Try-CollectBgAdbCmd $script:FbOpJob
                if ($c2.Done) {
                    $script:FbOpJob = $null
                    if ($script:FbSizeJob) { Stop-BgAdbJob $script:FbSizeJob; $script:FbSizeJob = $null; $script:FbVDragShown = $false }
    try { [SyncFrameVirtualDrag]::CancelAll() } catch {}
                    if ($script:FbQueue) {
                        $curIt = $script:FbQueue.Items[$script:FbQueue.Index]
                        if ($c2.Result.Success) {
                            $script:FbQueue.Done++
                            if ($curIt.PostScan) {
                                Invoke-AdbAsync "-s $($script:Target) shell am broadcast -a android.intent.action.MEDIA_SCANNER_SCAN_FILE -d `"file://$($curIt.PostScan)`""
                            }
                        } else { $script:FbQueue.Failed++ }
                        $script:FbQueue.Index++
                        Step-FbAsyncQueue
                    }
                } elseif ($script:FbQueue -and $script:FbQueue.CurBytesTotal -gt 0) {
                    $curIt = $script:FbQueue.Items[$script:FbQueue.Index]
                    $totB  = $script:FbQueue.CurBytesTotal
                    if ($curIt.Kind -eq "Pull" -and $curIt.LocalPath -and (Test-Path $curIt.LocalPath -PathType Leaf)) {
                        try {
                            $curB = (Get-Item $curIt.LocalPath).Length
                            $pct  = [Math]::Max(2, [Math]::Min(99, [int][Math]::Round(($curB / [double]$totB) * 100.0)))
                            $sec  = [Math]::Max(0.2, ([DateTime]::Now - $script:FbQueue.CurStartAt).TotalSeconds)
                            $spd  = [Math]::Round(($curB / 1MB) / $sec, 1)
                            $script:FbWin.FindName("PrgTransfer").IsIndeterminate = $false
                            $script:FbWin.FindName("PrgTransfer").Value = $pct
                            $script:FbWin.FindName("TxtTransferInfo").Text = "$($script:FbQueue.Index + 1)/$($script:FbQueue.Total)  —  $($curIt.Label)  •  $pct%  ($spd MB/s)"
                        } catch {}
                    } elseif ($curIt.Kind -eq "Push" -and $null -eq $script:FbSizeJob -and ([DateTime]::Now - $script:FbQueue.LastProbeAt).TotalMilliseconds -ge 550) {
                        $script:FbQueue.LastProbeAt = [DateTime]::Now
                        $escR = $curIt.RemotePath.Replace("'", "'\''")
                        $script:FbSizeJob = Start-BgAdbShell $script:Target "stat -c %s '$escR' 2>/dev/null" 1400
                    }
                }
            } else {
                if ([SyncFrameVirtualDrag]::IsTransferActive()) {
                    $snap = [SyncFrameVirtualDrag]::GetProgressSnapshot()
                    if ($snap) {
                        $sp = $snap -split '\|'
                        if ($sp.Count -ge 5) {
                            $vPct = [int]$sp[0]; $vDone = [Math]::Round([long]$sp[1] / 1MB, 1); $vTot = [Math]::Round([long]$sp[2] / 1MB, 1)
                            $script:FbWin.FindName("TransferBar").Visibility = "Visible"
                            $script:FbWin.FindName("PrgTransfer").IsIndeterminate = ($vTot -le 0)
                            $script:FbWin.FindName("PrgTransfer").Maximum = 100
                            $script:FbWin.FindName("PrgTransfer").Value = $vPct
                            $script:FbWin.FindName("TxtTransferInfo").Text = "Pull: $($sp[3])  •  $vPct%  ($vDone/$vTot MB  •  $($sp[4]) MB/s)"
                            $script:FbVDragShown = $true
                        }
                    }
                } elseif ($script:FbVDragShown) {
                    $script:FbVDragShown = $false
                    $script:FbWin.FindName("TransferBar").Visibility = "Collapsed"
                    $script:FbWin.FindName("PrgTransfer").Value = 0
                    $script:FbWin.FindName("TxtFbStatus").Text = if ($script:Cfg.Lang -eq "FA") { "✓ انتقال درگ به ویندوز کامل شد" } else { "✓ Drag transfer completed" }
                }
            }
        } catch {}
    })

    $script:FbWin.Add_Loaded({ $script:FbAsyncTimer.Start(); Load-FbDir "/sdcard" })
    $script:FbWin.Add_Closed({
        if ($script:FbAsyncTimer) { try { $script:FbAsyncTimer.Stop() } catch {}; $script:FbAsyncTimer = $null }
        Stop-FbJobs
    })
    $script:FbWin.ShowDialog() | Out-Null
}
#--- [/SUB-04.2] ---
#=== [/PART-04] ===

#=== [PART-05: AUDIO PANEL] ===
#--- [SUB-05.1: 3-COLUMN PRO AUDIO STUDIO (ROUNDED HERO COVER, CLEAN HEADER, 4-ICON DOCK, BOTTOM SPECS & FIXED LIBRARY)] ---
function Stop-LocalAudioPlayback {
    try {
        if ($script:LocalCacheJob) { Cancel-BgAdbCmd $script:LocalCacheJob; $script:LocalCacheJob = $null; $script:LocalCacheTarget = $null }
        if ($script:LocalPlayer) {
            try { $script:LocalPlayer.Stop() } catch {}
            try { $script:LocalPlayer.Close() } catch {}
        }
        $script:LocalTrackPath = ""
    } catch {}
}

function script:AF([string]$n) { return $script:AudioCtx.Win.FindName($n) }

function script:Set-AudioActiveQueue($items) {
    if ($null -eq $script:AudioActiveQueue) { $script:AudioActiveQueue = New-Object System.Collections.ArrayList }
    $script:AudioActiveQueue.Clear()
    if ($null -ne $items) {
        foreach ($it in $items) { if ($null -ne $it) { [void]$script:AudioActiveQueue.Add($it) } }
    }
}

# مدیریت چند پلی‌لیست (Multi-Playlist Helpers)
function Ensure-AudioPlaylists {
    if ($null -eq $script:Cfg) { return }
    $cur = @($script:Cfg.AudioPlaylists | Where-Object { $_ -and -not [string]::IsNullOrWhiteSpace($_.Name) })
    if ($cur.Count -eq 0) {
        $seed = if ($script:Cfg.SessionPlaylist -and $script:Cfg.SessionPlaylist.Count -gt 0) { @($script:Cfg.SessionPlaylist) } else { @() }
        $cur = @([PSCustomObject]@{ Name = "Favorites"; Tracks = $seed })
        $script:Cfg.AudioPlaylists = $cur
    }
    $act = [string]$script:Cfg.ActivePlaylistName
    $hit = $cur | Where-Object { $_.Name -eq $act } | Select-Object -First 1
    if ($null -eq $hit) { $script:Cfg.ActivePlaylistName = $cur[0].Name }
}

function Get-ActivePlaylistObj {
    Ensure-AudioPlaylists
    $act = [string]$script:Cfg.ActivePlaylistName
    $hit = @($script:Cfg.AudioPlaylists) | Where-Object { $_.Name -eq $act } | Select-Object -First 1
    if ($null -eq $hit) { $hit = $script:Cfg.AudioPlaylists[0] }
    return $hit
}

function Get-InstalledAudioPlayers {
    $found = New-Object System.Collections.Generic.List[object]
    $seen  = @{}
    $candidates = @(
        @{ Name="foobar2000 (WASAPI / ASIO)"; Paths=@("$env:ProgramFiles\foobar2000\foobar2000.exe","${env:ProgramFiles(x86)}\foobar2000\foobar2000.exe") }
        @{ Name="MusicBee (WASAPI Exclusive)"; Paths=@("${env:ProgramFiles(x86)}\MusicBee\MusicBee.exe","$env:ProgramFiles\MusicBee\MusicBee.exe") }
        @{ Name="AIMP (Audiophile Player)";    Paths=@("$env:ProgramFiles\AIMP\AIMP.exe","${env:ProgramFiles(x86)}\AIMP\AIMP.exe") }
        @{ Name="VLC Media Player";            Paths=@("$env:ProgramFiles\VideoLAN\VLC\vlc.exe","${env:ProgramFiles(x86)}\VideoLAN\VLC\vlc.exe") }
        @{ Name="PotPlayer";                   Paths=@("$env:ProgramFiles\DAUM\PotPlayer\PotPlayerMini64.exe","${env:ProgramFiles(x86)}\DAUM\PotPlayer\PotPlayerMini.exe") }
        @{ Name="MediaMonkey";                 Paths=@("${env:ProgramFiles(x86)}\MediaMonkey 5\MediaMonkey.exe","${env:ProgramFiles(x86)}\MediaMonkey\MediaMonkey.exe") }
        @{ Name="Audacious";                   Paths=@("$env:ProgramFiles\Audacious\bin\audacious.exe","${env:ProgramFiles(x86)}\Audacious\bin\audacious.exe") }
    )
    foreach ($c in $candidates) {
        foreach ($p in $c.Paths) {
            if ($p -and (Test-Path $p -PathType Leaf) -and -not $seen.ContainsKey($p.ToLowerInvariant())) {
                $seen[$p.ToLowerInvariant()] = $true
                $found.Add([PSCustomObject]@{ Name = $c.Name; Path = $p })
                break
            }
        }
    }
    if ($script:Cfg -and $script:Cfg.DacPlayerPath -and (Test-Path $script:Cfg.DacPlayerPath -PathType Leaf)) {
        $k = $script:Cfg.DacPlayerPath.ToLowerInvariant()
        if (-not $seen.ContainsKey($k)) {
            $nm = if ($script:Cfg.DacPlayerName) { $script:Cfg.DacPlayerName } else { [IO.Path]::GetFileNameWithoutExtension($script:Cfg.DacPlayerPath) }
            $found.Insert(0, [PSCustomObject]@{ Name = "$nm (Saved)"; Path = $script:Cfg.DacPlayerPath })
        }
    }
    $defLbl = if ($script:Cfg.Lang -eq "FA") { "پلیر پیش‌فرض ویندوز (System Default)" } else { "Windows Default Player" }
    $found.Add([PSCustomObject]@{ Name = $defLbl; Path = "__DEFAULT__" })
    return ,$found
}

function Launch-ExternalDacPlayer([string]$localFile, [string]$playerExe) {
    if (-not (Test-Path $localFile -PathType Leaf)) { return }
    try {
        if ($script:LocalPlayer) { try { $script:LocalPlayer.Pause() } catch {} }
        if ([string]::IsNullOrWhiteSpace($playerExe) -or $playerExe -eq "__DEFAULT__") {
            Start-Process -FilePath $localFile
        } elseif (Test-Path $playerExe -PathType Leaf) {
            Start-Process -FilePath $playerExe -ArgumentList ("`"" + $localFile + "`"")
        } else {
            Start-Process -FilePath $localFile
        }
    } catch { Write-PhoneHubException "DacLaunch" $_ $false }
}

function Confirm-SwitchToPcEngine([string]$reasonFa, [string]$reasonEn) {
    $T = Get-ThemeTokens; $fa = ($script:Cfg.Lang -eq "FA")
    $icoAu = Get-PhoneHubIconXaml "Audio" 15 $T.Primary 1.9
    [xml]$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="SyncFrame PC Engine" Width="388" SizeToContent="Height" WindowStartupLocation="CenterScreen" WindowStyle="None"
        AllowsTransparency="True" Background="Transparent" Topmost="True" ShowInTaskbar="False" FontFamily="Segoe UI, Tahoma">
<Border CornerRadius="$($T.CardRadius)" BorderThickness="1.2" Padding="17">
    <Border.Background><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBg)" Offset="0"/><GradientStop Color="$($T.WinBg2)" Offset="1"/></LinearGradientBrush></Border.Background>
    <Border.BorderBrush><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBorder)" Offset="0"/><GradientStop Color="$($T.WinBorder2)" Offset="1"/></LinearGradientBrush></Border.BorderBrush>
    <Border.Effect><DropShadowEffect BlurRadius="26" ShadowDepth="6" Opacity="0.6" Color="Black"/></Border.Effect>
    <Border.Resources>
        <Style x:Key="CBtn" TargetType="Button"><Setter Property="Height" Value="34"/><Setter Property="BorderThickness" Value="0"/><Setter Property="FontSize" Value="10.4"/><Setter Property="FontWeight" Value="SemiBold"/><Setter Property="Cursor" Value="Hand"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" CornerRadius="11" Padding="10,0"><Grid><Border x:Name="hov" Background="#22FFFFFF" CornerRadius="11" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
    </Border.Resources>
    <StackPanel x:Name="CfgRoot">
        <StackPanel Orientation="Horizontal" Margin="0,0,0,9">
            <Grid Margin="0,0,8,0" VerticalAlignment="Center">$icoAu</Grid>
            <TextBlock x:Name="LblCTitle" Foreground="$($T.OnSurface)" FontSize="13.2" FontWeight="Bold" VerticalAlignment="Center"/>
        </StackPanel>
        <TextBlock x:Name="LblCBody" Foreground="$($T.OnSurfaceVar)" FontSize="10.4" TextWrapping="Wrap" Margin="2,0,2,14"/>
        <Grid>
            <Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="8"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
            <Button x:Name="BtnCNo"  Grid.Column="0" Background="$($T.SurfaceHigh)" Foreground="$($T.OnSurface)" Style="{StaticResource CBtn}"/>
            <Button x:Name="BtnCYes" Grid.Column="2" Background="$($T.Primary)"     Foreground="$($T.OnPrimary)" Style="{StaticResource CBtn}"/>
        </Grid>
    </StackPanel>
</Border></Window>
"@
    $cw = [Windows.Markup.XamlReader]::Load((New-Object System.Xml.XmlNodeReader $xaml))
    Apply-WindowGlass $cw
    $script:ConfirmWin = $cw; $script:ConfirmAns = $false
    $cw.FindName("CfgRoot").FlowDirection = $script:L.Dir
    $cw.FindName("LblCTitle").Text        = if ($fa) { "انتقال به موتور پخش PC؟" } else { "Switch to PC Audio Engine?" }
    $cw.FindName("LblCBody").Text         = if ($fa) { $reasonFa } else { $reasonEn }
    $cw.FindName("BtnCNo").Content        = if ($fa) { "خیر، روی گوشی بمان" } else { "No, Stay on Phone" }
    $cw.FindName("BtnCYes").Content       = if ($fa) { "بله، برو به موتور PC" } else { "Yes, Switch to PC Engine" }
    $cw.FindName("BtnCNo").Add_Click({  $script:ConfirmAns = $false; $script:ConfirmWin.Close() })
    $cw.FindName("BtnCYes").Add_Click({ $script:ConfirmAns = $true;  $script:ConfirmWin.Close() })
    $cw.ShowDialog() | Out-Null
    $script:ConfirmWin = $null
    return [bool]$script:ConfirmAns
}

function Show-DacPlayerPicker([string]$localFile) {
    $T = Get-ThemeTokens; $fa = ($script:Cfg.Lang -eq "FA")
    $icoExt = Get-PhoneHubIconXaml "External" 15 $T.Primary 1.9
    $icoCl  = Get-PhoneHubIconXaml "Close"    11 $T.OnErrCont 2.0
    $sbStyle = Get-ModernScrollBarStyleXaml $T

    [xml]$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="SyncFrame DAC Player" Width="400" SizeToContent="Height" WindowStartupLocation="CenterScreen" WindowStyle="None"
        AllowsTransparency="True" Background="Transparent" Topmost="True" ShowInTaskbar="False" FontFamily="Segoe UI, Tahoma">
<Border CornerRadius="$($T.CardRadius)" BorderThickness="1.2" Padding="16">
    <Border.Background><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBg)" Offset="0"/><GradientStop Color="$($T.WinBg2)" Offset="1"/></LinearGradientBrush></Border.Background>
    <Border.BorderBrush><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBorder)" Offset="0"/><GradientStop Color="$($T.WinBorder2)" Offset="1"/></LinearGradientBrush></Border.BorderBrush>
    <Border.Effect><DropShadowEffect BlurRadius="26" ShadowDepth="6" Opacity="0.58" Color="Black"/></Border.Effect>
    <Border.Resources>
        $sbStyle
        <Style x:Key="DBtn" TargetType="Button"><Setter Property="Height" Value="34"/><Setter Property="BorderThickness" Value="0"/><Setter Property="FontSize" Value="10.5"/><Setter Property="FontWeight" Value="SemiBold"/><Setter Property="Cursor" Value="Hand"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" CornerRadius="12" Padding="10,0"><Grid><Border x:Name="hov" Background="#22FFFFFF" CornerRadius="12" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
    </Border.Resources>
    <StackPanel x:Name="DacRoot">
        <Grid Margin="0,0,0,10" Cursor="SizeAll">
            <StackPanel Orientation="Horizontal" VerticalAlignment="Center"><Grid Margin="0,0,8,0">$icoExt</Grid><TextBlock x:Name="LblDacTitle" Foreground="$($T.OnSurface)" FontSize="13.5" FontWeight="Bold" VerticalAlignment="Center"/></StackPanel>
            <Button x:Name="BtnDacClose" HorizontalAlignment="Right" Width="26" Height="26" Background="$($T.ErrCont)" Style="{StaticResource DBtn}" Padding="0">$icoCl</Button>
        </Grid>
        <TextBlock x:Name="LblDacSub" Foreground="$($T.OnSurfaceVar)" FontSize="10" TextWrapping="Wrap" Margin="2,0,2,8"/>
        <ListBox x:Name="LstDacPlayers" MaxHeight="165" Background="$($T.SurfaceLow)" BorderBrush="$($T.WinBorder2)" BorderThickness="0.8" Margin="0,0,0,8">
            <ListBox.Resources><Style TargetType="Border"><Setter Property="CornerRadius" Value="12"/></Style></ListBox.Resources>
            <ListBox.ItemContainerStyle>
                <Style TargetType="ListBoxItem">
                    <Setter Property="HorizontalContentAlignment" Value="Stretch"/><Setter Property="Padding" Value="10,7"/><Setter Property="Margin" Value="2"/><Setter Property="Background" Value="Transparent"/>
                    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ListBoxItem"><Border x:Name="bd" Background="{TemplateBinding Background}" CornerRadius="9" Padding="{TemplateBinding Padding}"><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="bd" Property="Background" Value="$($T.SurfaceHigh)"/></Trigger><Trigger Property="IsSelected" Value="True"><Setter TargetName="bd" Property="Background" Value="$($T.PrimaryCont)"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
                </Style>
            </ListBox.ItemContainerStyle>
            <ListBox.ItemTemplate>
                <DataTemplate>
                    <StackPanel>
                        <TextBlock Text="{Binding Name}" Foreground="$($T.OnSurface)" FontSize="11.2" FontWeight="SemiBold" TextTrimming="CharacterEllipsis"/>
                        <TextBlock Text="{Binding Path}" Foreground="$($T.OnSurfaceVar)" FontSize="8.8" Opacity="0.72" TextTrimming="CharacterEllipsis"/>
                    </StackPanel>
                </DataTemplate>
            </ListBox.ItemTemplate>
        </ListBox>
        <Button x:Name="BtnDacBrowse" Height="31" Background="$($T.SurfaceHigh)" Foreground="$($T.OnSurface)" Style="{StaticResource DBtn}" Margin="0,0,0,9"/>
        <Grid>
            <Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="7"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
            <Button x:Name="BtnDacOnce"   Grid.Column="0" Background="$($T.SurfaceHigh)" Foreground="$($T.OnSurface)" Style="{StaticResource DBtn}"/>
            <Button x:Name="BtnDacAlways" Grid.Column="2" Background="$($T.Primary)"     Foreground="$($T.OnPrimary)" Style="{StaticResource DBtn}"/>
        </Grid>
    </StackPanel>
</Border></Window>
"@
    $dw = [Windows.Markup.XamlReader]::Load((New-Object System.Xml.XmlNodeReader $xaml))
    Apply-WindowGlass $dw
    $script:DacWin = $dw
    $dw.Add_MouseLeftButtonDown({ Safe-DragWindow $script:DacWin $_.OriginalSource })
    $dw.FindName("DacRoot").FlowDirection = $script:L.Dir
    $dw.FindName("LblDacTitle").Text      = if ($fa) { "انتخاب پلیر صوتی / DAC ویندوز" } else { "Choose External / DAC Audio Player" }
    $dw.FindName("LblDacSub").Text        = if ($fa) { "فایل اصلی بدون تبدیل برای پخش آماده است. پلیر دلخواه را انتخاب کن:" } else { "Untouched cached audio file is ready. Pick your player:" }
    $dw.FindName("BtnDacBrowse").Content  = if ($fa) { "انتخاب دستی فایل اجرایی پلیر (.exe)..." } else { "Browse Player Executable (.exe)..." }
    $dw.FindName("BtnDacOnce").Content    = if ($fa) { "فقط همین یک بار" } else { "Just Once" }
    $dw.FindName("BtnDacAlways").Content  = if ($fa) { "همیشه با این پلیر" } else { "Always Use This" }

    $lst = $dw.FindName("LstDacPlayers")
    foreach ($pl in (Get-InstalledAudioPlayers)) { [void]$lst.Items.Add($pl) }
    if ($lst.Items.Count -gt 0) { $lst.SelectedIndex = 0 }

    $script:DacPickRes = @{ Chosen = $null; Always = $false }
    $dw.FindName("BtnDacClose").Add_Click({ $script:DacWin.Close() })
    $dw.FindName("BtnDacBrowse").Add_Click({
        $dlg = New-Object Microsoft.Win32.OpenFileDialog
        $dlg.Filter = "Audio Player (*.exe)|*.exe"
        $dlg.Title  = if ($script:Cfg.Lang -eq "FA") { "انتخاب فایل اجرایی پلیر صوتی" } else { "Select Audio Player Executable" }
        if ($dlg.ShowDialog() -eq $true) {
            $nm = [IO.Path]::GetFileNameWithoutExtension($dlg.FileName)
            $item = [PSCustomObject]@{ Name = $nm; Path = $dlg.FileName }
            $l = $script:DacWin.FindName("LstDacPlayers")
            [void]$l.Items.Insert(0, $item)
            $l.SelectedIndex = 0
        }
    })
    $dw.FindName("BtnDacOnce").Add_Click({
        $sel = $script:DacWin.FindName("LstDacPlayers").SelectedItem
        if ($sel) { $script:DacPickRes.Chosen = $sel; $script:DacPickRes.Always = $false; $script:DacWin.Close() }
    })
    $dw.FindName("BtnDacAlways").Add_Click({
        $sel = $script:DacWin.FindName("LstDacPlayers").SelectedItem
        if ($sel) { $script:DacPickRes.Chosen = $sel; $script:DacPickRes.Always = $true; $script:DacWin.Close() }
    })

    $dw.ShowDialog() | Out-Null
    $script:DacWin = $null

    if ($script:DacPickRes.Chosen) {
        $ch = $script:DacPickRes.Chosen
        if ($script:DacPickRes.Always) {
            $script:Cfg.DacPlayerPath = if ($ch.Path -eq "__DEFAULT__") { "__DEFAULT__" } else { $ch.Path }
            $script:Cfg.DacPlayerName = $ch.Name
            Save-Config
        }
        if ($localFile -and (Test-Path $localFile)) { Launch-ExternalDacPlayer $localFile $ch.Path }
    }
}

function Show-MusicFolderPicker {
    $T = Get-ThemeTokens; $fa = ($script:Cfg.Lang -eq "FA")
    $icoFld = Get-PhoneHubIconXaml "Folder" 15 $T.Primary 1.9
    $icoCl  = Get-PhoneHubIconXaml "Close"  11 $T.OnErrCont 2.0
    $sbStyle = Get-ModernScrollBarStyleXaml $T

    [xml]$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="SyncFrame Music Folder" Width="430" SizeToContent="Height" WindowStartupLocation="CenterScreen" WindowStyle="None"
        AllowsTransparency="True" Background="Transparent" Topmost="True" ShowInTaskbar="False" FontFamily="Segoe UI, Tahoma">
<Border CornerRadius="$($T.CardRadius)" BorderThickness="1.2" Padding="16">
    <Border.Background><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBg)" Offset="0"/><GradientStop Color="$($T.WinBg2)" Offset="1"/></LinearGradientBrush></Border.Background>
    <Border.BorderBrush><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBorder)" Offset="0"/><GradientStop Color="$($T.WinBorder2)" Offset="1"/></LinearGradientBrush></Border.BorderBrush>
    <Border.Effect><DropShadowEffect BlurRadius="26" ShadowDepth="6" Opacity="0.58" Color="Black"/></Border.Effect>
    <Border.Resources>
        $sbStyle
        <Style x:Key="FBtn" TargetType="Button"><Setter Property="Height" Value="33"/><Setter Property="BorderThickness" Value="0"/><Setter Property="FontSize" Value="10.4"/><Setter Property="FontWeight" Value="SemiBold"/><Setter Property="Cursor" Value="Hand"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" CornerRadius="11" Padding="11,0"><Grid><Border x:Name="hov" Background="#22FFFFFF" CornerRadius="11" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
    </Border.Resources>
    <StackPanel x:Name="MfRoot">
        <Grid Margin="0,0,0,9" Cursor="SizeAll">
            <StackPanel Orientation="Horizontal" VerticalAlignment="Center"><Grid Margin="0,0,8,0">$icoFld</Grid><TextBlock x:Name="LblMfTitle" Foreground="$($T.OnSurface)" FontSize="13.5" FontWeight="Bold" VerticalAlignment="Center"/></StackPanel>
            <Button x:Name="BtnMfClose" HorizontalAlignment="Right" Width="26" Height="26" Background="$($T.ErrCont)" Style="{StaticResource FBtn}" Padding="0">$icoCl</Button>
        </Grid>
        <TextBlock x:Name="LblMfSub" Foreground="$($T.OnSurfaceVar)" FontSize="9.8" TextWrapping="Wrap" Margin="2,0,2,8"/>
        <ListBox x:Name="LstMfFolders" MaxHeight="225" Background="$($T.SurfaceLow)" BorderBrush="$($T.WinBorder2)" BorderThickness="0.8" Margin="0,0,0,8" ScrollViewer.HorizontalScrollBarVisibility="Disabled">
            <ListBox.Resources><Style TargetType="Border"><Setter Property="CornerRadius" Value="12"/></Style></ListBox.Resources>
            <ListBox.ItemContainerStyle>
                <Style TargetType="ListBoxItem">
                    <Setter Property="HorizontalContentAlignment" Value="Stretch"/><Setter Property="Padding" Value="9,7"/><Setter Property="Margin" Value="2"/><Setter Property="Background" Value="Transparent"/>
                    <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ListBoxItem"><Border x:Name="bd" Background="{TemplateBinding Background}" CornerRadius="9" Padding="{TemplateBinding Padding}"><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="bd" Property="Background" Value="$($T.SurfaceHigh)"/></Trigger><Trigger Property="IsSelected" Value="True"><Setter TargetName="bd" Property="Background" Value="$($T.PrimaryCont)"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
                </Style>
            </ListBox.ItemContainerStyle>
            <ListBox.ItemTemplate>
                <DataTemplate>
                    <Grid>
                        <Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
                        <StackPanel Grid.Column="0" VerticalAlignment="Center">
                            <TextBlock Text="{Binding Name}" Foreground="$($T.OnSurface)" FontSize="11.2" FontWeight="SemiBold" TextTrimming="CharacterEllipsis"/>
                            <TextBlock Text="{Binding RelPath}" Foreground="$($T.OnSurfaceVar)" FontSize="8.8" Opacity="0.74" TextTrimming="CharacterEllipsis"/>
                        </StackPanel>
                        <Border Grid.Column="1" Background="$($T.SurfaceHigh)" CornerRadius="8" Padding="7,2" VerticalAlignment="Center"><TextBlock Text="{Binding CountLabel}" Foreground="$($T.Primary)" FontSize="9.2" FontWeight="Bold"/></Border>
                    </Grid>
                </DataTemplate>
            </ListBox.ItemTemplate>
        </ListBox>
        <Grid Margin="0,0,0,8">
            <Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="6"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
            <TextBox x:Name="TxtMfCustom" Grid.Column="0" Height="32" Background="$($T.SurfaceLow)" Foreground="$($T.OnSurface)" BorderBrush="$($T.WinBorder2)" BorderThickness="0.9" Padding="9,5" FontSize="10.8" VerticalContentAlignment="Center"><TextBox.Resources><Style TargetType="Border"><Setter Property="CornerRadius" Value="10"/></Style></TextBox.Resources></TextBox>
            <Button  x:Name="BtnMfAll"    Grid.Column="2" Height="32" Background="$($T.SurfaceHigh)" Foreground="$($T.OnSurface)" Style="{StaticResource FBtn}"/>
        </Grid>
        <Button x:Name="BtnMfOk" Background="$($T.Primary)" Foreground="$($T.OnPrimary)" Style="{StaticResource FBtn}"/>
    </StackPanel>
</Border></Window>
"@
    $fw = [Windows.Markup.XamlReader]::Load((New-Object System.Xml.XmlNodeReader $xaml))
    Apply-WindowGlass $fw
    $script:MusicFolderWin = $fw
    $fw.Add_MouseLeftButtonDown({ Safe-DragWindow $script:MusicFolderWin $_.OriginalSource })
    $fw.FindName("MfRoot").FlowDirection = $script:L.Dir
    $fw.FindName("LblMfTitle").Text      = if ($fa) { "انتخاب پوشه اصلی موسیقی گوشی" } else { "Select Phone Music Root Folder" }
    $fw.FindName("LblMfSub").Text        = if ($fa) { "پوشه اصلی موزیک‌ها را انتخاب کن تا تمام آهنگ‌ها و زیرپوشه‌های آن در کتابخانه نمایش داده شوند:" } else { "Pick your main music folder to browse all tracks and subfolders:" }
    $fw.FindName("BtnMfAll").Content     = if ($fa) { "همه حافظه" } else { "All Storage" }
    $fw.FindName("BtnMfOk").Content      = if ($fa) { "تایید و بارگذاری کتابخانه" } else { "Apply Music Folder" }
    $fw.FindName("TxtMfCustom").Text     = [string]$script:Cfg.MusicRootDir

    $lst = $fw.FindName("LstMfFolders")
    $folders = Get-LibrarySubfolders ""
    foreach ($fd in $folders) { [void]$lst.Items.Add($fd) }

    $script:MfPickDone = $false; $script:MfPickedPath = [string]$script:Cfg.MusicRootDir
    $lst.Add_SelectionChanged({
        $sel = $script:MusicFolderWin.FindName("LstMfFolders").SelectedItem
        if ($sel) { $script:MusicFolderWin.FindName("TxtMfCustom").Text = $sel.Path }
    })
    $lst.Add_MouseDoubleClick({
        $sel = $script:MusicFolderWin.FindName("LstMfFolders").SelectedItem
        if ($sel) { $script:MfPickedPath = $sel.Path; $script:MfPickDone = $true; $script:MusicFolderWin.Close() }
    })
    $fw.FindName("BtnMfClose").Add_Click({ $script:MusicFolderWin.Close() })
    $fw.FindName("BtnMfAll").Add_Click({ $script:MfPickedPath = ""; $script:MfPickDone = $true; $script:MusicFolderWin.Close() })
    $fw.FindName("BtnMfOk").Add_Click({
        $p = $script:MusicFolderWin.FindName("TxtMfCustom").Text.Trim()
        if ([string]::IsNullOrWhiteSpace($p) -or (Test-SafePhonePath $p)) {
            $script:MfPickedPath = Normalize-PhoneMusicPath $p
            $script:MfPickDone   = $true
            $script:MusicFolderWin.Close()
        }
    })
    $fw.ShowDialog() | Out-Null
    $script:MusicFolderWin = $null
    if ($script:MfPickDone) {
        $script:Cfg.MusicRootDir = $script:MfPickedPath
        Save-Config
        return $true
    }
    return $false
}

function script:Open-TrackInDacPlayer([bool]$forcePicker = $false) {
    if ($null -eq $script:AudioCtx) { return }
    $lp = ""
    if ($script:LocalTrackPath -and (Test-Path $script:LocalTrackPath)) { $lp = $script:LocalTrackPath }
    elseif ($script:AudioCtx.ActiveTrack -and $script:AudioCtx.ActiveTrack.Path) {
        $cand = Get-LocalCachePathForRemote $script:AudioCtx.ActiveTrack.Path
        if (Test-Path $cand) { $lp = $cand }
        else {
            if ($script:LocalCacheJob) { Cancel-BgAdbCmd $script:LocalCacheJob; $script:LocalCacheJob = $null }
            $script:LocalCacheTarget = @{ Track = $script:AudioCtx.ActiveTrack; LocalPath = $cand; OpenDacAfter = $true; ForcePicker = $forcePicker; SeekAfterMs = -1L; CacheOnly = $false }
            (AF "TxtAudioSpecs").Text = if ($script:Cfg.Lang -eq "FA") { "در حال کش کردن فایل اصلی برای پلیر DAC..." } else { "Caching original track for DAC player..." }
            $script:LocalCacheJob = Start-BgAdbCmd "-s $($script:Target) pull `"$($script:AudioCtx.ActiveTrack.Path)`" `"$cand`"" 90000
            return
        }
    }
    if ([string]::IsNullOrWhiteSpace($lp)) {
        (AF "TxtAudioSpecs").Text = if ($script:Cfg.Lang -eq "FA") { "ابتدا یک آهنگ از کتابخانه یا گوشی پخش کن" } else { "Play or select a track first" }
        return
    }
    $savedP = [string]$script:Cfg.DacPlayerPath
    if (-not $forcePicker -and (-not [string]::IsNullOrWhiteSpace($savedP)) -and ($savedP -eq "__DEFAULT__" -or (Test-Path $savedP -PathType Leaf))) {
        Launch-ExternalDacPlayer $lp $savedP
    } else {
        Show-DacPlayerPicker $lp
    }
}

# هماهنگی زنده رنگ پوسته با رنگ کاور موزیک
function script:Apply-DynamicAudioAccent([string]$hexSeed) {
    if ($null -eq $script:AudioCtx) { return }
    try {
        $effSeed = if ($script:Cfg.SyncCoverColor -and $hexSeed -match '^#?[0-9A-Fa-f]{6}$') { $hexSeed } else { "" }
        $tk = Get-ThemeTokens $effSeed
        $script:AudioCtx.Tokens = $tk
        $bc = [Windows.Media.BrushConverter]::new()

        $rb = AF "AudioRootBorder"
        $bgB = New-Object System.Windows.Media.LinearGradientBrush; $bgB.StartPoint = New-Object System.Windows.Point(0,0); $bgB.EndPoint = New-Object System.Windows.Point(1,1)
        $bgB.GradientStops.Add((New-Object System.Windows.Media.GradientStop($bc.ConvertFrom($tk.WinBg).Color, 0.0)))
        $bgB.GradientStops.Add((New-Object System.Windows.Media.GradientStop($bc.ConvertFrom($tk.WinBg2).Color, 1.0)))
        $rb.Background = $bgB

        $brB = New-Object System.Windows.Media.LinearGradientBrush; $brB.StartPoint = New-Object System.Windows.Point(0,0); $brB.EndPoint = New-Object System.Windows.Point(1,1)
        $brB.GradientStops.Add((New-Object System.Windows.Media.GradientStop($bc.ConvertFrom($tk.WinBorder).Color, 0.0)))
        $brB.GradientStops.Add((New-Object System.Windows.Media.GradientStop($bc.ConvertFrom($tk.WinBorder2).Color, 1.0)))
        $rb.BorderBrush = $brB

        $pBrush = $bc.ConvertFrom($tk.Primary); $onP = $bc.ConvertFrom($tk.OnPrimary)
        foreach ($bn in @("BtnPlay","BtnPlayBig","BtnCapPlay")) {
            (AF $bn).Background = $pBrush; (AF $bn).Foreground = $onP
        }
        foreach ($pb in @("PrgPhoneSeek","MiniSeekBar","CapSeekBar","PrgProVol","PrgCapVol","PrgCovVol")) {
            (AF $pb).Foreground = $pBrush
        }
        (AF "TxtAudioSpecs").Foreground = $pBrush
        (AF "TxtCapSpec").Foreground    = $pBrush
        Update-AudioModeVisuals
        Update-AudioDockToggles
    } catch {}
}

# به‌روزرسانی ظاهر و کنترل‌های حالت گوشی در مقابل موتور PC:
# - در حالت گوشی: دکمه‌های ±10 مخفی می‌شوند و سیک‌بار غیرقابل جابه‌جایی (PrgPhoneSeek) نمایش داده می‌شود
# - در حالت PC Engine: دکمه‌های ±10 و اسلایدر تعاملی SldSeek فعال و نمایش داده می‌شوند
function script:Update-AudioModeVisuals {
    if ($null -eq $script:AudioCtx) { return }
    $bc = [Windows.Media.BrushConverter]::new(); $tk = $script:AudioCtx.Tokens
    $isLoc = ($script:Cfg.AudioPlayMode -eq "LocalCache")
    $bPh = AF "BtnModePhone"; $bLc = AF "BtnModeLocal"
    if ($isLoc) {
        $bPh.Background = [Windows.Media.Brushes]::Transparent; $bPh.Foreground = $bc.ConvertFrom($tk.OnSurfaceVar)
        $bLc.Background = $bc.ConvertFrom($tk.Primary); $bLc.Foreground = $bc.ConvertFrom($tk.OnPrimary)
        (AF "BtnRew10").Visibility     = "Visible"
        (AF "BtnFwd10").Visibility     = "Visible"
        (AF "SldSeek").Visibility      = "Visible"
        (AF "PrgPhoneSeek").Visibility = "Collapsed"
    } else {
        $bPh.Background = $bc.ConvertFrom($tk.PrimaryCont); $bPh.Foreground = $bc.ConvertFrom($tk.OnPrimaryCont)
        $bLc.Background = [Windows.Media.Brushes]::Transparent; $bLc.Foreground = $bc.ConvertFrom($tk.OnSurfaceVar)
        (AF "BtnRew10").Visibility     = "Collapsed"
        (AF "BtnFwd10").Visibility     = "Collapsed"
        (AF "SldSeek").Visibility      = "Collapsed"
        (AF "PrgPhoneSeek").Visibility = "Visible"
    }
}

function script:Update-AudioDockToggles {
    if ($null -eq $script:AudioCtx) { return }
    $bc = [Windows.Media.BrushConverter]::new(); $tk = $script:AudioCtx.Tokens
    $c  = $script:AudioCtx
    $ap = Get-ActivePlaylistObj

    # ۱) پوشه/کتابخانه (پایین سمت چپ)
    $btl = AF "BtnToggleLib"
    if ($script:Cfg.AudioLibOpen) { $btl.Background = $bc.ConvertFrom($tk.PrimaryCont); $btl.Content = New-PhoneHubIcon "Folder" 15 $tk.OnPrimaryCont 1.95 }
    else                          { $btl.Background = $bc.ConvertFrom($tk.SurfaceHigh); $btl.Content = New-PhoneHubIcon "Folder" 15 $tk.OnSurfaceVar 1.85 }

    # ۲) قلب (♥) کنار پوشه
    $isFav = $false
    if ($c.ActiveTrack -and $c.ActiveTrack.Path -and $ap) {
        foreach ($p in @($ap.Tracks)) { if ($p -and $p.Path -eq $c.ActiveTrack.Path) { $isFav = $true; break } }
    }
    $bh = AF "BtnHeart"
    if ($isFav) { $bh.Background = $bc.ConvertFrom("#58F43F5E"); $bh.Content = New-PhoneHubIcon "Heart" 15 "#FFFF4D6D" 2.2 }
    else        { $bh.Background = $bc.ConvertFrom($tk.SurfaceHigh); $bh.Content = New-PhoneHubIcon "Heart" 15 $tk.OnSurfaceVar 1.85 }

    # ۳) شافل (🔀)
    $bs = AF "BtnShuffle"
    if ($script:Cfg.AudioShuffle) { $bs.Background = $bc.ConvertFrom($tk.PrimaryCont); $bs.Content = New-PhoneHubIcon "Shuffle" 15 $tk.OnPrimaryCont 2.0 }
    else                          { $bs.Background = $bc.ConvertFrom($tk.SurfaceHigh); $bs.Content = New-PhoneHubIcon "Shuffle" 15 $tk.OnSurfaceVar 1.85 }

    # ۴) لایریکس (پایین سمت راست)
    $bl = AF "BtnLyrics"
    if ($script:Cfg.AudioLyricsOpen) { $bl.Background = $bc.ConvertFrom($tk.PrimaryCont); $bl.Content = New-PhoneHubIcon "Lyrics" 15 $tk.OnPrimaryCont 2.0 }
    else                             { $bl.Background = $bc.ConvertFrom($tk.SurfaceHigh); $bl.Content = New-PhoneHubIcon "Lyrics" 15 $tk.OnSurfaceVar 1.85 }
}

function script:Center-ActiveLyricLine([int]$idx) {
    if ($null -eq $script:AudioCtx -or $idx -lt 0) { return }
    try {
        $lstL = AF "LstLyrics"
        if ($null -eq $lstL -or $idx -ge $lstL.Items.Count) { return }
        $sv = Get-VisualScrollViewer $lstL
        if ($null -eq $sv -or $sv.ViewportHeight -le 20) { $lstL.ScrollIntoView($lstL.Items[$idx]); return }
        $lstL.UpdateLayout()
        $container = $lstL.ItemContainerGenerator.ContainerFromIndex($idx)
        if ($null -eq $container) {
            $lstL.ScrollIntoView($lstL.Items[$idx])
            $lstL.UpdateLayout()
            $container = $lstL.ItemContainerGenerator.ContainerFromIndex($idx)
        }
        if ($null -ne $container) {
            $pt = $container.TransformToAncestor($sv).Transform((New-Object System.Windows.Point(0, 0)))
            $targetOffset = $sv.VerticalOffset + $pt.Y - (($sv.ViewportHeight - $container.ActualHeight) / 2.0)
            $clamped = [Math]::Max(0.0, [Math]::Min($sv.ScrollableHeight, $targetOffset))
            $sv.ScrollToVerticalOffset($clamped)
        }
    } catch {}
}

function script:Populate-FullLyricsList {
    if ($null -eq $script:AudioCtx) { return }
    try {
        $c = $script:AudioCtx
        $lst = AF "LstLyrics"
        $lst.Items.Clear()
        $c.LastLyricIdx = -1
        if ($null -eq $c.Lyrics -or $c.Lyrics.Count -eq 0) {
            (AF "TxtLyricsEmpty").Visibility = "Visible"
            return
        }
        (AF "TxtLyricsEmpty").Visibility = "Collapsed"
        $idx = 0
        foreach ($ln in $c.Lyrics) {
            $isFa1 = ($ln.Line1 -match '[\u0600-\u06FF]')
            $hasL2 = (-not [string]::IsNullOrWhiteSpace($ln.Line2))
            $isFa2 = ($hasL2 -and ($ln.Line2 -match '[\u0600-\u06FF]'))
            [void]$lst.Items.Add([PSCustomObject]@{
                Idx      = $idx
                Ms       = $ln.Ms
                TimeStr  = (Format-TimeMs $ln.Ms)
                Line1    = $ln.Line1
                Line2    = $ln.Line2
                Dir1     = $(if ($isFa1) { "RightToLeft" } else { "LeftToRight" })
                Dir2     = $(if ($isFa2) { "RightToLeft" } else { "LeftToRight" })
                Vis2     = $(if ($hasL2) { "Visible" } else { "Collapsed" })
                IsActive = $false
            })
            $idx++
        }
    } catch {}
}

function script:Refresh-PlaylistChips {
    if ($null -eq $script:AudioCtx) { return }
    Ensure-AudioPlaylists
    $wrap = AF "PlSelectorWrap"
    $wrap.Children.Clear()
    $bc = [Windows.Media.BrushConverter]::new(); $tk = $script:AudioCtx.Tokens
    $cStyle = $script:AudioCtx.Win.Content.Resources["ChipSm"]
    foreach ($pl in @($script:Cfg.AudioPlaylists)) {
        $b = New-Object System.Windows.Controls.Button
        $isAct = ($pl.Name -eq $script:Cfg.ActivePlaylistName)
        $b.Content = "$($pl.Name) ($($pl.Tracks.Count))"
        $b.Tag     = $pl.Name
        $b.Style   = $cStyle
        $b.Height  = 22
        $b.Margin  = "0,0,4,4"
        $b.Padding = "8,0"
        $b.FontSize = 8.8
        if ($isAct) { $b.Background = $bc.ConvertFrom($tk.Primary); $b.Foreground = $bc.ConvertFrom($tk.OnPrimary) }
        else        { $b.Background = $bc.ConvertFrom($tk.SurfaceHigh); $b.Foreground = $bc.ConvertFrom($tk.OnSurface) }
        $b.Add_Click({
            param($s,$e)
            $script:Cfg.ActivePlaylistName = [string]$s.Tag
            Save-ConfigDebounced
            Refresh-AudioLibraryUI
        })
        [void]$wrap.Children.Add($b)
    }
    (AF "BtnDelPlaylist").Visibility = if (@($script:Cfg.AudioPlaylists).Count -gt 1) { "Visible" } else { "Collapsed" }
}

# بارگذاری پنل سمت چپ کتابخانه (رفع قطعی باگ Argument types do not match با Set-AudioActiveQueue!)
function script:Refresh-AudioLibraryUI {
    if ($null -eq $script:AudioCtx) { return }
    $script:LibRefreshing = $true
    try {
        Ensure-AudioPlaylists
        $c   = $script:AudioCtx; $fa = ($script:Cfg.Lang -eq "FA")
        $tab = $script:Cfg.AudioLibTab
        $q   = (AF "TxtLibSearch").Text.Trim()
        $rootLbl = if ([string]::IsNullOrWhiteSpace($script:Cfg.MusicRootDir)) {
            if ($fa) { "همه حافظه گوشی" } else { "All Phone Storage" }
        } else {
            $script:Cfg.MusicRootDir.Substring($script:Cfg.MusicRootDir.LastIndexOf('/') + 1)
        }
        (AF "TxtMusicRootLbl").Text = $rootLbl

        $bc = [Windows.Media.BrushConverter]::new(); $tk = $c.Tokens
        foreach ($tp in @(@("BtnLibAll","All"),@("BtnLibFold","Folders"),@("BtnLibPl","Playlist"))) {
            $tb = AF $tp[0]
            if ($tp[1] -eq $tab) { $tb.Background = $bc.ConvertFrom($tk.PrimaryCont); $tb.Foreground = $bc.ConvertFrom($tk.OnPrimaryCont) }
            else                 { $tb.Background = [Windows.Media.Brushes]::Transparent; $tb.Foreground = $bc.ConvertFrom($tk.OnSurfaceVar) }
        }

        $inSubFolder = ($tab -eq "Folders" -and -not [string]::IsNullOrWhiteSpace($c.BrowseFolder))
        (AF "LibTracksWrap").Visibility   = if ($tab -eq "All" -or $inSubFolder) { "Visible" } else { "Collapsed" }
        (AF "LibFoldersWrap").Visibility  = if ($tab -eq "Folders" -and -not $inSubFolder) { "Visible" } else { "Collapsed" }
        (AF "LibPlaylistWrap").Visibility = if ($tab -eq "Playlist") { "Visible" } else { "Collapsed" }
        (AF "FolderCrumbBar").Visibility  = if ($inSubFolder) { "Visible" } else { "Collapsed" }

        if ($tab -eq "All") {
            $tracks = Get-LibraryTracks $script:Cfg.MusicRootDir $q
            Set-AudioActiveQueue $tracks
            $lstT = AF "LstLibTracks"; $lstT.Items.Clear()
            foreach ($tr in $script:AudioActiveQueue) { [void]$lstT.Items.Add($tr) }
            (AF "TxtLibCount").Text = if ($fa) { "$($script:AudioActiveQueue.Count) آهنگ" } else { "$($script:AudioActiveQueue.Count) tracks" }
            (AF "TxtLibEmpty").Visibility = if ($script:AudioActiveQueue.Count -eq 0) { "Visible" } else { "Collapsed" }
        }
        elseif ($tab -eq "Folders") {
            if (-not $inSubFolder) {
                $flds = Get-LibrarySubfolders $script:Cfg.MusicRootDir
                $lstF = AF "LstLibFolders"
                $lstF.SelectedItem = $null
                $lstF.Items.Clear()
                foreach ($fd in $flds) {
                    if ([string]::IsNullOrEmpty($q) -or ([string]$fd.Name).ToLowerInvariant().Contains($q.ToLowerInvariant()) -or ([string]$fd.RelPath).ToLowerInvariant().Contains($q.ToLowerInvariant())) {
                        [void]$lstF.Items.Add($fd)
                    }
                }
                (AF "TxtLibCount").Text = if ($fa) { "$($lstF.Items.Count) پوشه" } else { "$($lstF.Items.Count) folders" }
                (AF "TxtFoldersEmpty").Visibility = if ($lstF.Items.Count -eq 0) { "Visible" } else { "Collapsed" }
            } else {
                $bfName = $c.BrowseFolder.Substring($c.BrowseFolder.LastIndexOf('/') + 1)
                (AF "TxtFolderCrumb").Text = $bfName
                $tracks = Get-LibraryTracks $c.BrowseFolder $q
                Set-AudioActiveQueue $tracks
                $lstT = AF "LstLibTracks"; $lstT.Items.Clear()
                foreach ($tr in $script:AudioActiveQueue) { [void]$lstT.Items.Add($tr) }
                (AF "TxtLibCount").Text = if ($fa) { "$($script:AudioActiveQueue.Count) آهنگ" } else { "$($script:AudioActiveQueue.Count) tracks" }
                (AF "TxtLibEmpty").Visibility = if ($script:AudioActiveQueue.Count -eq 0) { "Visible" } else { "Collapsed" }
            }
        }
        elseif ($tab -eq "Playlist") {
            Refresh-PlaylistChips
            $ap = Get-ActivePlaylistObj
            $pl = if ($ap) { @($ap.Tracks) } else { @() }
            $lstP = AF "LstPlaylist"; $lstP.Items.Clear()
            $plQueue = New-Object System.Collections.ArrayList
            foreach ($p in $pl) {
                if ($q -and (-not ([string]$p.Title).ToLowerInvariant().Contains($q.ToLowerInvariant())) -and (-not ([string]$p.Artist).ToLowerInvariant().Contains($q.ToLowerInvariant()))) { continue }
                $cached = Test-TrackIsCached $p.Path
                $tagP = if ($cached) { "✓ $($p.Format)" } else { $p.Format }
                $viewP = [PSCustomObject]@{
                    MediaId=$p.MediaId; Path=$p.Path; Title=$p.Title; Artist=$p.Artist; Album=$p.Album
                    DurationMs=$p.DurationMs; Size=$p.Size; Format=$p.Format; Tag=$tagP; DurStr=$p.DurStr
                    IsCached=$cached; Cover=(Load-CachedCoverImage (Get-ThumbCacheFile $p.Path) 72)
                }
                [void]$plQueue.Add($viewP)
                [void]$lstP.Items.Add($viewP)
            }
            Set-AudioActiveQueue $plQueue
            (AF "TxtLibCount").Text = if ($fa) { "$($plQueue.Count) آهنگ" } else { "$($plQueue.Count) tracks" }
            (AF "TxtPlEmpty").Visibility = if ($plQueue.Count -eq 0) { "Visible" } else { "Collapsed" }
        }
        Update-AudioDockToggles
    } catch { Write-PhoneHubException "AudioLib" $_ $false }
    finally { $script:LibRefreshing = $false }
}

function script:Make-CleanPlaylistEntry($trk) {
    return [PSCustomObject]@{
        MediaId    = if ($trk.PSObject.Properties['MediaId'] -and $trk.MediaId) { [string]$trk.MediaId } else { "" }
        Path       = [string]$trk.Path
        Title      = if ($trk.Title) { [string]$trk.Title } else { [IO.Path]::GetFileNameWithoutExtension($trk.Path) }
        Artist     = if ($trk.Artist) { [string]$trk.Artist } else { "Unknown" }
        Album      = if ($trk.PSObject.Properties['Album'] -and $trk.Album) { [string]$trk.Album } else { "" }
        DurationMs = if ($trk.DurationMs) { [long]$trk.DurationMs } else { 0L }
        Size       = if ($trk.Size) { [long]$trk.Size } else { 0L }
        Format     = if ($trk.Format) { [string]$trk.Format } else { [IO.Path]::GetExtension($trk.Path).TrimStart('.').ToUpperInvariant() }
        DurStr     = Format-TimeMs $(if ($trk.DurationMs) { [long]$trk.DurationMs } else { 0L })
    }
}

function script:Add-FolderTracksToActivePlaylist($tracksList) {
    if ($null -eq $tracksList -or $tracksList.Count -eq 0) { return }
    $ap = Get-ActivePlaylistObj
    if ($null -eq $ap) { return }
    $seen = @{}
    $merged = New-Object System.Collections.Generic.List[object]
    foreach ($ex in @($ap.Tracks)) {
        if ($ex -and $ex.Path -and -not $seen.ContainsKey($ex.Path)) { $seen[$ex.Path] = $true; $merged.Add((Make-CleanPlaylistEntry $ex)) }
    }
    $added = 0
    foreach ($t in $tracksList) {
        if ($t -and $t.Path -and -not $seen.ContainsKey($t.Path) -and $merged.Count -lt 200) {
            $seen[$t.Path] = $true; $merged.Add((Make-CleanPlaylistEntry $t)); $added++
        }
    }
    $ap.Tracks = @($merged)
    Save-Config
    $fa = ($script:Cfg.Lang -eq "FA")
    (AF "TxtAudioSpecs").Text = if ($fa) { "✓ $added آهنگ به پلی‌لیست «$($ap.Name)» اضافه شد" } else { "✓ Added $added track(s) to '$($ap.Name)'" }
    Update-AudioDockToggles
}

function script:Toggle-HeartCurrentTrack {
    if ($null -eq $script:AudioCtx -or $null -eq $script:AudioCtx.ActiveTrack -or [string]::IsNullOrWhiteSpace($script:AudioCtx.ActiveTrack.Path)) {
        if ($script:AudioCtx) {
            (AF "TxtAudioSpecs").Text = if ($script:Cfg.Lang -eq "FA") { "آهنگ محلی برای ذخیره پیدا نشد" } else { "No phone track found to favorite" }
        }
        return
    }
    $ap = Get-ActivePlaylistObj
    $trk = $script:AudioCtx.ActiveTrack
    $exists = (@($ap.Tracks | Where-Object { $_ -and $_.Path -eq $trk.Path })).Count -gt 0
    if ($exists) {
        $ap.Tracks = @($ap.Tracks | Where-Object { $_ -and $_.Path -ne $trk.Path })
        Save-Config
        Update-AudioDockToggles
        if ($script:Cfg.AudioLibTab -eq "Playlist") { Refresh-AudioLibraryUI }
        return
    }
    $cur = @($ap.Tracks | Where-Object { $_ -and $_.Path -ne $trk.Path } | ForEach-Object { Make-CleanPlaylistEntry $_ })
    $entry = Make-CleanPlaylistEntry $trk
    $ap.Tracks = @($cur + $entry) | Select-Object -First 200
    Save-Config
    Update-AudioDockToggles

    $lp = Get-LocalCachePathForRemote $trk.Path
    if (-not (Test-Path $lp -PathType Leaf) -and $null -eq $script:LocalCacheJob) {
        $script:LocalCacheTarget = @{ Track = $entry; LocalPath = $lp; OpenDacAfter = $false; ForcePicker = $false; SeekAfterMs = -1L; CacheOnly = $true }
        $script:LocalCacheJob = Start-BgAdbCmd "-s $($script:Target) pull `"$($trk.Path)`" `"$lp`"" 90000
    }
    if ($script:Cfg.AudioLibTab -eq "Playlist") { Refresh-AudioLibraryUI }
}

function script:Sync-AllAudioPlayIcons([bool]$playing) {
    $g = if ($playing) { [char]0xE769 } else { [char]0xE768 }
    foreach ($bn in @("BtnPlay","BtnPlayBig","BtnCapPlay")) { try { (AF $bn).Content = $g } catch {} }
}

function script:Sync-AllAudioTitles([string]$t, [string]$a) {
    foreach ($tn in @("TxtTitle","TxtTitleBig","TxtCapTitle"))    { try { (AF $tn).Text = $t } catch {} }
    foreach ($an in @("TxtArtist","TxtArtistBig","TxtCapArtist")) { try { (AF $an).Text = $a } catch {} }
}

function script:Step-AudioHubVolume([int]$delta, [bool]$showHud = $true) {
    if ($null -eq $script:AudioCtx) { return }
    $c = $script:AudioCtx
    $maxV = [Math]::Max(1, [int]$c.MaxVol)
    $newV = [Math]::Max(0, [Math]::Min($maxV, ([int]$c.VolCur + $delta)))
    $c.VolCur = $newV
    $pct = [int][Math]::Round(($newV / $maxV) * 100)

    foreach ($pair in @(@("PrgProVol","TxtProVolPct"),@("PrgCapVol","TxtCapVolPct"),@("PrgCovVol","TxtCovVolPct"))) {
        try { (AF $pair[0]).Maximum = $maxV; (AF $pair[0]).Value = $newV; (AF $pair[1]).Text = "$pct%" } catch {}
    }

    if ($script:Cfg.AudioPlayMode -eq "LocalCache" -and $script:LocalPlayer) {
        $script:LocalPlayer.Volume = [Math]::Max(0.0, [Math]::Min(1.0, ($newV / [double]$maxV)))
    } else {
        $c.VolLockUntil = [DateTime]::Now.AddSeconds(3.0)
        $c.VolTimer.Stop(); $c.VolTimer.Start()
    }

    if ($showHud) {
        $until = [DateTime]::Now.AddMilliseconds(1400)
        if ($c.ViewMode -eq "Pro") {
            $c.ProVolHudUntil = $until
            (AF "ProVolHud").Visibility = "Visible"
        } elseif ($c.ViewMode -eq "Capsule") {
            $c.CapVolHudUntil = $until
            (AF "CapTrackInfo").Visibility = "Collapsed"; (AF "CapVolHud").Visibility = "Visible"
        } elseif ($c.ViewMode -eq "Cover") {
            $c.CovVolHudUntil = $until
            (AF "CovVolHud").Visibility = "Visible"
        }
    }
}

function script:Apply-MetaAssetsToAudioUI($meta, [long]$fallbackDurMs = 0L) {
    if ($null -eq $script:AudioCtx -or $null -eq $meta) { return }
    $c = $script:AudioCtx
    # کاور Pro روی Rectangle گرد با ImageBrush رندر می‌شود تا لبه تیز هرگز نداشته باشد!
    $rcPro = AF "RectCoverPro"
    if ($meta.Cover) {
        $ib = New-Object System.Windows.Media.ImageBrush($meta.Cover)
        $ib.Stretch = "UniformToFill"
        [System.Windows.Media.RenderOptions]::SetBitmapScalingMode($ib, [System.Windows.Media.BitmapScalingMode]::HighQuality)
        $rcPro.Fill = $ib
        $rcPro.Visibility = "Visible"; (AF "TxtIcon").Visibility = "Collapsed"
    } else {
        $rcPro.Fill = $null
        $rcPro.Visibility = "Collapsed"; (AF "TxtIcon").Visibility = "Visible"
    }
    foreach ($pair in @(@("ImgCoverBig","TxtIconBig"),@("ImgCapCover","TxtCapIcon"))) {
        if ($meta.Cover) { (AF $pair[0]).Source = $meta.Cover; (AF $pair[1]).Visibility = "Collapsed" }
        else             { (AF $pair[0]).Source = $null;       (AF $pair[1]).Visibility = "Visible"   }
    }

    if ($script:Cfg.SyncCoverColor -and $meta.CoverHex) { Apply-DynamicAudioAccent $meta.CoverHex }
    $c.Lyrics = $meta.Lyrics
    Populate-FullLyricsList
    if ($c.Lyrics.Count -eq 0) { (AF "TxtLyric1").Text = $script:L.NoLyrics; (AF "TxtLyric2").Visibility = "Collapsed" }

    $dur = if ($meta.DurationMs -gt 0) { $meta.DurationMs } else { $fallbackDurMs }
    if ($dur -gt 0) {
        $c.DurationMs = $dur
        (AF "TxtTimeTotal").Text    = Format-TimeMs $dur
        (AF "SldSeek").Maximum      = [Math]::Max(1000, $dur)
        (AF "PrgPhoneSeek").Maximum = [Math]::Max(1000, $dur)
        (AF "MiniSeekBar").Maximum  = [Math]::Max(1000, $dur)
        (AF "CapSeekBar").Maximum   = [Math]::Max(1000, $dur)
    }
    $specStr = if ($meta.Specs -and $meta.Specs.Display) { $meta.Specs.Display } else { "STREAM • OPUS 48 kHz" }
    $shortSpec = if ($meta.Specs -and $meta.Specs.Format) {
        if ($meta.Specs.BitrateKbps -gt 0) { "$($meta.Specs.Format) • $($meta.Specs.BitrateKbps)k" } else { $meta.Specs.Format }
    } else { "STREAM" }
    if (-not [string]::IsNullOrWhiteSpace($meta.Album) -and $meta.Album -ne "null") { $specStr += "  •  $($meta.Album)" }
    (AF "TxtAudioSpecs").Text = $specStr
    (AF "TxtCovSpec").Text    = $shortSpec
    (AF "TxtCapSpec").Text    = $shortSpec
    Update-AudioDockToggles
}

function script:Start-LocalFilePlayback([string]$localFile, $metaObj, [long]$seekMs = 0L) {
    if (-not (Test-Path $localFile -PathType Leaf) -or $null -eq $script:AudioCtx) { return }
    try {
        if ($script:AudioCtx.Standalone) { Stop-ScrcpySafe }
        if (-not [string]::IsNullOrWhiteSpace($script:Target)) {
            Invoke-AdbAsync "-s $($script:Target) shell `"cmd media_session dispatch pause 2>/dev/null || true`""
        }
        if ($null -eq $script:LocalPlayer) {
            $script:LocalPlayer = New-Object System.Windows.Media.MediaPlayer
            $script:LocalPlayer.add_MediaEnded({
                try { if ($script:AudioCtx -and $script:Cfg.AudioPlayMode -eq "LocalCache") { Step-LibraryTrack 1 } } catch {}
            })
        }
        $script:LocalPlayer.Stop()
        $script:LocalPlayer.Open((New-Object System.Uri($localFile, [System.UriKind]::Absolute)))
        $script:LocalPlayer.Volume = [Math]::Max(0.0, [Math]::Min(1.0, ($script:AudioCtx.VolCur / [Math]::Max(1.0, $script:AudioCtx.MaxVol))))
        if ($seekMs -gt 0) { try { $script:LocalPlayer.Position = [TimeSpan]::FromMilliseconds($seekMs) } catch {} }
        $script:LocalPlayer.Play()

        $script:LocalTrackPath = $localFile
        $c = $script:AudioCtx
        $c.IsPlaying  = $true; $c.PosMs = $seekMs; $c.LastSync = [DateTime]::Now; $c.ActiveTrack = $metaObj
        $t = if ($metaObj.Title) { $metaObj.Title } else { [IO.Path]::GetFileNameWithoutExtension($localFile) }
        $a = if ($metaObj.Artist) { $metaObj.Artist } else { $script:L.Offline }
        Sync-AllAudioTitles $t $a
        Sync-AllAudioPlayIcons $true

        $info = Get-OfflineCoverAndLyrics $t $a $metaObj.Path
        Apply-MetaAssetsToAudioUI $info $metaObj.DurationMs
    } catch { Write-PhoneHubException "LocalAudio" $_ $false }
}

function script:Play-LibraryTrack($trkObj, [long]$seekMs = 0L, [bool]$askIfPhoneMode = $true) {
    if ($null -eq $trkObj -or [string]::IsNullOrWhiteSpace($trkObj.Path) -or $null -eq $script:AudioCtx) { return }
    if ($script:Cfg.AudioPlayMode -ne "LocalCache") {
        if ($askIfPhoneMode) {
            $ok = Confirm-SwitchToPcEngine "پخش مستقیم آهنگ از پوشه‌ها و پلی‌لیست از موتور پخش PC (کش محلی) استفاده می‌کند تا سیک‌بار، کاور و لایریکس کاملاً دقیق باشند. به موتور PC برویم؟" "Playing tracks from Folders & Playlists uses SyncFrame's PC Audio Engine for exact seek, covers & lyrics. Switch to PC Engine?"
            if (-not $ok) { return }
        }
        $script:Cfg.AudioPlayMode = "LocalCache"; Save-Config; Update-AudioModeVisuals
    }
    $localP = Get-LocalCachePathForRemote $trkObj.Path
    if (Test-Path $localP -PathType Leaf) {
        Start-LocalFilePlayback $localP $trkObj $seekMs
        return
    }
    if ($script:LocalCacheJob) { Cancel-BgAdbCmd $script:LocalCacheJob; $script:LocalCacheJob = $null }
    $script:LocalCacheTarget = @{ Track = $trkObj; LocalPath = $localP; OpenDacAfter = $false; ForcePicker = $false; SeekAfterMs = $seekMs; CacheOnly = $false }
    Sync-AllAudioTitles $trkObj.Title $trkObj.Artist
    (AF "TxtAudioSpecs").Text = if ($script:Cfg.Lang -eq "FA") { "در حال بارگذاری فایل اصلی در موتور پخش PC..." } else { "Loading original track into PC Audio Engine..." }
    $script:LocalCacheJob = Start-BgAdbCmd "-s $($script:Target) pull `"$($trkObj.Path)`" `"$localP`"" 90000
}

function script:Step-LibraryTrack([int]$dir) {
    if ($null -eq $script:AudioCtx) { return }
    $c = $script:AudioCtx
    $list = New-Object System.Collections.ArrayList
    if ($script:AudioActiveQueue -and $script:AudioActiveQueue.Count -gt 0) {
        foreach ($x in $script:AudioActiveQueue) { [void]$list.Add($x) }
    }
    if ($list.Count -eq 0) {
        $ap = Get-ActivePlaylistObj
        if ($ap -and $ap.Tracks) { foreach ($x in $ap.Tracks) { [void]$list.Add($x) } }
    }
    if ($list.Count -eq 0) {
        foreach ($x in (Get-LibraryTracks $script:Cfg.MusicRootDir "")) { [void]$list.Add($x) }
    }
    if ($list.Count -eq 0) { return }

    $curPath = if ($c.ActiveTrack) { [string]$c.ActiveTrack.Path } else { "" }
    $idx = -1
    for ($i = 0; $i -lt $list.Count; $i++) { if ($list[$i].Path -eq $curPath) { $idx = $i; break } }

    if ($script:Cfg.AudioShuffle -and $list.Count -gt 1) {
        $rnd = New-Object System.Random
        $pick = $idx
        for ($t = 0; $t -lt 6 -and $pick -eq $idx; $t++) { $pick = $rnd.Next(0, $list.Count) }
        Play-LibraryTrack $list[$pick] 0L $false
        return
    }
    $nextIdx = if ($idx -lt 0) { 0 } else { ($idx + $dir + $list.Count) % $list.Count }
    Play-LibraryTrack $list[$nextIdx] 0L $false
}

function script:Invoke-AudioSeek([long]$targetMs, [bool]$fromLyricClick = $false) {
    if ($null -eq $script:AudioCtx) { return }
    $c = $script:AudioCtx
    $oldMs = [long]$c.PosMs
    if ($c.DurationMs -gt 0) { $targetMs = [Math]::Max(0L, [Math]::Min($c.DurationMs, $targetMs)) }
    else { $targetMs = [Math]::Max(0L, $targetMs) }

    if ($script:Cfg.AudioPlayMode -eq "LocalCache" -and $script:LocalPlayer -and $script:LocalTrackPath) {
        $c.PosMs = $targetMs; $c.LastSync = [DateTime]::Now; $c.SeekLockUntil = [DateTime]::Now.AddSeconds(2.5)
        try { (AF "TxtTimeCur").Text = Format-TimeMs $targetMs } catch {}
        try { (AF "SldSeek").Value = [Math]::Min((AF "SldSeek").Maximum, $targetMs) } catch {}
        try { (AF "PrgPhoneSeek").Value = [Math]::Min((AF "PrgPhoneSeek").Maximum, $targetMs) } catch {}
        try { (AF "MiniSeekBar").Value  = [Math]::Min((AF "MiniSeekBar").Maximum,  $targetMs) } catch {}
        try { (AF "CapSeekBar").Value   = [Math]::Min((AF "CapSeekBar").Maximum,   $targetMs) } catch {}
        try { $script:LocalPlayer.Position = [TimeSpan]::FromMilliseconds($targetMs) } catch {}
        return
    }

    if ($c.ActiveTrack -and $c.ActiveTrack.Path) {
        $rFa = if ($fromLyricClick) { "برای پرش دقیق به این جمله لایریکس، لازم است آهنگ روی موتور پخش PC (کش محلی) اجرا شود. مایلید به موتور PC برویم؟" } else { "اندروید اجازه جابه‌جایی دقیق سیک‌بار را از طریق ADB نمی‌دهد. برای Seek دقیق میلی‌ثانیه‌ای به موتور پخش PC برویم؟" }
        $rEn = if ($fromLyricClick) { "Jumping to an exact lyric line requires playing this track on SyncFrame's PC Audio Engine. Switch to PC Engine?" } else { "Android restricts exact ADB seeking. Switch this track to SyncFrame's PC Audio Engine for exact millisecond seek?" }
        if (Confirm-SwitchToPcEngine $rFa $rEn) {
            Play-LibraryTrack $c.ActiveTrack $targetMs $false
            return
        }
    }
    $c.SeekLockUntil = [DateTime]::Now.AddSeconds(1.1)
    Invoke-PhoneMediaSeek $targetMs $oldMs
}

function script:Refresh-AudioWindowRoundClip {
    if ($null -eq $script:AudioCtx -or $null -eq $script:AudioCtx.Win) { return }
    try {
        $w = $script:AudioCtx.Win
        $w.Uid = ""
        if ($script:Cfg.Theme -eq "Glass" -and $w.IsLoaded) {
            $w.Dispatcher.BeginInvoke([Action]{
                try { if ($script:AudioCtx -and $script:AudioCtx.Win) { $script:AudioCtx.Win.Uid = ""; Update-GlassRoundedClip $script:AudioCtx.Win } } catch {}
            }, [System.Windows.Threading.DispatcherPriority]::Loaded) | Out-Null
        }
    } catch {}
}

function script:Update-ProWindowWidth {
    if ($null -eq $script:AudioCtx -or $script:AudioCtx.ViewMode -ne "Pro") { return }
    $libOn = [bool]$script:Cfg.AudioLibOpen
    $lrcOn = [bool]$script:Cfg.AudioLyricsOpen
    (AF "LeftLibCol").Visibility     = if ($libOn) { "Visible" } else { "Collapsed" }
    (AF "ColLeftDef").Width          = if ($libOn) { [System.Windows.GridLength]::new(266) } else { [System.Windows.GridLength]::new(0) }
    (AF "ColLeftGap").Width          = if ($libOn) { [System.Windows.GridLength]::new(10)  } else { [System.Windows.GridLength]::new(0) }

    (AF "RightLyricsCol").Visibility = if ($lrcOn) { "Visible" } else { "Collapsed" }
    (AF "ColRightDef").Width         = if ($lrcOn) { [System.Windows.GridLength]::new(274) } else { [System.Windows.GridLength]::new(0) }
    (AF "ColRightGap").Width         = if ($lrcOn) { [System.Windows.GridLength]::new(10)  } else { [System.Windows.GridLength]::new(0) }

    $w = 382
    if ($libOn) { $w += 276 }
    if ($lrcOn) { $w += 284 }
    $script:AudioCtx.Win.Width = $w
    Update-AudioDockToggles
    Refresh-AudioWindowRoundClip
}

function script:Set-AudioViewMode([string]$newMode, [bool]$saveOldPos = $true) {
    if ($null -eq $script:AudioCtx) { return }
    if ($newMode -notin @("Capsule","Cover","Pro")) { $newMode = "Pro" }
    $c = $script:AudioCtx; $win = $c.Win; $wa = [System.Windows.SystemParameters]::WorkArea
    if ($saveOldPos -and $win.IsLoaded -and $win.WindowState -eq "Normal") {
        $oldK = switch ($c.ViewMode) { "Capsule" { "AudioCapsule" } "Cover" { "AudioCover" } default { "AudioPro" } }
        Save-WinPos $oldK $win.Left $win.Top
    }

    $c.ViewMode = $newMode
    if ($c.Standalone) { $script:Cfg.AudioViewMode = $newMode; Save-ConfigDebounced }

    (AF "CapsuleView").Visibility  = if ($newMode -eq "Capsule") { "Visible" } else { "Collapsed" }
    (AF "CoverView").Visibility    = if ($newMode -eq "Cover")   { "Visible" } else { "Collapsed" }
    (AF "ProView").Visibility      = if ($newMode -eq "Pro")     { "Visible" } else { "Collapsed" }
    (AF "MiniSeekWrap").Visibility = if ($newMode -eq "Cover")   { "Visible" } else { "Collapsed" }
    (AF "LyricsBox").Visibility    = if ($newMode -eq "Cover")   { "Visible" } else { "Collapsed" }

    $rootBd = AF "AudioRootBorder"
    $mainSp = AF "AudioMainStack"
    if ($newMode -eq "Capsule") {
        $rootBd.CornerRadius = 22
        $mainSp.Margin = [System.Windows.Thickness]::new(7, 4, 7, 4)
    } else {
        $rootBd.CornerRadius = $c.Tokens.CardRadius
        $mainSp.Margin = [System.Windows.Thickness]::new(11, 10, 11, 10)
    }

    if ($newMode -eq "Pro") { Update-ProWindowWidth }
    $proW = 382 + $(if($script:Cfg.AudioLibOpen){276}else{0}) + $(if($script:Cfg.AudioLyricsOpen){284}else{0})
    $targetW = switch ($newMode) { "Capsule" { 436 } "Cover" { 246 } default { $proW } }
    $estH    = switch ($newMode) { "Capsule" { 48  } "Cover" { 270 } default { 564 } }
    $posK    = switch ($newMode) { "Capsule" { "AudioCapsule" } "Cover" { "AudioCover" } default { "AudioPro" } }
    $win.Width = $targetW
    $defX = $wa.Left + (($wa.Width - $targetW) / 2)
    $defY = if ($newMode -eq "Capsule") { $wa.Bottom - 64 } elseif ($newMode -eq "Cover") { [Math]::Max($wa.Top + 16, $wa.Bottom - 295) } else { [Math]::Max($wa.Top + 14, ($wa.Height - $estH) / 2) }
    $pos = Get-SavedWinPos $posK $targetW $estH $defX $defY
    $win.Left = $pos.X; $win.Top = $pos.Y

    Refresh-AudioWindowRoundClip
    if ($newMode -eq "Pro" -and $win.IsLoaded) { Refresh-AudioLibraryUI }
}

function Init-AudioPanel([bool]$isStandalone) {
    $T = Get-ThemeTokens; $fa = ($script:Cfg.Lang -eq "FA")
    $thumbXaml = if ($T.IsGlass) {
        '<Thumb Width="13" Height="13" Cursor="Hand"><Thumb.Template><ControlTemplate TargetType="Thumb"><Ellipse Fill="White" Stroke="#66FFFFFF" StrokeThickness="1.4"/></ControlTemplate></Thumb.Template></Thumb>'
    } else {
        "<Thumb Width=""6"" Height=""16"" Cursor=""Hand""><Thumb.Template><ControlTemplate TargetType=""Thumb""><Border CornerRadius=""3"" Background=""$($T.Primary)""/></ControlTemplate></Thumb.Template></Thumb>"
    }
    $trackH   = if ($T.IsGlass) { 5 } else { 6 }
    $playRad  = if ($T.IsGlass) { 24 } else { 18 }
    $icoAuLrc = Get-PhoneHubIconXaml "Lyrics"   14 $T.Lyric1Color 1.85
    $icoAuMnu = Get-PhoneHubIconXaml "Menu"     12 $T.OnSurface 1.9
    $icoAuBug = Get-PhoneHubIconXaml "Debug"    12 $T.Primary 1.85
    $icoAuCl  = Get-PhoneHubIconXaml "Close"    11 $T.OnErrCont 2.0
    $icoAuPro = Get-PhoneHubIconXaml "Queue"    12 "#FFFFFFFF" 1.9
    $icoAuCap = Get-PhoneHubIconXaml "Capsule"  12 "#FFFFFFFF" 1.9
    $icoAuCapH = Get-PhoneHubIconXaml "Capsule" 12 $T.OnSurface 1.85
    $icoAuCovH = Get-PhoneHubIconXaml "CoverArt" 12 $T.OnSurface 1.85
    $icoAuVol = Get-PhoneHubIconXaml "Volume"   13 $T.Primary 1.9
    $icoAuFld = Get-PhoneHubIconXaml "Folder"   14 $T.Primary 1.9
    $icoAuRef = Get-PhoneHubIconXaml "Refresh"  12 $T.OnSurfaceVar 1.85
    $icoAuBck = Get-PhoneHubIconXaml "Back"     12 $T.OnSurface 1.9
    $icoAuHrt = Get-PhoneHubIconXaml "Heart"    15 $T.OnSurfaceVar 1.85
    $icoAuShf = Get-PhoneHubIconXaml "Shuffle"  15 $T.OnSurfaceVar 1.85
    $icoAuPls = Get-PhoneHubIconXaml "Plus"     11 $T.OnPrimary 2.0
    $sbStyle  = Get-ModernScrollBarStyleXaml $T

    [xml]$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="SyncFrame Audio Studio" Width="942" SizeToContent="Height" WindowStyle="None"
        AllowsTransparency="True" Background="Transparent" ShowInTaskbar="True" Topmost="True"
        FontFamily="Segoe UI, Tahoma">
    <Border x:Name="AudioRootBorder" CornerRadius="$($T.CardRadius)" BorderThickness="1.3">
        <Border.Background>
            <LinearGradientBrush StartPoint="0,0" EndPoint="1,1">
                <GradientStop Color="$($T.WinBg)" Offset="0"/><GradientStop Color="$($T.WinBg2)" Offset="1"/>
            </LinearGradientBrush>
        </Border.Background>
        <Border.BorderBrush>
            <LinearGradientBrush StartPoint="0,0" EndPoint="1,1">
                <GradientStop Color="$($T.WinBorder)" Offset="0"/><GradientStop Color="$($T.WinBorder2)" Offset="1"/>
            </LinearGradientBrush>
        </Border.BorderBrush>
        <Border.Effect><DropShadowEffect BlurRadius="26" ShadowDepth="6" Opacity="0.55" Color="Black"/></Border.Effect>
        <Border.Resources>
            $sbStyle
            <Style x:Key="IconBtn" TargetType="Button">
                <Setter Property="Width" Value="28"/><Setter Property="Height" Value="28"/><Setter Property="Margin" Value="1.5,0"/>
                <Setter Property="Background" Value="Transparent"/><Setter Property="Foreground" Value="$($T.OnSurface)"/>
                <Setter Property="BorderThickness" Value="0"/><Setter Property="FontSize" Value="12.5"/>
                <Setter Property="FontFamily" Value="Segoe Fluent Icons, Segoe MDL2 Assets"/><Setter Property="Cursor" Value="Hand"/>
                <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button">
                    <Border Background="{TemplateBinding Background}" CornerRadius="14">
                        <Grid><Border x:Name="hov" Background="#26FFFFFF" CornerRadius="14" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid>
                    </Border>
                    <ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers>
                </ControlTemplate></Setter.Value></Setter>
            </Style>
            <Style x:Key="PlayBtn" TargetType="Button">
                <Setter Property="BorderThickness" Value="0"/><Setter Property="FontFamily" Value="Segoe Fluent Icons, Segoe MDL2 Assets"/><Setter Property="Cursor" Value="Hand"/>
                <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button">
                    <Border Background="{TemplateBinding Background}" CornerRadius="$playRad">
                        <Grid><Border x:Name="hov" Background="#24FFFFFF" CornerRadius="$playRad" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid>
                    </Border>
                    <ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers>
                </ControlTemplate></Setter.Value></Setter>
            </Style>
            <Style x:Key="ChipSm" TargetType="Button">
                <Setter Property="Height" Value="25"/><Setter Property="Padding" Value="9,0"/><Setter Property="BorderThickness" Value="0"/><Setter Property="FontSize" Value="9.6"/><Setter Property="FontWeight" Value="SemiBold"/><Setter Property="Cursor" Value="Hand"/>
                <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button">
                    <Border Background="{TemplateBinding Background}" CornerRadius="10" Padding="{TemplateBinding Padding}">
                        <Grid><Border x:Name="hov" Background="#22FFFFFF" CornerRadius="10" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid>
                    </Border>
                    <ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers>
                </ControlTemplate></Setter.Value></Setter>
            </Style>
            <Style x:Key="SlimSlider" TargetType="Slider">
                <Setter Property="Height" Value="18"/>
                <Setter Property="Template">
                    <Setter.Value>
                        <ControlTemplate TargetType="Slider">
                            <Grid VerticalAlignment="Center">
                                <Border Height="$trackH" CornerRadius="3" Background="$($T.SliderTrack)"/>
                                <Track x:Name="PART_Track">
                                    <Track.DecreaseRepeatButton><RepeatButton Command="Slider.DecreaseLarge"><RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Height="$trackH" CornerRadius="3" Background="$($T.SliderFill)"/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
                                    <Track.IncreaseRepeatButton><RepeatButton Command="Slider.IncreaseLarge"><RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Height="$trackH" Background="Transparent"/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
                                    <Track.Thumb>$thumbXaml</Track.Thumb>
                                </Track>
                            </Grid>
                        </ControlTemplate>
                    </Setter.Value>
                </Setter>
            </Style>
        </Border.Resources>
        <Grid>
            <Border CornerRadius="24,24,42,42" Height="38" VerticalAlignment="Top" IsHitTestVisible="False" Visibility="$($T.SheenVis)">
                <Border.Background><LinearGradientBrush StartPoint="0,0" EndPoint="0,1"><GradientStop Color="#36FFFFFF" Offset="0"/><GradientStop Color="#00FFFFFF" Offset="1"/></LinearGradientBrush></Border.Background>
            </Border>

            <StackPanel x:Name="AudioMainStack" Margin="11,10">
                <!-- ========================================================= -->
                <!-- نمای ۱: کپسول فوق‌باریک کامپکت (با خط Seek یکپارچه در لبه پایین!) -->
                <!-- ========================================================= -->
                <Grid x:Name="CapsuleView" Visibility="Collapsed" Height="38" Background="#01000000">
                    <Grid.RowDefinitions><RowDefinition Height="*"/><RowDefinition Height="2.5"/></Grid.RowDefinitions>
                    <Grid Grid.Row="0">
                        <Grid.ColumnDefinitions><ColumnDefinition Width="Auto"/><ColumnDefinition Width="*"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
                        <Border Grid.Column="0" Width="30" Height="30" CornerRadius="15" ClipToBounds="True" Background="$($T.PrimaryCont)" VerticalAlignment="Center">
                            <Grid>
                                <TextBlock x:Name="TxtCapIcon" Text="&#xE8D6;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" Foreground="$($T.OnPrimaryCont)" FontSize="13" HorizontalAlignment="Center" VerticalAlignment="Center"/>
                                <Image x:Name="ImgCapCover" Stretch="UniformToFill" RenderOptions.BitmapScalingMode="HighQuality"/>
                            </Grid>
                        </Border>
                        <Grid Grid.Column="1" Margin="8,0,6,0" VerticalAlignment="Center" Background="#01000000">
                            <StackPanel x:Name="CapTrackInfo" Visibility="Visible">
                                <DockPanel>
                                    <Border DockPanel.Dock="Right" Background="$($T.SurfaceHigh)" CornerRadius="6" Padding="5,0.5" Margin="5,0,0,0" VerticalAlignment="Center">
                                        <TextBlock x:Name="TxtCapSpec" Text="STREAM" Foreground="$($T.Primary)" FontSize="7.6" FontWeight="Bold"/>
                                    </Border>
                                    <TextBlock x:Name="TxtCapTitle" Text="SyncFrame" Foreground="$($T.OnSurface)" FontSize="10.8" FontWeight="Bold" TextTrimming="CharacterEllipsis" VerticalAlignment="Center"/>
                                </DockPanel>
                                <TextBlock x:Name="TxtCapArtist" Text="..." Foreground="$($T.OnSurfaceVar)" FontSize="8.5" Opacity="0.82" TextTrimming="CharacterEllipsis"/>
                            </StackPanel>
                            <Grid x:Name="CapVolHud" Visibility="Collapsed">
                                <Grid.ColumnDefinitions><ColumnDefinition Width="Auto"/><ColumnDefinition Width="*"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
                                <Grid Grid.Column="0" Margin="0,0,6,0" VerticalAlignment="Center">$icoAuVol</Grid>
                                <ProgressBar x:Name="PrgCapVol" Grid.Column="1" Minimum="0" Maximum="15" Value="10" Height="5" Background="$($T.SurfaceHigh)" Foreground="$($T.Primary)" BorderThickness="0" VerticalAlignment="Center"/>
                                <TextBlock x:Name="TxtCapVolPct" Grid.Column="2" Text="70%" Foreground="$($T.Primary)" FontSize="9.4" FontWeight="Bold" Margin="6,0,0,0" VerticalAlignment="Center"/>
                            </Grid>
                        </Grid>
                        <StackPanel Grid.Column="2" Orientation="Horizontal" VerticalAlignment="Center">
                            <Button x:Name="BtnCapPrev"   Content="&#xE892;" Style="{StaticResource IconBtn}" Width="24" Height="24" FontSize="10"/>
                            <Button x:Name="BtnCapPlay"   Content="&#xE768;" Width="28" Height="28" Margin="2,0" Background="$($T.Primary)" Foreground="$($T.OnPrimary)" FontSize="11.5" Style="{StaticResource PlayBtn}"/>
                            <Button x:Name="BtnCapNext"   Content="&#xE893;" Style="{StaticResource IconBtn}" Width="24" Height="24" FontSize="10"/>
                            <Button x:Name="BtnCapLyrics" Style="{StaticResource IconBtn}" Width="24" Height="24" Margin="2,0,0,0">$icoAuLrc</Button>
                            <Button x:Name="BtnCapToCov"  Content="&#xEB9F;" Style="{StaticResource IconBtn}" Width="24" Height="24" FontSize="10.5"/>
                            <Button x:Name="BtnCapToPro"  Content="&#xE740;" Style="{StaticResource IconBtn}" Width="24" Height="24" FontSize="10"/>
                            <Button x:Name="BtnCapExit"   Style="{StaticResource IconBtn}" Width="24" Height="24" Background="$($T.ErrCont)">$icoAuCl</Button>
                        </StackPanel>
                    </Grid>
                    <Border Grid.Row="1" CornerRadius="1.5" ClipToBounds="True" Margin="14,0,14,0" IsHitTestVisible="False">
                        <ProgressBar x:Name="CapSeekBar" Minimum="0" Maximum="180000" Value="0" Height="2.5" Background="#28FFFFFF" Foreground="$($T.Primary)" BorderThickness="0" IsHitTestVisible="False"/>
                    </Border>
                </Grid>

                <!-- ========================================================= -->
                <!-- نمای ۲: حالت کاور (کارت مربعی مینیمال + HUD ولوم شناور)   -->
                <!-- ========================================================= -->
                <Border x:Name="CoverView" Visibility="Collapsed" Width="224" Height="224" CornerRadius="20" ClipToBounds="True" Background="$($T.PrimaryCont)">
                    <Grid>
                        <TextBlock x:Name="TxtIconBig" Text="&#xE8D6;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" Foreground="$($T.OnPrimaryCont)" FontSize="58" HorizontalAlignment="Center" VerticalAlignment="Center"/>
                        <Image x:Name="ImgCoverBig" Stretch="UniformToFill" RenderOptions.BitmapScalingMode="HighQuality"/>
                        <Border VerticalAlignment="Top" Height="46" IsHitTestVisible="False"><Border.Background><LinearGradientBrush StartPoint="0,0" EndPoint="0,1"><GradientStop Color="#B0000000" Offset="0"/><GradientStop Color="#00000000" Offset="1"/></LinearGradientBrush></Border.Background></Border>
                        <Border VerticalAlignment="Bottom" Height="106" IsHitTestVisible="False"><Border.Background><LinearGradientBrush StartPoint="0,0" EndPoint="0,1"><GradientStop Color="#00000000" Offset="0"/><GradientStop Color="#EC0D1017" Offset="1"/></LinearGradientBrush></Border.Background></Border>
                        <Border HorizontalAlignment="Left" VerticalAlignment="Top" Margin="8" Background="#88000000" CornerRadius="8" Padding="6,2">
                            <TextBlock x:Name="TxtCovSpec" Text="STREAM" Foreground="#E2E8F0" FontSize="8.5" FontWeight="Bold"/>
                        </Border>
                        <StackPanel x:Name="CovTopControls" Orientation="Horizontal" HorizontalAlignment="Right" VerticalAlignment="Top" Margin="6">
                            <StackPanel.Style>
                                <Style TargetType="StackPanel">
                                    <Setter Property="Opacity" Value="0"/>
                                    <Style.Triggers><DataTrigger Binding="{Binding IsMouseOver, ElementName=CoverView}" Value="True"><Setter Property="Opacity" Value="1"/></DataTrigger></Style.Triggers>
                                </Style>
                            </StackPanel.Style>
                            <Button x:Name="BtnCovToCap" Style="{StaticResource IconBtn}" Width="26" Height="26" Background="#88000000">$icoAuCap</Button>
                            <Button x:Name="BtnCovToPro" Style="{StaticResource IconBtn}" Width="26" Height="26" Background="#88000000">$icoAuPro</Button>
                            <Button x:Name="BtnCovExit"  Style="{StaticResource IconBtn}" Width="26" Height="26" Background="$($T.ErrCont)">$icoAuCl</Button>
                        </StackPanel>
                        <StackPanel VerticalAlignment="Bottom" Margin="10,0,10,10">
                            <TextBlock x:Name="TxtTitleBig"  Text="SyncFrame" Foreground="White" FontSize="12.8" FontWeight="Bold" HorizontalAlignment="Center" TextTrimming="CharacterEllipsis"/>
                            <TextBlock x:Name="TxtArtistBig" Text="..." Foreground="#CBD5E1" FontSize="9.8" HorizontalAlignment="Center" TextTrimming="CharacterEllipsis" Margin="0,1,0,7"/>
                            <StackPanel Orientation="Horizontal" HorizontalAlignment="Center">
                                <Button x:Name="BtnPrevBig" Content="&#xE892;" Style="{StaticResource IconBtn}" Width="32" Height="32" Background="#66000000" Foreground="White"/>
                                <Button x:Name="BtnPlayBig" Content="&#xE768;" Width="40" Height="40" Margin="9,0" FontSize="15" Background="$($T.Primary)" Foreground="$($T.OnPrimary)" Style="{StaticResource PlayBtn}"/>
                                <Button x:Name="BtnNextBig" Content="&#xE893;" Style="{StaticResource IconBtn}" Width="32" Height="32" Background="#66000000" Foreground="White"/>
                            </StackPanel>
                        </StackPanel>
                        <Border x:Name="CovVolHud" Visibility="Collapsed" HorizontalAlignment="Center" VerticalAlignment="Center" Background="#CC0C1018" BorderBrush="$($T.WinBorder2)" BorderThickness="0.9" CornerRadius="12" Padding="10,6" Width="154" IsHitTestVisible="False">
                            <Grid>
                                <Grid.ColumnDefinitions><ColumnDefinition Width="Auto"/><ColumnDefinition Width="*"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
                                <Grid Grid.Column="0" Margin="0,0,7,0" VerticalAlignment="Center">$icoAuVol</Grid>
                                <ProgressBar x:Name="PrgCovVol" Grid.Column="1" Minimum="0" Maximum="15" Value="10" Height="5" Background="#40FFFFFF" Foreground="$($T.Primary)" BorderThickness="0" VerticalAlignment="Center"/>
                                <TextBlock x:Name="TxtCovVolPct" Grid.Column="2" Text="70%" Foreground="White" FontSize="9.5" FontWeight="Bold" Margin="7,0,0,0" VerticalAlignment="Center"/>
                            </Grid>
                        </Border>
                    </Grid>
                </Border>

                <!-- ========================================================= -->
                <!-- نمای ۳: استودیوی ۳ ستونه (کتابخانه | پلیر گرد و منظم | لایریکس وسط‌چین) -->
                <!-- ========================================================= -->
                <Grid x:Name="ProView" Visibility="Visible" Height="542">
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition x:Name="ColLeftDef"  Width="266"/>
                        <ColumnDefinition x:Name="ColLeftGap"  Width="10"/>
                        <ColumnDefinition Width="360"/>
                        <ColumnDefinition x:Name="ColRightGap" Width="10"/>
                        <ColumnDefinition x:Name="ColRightDef" Width="274"/>
                    </Grid.ColumnDefinitions>

                    <!-- ستون چپ (باز و بسته‌شونده): کتابخانه موزیک، پوشه‌ها و چند پلی‌لیست -->
                    <Border x:Name="LeftLibCol" Grid.Column="0" Background="$($T.SurfaceCont)" BorderBrush="$($T.WinBorder2)" BorderThickness="0.85" CornerRadius="18" Padding="10">
                        <Grid>
                            <Grid.RowDefinitions>
                                <RowDefinition Height="Auto"/><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/><RowDefinition Height="*"/>
                            </Grid.RowDefinitions>

                            <Grid Grid.Row="0" Margin="0,0,0,7">
                                <Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="5"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
                                <Button x:Name="BtnPickMusicDir" Grid.Column="0" Height="28" Background="$($T.SurfaceHigh)" Foreground="$($T.OnSurface)" Style="{StaticResource ChipSm}" HorizontalContentAlignment="Left">
                                    <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                                        <Grid Margin="0,0,6,0" VerticalAlignment="Center">$icoAuFld</Grid>
                                        <TextBlock x:Name="TxtMusicRootLbl" Text="All Storage" FontSize="10" FontWeight="SemiBold" MaxWidth="162" TextTrimming="CharacterEllipsis" VerticalAlignment="Center"/>
                                    </StackPanel>
                                </Button>
                                <Button x:Name="BtnRefreshLib" Grid.Column="2" Width="28" Height="28" Padding="0" Background="$($T.SurfaceHigh)" Style="{StaticResource ChipSm}">$icoAuRef</Button>
                            </Grid>

                            <Border Grid.Row="1" Background="$($T.SurfaceLow)" CornerRadius="10" Padding="2.5" Margin="0,0,0,7">
                                <Grid>
                                    <Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="2"/><ColumnDefinition Width="*"/><ColumnDefinition Width="2"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
                                    <Button x:Name="BtnLibAll"  Grid.Column="0" Height="23" Padding="4,0" FontSize="9.2" Style="{StaticResource ChipSm}"/>
                                    <Button x:Name="BtnLibFold" Grid.Column="2" Height="23" Padding="4,0" FontSize="9.2" Style="{StaticResource ChipSm}"/>
                                    <Button x:Name="BtnLibPl"   Grid.Column="4" Height="23" Padding="4,0" FontSize="9.2" Style="{StaticResource ChipSm}"/>
                                </Grid>
                            </Border>

                            <Grid Grid.Row="2" Margin="0,0,0,7">
                                <Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
                                <TextBox x:Name="TxtLibSearch" Grid.Column="0" Height="27" Background="$($T.SurfaceLow)" Foreground="$($T.OnSurface)" BorderBrush="$($T.WinBorder2)" BorderThickness="0.8" Padding="8,4" FontSize="10.2" CaretBrush="$($T.Primary)" VerticalContentAlignment="Center">
                                    <TextBox.Resources><Style TargetType="Border"><Setter Property="CornerRadius" Value="9"/></Style></TextBox.Resources>
                                </TextBox>
                                <TextBlock x:Name="LblLibSearchPh" Grid.Column="0" Foreground="$($T.OnSurfaceVar)" Opacity="0.55" FontSize="9.5" Margin="10,0" VerticalAlignment="Center" IsHitTestVisible="False"/>
                                <TextBlock x:Name="TxtLibCount" Grid.Column="1" Text="0" Foreground="$($T.Primary)" FontSize="9" FontWeight="Bold" Margin="7,0,2,0" VerticalAlignment="Center"/>
                            </Grid>

                            <Grid Grid.Row="3">
                                <Grid x:Name="LibTracksWrap" Visibility="Visible">
                                    <Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="*"/></Grid.RowDefinitions>
                                    <Border x:Name="FolderCrumbBar" Grid.Row="0" Visibility="Collapsed" Background="$($T.SurfaceHigh)" CornerRadius="10" Padding="6,5" Margin="0,0,0,6">
                                        <StackPanel>
                                            <DockPanel Margin="0,0,0,5">
                                                <Button x:Name="BtnBackFolders" DockPanel.Dock="Left" Width="22" Height="22" Padding="0" Background="$($T.SurfaceLow)" Style="{StaticResource ChipSm}" Margin="0,0,6,0">$icoAuBck</Button>
                                                <TextBlock x:Name="TxtFolderCrumb" Foreground="$($T.Primary)" FontSize="10" FontWeight="Bold" VerticalAlignment="Center" TextTrimming="CharacterEllipsis"/>
                                            </DockPanel>
                                            <Grid>
                                                <Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="5"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
                                                <Button x:Name="BtnPlayFolder"    Grid.Column="0" Height="24" Padding="6,0" FontSize="9" Background="$($T.Primary)" Foreground="$($T.OnPrimary)" Style="{StaticResource ChipSm}"/>
                                                <Button x:Name="BtnAddFolderToPl" Grid.Column="2" Height="24" Padding="6,0" FontSize="9" Background="$($T.PrimaryCont)" Foreground="$($T.OnPrimaryCont)" Style="{StaticResource ChipSm}"/>
                                            </Grid>
                                        </StackPanel>
                                    </Border>
                                    <ListBox x:Name="LstLibTracks" Grid.Row="1" Background="$($T.SurfaceLow)" BorderThickness="0" ScrollViewer.HorizontalScrollBarVisibility="Disabled">
                                        <ListBox.Resources><Style TargetType="Border"><Setter Property="CornerRadius" Value="12"/></Style></ListBox.Resources>
                                        <ListBox.ItemContainerStyle>
                                            <Style TargetType="ListBoxItem">
                                                <Setter Property="HorizontalContentAlignment" Value="Stretch"/><Setter Property="Padding" Value="6,5"/><Setter Property="Margin" Value="2,1"/><Setter Property="Background" Value="Transparent"/>
                                                <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ListBoxItem"><Border x:Name="bd" Background="{TemplateBinding Background}" CornerRadius="9" Padding="{TemplateBinding Padding}"><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="bd" Property="Background" Value="$($T.SurfaceHigh)"/></Trigger><Trigger Property="IsSelected" Value="True"><Setter TargetName="bd" Property="Background" Value="$($T.PrimaryCont)"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
                                            </Style>
                                        </ListBox.ItemContainerStyle>
                                        <ListBox.ItemTemplate>
                                            <DataTemplate>
                                                <Grid>
                                                    <Grid.ColumnDefinitions><ColumnDefinition Width="30"/><ColumnDefinition Width="*"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
                                                    <Border Grid.Column="0" Width="28" Height="28" CornerRadius="7" ClipToBounds="True" Background="$($T.PrimaryCont)" VerticalAlignment="Center">
                                                        <Grid>
                                                            <TextBlock Text="&#xE8D6;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" Foreground="$($T.OnPrimaryCont)" FontSize="11" HorizontalAlignment="Center" VerticalAlignment="Center"/>
                                                            <Image Source="{Binding Cover}" Stretch="UniformToFill" RenderOptions.BitmapScalingMode="HighQuality"/>
                                                        </Grid>
                                                    </Border>
                                                    <StackPanel Grid.Column="1" VerticalAlignment="Center" Margin="7,0,4,0">
                                                        <TextBlock Text="{Binding Title}" Foreground="$($T.OnSurface)" FontSize="10.4" FontWeight="SemiBold" TextTrimming="CharacterEllipsis"/>
                                                        <TextBlock Text="{Binding Artist}" Foreground="$($T.OnSurfaceVar)" FontSize="8.6" Opacity="0.78" TextTrimming="CharacterEllipsis"/>
                                                    </StackPanel>
                                                    <StackPanel Grid.Column="2" VerticalAlignment="Center" HorizontalAlignment="Right">
                                                        <TextBlock Text="{Binding DurStr}" Foreground="$($T.OnSurfaceVar)" FontSize="8.6" HorizontalAlignment="Right"/>
                                                        <TextBlock Text="{Binding Tag}" Foreground="$($T.Primary)" FontSize="7.8" FontWeight="Bold" HorizontalAlignment="Right"/>
                                                    </StackPanel>
                                                </Grid>
                                            </DataTemplate>
                                        </ListBox.ItemTemplate>
                                    </ListBox>
                                    <TextBlock x:Name="TxtLibEmpty" Grid.Row="1" Foreground="$($T.OnSurfaceVar)" FontSize="9.8" TextAlignment="Center" TextWrapping="Wrap" HorizontalAlignment="Center" VerticalAlignment="Center" Margin="10" Visibility="Collapsed"/>
                                </Grid>

                                <Grid x:Name="LibFoldersWrap" Visibility="Collapsed">
                                    <ListBox x:Name="LstLibFolders" Background="$($T.SurfaceLow)" BorderThickness="0" ScrollViewer.HorizontalScrollBarVisibility="Disabled">
                                        <ListBox.Resources><Style TargetType="Border"><Setter Property="CornerRadius" Value="12"/></Style></ListBox.Resources>
                                        <ListBox.ItemContainerStyle>
                                            <Style TargetType="ListBoxItem">
                                                <Setter Property="HorizontalContentAlignment" Value="Stretch"/><Setter Property="Padding" Value="8,6"/><Setter Property="Margin" Value="2,1"/><Setter Property="Background" Value="Transparent"/><Setter Property="Cursor" Value="Hand"/>
                                                <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ListBoxItem"><Border x:Name="bd" Background="{TemplateBinding Background}" CornerRadius="9" Padding="{TemplateBinding Padding}"><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="bd" Property="Background" Value="$($T.SurfaceHigh)"/></Trigger><Trigger Property="IsSelected" Value="True"><Setter TargetName="bd" Property="Background" Value="$($T.PrimaryCont)"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
                                            </Style>
                                        </ListBox.ItemContainerStyle>
                                        <ListBox.ItemTemplate>
                                            <DataTemplate>
                                                <Grid>
                                                    <Grid.ColumnDefinitions><ColumnDefinition Width="26"/><ColumnDefinition Width="*"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
                                                    <TextBlock Grid.Column="0" Text="&#xE8B7;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" Foreground="$($T.Primary)" FontSize="14" VerticalAlignment="Center"/>
                                                    <StackPanel Grid.Column="1" VerticalAlignment="Center" Margin="4,0">
                                                        <TextBlock Text="{Binding Name}" Foreground="$($T.OnSurface)" FontSize="10.6" FontWeight="SemiBold" TextTrimming="CharacterEllipsis"/>
                                                        <TextBlock Text="{Binding RelPath}" Foreground="$($T.OnSurfaceVar)" FontSize="8.2" Opacity="0.72" TextTrimming="CharacterEllipsis"/>
                                                    </StackPanel>
                                                    <Border Grid.Column="2" Background="$($T.SurfaceHigh)" CornerRadius="7" Padding="6,1.5" VerticalAlignment="Center"><TextBlock Text="{Binding CountLabel}" Foreground="$($T.Primary)" FontSize="8.6" FontWeight="Bold"/></Border>
                                                </Grid>
                                            </DataTemplate>
                                        </ListBox.ItemTemplate>
                                    </ListBox>
                                    <TextBlock x:Name="TxtFoldersEmpty" Foreground="$($T.OnSurfaceVar)" FontSize="9.8" TextAlignment="Center" HorizontalAlignment="Center" VerticalAlignment="Center" Margin="10" Visibility="Collapsed"/>
                                </Grid>

                                <Grid x:Name="LibPlaylistWrap" Visibility="Collapsed">
                                    <Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/><RowDefinition Height="*"/><RowDefinition Height="Auto"/></Grid.RowDefinitions>
                                    <DockPanel Grid.Row="0" Margin="0,0,0,5">
                                        <StackPanel DockPanel.Dock="Right" Orientation="Horizontal" VerticalAlignment="Top">
                                            <Button x:Name="BtnNewPlaylist" Width="23" Height="22" Padding="0" Background="$($T.Primary)" Style="{StaticResource ChipSm}" Margin="3,0,0,0">$icoAuPls</Button>
                                            <Button x:Name="BtnDelPlaylist" Width="23" Height="22" Padding="0" Background="$($T.ErrCont)" Foreground="$($T.OnErrCont)" Content="✕" FontSize="9" Style="{StaticResource ChipSm}" Margin="3,0,0,0"/>
                                        </StackPanel>
                                        <WrapPanel x:Name="PlSelectorWrap"/>
                                    </DockPanel>
                                    <Grid x:Name="NewPlBar" Grid.Row="1" Visibility="Collapsed" Margin="0,0,0,6">
                                        <Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="4"/><ColumnDefinition Width="Auto"/><ColumnDefinition Width="3"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
                                        <TextBox x:Name="TxtNewPlName" Grid.Column="0" Height="26" Background="$($T.SurfaceLow)" Foreground="$($T.OnSurface)" BorderBrush="$($T.WinBorder2)" BorderThickness="0.9" Padding="7,3" FontSize="10" CaretBrush="$($T.Primary)" VerticalContentAlignment="Center"><TextBox.Resources><Style TargetType="Border"><Setter Property="CornerRadius" Value="8"/></Style></TextBox.Resources></TextBox>
                                        <Button x:Name="BtnNewPlOk" Grid.Column="2" Content="✓" Width="26" Height="26" Padding="0" Background="$($T.Primary)" Foreground="$($T.OnPrimary)" Style="{StaticResource ChipSm}"/>
                                        <Button x:Name="BtnNewPlNo" Grid.Column="4" Content="✕" Width="24" Height="26" Padding="0" Background="$($T.SurfaceHigh)" Foreground="$($T.OnSurface)" Style="{StaticResource ChipSm}"/>
                                    </Grid>
                                    <ListBox x:Name="LstPlaylist" Grid.Row="2" Background="$($T.SurfaceLow)" BorderThickness="0" ScrollViewer.HorizontalScrollBarVisibility="Disabled">
                                        <ListBox.Resources><Style TargetType="Border"><Setter Property="CornerRadius" Value="12"/></Style></ListBox.Resources>
                                        <ListBox.ItemContainerStyle>
                                            <Style TargetType="ListBoxItem">
                                                <Setter Property="HorizontalContentAlignment" Value="Stretch"/><Setter Property="Padding" Value="6,5"/><Setter Property="Margin" Value="2,1"/><Setter Property="Background" Value="Transparent"/>
                                                <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ListBoxItem"><Border x:Name="bd" Background="{TemplateBinding Background}" CornerRadius="9" Padding="{TemplateBinding Padding}"><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="bd" Property="Background" Value="$($T.SurfaceHigh)"/></Trigger><Trigger Property="IsSelected" Value="True"><Setter TargetName="bd" Property="Background" Value="$($T.PrimaryCont)"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
                                            </Style>
                                        </ListBox.ItemContainerStyle>
                                        <ListBox.ItemTemplate>
                                            <DataTemplate>
                                                <Grid>
                                                    <Grid.ColumnDefinitions><ColumnDefinition Width="30"/><ColumnDefinition Width="*"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
                                                    <Border Grid.Column="0" Width="28" Height="28" CornerRadius="7" ClipToBounds="True" Background="$($T.SecCont)" VerticalAlignment="Center">
                                                        <Grid>
                                                            <TextBlock Text="&#xE768;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" Foreground="$($T.OnSecCont)" FontSize="10" HorizontalAlignment="Center" VerticalAlignment="Center"/>
                                                            <Image Source="{Binding Cover}" Stretch="UniformToFill" RenderOptions.BitmapScalingMode="HighQuality"/>
                                                        </Grid>
                                                    </Border>
                                                    <StackPanel Grid.Column="1" VerticalAlignment="Center" Margin="7,0,4,0">
                                                        <TextBlock Text="{Binding Title}" Foreground="$($T.OnSurface)" FontSize="10.4" FontWeight="SemiBold" TextTrimming="CharacterEllipsis"/>
                                                        <TextBlock Text="{Binding Artist}" Foreground="$($T.OnSurfaceVar)" FontSize="8.6" Opacity="0.78" TextTrimming="CharacterEllipsis"/>
                                                    </StackPanel>
                                                    <StackPanel Grid.Column="2" VerticalAlignment="Center" HorizontalAlignment="Right">
                                                        <TextBlock Text="{Binding DurStr}" Foreground="$($T.OnSurfaceVar)" FontSize="8.6" HorizontalAlignment="Right"/>
                                                        <TextBlock Text="{Binding Tag}" Foreground="$($T.Primary)" FontSize="7.8" FontWeight="Bold" HorizontalAlignment="Right"/>
                                                    </StackPanel>
                                                </Grid>
                                            </DataTemplate>
                                        </ListBox.ItemTemplate>
                                    </ListBox>
                                    <TextBlock x:Name="TxtPlEmpty" Grid.Row="2" Foreground="$($T.OnSurfaceVar)" FontSize="9.8" TextAlignment="Center" TextWrapping="Wrap" HorizontalAlignment="Center" VerticalAlignment="Center" Margin="10" Visibility="Collapsed"/>
                                    <StackPanel Grid.Row="3" Orientation="Horizontal" HorizontalAlignment="Center" Margin="0,6,0,0">
                                        <Button x:Name="BtnPlPlay"  Background="$($T.Primary)" Foreground="$($T.OnPrimary)" Style="{StaticResource ChipSm}" Height="23" Padding="8,0" Margin="0,0,3,0"/>
                                        <Button x:Name="BtnPlUp"    Content="▲" Background="$($T.SurfaceHigh)" Foreground="$($T.OnSurface)" Style="{StaticResource ChipSm}" Height="23" Padding="7,0" Margin="0,0,3,0"/>
                                        <Button x:Name="BtnPlDown"  Content="▼" Background="$($T.SurfaceHigh)" Foreground="$($T.OnSurface)" Style="{StaticResource ChipSm}" Height="23" Padding="7,0" Margin="0,0,3,0"/>
                                        <Button x:Name="BtnPlRem"   Background="$($T.ErrCont)" Foreground="$($T.OnErrCont)" Style="{StaticResource ChipSm}" Height="23" Padding="8,0" Margin="0,0,3,0"/>
                                        <Button x:Name="BtnPlClear" Background="$($T.SurfaceHigh)" Foreground="$($T.OnSurfaceVar)" Style="{StaticResource ChipSm}" Height="23" Padding="7,0"/>
                                    </StackPanel>
                                </Grid>
                            </Grid>
                        </Grid>
                    </Border>

                    <!-- ستون وسط (ثابت): هدر تک‌ردیفه منظم بالای کاور + کاور بزرگ کاملاً گرد با فید + داک ۴دکمه‌ای + مشخصات موزیک در پایین‌ترین ردیف -->
                    <Border Grid.Column="2" Background="$($T.SurfaceCont)" BorderBrush="$($T.WinBorder2)" BorderThickness="0.95" CornerRadius="20" Padding="10,9,10,10">
                        <Grid>
                            <Grid.RowDefinitions>
                                <RowDefinition Height="Auto"/>
                                <RowDefinition Height="*"/>
                                <RowDefinition Height="Auto"/>
                                <RowDefinition Height="Auto"/>
                                <RowDefinition Height="Auto"/>
                                <RowDefinition Height="Auto"/>
                            </Grid.RowDefinitions>

                            <!-- ردیف ۰: هدر خلوت و تک‌ردیفه بالای کاور (کاور هرگز زیر ضربدر و مینیمایز نمی‌رود!) -->
                            <Grid Grid.Row="0" Margin="0,0,0,8">
                                <Border HorizontalAlignment="Left" Background="$($T.SurfaceLow)" CornerRadius="10" Padding="2">
                                    <StackPanel Orientation="Horizontal">
                                        <Button x:Name="BtnModePhone" Style="{StaticResource ChipSm}" Height="22" Padding="9,0" FontSize="9.2" Margin="0,0,2,0"/>
                                        <Button x:Name="BtnModeLocal" Style="{StaticResource ChipSm}" Height="22" Padding="9,0" FontSize="9.2"/>
                                    </StackPanel>
                                </Border>
                                <StackPanel Orientation="Horizontal" HorizontalAlignment="Right" VerticalAlignment="Center">
                                    <Button x:Name="BtnViewCap"   Style="{StaticResource IconBtn}" Width="25" Height="25" Background="$($T.SurfaceHigh)">$icoAuCapH</Button>
                                    <Button x:Name="BtnViewCov"   Style="{StaticResource IconBtn}" Width="25" Height="25" Background="$($T.SurfaceHigh)">$icoAuCovH</Button>
                                    <Button x:Name="BtnAudioMenu" Style="{StaticResource IconBtn}" Width="25" Height="25" Background="$($T.SurfaceHigh)">$icoAuMnu</Button>
                                    <Button x:Name="BtnAudioBug"  Style="{StaticResource IconBtn}" Width="25" Height="25" Background="$($T.SurfaceHigh)">$icoAuBug</Button>
                                    <Button x:Name="BtnMin"       Content="&#xE921;" Style="{StaticResource IconBtn}" Width="25" Height="25" FontSize="9" Background="$($T.SurfaceHigh)"/>
                                    <Button x:Name="BtnExit"      Style="{StaticResource IconBtn}" Width="25" Height="25" Background="$($T.ErrCont)">$icoAuCl</Button>
                                </StackPanel>
                            </Grid>

                            <!-- ردیف ۱: کاور بزرگ فیت لبه‌ها با گوشه‌های ۱۰۰٪ گرد (Rectangle + ImageBrush) + فید نرم + عنوان روی کاور + ولوم فقط با اسکرول روی کاور -->
                            <Grid x:Name="ProCoverHero" Grid.Row="1" Margin="0,0,0,10">
                                <Border CornerRadius="18" Background="$($T.PrimaryCont)" BorderBrush="$($T.WinBorder2)" BorderThickness="0.8">
                                    <TextBlock x:Name="TxtIcon" Text="&#xE8D6;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" Foreground="$($T.OnPrimaryCont)" FontSize="78" HorizontalAlignment="Center" VerticalAlignment="Center" Opacity="0.82"/>
                                </Border>
                                <Rectangle x:Name="RectCoverPro" RadiusX="18" RadiusY="18" Visibility="Collapsed" RenderOptions.BitmapScalingMode="HighQuality"/>
                                <!-- فید نرم پایینی دقیقاً با همین RadiusX/Y=18 تا گوشه‌های پایینی کاور هم کاملاً گرد بمانند -->
                                <Rectangle RadiusX="18" RadiusY="18" IsHitTestVisible="False">
                                    <Rectangle.Fill>
                                        <LinearGradientBrush StartPoint="0,0" EndPoint="0,1">
                                            <GradientStop Color="#00090C14" Offset="0.46"/>
                                            <GradientStop Color="#9E090C14" Offset="0.74"/>
                                            <GradientStop Color="#EE090C14" Offset="1"/>
                                        </LinearGradientBrush>
                                    </Rectangle.Fill>
                                </Rectangle>

                                <!-- نمایشگر شناور ولوم (فقط با اسکرول موس روی کاور) -->
                                <Border x:Name="ProVolHud" Visibility="Collapsed" HorizontalAlignment="Center" VerticalAlignment="Center" Background="#D80B0E16" BorderBrush="$($T.WinBorder)" BorderThickness="1" CornerRadius="14" Padding="13,8" Width="188" IsHitTestVisible="False">
                                    <Grid>
                                        <Grid.ColumnDefinitions><ColumnDefinition Width="Auto"/><ColumnDefinition Width="*"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
                                        <Grid Grid.Column="0" Margin="0,0,8,0" VerticalAlignment="Center">$icoAuVol</Grid>
                                        <ProgressBar x:Name="PrgProVol" Grid.Column="1" Minimum="0" Maximum="15" Value="10" Height="6" Background="#40FFFFFF" Foreground="$($T.Primary)" BorderThickness="0" VerticalAlignment="Center"/>
                                        <TextBlock x:Name="TxtProVolPct" Grid.Column="2" Text="70%" Foreground="White" FontSize="10.2" FontWeight="Bold" Margin="8,0,0,0" VerticalAlignment="Center"/>
                                    </Grid>
                                </Border>

                                <!-- عنوان آهنگ و خواننده روی بخش فید پایینی کاور -->
                                <StackPanel VerticalAlignment="Bottom" Margin="14,0,14,13">
                                    <TextBlock x:Name="TxtTitle"  Text="SyncFrame" Foreground="White" FontSize="17" FontWeight="Bold" HorizontalAlignment="Center" TextTrimming="CharacterEllipsis">
                                        <TextBlock.Effect><DropShadowEffect BlurRadius="10" ShadowDepth="1" Opacity="0.72" Color="Black"/></TextBlock.Effect>
                                    </TextBlock>
                                    <TextBlock x:Name="TxtArtist" Text="..." Foreground="#CBD5E1" FontSize="11.2" HorizontalAlignment="Center" TextTrimming="CharacterEllipsis" Margin="0,2,0,0"/>
                                </StackPanel>
                            </Grid>

                            <!-- ردیف ۲: سیک‌بار (حالت گوشی: نمایشی غیرقابل جابه‌جایی | حالت PC: اسلایدر تعاملی دقیق) -->
                            <Grid Grid.Row="2" Margin="4,0,4,8">
                                <Grid.ColumnDefinitions><ColumnDefinition Width="36"/><ColumnDefinition Width="*"/><ColumnDefinition Width="36"/></Grid.ColumnDefinitions>
                                <TextBlock x:Name="TxtTimeCur" Grid.Column="0" Text="00:00" Foreground="$($T.OnSurfaceVar)" FontSize="9.4" VerticalAlignment="Center"/>
                                <Grid Grid.Column="1" Margin="6,0" VerticalAlignment="Center">
                                    <Border CornerRadius="3" ClipToBounds="True" Height="5" VerticalAlignment="Center" IsHitTestVisible="False">
                                        <ProgressBar x:Name="PrgPhoneSeek" Minimum="0" Maximum="180000" Value="0" Height="5" Background="$($T.SliderTrack)" Foreground="$($T.Primary)" BorderThickness="0" IsHitTestVisible="False"/>
                                    </Border>
                                    <Slider x:Name="SldSeek" Visibility="Collapsed" Minimum="0" Maximum="180000" Value="0" IsMoveToPointEnabled="True" Style="{StaticResource SlimSlider}" Cursor="Hand"/>
                                </Grid>
                                <TextBlock x:Name="TxtTimeTotal" Grid.Column="2" Text="00:00" Foreground="$($T.OnSurfaceVar)" FontSize="9.4" TextAlignment="Right" VerticalAlignment="Center"/>
                            </Grid>

                            <!-- ردیف ۳: کنترل‌های پخش (دکمه‌های ±10 فقط در حالت موتور PC ظاهر می‌شوند) -->
                            <StackPanel Grid.Row="3" Orientation="Horizontal" HorizontalAlignment="Center" VerticalAlignment="Center" Margin="0,0,0,10">
                                <Button x:Name="BtnPrev"  Content="&#xE892;" Style="{StaticResource IconBtn}" Width="36" Height="36" FontSize="15.5"/>
                                <Button x:Name="BtnRew10" Content="-10" Visibility="Collapsed" FontFamily="Segoe UI" FontSize="9.8" FontWeight="Bold" Style="{StaticResource IconBtn}" Width="32" Height="32" Margin="4,0"/>
                                <Button x:Name="BtnPlay"  Content="&#xE768;" Width="50" Height="50" Margin="9,0" Background="$($T.Primary)" Foreground="$($T.OnPrimary)" FontSize="19.5" Style="{StaticResource PlayBtn}"/>
                                <Button x:Name="BtnFwd10" Content="+10" Visibility="Collapsed" FontFamily="Segoe UI" FontSize="9.8" FontWeight="Bold" Style="{StaticResource IconBtn}" Width="32" Height="32" Margin="4,0"/>
                                <Button x:Name="BtnNext"  Content="&#xE893;" Style="{StaticResource IconBtn}" Width="36" Height="36" FontSize="15.5"/>
                            </StackPanel>

                            <!-- ردیف ۴: ۴ دکمه متعادل و تمیز پایین: پوشه | قلب | شافل | لایریکس -->
                            <Grid Grid.Row="4" Margin="14,0,14,8">
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width="*"/><ColumnDefinition Width="*"/><ColumnDefinition Width="*"/><ColumnDefinition Width="*"/>
                                </Grid.ColumnDefinitions>
                                <Button x:Name="BtnToggleLib" Grid.Column="0" Width="36" Height="34" HorizontalAlignment="Center" Background="$($T.PrimaryCont)" Style="{StaticResource IconBtn}">$icoAuFld</Button>
                                <Button x:Name="BtnHeart"     Grid.Column="1" Width="36" Height="34" HorizontalAlignment="Center" Background="$($T.SurfaceHigh)" Style="{StaticResource IconBtn}">$icoAuHrt</Button>
                                <Button x:Name="BtnShuffle"   Grid.Column="2" Width="36" Height="34" HorizontalAlignment="Center" Background="$($T.SurfaceHigh)" Style="{StaticResource IconBtn}">$icoAuShf</Button>
                                <Button x:Name="BtnLyrics"    Grid.Column="3" Width="36" Height="34" HorizontalAlignment="Center" Background="$($T.PrimaryCont)" Style="{StaticResource IconBtn}">$icoAuLrc</Button>
                            </Grid>

                            <!-- ردیف ۵ (پایین‌ترین بخش): مشخصات فنی موزیک زیر شافل و دکمه‌های پایین -->
                            <Border Grid.Row="5" Background="$($T.SurfaceLow)" BorderBrush="$($T.WinBorder2)" BorderThickness="0.7" CornerRadius="10" Padding="10,4" HorizontalAlignment="Center" MaxWidth="334">
                                <TextBlock x:Name="TxtAudioSpecs" Text="STREAM • Auto" Foreground="$($T.Primary)" FontSize="9.2" FontWeight="SemiBold" TextTrimming="CharacterEllipsis"/>
                            </Border>
                        </Grid>
                    </Border>

                    <!-- ستون راست (باز و بسته‌شونده): لایریکس کامل با وسط‌چینی خودکار و بازگشت بعد از اسکرول کاربر -->
                    <Border x:Name="RightLyricsCol" Grid.Column="4" Visibility="Visible" Background="$($T.SurfaceCont)" BorderBrush="$($T.WinBorder2)" BorderThickness="0.85" CornerRadius="18" Padding="10">
                        <Grid>
                            <Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="*"/></Grid.RowDefinitions>
                            <DockPanel Grid.Row="0" Margin="3,0,3,8">
                                <TextBlock x:Name="LblLyricsHint" DockPanel.Dock="Right" Foreground="$($T.Primary)" FontSize="8.4" Opacity="0.88" VerticalAlignment="Center"/>
                                <TextBlock x:Name="LblLyricsHdr"  Foreground="$($T.OnSurface)" FontSize="12" FontWeight="Bold" VerticalAlignment="Center"/>
                            </DockPanel>
                            <ListBox x:Name="LstLyrics" Grid.Row="1" Background="$($T.SurfaceLow)" BorderThickness="0"
                                     ScrollViewer.HorizontalScrollBarVisibility="Disabled" ScrollViewer.CanContentScroll="False">
                                <ListBox.Template>
                                    <ControlTemplate TargetType="ListBox">
                                        <Border Background="{TemplateBinding Background}" CornerRadius="12" Padding="2">
                                            <ScrollViewer Focusable="False" VerticalScrollBarVisibility="Auto" HorizontalScrollBarVisibility="Disabled" CanContentScroll="False">
                                                <ItemsPresenter Margin="0,175,0,175"/>
                                            </ScrollViewer>
                                        </Border>
                                    </ControlTemplate>
                                </ListBox.Template>
                                <ListBox.ItemContainerStyle>
                                    <Style TargetType="ListBoxItem">
                                        <Setter Property="HorizontalContentAlignment" Value="Stretch"/><Setter Property="Padding" Value="9,7"/><Setter Property="Margin" Value="2,2"/><Setter Property="Background" Value="Transparent"/><Setter Property="Cursor" Value="Hand"/>
                                        <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ListBoxItem">
                                            <Border x:Name="bd" Background="{TemplateBinding Background}" CornerRadius="10" Padding="{TemplateBinding Padding}"><ContentPresenter/></Border>
                                            <ControlTemplate.Triggers>
                                                <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="bd" Property="Background" Value="$($T.SurfaceHigh)"/></Trigger>
                                                <DataTrigger Binding="{Binding IsActive}" Value="True"><Setter TargetName="bd" Property="Background" Value="$($T.PrimaryCont)"/></DataTrigger>
                                            </ControlTemplate.Triggers>
                                        </ControlTemplate></Setter.Value></Setter>
                                    </Style>
                                </ListBox.ItemContainerStyle>
                                <ListBox.ItemTemplate>
                                    <DataTemplate>
                                        <StackPanel>
                                            <TextBlock Text="{Binding Line1}" FlowDirection="{Binding Dir1}" TextAlignment="Center" TextWrapping="Wrap">
                                                <TextBlock.Style>
                                                    <Style TargetType="TextBlock">
                                                        <Setter Property="Foreground" Value="$($T.OnSurfaceVar)"/>
                                                        <Setter Property="FontSize" Value="11"/>
                                                        <Setter Property="Opacity" Value="0.62"/>
                                                        <Style.Triggers>
                                                            <DataTrigger Binding="{Binding IsActive}" Value="True">
                                                                <Setter Property="Foreground" Value="$($T.OnPrimaryCont)"/>
                                                                <Setter Property="FontSize" Value="13"/>
                                                                <Setter Property="FontWeight" Value="Bold"/>
                                                                <Setter Property="Opacity" Value="1"/>
                                                            </DataTrigger>
                                                        </Style.Triggers>
                                                    </Style>
                                                </TextBlock.Style>
                                            </TextBlock>
                                            <TextBlock Text="{Binding Line2}" FlowDirection="{Binding Dir2}" Visibility="{Binding Vis2}" TextAlignment="Center" TextWrapping="Wrap" Margin="0,2,0,0">
                                                <TextBlock.Style>
                                                    <Style TargetType="TextBlock">
                                                        <Setter Property="Foreground" Value="$($T.Lyric2Color)"/>
                                                        <Setter Property="FontSize" Value="9.8"/>
                                                        <Setter Property="Opacity" Value="0.60"/>
                                                        <Style.Triggers>
                                                            <DataTrigger Binding="{Binding IsActive}" Value="True">
                                                                <Setter Property="FontWeight" Value="SemiBold"/>
                                                                <Setter Property="Opacity" Value="0.96"/>
                                                            </DataTrigger>
                                                        </Style.Triggers>
                                                    </Style>
                                                </TextBlock.Style>
                                            </TextBlock>
                                        </StackPanel>
                                    </DataTemplate>
                                </ListBox.ItemTemplate>
                            </ListBox>
                            <TextBlock x:Name="TxtLyricsEmpty" Grid.Row="1" Foreground="$($T.OnSurfaceVar)" FontSize="10" TextAlignment="Center" TextWrapping="Wrap" HorizontalAlignment="Center" VerticalAlignment="Center" Margin="14" Visibility="Visible"/>
                        </Grid>
                    </Border>
                </Grid>

                <!-- خط باریک و غیرتعاملی پیشرفت آهنگ (برای حالت کاور بین کاور و لایریکس) -->
                <Border x:Name="MiniSeekWrap" Visibility="Collapsed" CornerRadius="2" ClipToBounds="True" Margin="6,6,6,0" Height="3.5" IsHitTestVisible="False">
                    <ProgressBar x:Name="MiniSeekBar" Minimum="0" Maximum="180000" Value="0" Height="3.5" Background="$($T.SliderTrack)" Foreground="$($T.Primary)" BorderThickness="0" IsHitTestVisible="False"/>
                </Border>

                <!-- کادر کوچک لایریکس (برای حالت کاور و در صورت باز کردن لایریکس در کامپکت) -->
                <Border x:Name="LyricsBox" Background="$($T.SurfaceCont)" BorderBrush="$($T.WinBorder)" BorderThickness="0.8" CornerRadius="14" Padding="10,5" Margin="0,6,0,0" Visibility="Collapsed">
                    <StackPanel>
                        <TextBlock x:Name="TxtLyric1" Text="♪ ..." Foreground="$($T.Lyric1Color)" FontSize="11.2" FontWeight="SemiBold" HorizontalAlignment="Center" TextAlignment="Center" TextWrapping="Wrap"/>
                        <TextBlock x:Name="TxtLyric2" Text="" Foreground="$($T.Lyric2Color)" FontSize="9.8" HorizontalAlignment="Center" TextAlignment="Center" TextWrapping="Wrap" Margin="0,1.5,0,0" Visibility="Collapsed"/>
                    </StackPanel>
                </Border>
            </StackPanel>
        </Grid>
    </Border>
</Window>
"@
    $w = [Windows.Markup.XamlReader]::Load((New-Object System.Xml.XmlNodeReader $xaml))
    Apply-WindowGlass $w
    $volDebounce = New-Object System.Windows.Threading.DispatcherTimer; $volDebounce.Interval = [TimeSpan]::FromMilliseconds(160)
    $lrcTimer    = New-Object System.Windows.Threading.DispatcherTimer; $lrcTimer.Interval    = [TimeSpan]::FromMilliseconds(170)

    $initMode = if ($isStandalone) { if ($script:Cfg.AudioViewMode -in @("Capsule","Cover","Pro")) { $script:Cfg.AudioViewMode } else { "Pro" } } else { "Capsule" }
    Set-AudioActiveQueue $null
    $script:AudioCtx = @{
        Win = $w; Standalone = $isStandalone; ViewMode = $initMode; Tokens = $T
        VolCur = 10; MaxVol = 15; Muted = $false; Seeking = $false
        VolLockUntil = [DateTime]::MinValue; SeekLockUntil = [DateTime]::MinValue
        ProVolHudUntil = [DateTime]::MinValue; CapVolHudUntil = [DateTime]::MinValue; CovVolHudUntil = [DateTime]::MinValue
        LyricsUserScrollUntil = [DateTime]::MinValue; LyricsNeedsRecenter = $false
        LastSongKey = ""; Lyrics = @(); LastLyricIdx = -1; PosMs = 0L; DurationMs = 0L; IsPlaying = $false; LastSync = [DateTime]::Now
        ActiveTrack = $null; BrowseFolder = ""
        VolTimer = $volDebounce; LrcTimer = $lrcTimer; BgJob = $null; LastPollAt = [DateTime]::MinValue
    }

    $w.Add_MouseLeftButtonDown({ Safe-DragWindow $script:AudioCtx.Win $_.OriginalSource })

    # برچسب‌های دوزبانه
    (AF "BtnModePhone").Content     = if ($fa) { "گوشی" } else { "Phone" }
    (AF "BtnModeLocal").Content     = if ($fa) { "موتور PC" } else { "PC Engine" }
    (AF "BtnLibAll").Content        = if ($fa) { "همه موزیک‌ها" } else { "All Music" }
    (AF "BtnLibFold").Content       = if ($fa) { "پوشه‌ها" } else { "Folders" }
    (AF "BtnLibPl").Content         = if ($fa) { "پلی‌لیست‌ها" } else { "Playlists" }
    (AF "BtnPlayFolder").Content    = if ($fa) { "▶ پخش پوشه" } else { "▶ Play Folder" }
    (AF "BtnAddFolderToPl").Content = if ($fa) { "+♥ به پلی‌لیست" } else { "+♥ Add to Playlist" }
    (AF "LblLibSearchPh").Text      = if ($fa) { "جستجو..." } else { "Search..." }
    (AF "TxtLibEmpty").Text         = if ($fa) { "آهنگی در این مسیر پیدا نشد." } else { "No songs found in this folder." }
    (AF "TxtFoldersEmpty").Text     = if ($fa) { "پوشه‌ای با فایل صوتی پیدا نشد." } else { "No folders with audio found." }
    (AF "TxtPlEmpty").Text          = if ($fa) { "این پلی‌لیست خالی است — روی ♥ بزن یا یک پوشه اضافه کن." } else { "Playlist is empty — click ♥ or add a folder." }
    (AF "BtnPlPlay").Content        = if ($fa) { "پخش" } else { "Play" }
    (AF "BtnPlRem").Content         = if ($fa) { "حذف" } else { "Del" }
    (AF "BtnPlClear").Content       = if ($fa) { "پاک" } else { "Clear" }
    (AF "LblLyricsHdr").Text        = if ($fa) { "لایریکس همگام" } else { "Synced Lyrics" }
    (AF "LblLyricsHint").Text       = if ($fa) { "کلیک = پرش  •  وسط‌چین خودکار" } else { "Click = seek  •  Auto-center" }
    (AF "TxtLyricsEmpty").Text      = $script:L.NoLyrics

    (AF "BtnViewCap").ToolTip      = if ($fa) { "نمای کپسول کامپکت" } else { "Compact Capsule View" }
    (AF "BtnViewCov").ToolTip      = if ($fa) { "نمای کاور مربعی" } else { "Minimal Cover View" }
    (AF "BtnAudioMenu").ToolTip    = if ($fa) { "منوی ابزارها (پلیر DAC، خروجی صدا، پاکسازی کش، تغییر حالت‌ها و سنجاق)" } else { "Menu (DAC Player, Audio Output, Clear Cache, Switch Modes & Pin)" }
    (AF "BtnToggleLib").ToolTip    = if ($fa) { "باز و بسته کردن پنل کتابخانه فایل (سمت چپ)" } else { "Open / Close Left Music Library Panel" }
    (AF "BtnPickMusicDir").ToolTip = if ($fa) { "انتخاب پوشه اصلی موزیک‌ها روی گوشی" } else { "Choose main music folder on phone" }
    (AF "BtnRefreshLib").ToolTip   = if ($fa) { "اسکن مجدد موزیک‌های گوشی" } else { "Rescan phone music library" }
    (AF "BtnNewPlaylist").ToolTip  = if ($fa) { "ساخت پلی‌لیست جدید" } else { "Create new playlist" }
    (AF "BtnDelPlaylist").ToolTip  = if ($fa) { "حذف پلی‌لیست فعلی" } else { "Delete active playlist" }
    (AF "BtnHeart").ToolTip        = if ($fa) { "افزودن به پلی‌لیست فعال + ذخیره در کش محلی PC" } else { "Add to Active Playlist + Save in PC Cache" }
    (AF "BtnShuffle").ToolTip      = if ($fa) { "پخش تصادفی (Shuffle)" } else { "Toggle Shuffle Playback" }
    (AF "BtnLyrics").ToolTip       = if ($fa) { "باز و بسته کردن پنل لایریکس (سمت راست)" } else { "Open / Close Right Synced Lyrics Panel" }
    (AF "BtnAudioBug").ToolTip     = if ($fa) { "گزارش سریع مشکل + کپی خودکار لاگ‌های امن" } else { "Quick Bug Report + Copy Masked Logs" }
    (AF "BtnCapToCov").ToolTip     = if ($fa) { "نمای کاور" } else { "Cover View" }
    (AF "BtnCapToPro").ToolTip     = if ($fa) { "نمای پلیر حرفه‌ای" } else { "Pro Player View" }
    (AF "BtnCovToCap").ToolTip     = if ($fa) { "نمای کامپکت" } else { "Compact View" }
    (AF "BtnCovToPro").ToolTip     = if ($fa) { "نمای پلیر حرفه‌ای" } else { "Pro Player View" }
    (AF "BtnCapLyrics").ToolTip    = $script:L.TipLyrics
    (AF "BtnMin").ToolTip          = $script:L.TipMin;      (AF "BtnExit").ToolTip = $script:L.TipExit
    (AF "ProCoverHero").ToolTip    = if ($fa) { "اسکرول موس روی کاور = تنظیم صدا" } else { "Scroll mouse wheel over cover to adjust volume" }

    Update-AudioModeVisuals
    Update-AudioDockToggles
    Set-AudioViewMode $initMode $false

    # سوییچ نماها + باز/بستن ستون چپ و راست
    (AF "BtnViewCap").Add_Click({   Set-AudioViewMode "Capsule" $true })
    (AF "BtnViewCov").Add_Click({   Set-AudioViewMode "Cover"   $true })
    (AF "BtnCapToCov").Add_Click({  Set-AudioViewMode "Cover"   $true })
    (AF "BtnCapToPro").Add_Click({  Set-AudioViewMode "Pro"     $true })
    (AF "BtnCovToCap").Add_Click({  Set-AudioViewMode "Capsule" $true })
    (AF "BtnCovToPro").Add_Click({  Set-AudioViewMode "Pro"     $true })
    (AF "BtnAudioBug").Add_Click({  Show-QuickBugReporter "Audio" })
    (AF "BtnToggleLib").Add_Click({ $script:Cfg.AudioLibOpen = -not $script:Cfg.AudioLibOpen; Save-Config; Update-ProWindowWidth; if ($script:Cfg.AudioLibOpen) { Refresh-AudioLibraryUI } })
    (AF "BtnLyrics").Add_Click({    $script:Cfg.AudioLyricsOpen = -not $script:Cfg.AudioLyricsOpen; Save-Config; Update-ProWindowWidth })
    (AF "BtnCapLyrics").Add_Click({ $lb = AF "LyricsBox"; $lb.Visibility = if ($lb.Visibility -eq "Visible") { "Collapsed" } else { "Visible" } })

    # ستون چپ: پوشه اصلی، تب‌ها، پوشه‌ها، پخش پوشه، افزودن پوشه به پلی‌لیست، و چند پلی‌لیست
    (AF "BtnPickMusicDir").Add_Click({ if (Show-MusicFolderPicker) { $script:AudioCtx.BrowseFolder = ""; Refresh-AudioLibraryUI } })
    (AF "BtnRefreshLib").Add_Click({   $script:AudioIndex = $null; if ($script:MetaCache) { $script:MetaCache.Clear() }; Ensure-AudioIndex $true | Out-Null; Refresh-AudioLibraryUI })
    (AF "BtnLibAll").Add_Click({  $script:Cfg.AudioLibTab = "All";      $script:AudioCtx.BrowseFolder = ""; Save-ConfigDebounced; Refresh-AudioLibraryUI })
    (AF "BtnLibFold").Add_Click({ $script:Cfg.AudioLibTab = "Folders";  $script:AudioCtx.BrowseFolder = ""; Save-ConfigDebounced; Refresh-AudioLibraryUI })
    (AF "BtnLibPl").Add_Click({   $script:Cfg.AudioLibTab = "Playlist"; $script:AudioCtx.BrowseFolder = ""; Save-ConfigDebounced; Refresh-AudioLibraryUI })
    (AF "BtnBackFolders").Add_Click({ $script:AudioCtx.BrowseFolder = ""; Refresh-AudioLibraryUI })
    (AF "TxtLibSearch").Add_TextChanged({
        (AF "LblLibSearchPh").Visibility = if ([string]::IsNullOrEmpty((AF "TxtLibSearch").Text)) { "Visible" } else { "Collapsed" }
        Refresh-AudioLibraryUI
    })

    # انتخاب مطمئن پوشه -> باز شدن فوری آهنگ‌های آن پوشه و زیرپوشه‌هایش!
    (AF "LstLibFolders").Add_SelectionChanged({
        if ($script:LibRefreshing) { return }
        $sel = (AF "LstLibFolders").SelectedItem
        if ($sel -and $sel.Path) {
            $script:AudioCtx.BrowseFolder = [string]$sel.Path
            Refresh-AudioLibraryUI
        }
    })
    (AF "BtnPlayFolder").Add_Click({
        if ($script:AudioActiveQueue -and $script:AudioActiveQueue.Count -gt 0) {
            if ($script:Cfg.AudioShuffle -and $script:AudioActiveQueue.Count -gt 1) {
                $rnd = New-Object System.Random; Play-LibraryTrack $script:AudioActiveQueue[$rnd.Next(0, $script:AudioActiveQueue.Count)] 0L $true
            } else { Play-LibraryTrack $script:AudioActiveQueue[0] 0L $true }
        }
    })
    (AF "BtnAddFolderToPl").Add_Click({ Add-FolderTracksToActivePlaylist $script:AudioActiveQueue })

    (AF "LstLibTracks").Add_MouseDoubleClick({ $sel = (AF "LstLibTracks").SelectedItem; if ($sel) { Play-LibraryTrack $sel 0L $true } })
    (AF "LstPlaylist").Add_MouseDoubleClick({  $sel = (AF "LstPlaylist").SelectedItem;  if ($sel) { Play-LibraryTrack $sel 0L $true } })

    # مدیریت چند پلی‌لیست
    (AF "BtnNewPlaylist").Add_Click({
        (AF "NewPlBar").Visibility = "Visible"; (AF "TxtNewPlName").Text = ""; (AF "TxtNewPlName").Focus() | Out-Null
    })
    (AF "BtnNewPlNo").Add_Click({ (AF "NewPlBar").Visibility = "Collapsed" })
    (AF "BtnNewPlOk").Add_Click({
        $nm = (AF "TxtNewPlName").Text.Trim()
        if (-not [string]::IsNullOrWhiteSpace($nm)) {
            Ensure-AudioPlaylists
            $exists = (@($script:Cfg.AudioPlaylists | Where-Object { $_.Name -ieq $nm })).Count -gt 0
            if (-not $exists) {
                $script:Cfg.AudioPlaylists = @($script:Cfg.AudioPlaylists) + ([PSCustomObject]@{ Name = $nm; Tracks = @() })
            }
            $script:Cfg.ActivePlaylistName = $nm
            Save-Config
        }
        (AF "NewPlBar").Visibility = "Collapsed"
        Refresh-AudioLibraryUI
    })
    (AF "BtnDelPlaylist").Add_Click({
        Ensure-AudioPlaylists
        if (@($script:Cfg.AudioPlaylists).Count -le 1) { return }
        $act = [string]$script:Cfg.ActivePlaylistName
        $script:Cfg.AudioPlaylists = @($script:Cfg.AudioPlaylists | Where-Object { $_.Name -ne $act })
        $script:Cfg.ActivePlaylistName = $script:Cfg.AudioPlaylists[0].Name
        Save-Config; Refresh-AudioLibraryUI
    })
    (AF "BtnPlPlay").Add_Click({
        $sel = (AF "LstPlaylist").SelectedItem
        if ($sel) { Play-LibraryTrack $sel 0L $true }
        elseif ($script:AudioActiveQueue -and $script:AudioActiveQueue.Count -gt 0) { Play-LibraryTrack $script:AudioActiveQueue[0] 0L $true }
    })
    (AF "BtnPlRem").Add_Click({
        $sel = (AF "LstPlaylist").SelectedItem; $ap = Get-ActivePlaylistObj
        if ($sel -and $ap) { $ap.Tracks = @($ap.Tracks | Where-Object { $_.Path -ne $sel.Path }); Save-Config; Refresh-AudioLibraryUI }
    })
    (AF "BtnPlUp").Add_Click({
        $lst = AF "LstPlaylist"; $i = $lst.SelectedIndex; $ap = Get-ActivePlaylistObj
        if ($ap -and $i -gt 0) {
            $arr = @($ap.Tracks); $tmp = $arr[$i - 1]; $arr[$i - 1] = $arr[$i]; $arr[$i] = $tmp
            $ap.Tracks = $arr; Save-Config; Refresh-AudioLibraryUI; $lst.SelectedIndex = $i - 1
        }
    })
    (AF "BtnPlDown").Add_Click({
        $lst = AF "LstPlaylist"; $i = $lst.SelectedIndex; $ap = Get-ActivePlaylistObj
        if ($ap -and $i -ge 0 -and $i -lt (@($ap.Tracks).Count - 1)) {
            $arr = @($ap.Tracks); $tmp = $arr[$i + 1]; $arr[$i + 1] = $arr[$i]; $arr[$i] = $tmp
            $ap.Tracks = $arr; Save-Config; Refresh-AudioLibraryUI; $lst.SelectedIndex = $i + 1
        }
    })
    (AF "BtnPlClear").Add_Click({ $ap = Get-ActivePlaylistObj; if ($ap) { $ap.Tracks = @(); Save-Config; Refresh-AudioLibraryUI } })

    # لایریکس: مکث ۴.۵ ثانیه‌ای هنگام اسکرول کاربر + کلیک روی هر جمله برای پرش
    (AF "LstLyrics").Add_PreviewMouseWheel({
        if ($script:AudioCtx) {
            $script:AudioCtx.LyricsUserScrollUntil = [DateTime]::Now.AddSeconds(4.5)
            $script:AudioCtx.LyricsNeedsRecenter   = $true
        }
    })
    (AF "LstLyrics").Add_PreviewMouseLeftButtonDown({
        param($s,$e)
        $cur = $e.OriginalSource
        while ($cur -ne $null) {
            if ($cur -is [System.Windows.Controls.Primitives.ScrollBar] -or $cur -is [System.Windows.Controls.Primitives.Thumb]) {
                if ($script:AudioCtx) {
                    $script:AudioCtx.LyricsUserScrollUntil = [DateTime]::Now.AddSeconds(4.5)
                    $script:AudioCtx.LyricsNeedsRecenter   = $true
                }
                return
            }
            $cur = if ($cur -is [System.Windows.Media.Visual]) { [System.Windows.Media.VisualTreeHelper]::GetParent($cur) } else { [System.Windows.LogicalTreeHelper]::GetParent($cur) }
        }
    })
    (AF "LstLyrics").Add_PreviewMouseLeftButtonUp({
        param($s,$e)
        $cur = $e.OriginalSource
        while ($cur -ne $null) {
            if ($cur -is [System.Windows.Controls.Primitives.ScrollBar] -or $cur -is [System.Windows.Controls.Primitives.Thumb]) { return }
            if ($cur -is [System.Windows.Controls.ListBoxItem]) {
                $sel = $cur.Content
                if ($sel -and $null -ne $sel.Ms) {
                    $script:AudioCtx.LyricsUserScrollUntil = [DateTime]::MinValue
                    $script:AudioCtx.LyricsNeedsRecenter   = $true
                    Invoke-AudioSeek ([long]$sel.Ms) $true
                }
                return
            }
            $cur = if ($cur -is [System.Windows.Media.Visual]) { [System.Windows.Media.VisualTreeHelper]::GetParent($cur) } else { [System.Windows.LogicalTreeHelper]::GetParent($cur) }
        }
    })

    (AF "BtnHeart").Add_Click({ Toggle-HeartCurrentTrack })
    (AF "BtnShuffle").Add_Click({ $script:Cfg.AudioShuffle = -not $script:Cfg.AudioShuffle; Save-Config; Update-AudioDockToggles })

    # سوییچ موتور پخش (گوشی / موتور PC)
    (AF "BtnModePhone").Add_Click({
        $script:Cfg.AudioPlayMode = "Phone"; Save-Config
        Stop-LocalAudioPlayback; Update-AudioModeVisuals
        if ($script:AudioCtx.Standalone -and ($null -eq $script:ScProc -or $script:ScProc.HasExited)) {
            $pArg = "--tcpip=$($script:Target) --no-video --no-window --audio-buffer=80"
            $fArg = "--tcpip=$($script:Target) --no-video --audio-buffer=80 --window-x=-32000 --window-y=-32000 --window-width=1 --window-height=1"
            Start-ScrcpyTracked $pArg $fArg "Audio" 420 $true $true | Out-Null
        }
    })
    (AF "BtnModeLocal").Add_Click({
        $script:Cfg.AudioPlayMode = "LocalCache"; Save-Config; Update-AudioModeVisuals
        try { if ($script:AudioCtx.ActiveTrack -and $script:AudioCtx.ActiveTrack.Path) { Play-LibraryTrack $script:AudioCtx.ActiveTrack $script:AudioCtx.PosMs $false } } catch { Write-PhoneHubException "BtnModeLocal" $_ $false }
    })

    # منوی یکپارچه ☰ بالای پلیر: پلیر DAC + انتخاب پلیر DAC + خروجی صدا + پاکسازی کش (با حجم) + تغییر حالت‌ها + سنجاق!
    $closeAct = if (-not $isStandalone) { { $script:AudioCtx.Win.Hide() } }
                else { { $script:NextAction = "Exit"; Stop-LocalAudioPlayback; Stop-ScrcpySafe; $script:AudioCtx.Win.Close() } }
    if (-not $isStandalone) {
        $w.ShowInTaskbar = $false
        (AF "BtnMin").Visibility = "Collapsed"
    } else {
        (AF "BtnMin").Add_Click({ $script:AudioCtx.Win.WindowState = "Minimized" })
    }
    (AF "BtnAudioMenu").Add_Click({
        $faM = ($script:Cfg.Lang -eq "FA"); $mbM = Get-AudioCacheSizeMB; $tkM = $script:AudioCtx.Tokens
        $extras = @(
            @{ Tag="DacOpen";    Icon="External"; Label=$(if($faM){"پخش در پلیر DAC"}else{"Open in DAC Player"});                 Color=$tkM.Primary }
            @{ Tag="DacPick";    Icon="Settings"; Label=$(if($faM){"انتخاب پلیر DAC..."}else{"Choose DAC Player..."});             Color=$tkM.OnSurface }
            @{ Tag="AudioOut";   Icon="Volume";   Label=$(if($faM){"خروجی صدای ویندوز (Win+Ctrl+V)"}else{"Windows Audio Output"});  Color=$tkM.Primary }
            @{ Tag="ClearCache"; Icon="Trash";    Label=$(if($faM){"پاکسازی کش صوتی ($mbM MB)"}else{"Clear Audio Cache ($mbM MB)"}); Color=$tkM.OnErrCont }
        )
        Show-ModeMenuPopup $script:AudioCtx.Win "Audio" ([bool]$script:AudioCtx.Win.Topmost) {
            param($act)
            if     ($act -eq "DacOpen")    { Open-TrackInDacPlayer $false }
            elseif ($act -eq "DacPick")    { Open-TrackInDacPlayer $true  }
            elseif ($act -eq "AudioOut")   { [SyncFrameNative]::SendWinCtrlV() }
            elseif ($act -eq "ClearCache") { Clear-AudioCache; Refresh-AudioLibraryUI }
            elseif ($act -eq "Pin")        { $script:AudioCtx.Win.Topmost = -not $script:AudioCtx.Win.Topmost }
            elseif ($script:AudioCtx.Standalone -and $act -in @("Mirror","Sync","Desktop","Reconnect")) {
                $script:NextAction = $act; Stop-LocalAudioPlayback; Stop-ScrcpySafe; $script:AudioCtx.Win.Close()
            }
        } $extras
    })
    (AF "BtnExit").Add_Click($closeAct); (AF "BtnCapExit").Add_Click($closeAct); (AF "BtnCovExit").Add_Click($closeAct)

    # سیک‌بار و ±10 (فقط در حالت PC فعالند)
    $seekSld = AF "SldSeek"
    $seekSld.Add_PreviewMouseLeftButtonDown({ if ($script:AudioCtx) { $script:AudioCtx.Seeking = $true } })
    $seekSld.Add_PreviewMouseLeftButtonUp({
        if ($script:AudioCtx) { $script:AudioCtx.Seeking = $false; Invoke-AudioSeek ([long](AF "SldSeek").Value) $false }
    })
    (AF "BtnRew10").Add_Click({ if ($script:AudioCtx) { Invoke-AudioSeek ($script:AudioCtx.PosMs - 10000L) $false } })
    (AF "BtnFwd10").Add_Click({ if ($script:AudioCtx) { Invoke-AudioSeek ($script:AudioCtx.PosMs + 10000L) $false } })

    # ولوم با اسکرول موس روی کاور Pro + کپسول + کاور
    $volDebounce.Add_Tick({
        try {
            $script:AudioCtx.VolTimer.Stop()
            $script:AudioCtx.VolLockUntil = [DateTime]::Now.AddSeconds(3.0)
            Set-PhoneVolume ([int]$script:AudioCtx.VolCur)
        } catch {}
    })
    (AF "ProCoverHero").Add_PreviewMouseWheel({
        param($s,$e)
        $e.Handled = $true
        Step-AudioHubVolume $(if ($e.Delta -gt 0) { 1 } else { -1 }) $true
    })
    $w.Add_PreviewMouseWheel({
        param($s,$e)
        if ($null -eq $script:AudioCtx) { return }
        if ($script:AudioCtx.ViewMode -in @("Capsule","Cover")) {
            $e.Handled = $true
            Step-AudioHubVolume $(if ($e.Delta -gt 0) { 1 } else { -1 }) $true
        }
    })

    $onPrev = {
        if ($script:Cfg.AudioPlayMode -eq "LocalCache") { Step-LibraryTrack -1 }
        else { Invoke-AdbAsync "-s $($script:Target) shell input keyevent 88"; $script:AudioCtx.LastPollAt = [DateTime]::Now.AddSeconds(-2.0) }
    }
    $onPlay = {
        if ($script:Cfg.AudioPlayMode -eq "LocalCache" -and $script:LocalPlayer -and $script:LocalTrackPath) {
            if ($script:AudioCtx.IsPlaying) { $script:LocalPlayer.Pause(); $script:AudioCtx.IsPlaying = $false }
            else                            { $script:LocalPlayer.Play();  $script:AudioCtx.IsPlaying = $true  }
            $script:AudioCtx.LastSync = [DateTime]::Now
        } elseif ($script:Cfg.AudioPlayMode -eq "LocalCache") { Step-LibraryTrack 0; return }
        else {
            $wasPlaying = [bool]$script:AudioCtx.IsPlaying
            Invoke-SmartMediaToggle $wasPlaying
            $script:AudioCtx.IsPlaying = (-not $wasPlaying); $script:AudioCtx.LastSync = [DateTime]::Now
            $script:AudioCtx.LastPollAt = [DateTime]::Now.AddSeconds(-1.5)
        }
        Sync-AllAudioPlayIcons $script:AudioCtx.IsPlaying
    }
    $onNext = {
        if ($script:Cfg.AudioPlayMode -eq "LocalCache") { Step-LibraryTrack 1 }
        else { Invoke-AdbAsync "-s $($script:Target) shell input keyevent 87"; $script:AudioCtx.LastPollAt = [DateTime]::Now.AddSeconds(-2.0) }
    }
    foreach ($bp in @("BtnPrev","BtnPrevBig","BtnCapPrev")) { (AF $bp).Add_Click($onPrev) }
    foreach ($bl in @("BtnPlay","BtnPlayBig","BtnCapPlay")) { (AF $bl).Add_Click($onPlay) }
    foreach ($bn in @("BtnNext","BtnNextBig","BtnCapNext")) { (AF $bn).Add_Click($onNext) }

    $w.Add_PreviewKeyDown({
        param($s,$e)
        try {
            if ($e.OriginalSource -is [System.Windows.Controls.TextBox]) { return }
            if ($e.Key -eq [System.Windows.Input.Key]::Space -or $e.Key -eq [System.Windows.Input.Key]::MediaPlayPause) {
                $e.Handled = $true; (AF "BtnPlay").RaiseEvent((New-Object System.Windows.RoutedEventArgs([System.Windows.Controls.Primitives.ButtonBase]::ClickEvent)))
            } elseif ($e.Key -eq [System.Windows.Input.Key]::MediaNextTrack) {
                $e.Handled = $true; (AF "BtnNext").RaiseEvent((New-Object System.Windows.RoutedEventArgs([System.Windows.Controls.Primitives.ButtonBase]::ClickEvent)))
            } elseif ($e.Key -eq [System.Windows.Input.Key]::MediaPreviousTrack) {
                $e.Handled = $true; (AF "BtnPrev").RaiseEvent((New-Object System.Windows.RoutedEventArgs([System.Windows.Controls.Primitives.ButtonBase]::ClickEvent)))
            } elseif ($e.Key -eq [System.Windows.Input.Key]::Up) {
                $e.Handled = $true; Step-AudioHubVolume 1 $true
            } elseif ($e.Key -eq [System.Windows.Input.Key]::Down) {
                $e.Handled = $true; Step-AudioHubVolume -1 $true
            } elseif ($e.Key -eq [System.Windows.Input.Key]::Right -or $e.Key -eq [System.Windows.Input.Key]::Left) {
                if ([System.Windows.Input.Keyboard]::Modifiers -eq [System.Windows.Input.ModifierKeys]::Control) {
                    $e.Handled = $true
                    $btnK = if ($e.Key -eq [System.Windows.Input.Key]::Right) { AF "BtnNext" } else { AF "BtnPrev" }
                    $btnK.RaiseEvent((New-Object System.Windows.RoutedEventArgs([System.Windows.Controls.Primitives.ButtonBase]::ClickEvent)))
                } elseif ($script:Cfg.AudioPlayMode -eq "LocalCache") {
                    $e.Handled = $true
                    $bSk = if ($e.Key -eq [System.Windows.Input.Key]::Right) { AF "BtnFwd10" } else { AF "BtnRew10" }
                    $bSk.RaiseEvent((New-Object System.Windows.RoutedEventArgs([System.Windows.Controls.Primitives.ButtonBase]::ClickEvent)))
                }
            }
        } catch {}
    })

    # تایمر کش محلی
    $auxTimer = New-Object System.Windows.Threading.DispatcherTimer
    $auxTimer.Interval = [TimeSpan]::FromMilliseconds(220)
    $auxTimer.Add_Tick({
        try {
            if ($null -eq $script:AudioCtx -or -not $script:AudioCtx.Win.IsVisible) { return }
            if ($null -ne $script:LocalCacheJob) {
                $lc = Try-CollectBgAdbCmd $script:LocalCacheJob
                if ($lc.Done) {
                    $script:LocalCacheJob = $null
                    $tgt = $script:LocalCacheTarget; $script:LocalCacheTarget = $null
                    if ($lc.Result.Success -and $tgt -and (Test-Path $tgt.LocalPath)) {
                        if ($tgt.CacheOnly) {
                            if ($script:AudioCtx.ViewMode -eq "Pro") { Refresh-AudioLibraryUI }
                        } elseif ($tgt.OpenDacAfter) {
                            $savedP = [string]$script:Cfg.DacPlayerPath
                            if (-not $tgt.ForcePicker -and (-not [string]::IsNullOrWhiteSpace($savedP)) -and ($savedP -eq "__DEFAULT__" -or (Test-Path $savedP -PathType Leaf))) {
                                Launch-ExternalDacPlayer $tgt.LocalPath $savedP
                            } else { Show-DacPlayerPicker $tgt.LocalPath }
                        } else {
                            $skMs = if ($tgt.SeekAfterMs -gt 0) { [long]$tgt.SeekAfterMs } else { 0L }
                            Start-LocalFilePlayback $tgt.LocalPath $tgt.Track $skMs
                        }
                    } else {
                        (AF "TxtAudioSpecs").Text = if ($script:Cfg.Lang -eq "FA") { "⚠ خطا در کش فایل — اتصال گوشی را چک کن" } else { "⚠ File cache failed — check phone connection" }
                    }
                }
            }
        } catch {}
    })
    $script:AudioCtx.AuxTimer = $auxTimer
    $auxTimer.Start()

    # تایمر زنده نوار پیشرفت + HUD ولوم + لایریکس وسط‌چین با مکث ۴.۵ ثانیه‌ای اسکرول کاربر
    $lrcTimer.Add_Tick({
        try {
            $c = $script:AudioCtx
            if ($null -eq $c -or -not $c.Win.IsVisible) { return }
            $now = [DateTime]::Now

            if ((AF "ProVolHud").Visibility -eq "Visible" -and $now -gt $c.ProVolHudUntil) { (AF "ProVolHud").Visibility = "Collapsed" }
            if ((AF "CapVolHud").Visibility -eq "Visible" -and $now -gt $c.CapVolHudUntil) { (AF "CapVolHud").Visibility = "Collapsed"; (AF "CapTrackInfo").Visibility = "Visible" }
            if ((AF "CovVolHud").Visibility -eq "Visible" -and $now -gt $c.CovVolHudUntil) { (AF "CovVolHud").Visibility = "Collapsed" }

            $curMs = $c.PosMs
            if ($script:Cfg.AudioPlayMode -eq "LocalCache" -and $script:LocalPlayer -and $script:LocalTrackPath) {
                $curMs = [long]$script:LocalPlayer.Position.TotalMilliseconds
                $c.PosMs = $curMs
                if ($script:LocalPlayer.NaturalDuration.HasTimeSpan) {
                    $nd = [long]$script:LocalPlayer.NaturalDuration.TimeSpan.TotalMilliseconds
                    if ($nd -gt 0 -and $nd -ne $c.DurationMs) {
                        $c.DurationMs = $nd; (AF "TxtTimeTotal").Text = Format-TimeMs $nd
                        (AF "SldSeek").Maximum = $nd; (AF "PrgPhoneSeek").Maximum = $nd; (AF "MiniSeekBar").Maximum = $nd; (AF "CapSeekBar").Maximum = $nd
                    }
                }
            } elseif ($c.IsPlaying) {
                $curMs += [long]($now - $c.LastSync).TotalMilliseconds
            }
            if ($c.DurationMs -gt 0 -and $curMs -gt $c.DurationMs) { $curMs = $c.DurationMs }

            if (-not $c.Seeking) {
                (AF "TxtTimeCur").Text = Format-TimeMs $curMs
                $sk  = AF "SldSeek";      if ($sk.Maximum  -gt 0) { $sk.Value  = [Math]::Min($sk.Maximum,  [Math]::Max(0, $curMs)) }
                $psB = AF "PrgPhoneSeek"; if ($psB.Maximum -gt 0) { $psB.Value = [Math]::Min($psB.Maximum, [Math]::Max(0, $curMs)) }
                $msB = AF "MiniSeekBar";  if ($msB.Maximum -gt 0) { $msB.Value = [Math]::Min($msB.Maximum, [Math]::Max(0, $curMs)) }
                $csB = AF "CapSeekBar";   if ($csB.Maximum -gt 0) { $csB.Value = [Math]::Min($csB.Maximum, [Math]::Max(0, $curMs)) }
            }

            if ($c.Lyrics.Count -gt 0) {
                $actIdx = -1
                for ($i = 0; $i -lt $c.Lyrics.Count; $i++) {
                    if ($c.Lyrics[$i].Ms -le ($curMs + 160)) { $actIdx = $i } else { break }
                }
                if ($actIdx -ne $c.LastLyricIdx) {
                    $oldIdx = $c.LastLyricIdx
                    $c.LastLyricIdx = $actIdx

                    $t1 = AF "TxtLyric1"; $t2 = AF "TxtLyric2"
                    if ($actIdx -ge 0) {
                        $active = $c.Lyrics[$actIdx]
                        $t1.Text = $active.Line1; $t1.FlowDirection = if ($active.Line1 -match '[\u0600-\u06FF]') { "RightToLeft" } else { "LeftToRight" }
                        if (-not [string]::IsNullOrWhiteSpace($active.Line2)) {
                            $t2.Text = $active.Line2; $t2.FlowDirection = if ($active.Line2 -match '[\u0600-\u06FF]') { "RightToLeft" } else { "LeftToRight" }; $t2.Visibility = "Visible"
                        } else { $t2.Visibility = "Collapsed" }
                    } else { $t1.Text = "♪ ..."; $t2.Visibility = "Collapsed" }

                    $lstL = AF "LstLyrics"
                    if ($lstL -and $lstL.Items.Count -gt 0) {
                        if ($oldIdx -ge 0 -and $oldIdx -lt $lstL.Items.Count) {
                            $o = $lstL.Items[$oldIdx]
                            $lstL.Items[$oldIdx] = [PSCustomObject]@{ Idx=$o.Idx; Ms=$o.Ms; TimeStr=$o.TimeStr; Line1=$o.Line1; Line2=$o.Line2; Dir1=$o.Dir1; Dir2=$o.Dir2; Vis2=$o.Vis2; IsActive=$false }
                        }
                        if ($actIdx -ge 0 -and $actIdx -lt $lstL.Items.Count) {
                            $n = $lstL.Items[$actIdx]
                            $lstL.Items[$actIdx] = [PSCustomObject]@{ Idx=$n.Idx; Ms=$n.Ms; TimeStr=$n.TimeStr; Line1=$n.Line1; Line2=$n.Line2; Dir1=$n.Dir1; Dir2=$n.Dir2; Vis2=$n.Vis2; IsActive=$true }
                            if ($now -gt $c.LyricsUserScrollUntil) {
                                Center-ActiveLyricLine $actIdx
                                $c.LyricsNeedsRecenter = $false
                            }
                        }
                    }
                } elseif ($c.LyricsNeedsRecenter -and $c.LastLyricIdx -ge 0 -and $now -gt $c.LyricsUserScrollUntil) {
                    $c.LyricsNeedsRecenter = $false
                    Center-ActiveLyricLine $c.LastLyricIdx
                }
            }
        } catch {}
    })
    $lrcTimer.Start()
}
#--- [/SUB-05.1] ---

#--- [SUB-05.2: ASYNC PRO AUDIO UPDATER & ZERO-FREEZE SESSION] ---
function Ensure-AudioDrawer {
    if ($null -eq $script:AudioCtx) {
        Init-AudioPanel $false
        $w  = $script:AudioCtx.Win
        $w.Add_IsVisibleChanged({
            if ($script:AudioCtx) {
                if ($script:AudioCtx.Win.IsVisible) { $script:AudioCtx.LrcTimer.Start(); if ($script:AudioCtx.AuxTimer) { $script:AudioCtx.AuxTimer.Start() } }
                else {
                    if ($script:AudioCtx.LrcTimer) { $script:AudioCtx.LrcTimer.Stop() }; if ($script:AudioCtx.AuxTimer) { $script:AudioCtx.AuxTimer.Stop() }; if ($script:AudioCtx.VolTimer) { $script:AudioCtx.VolTimer.Stop() }
                    if ($script:AudioCtx.Win.WindowState -eq "Normal") {
                        $k = switch ($script:AudioCtx.ViewMode) { "Capsule" { "AudioCapsule" } "Cover" { "AudioCover" } default { "AudioPro" } }
                        Save-WinPos $k $script:AudioCtx.Win.Left $script:AudioCtx.Win.Top
                    }
                }
            }
        })
        $w.Add_Closing({
            if ($script:AudioCtx -and $script:AudioCtx.Win.WindowState -eq "Normal") {
                $k = switch ($script:AudioCtx.ViewMode) { "Capsule" { "AudioCapsule" } "Cover" { "AudioCover" } default { "AudioPro" } }
                Save-WinPos $k $script:AudioCtx.Win.Left $script:AudioCtx.Win.Top
            }
        })
    }
}

function Apply-AudioStateToUI($ms, $volObj = $null) {
    try {
        $c = $script:AudioCtx
        if ($null -eq $c -or -not $c.Win.IsVisible -or $null -eq $ms) { return }
        if ($script:Cfg.AudioPlayMode -eq "LocalCache" -and -not [string]::IsNullOrWhiteSpace($script:LocalTrackPath)) { return }

        $t = if ($ms.Title)  { $ms.Title }  else { $script:L.NoSong }
        $a = if ($ms.Artist) { $ms.Artist } else { $script:L.Offline }
        Sync-AllAudioTitles $t $a
        Sync-AllAudioPlayIcons $ms.IsPlaying

        if ([DateTime]::Now -gt $c.SeekLockUntil) {
            $c.PosMs = $ms.PositionMs
            $c.LastSync = [DateTime]::Now
        }
        $c.IsPlaying = $ms.IsPlaying
        if ($ms.DurationMs -gt 0 -and $c.DurationMs -eq 0) {
            $c.DurationMs = $ms.DurationMs; (AF "TxtTimeTotal").Text = Format-TimeMs $ms.DurationMs; (AF "SldSeek").Maximum = $ms.DurationMs; (AF "PrgPhoneSeek").Maximum = $ms.DurationMs; (AF "MiniSeekBar").Maximum = $ms.DurationMs; (AF "CapSeekBar").Maximum = $ms.DurationMs
        }

        $songKey = "$($ms.Title)|$($ms.Artist)"
        if ($ms.Title -and $songKey -ne $c.LastSongKey) {
            $c.LastSongKey   = $songKey
            $c.DurationMs    = $ms.DurationMs
            $c.SeekLockUntil = [DateTime]::MinValue
            $meta = Get-OfflineCoverAndLyrics $ms.Title $ms.Artist
            if ($meta.Track) {
                $c.ActiveTrack = [PSCustomObject]@{ MediaId=$meta.Track.MediaId; Path=$meta.Track.Path; Title=$meta.Track.TitleRaw; Artist=$meta.Track.ArtistRaw; Album=$meta.Track.AlbumRaw; DurationMs=$meta.DurationMs; Size=$meta.Track.Size; Format=$meta.Track.Format }
            } else {
                $c.ActiveTrack = $null
                if ($ms.Album -and -not $meta.Album) { $meta.Album = $ms.Album }
            }
            Apply-MetaAssetsToAudioUI $meta $ms.DurationMs
        }
        if ($null -ne $volObj -and [DateTime]::Now -gt $c.VolLockUntil -and -not $c.VolTimer.IsEnabled) {
            $c.MaxVol = [Math]::Max(1, [int]$volObj.Max)
            $c.VolCur = [Math]::Min([int]$volObj.Current, $c.MaxVol)
        }
    } catch {}
}

function Update-AudioPanelUI {
    try {
        $c = $script:AudioCtx
        if ($null -eq $c -or -not $c.Win.IsVisible) { return }
        if ($script:Cfg.AudioPlayMode -eq "LocalCache" -and -not [string]::IsNullOrWhiteSpace($script:LocalTrackPath)) { return }
        $ms = Get-MediaState
        $v = if ([DateTime]::Now -gt $c.VolLockUntil -and -not $c.VolTimer.IsEnabled) { Get-PhoneVolume } else { $null }
        Apply-AudioStateToUI $ms $v
    } catch {}
}

function Build-AudioBgPollScript([bool]$wantNotifs) {
    $nfBlock = if ($wantNotifs) { Build-DiffNotifShellScript $script:LastNotifSig } else { "" }
    return @"
cat /proc/uptime 2>/dev/null
echo '___SF_MS___'
dumpsys media_session 2>/dev/null | grep -E 'package=|state=PlaybackState|metadata:|description=' | head -n 70
echo '___PH_VOL___'
cmd media_session volume --stream 3 --get 2>/dev/null
echo '___PH_AUDNF___'
$nfBlock
"@
}

function Start-AudioSession {
    $script:AudioCtx = $null; $script:LastNotifSig = ""
    Ensure-AdbConnected $script:Target | Out-Null
    if ($script:Cfg.ScreenOff) { Invoke-AdbAsync "-s $($script:Target) shell input keyevent 223" }

    if ($script:Cfg.AudioPlayMode -ne "LocalCache") {
        $pArg = "--tcpip=$($script:Target) --no-video --no-window --audio-buffer=80"
        $fArg = "--tcpip=$($script:Target) --no-video --audio-buffer=80 --window-x=-32000 --window-y=-32000 --window-width=1 --window-height=1"
        Start-ScrcpyTracked $pArg $fArg "Audio" 260 $true $true | Out-Null
    } else {
        Set-SessionState "Active" "PC Engine Audio Studio" "Audio"
    }

    $script:NextAction = "Exit"
    Init-AudioPanel $true
    $w = $script:AudioCtx.Win

    Update-TrayCallbacks { $script:AudioCtx.Win.Show(); $script:AudioCtx.Win.WindowState = "Normal"; $script:AudioCtx.Win.Activate() } { $script:NextAction = "Exit"; Stop-LocalAudioPlayback; Stop-ScrcpySafe; $script:AudioCtx.Win.Close() }

    $script:PollTimer = New-Object System.Windows.Threading.DispatcherTimer
    $script:PollTimer.Interval = [TimeSpan]::FromMilliseconds(320)
    $script:PollTimer.Add_Tick({
        try {
            if ($null -eq $script:AudioCtx) { return }
            if ($script:Cfg.AudioPlayMode -ne "LocalCache") {
                $wd = Test-ScrcpyWatchdog
                if ($wd -eq "Failed") {
                    Sync-AllAudioTitles (AF "TxtTitle").Text $(if($script:Cfg.Lang -eq "FA"){"⚠ ارتباط صدا قطع شد"}else{"⚠ Audio stream lost"})
                }
            }
            if ($null -ne $script:AudioCtx.BgJob) {
                $col = Try-CollectBgAdb $script:AudioCtx.BgJob
                if (-not $col.Done) { return }
                $script:AudioCtx.BgJob = $null
                $raw = $col.Output
                if (-not [string]::IsNullOrWhiteSpace($raw)) {
                    $pVol = $raw.IndexOf("___PH_VOL___")
                    $pNf  = $raw.IndexOf("___PH_AUDNF___")
                    $msRaw  = if ($pVol -gt 0) { $raw.Substring(0, $pVol) } else { $raw }
                    $volRaw = if ($pVol -ge 0 -and $pNf -gt $pVol) { $raw.Substring($pVol + 12, $pNf - $pVol - 12) } else { "" }
                    $nfRaw  = if ($pNf  -ge 0) { $raw.Substring($pNf + 14) } else { "" }

                    $vObj = $null
                    if ($volRaw -match 'volume is (\d+) in range \[\d+\.\.(\d+)\]') { $vObj = @{ Current = [int]$Matches[1]; Max = [int]$Matches[2] } }
                    Apply-AudioStateToUI (Parse-MediaStateRaw $msRaw) $vObj
                    if ($script:Cfg.WinNotif -and -not [string]::IsNullOrWhiteSpace($nfRaw)) { Apply-DiffNotifRawResult $nfRaw }
                }
            }
            if ($null -eq $script:AudioCtx.BgJob -and ([DateTime]::Now - $script:AudioCtx.LastPollAt).TotalSeconds -ge 2.6) {
                $script:AudioCtx.LastPollAt = [DateTime]::Now
                $script:AudioCtx.BgJob = Start-BgAdbShell $script:Target (Build-AudioBgPollScript ([bool]$script:Cfg.WinNotif)) 3000
            }
        } catch {}
    })

    $w.Add_Loaded({
        try { if ($script:AudioCtx -and $script:AudioCtx.ViewMode -eq "Pro") { $script:AudioCtx.Win.Dispatcher.BeginInvoke([Action]{ try { if ($script:AudioCtx -and $script:AudioCtx.ViewMode -eq "Pro") { Refresh-AudioLibraryUI } } catch {} }, [System.Windows.Threading.DispatcherPriority]::Background) | Out-Null } } catch {}
        $script:PollTimer.Start()
    })
    $w.Add_Closing({
        if ($script:AudioCtx -and $script:AudioCtx.Win.WindowState -eq "Normal") {
            $k = switch ($script:AudioCtx.ViewMode) { "Capsule" { "AudioCapsule" } "Cover" { "AudioCover" } default { "AudioPro" } }
            Save-WinPos $k $script:AudioCtx.Win.Left $script:AudioCtx.Win.Top
        }
    })
    $w.Add_Closed({
        $script:PollTimer.Stop()
        Stop-LocalAudioPlayback
        if ($script:AudioCtx) {
            if ($script:AudioCtx.BgJob) { Stop-BgAdbJob $script:AudioCtx.BgJob; $script:AudioCtx.BgJob = $null }
            if ($script:AudioCtx.LrcTimer) { $script:AudioCtx.LrcTimer.Stop() }; if ($script:AudioCtx.AuxTimer) { $script:AudioCtx.AuxTimer.Stop() }; if ($script:AudioCtx.VolTimer) { $script:AudioCtx.VolTimer.Stop() }
        }
        $script:AudioCtx = $null; Stop-ScrcpySafe
    })
    $w.ShowDialog() | Out-Null
    return $script:NextAction
}
#--- [/SUB-05.2] ---
#=== [/PART-05] ===

#=== [PART-06: SYNC PANEL] ===
#--- [SUB-06.1: MODERN SYNC DASHBOARD UI (VECTOR ICONS + CLEAN SECTIONS)] ---
function script:SF([string]$n) { return $script:SyncCtx.Win.FindName($n) }

function script:Update-CallModeButtons {
    if ($null -eq $script:SyncCtx) { return }
    $bc = [Windows.Media.BrushConverter]::new(); $tk = $script:SyncCtx.Tokens
    $bp = SF "BtnCallPhone"; $bpc = SF "BtnCallPC"; $stL = SF "LblCallState"
    if ($script:Cfg.CallMode -eq "Phone") {
        $bp.Background = $bc.ConvertFrom($tk.PrimaryCont); $bp.Foreground = $bc.ConvertFrom($tk.OnPrimaryCont)
        $bpc.Background = [Windows.Media.Brushes]::Transparent; $bpc.Foreground = $bc.ConvertFrom($tk.OnSurfaceVar)
        $stL.Text = $script:L.CallCurPhone
    } else {
        $bp.Background = [Windows.Media.Brushes]::Transparent; $bp.Foreground = $bc.ConvertFrom($tk.OnSurfaceVar)
        $bpc.Background = $bc.ConvertFrom($tk.Primary); $bpc.Foreground = $bc.ConvertFrom($tk.OnPrimary)
        $stL.Text = $script:L.CallCurPC
    }
}

function Init-SyncPanel([bool]$isStandalone) {
    $T = Get-ThemeTokens; $isFa = ($script:Cfg.Lang -eq "FA")
    $icoSync   = Get-PhoneHubIconXaml "Sync"    15 $T.Primary 2.0
    $icoMenu   = Get-PhoneHubIconXaml "Menu"    13 $T.OnSurface 1.9
    $icoClose  = Get-PhoneHubIconXaml "Close"   12 $T.OnErrCont 2.0
    $icoBug    = Get-PhoneHubIconXaml "Debug"   13 $T.Primary 1.85
    $icoFolder = Get-PhoneHubIconXaml "Folder"  16 $T.OnPrimary 1.9
    $icoPhone  = Get-PhoneHubIconXaml "Phone"   13 $T.Primary 1.8
    $icoBell   = Get-PhoneHubIconXaml "Bell"    13 $T.Primary 1.8
    $icoRefSm  = Get-PhoneHubIconXaml "Refresh" 11 $T.OnSurface 1.9
    $sbStyle   = Get-ModernScrollBarStyleXaml $T

    function _Tile([string]$btnN, [string]$txtN, [string]$icoN, [int]$r, [int]$c) {
        $ic = Get-PhoneHubIconXaml $icoN 15 $T.Primary 1.8
        return "<Button x:Name=""$btnN"" Grid.Row=""$r"" Grid.Column=""$c"" Style=""{StaticResource ActionTile}""><StackPanel Orientation=""Horizontal"" VerticalAlignment=""Center""><Border Width=""28"" Height=""28"" CornerRadius=""9"" Background=""$($T.SurfaceHigh)"" Margin=""0,0,8,0""><Grid HorizontalAlignment=""Center"" VerticalAlignment=""Center"">$ic</Grid></Border><TextBlock x:Name=""$txtN"" Foreground=""$($T.OnSurface)"" FontSize=""11"" FontWeight=""SemiBold"" VerticalAlignment=""Center"" TextTrimming=""CharacterEllipsis""/></StackPanel></Button>"
    }
    $tilesXaml = (_Tile "BtnSendClip" "TxtSendClip" "Clipboard" 0 0) + (_Tile "BtnSendFile" "TxtSendFile" "Upload" 0 2) + (_Tile "BtnPullShot" "TxtPullShot" "Shot" 2 0) + (_Tile "BtnPullCam" "TxtPullCam" "Camera" 2 2)

    [xml]$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="SyncFrame Sync" Width="396" SizeToContent="Height" WindowStyle="None"
        AllowsTransparency="True" Background="Transparent" ShowInTaskbar="True" Topmost="True" FontFamily="Segoe UI, Tahoma">
<Border CornerRadius="$($T.CardRadius)" BorderThickness="1.2">
<Border.Background><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBg)" Offset="0"/><GradientStop Color="$($T.WinBg2)" Offset="1"/></LinearGradientBrush></Border.Background>
<Border.BorderBrush><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBorder)" Offset="0"/><GradientStop Color="$($T.WinBorder2)" Offset="1"/></LinearGradientBrush></Border.BorderBrush>
<Border.Effect><DropShadowEffect BlurRadius="26" ShadowDepth="6" Opacity="0.52" Color="Black"/></Border.Effect>
<Border.Resources>
$sbStyle
<Style x:Key="IB" TargetType="Button"><Setter Property="Width" Value="28"/><Setter Property="Height" Value="28"/><Setter Property="Margin" Value="2,0"/><Setter Property="Background" Value="$($T.SurfaceHigh)"/><Setter Property="Foreground" Value="$($T.OnSurface)"/><Setter Property="BorderThickness" Value="0"/><Setter Property="Cursor" Value="Hand"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" CornerRadius="14"><Grid><Border x:Name="hov" Background="#24FFFFFF" CornerRadius="14" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key="HeroBtn" TargetType="Button"><Setter Property="Height" Value="42"/><Setter Property="Background" Value="$($T.Primary)"/><Setter Property="Foreground" Value="$($T.OnPrimary)"/><Setter Property="BorderThickness" Value="0"/><Setter Property="Cursor" Value="Hand"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" CornerRadius="15" Padding="12,0"><Grid><Border x:Name="hov" Background="#22FFFFFF" CornerRadius="15" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key="ActionTile" TargetType="Button"><Setter Property="MinHeight" Value="46"/><Setter Property="Background" Value="$($T.SurfaceCont)"/><Setter Property="Foreground" Value="$($T.OnSurface)"/><Setter Property="BorderThickness" Value="0.8"/><Setter Property="BorderBrush" Value="$($T.WinBorder2)"/><Setter Property="Cursor" Value="Hand"/><Setter Property="HorizontalContentAlignment" Value="Stretch"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="14" Padding="10,7"><Grid><Border x:Name="hov" Background="#20FFFFFF" CornerRadius="14" Opacity="0"/><ContentPresenter VerticalAlignment="Center"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key="SegBtn" TargetType="Button"><Setter Property="Height" Value="30"/><Setter Property="BorderThickness" Value="0"/><Setter Property="FontSize" Value="10.2"/><Setter Property="FontWeight" Value="SemiBold"/><Setter Property="Cursor" Value="Hand"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" CornerRadius="10" Padding="8,0"><Grid><Border x:Name="hov" Background="#1CFFFFFF" CornerRadius="10" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key="ChipBtn" TargetType="Button"><Setter Property="Height" Value="25"/><Setter Property="Padding" Value="10,0"/><Setter Property="Background" Value="$($T.SurfaceHigh)"/><Setter Property="Foreground" Value="$($T.OnSurface)"/><Setter Property="BorderThickness" Value="0"/><Setter Property="FontSize" Value="10"/><Setter Property="Cursor" Value="Hand"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" CornerRadius="12" Padding="{TemplateBinding Padding}"><Grid><Border x:Name="hov" Background="#24FFFFFF" CornerRadius="12" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
</Border.Resources>
<Grid>
<Border CornerRadius="25,25,44,44" Height="50" VerticalAlignment="Top" IsHitTestVisible="False" Visibility="$($T.SheenVis)"><Border.Background><LinearGradientBrush StartPoint="0,0" EndPoint="0,1"><GradientStop Color="#3CFFFFFF" Offset="0"/><GradientStop Color="#00FFFFFF" Offset="1"/></LinearGradientBrush></Border.Background></Border>
<StackPanel Margin="16,14">
<Grid Margin="0,0,0,12" Cursor="SizeAll">
<StackPanel Orientation="Horizontal" VerticalAlignment="Center">
<Border Width="32" Height="32" CornerRadius="11" Background="$($T.SurfaceHigh)" Margin="0,0,9,0"><Grid HorizontalAlignment="Center" VerticalAlignment="Center">$icoSync</Grid></Border>
<StackPanel VerticalAlignment="Center"><TextBlock x:Name="LblPanelTitle" Text="SyncFrame Sync" Foreground="$($T.OnSurface)" FontSize="14" FontWeight="Bold"/><TextBlock x:Name="TxtSyncSt" Text="..." Foreground="$($T.Primary)" FontSize="9.8" MaxWidth="155" TextTrimming="CharacterEllipsis"/></StackPanel>
</StackPanel>
<StackPanel Orientation="Horizontal" HorizontalAlignment="Right" VerticalAlignment="Center">
<Button x:Name="BtnSyncMenu" Style="{StaticResource IB}">$icoMenu</Button>
<Button x:Name="BtnSyncBug" Style="{StaticResource IB}">$icoBug</Button>
<Button x:Name="BtnMin" Content="&#xE921;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" FontSize="9.5" Style="{StaticResource IB}"/>
<Button x:Name="BtnExit" Background="$($T.ErrCont)" Style="{StaticResource IB}">$icoClose</Button>
</StackPanel>
</Grid>
<Button x:Name="BtnBrowse" Style="{StaticResource HeroBtn}" Margin="0,0,0,12"><StackPanel Orientation="Horizontal" VerticalAlignment="Center"><Grid Margin="0,0,8,0" VerticalAlignment="Center">$icoFolder</Grid><TextBlock x:Name="TxtBrowseLbl" Foreground="$($T.OnPrimary)" FontSize="11.6" FontWeight="Bold" VerticalAlignment="Center"/></StackPanel></Button>
<StackPanel x:Name="QuickSec" Margin="0,0,0,11">
<TextBlock x:Name="LblQuickActions" Foreground="$($T.OnSurfaceVar)" FontSize="10" FontWeight="SemiBold" Opacity="0.85" Margin="2,0,2,6"/>
<Grid><Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="7"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions><Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="7"/><RowDefinition Height="Auto"/></Grid.RowDefinitions>$tilesXaml</Grid>
<DockPanel Margin="2,7,2,0"><Button x:Name="BtnOpenDir" DockPanel.Dock="Right" Style="{StaticResource ChipBtn}"/><TextBlock x:Name="LblAutoClip" Foreground="$($T.OnSurfaceVar)" FontSize="9.5" Opacity="0.75" VerticalAlignment="Center" TextTrimming="CharacterEllipsis" Margin="0,0,8,0"/></DockPanel>
<WrapPanel x:Name="ClipHistWrap" Margin="0,6,0,0" Visibility="Collapsed"/>
</StackPanel>
<StackPanel x:Name="CallSec" Margin="0,0,0,11">
<DockPanel Margin="2,0,2,5"><TextBlock x:Name="LblCallState" Foreground="$($T.Primary)" FontSize="9.5" FontWeight="Bold" DockPanel.Dock="Right" VerticalAlignment="Center"/><StackPanel Orientation="Horizontal" VerticalAlignment="Center"><Grid Margin="0,0,6,0" VerticalAlignment="Center">$icoPhone</Grid><TextBlock x:Name="LblCallTitle" Foreground="$($T.OnSurfaceVar)" FontSize="10" FontWeight="SemiBold" VerticalAlignment="Center"/></StackPanel></DockPanel>
<Border Background="$($T.SurfaceLow)" CornerRadius="13" Padding="3"><Grid><Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="4"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions><Button x:Name="BtnCallPhone" Grid.Column="0" Style="{StaticResource SegBtn}"/><Button x:Name="BtnCallPC" Grid.Column="2" Style="{StaticResource SegBtn}"/></Grid></Border>
</StackPanel>
<StackPanel x:Name="NotifSec">
<DockPanel Margin="2,0,2,6"><Button x:Name="BtnRefNotif" DockPanel.Dock="Right" Style="{StaticResource ChipBtn}" Padding="9,0"><StackPanel Orientation="Horizontal" VerticalAlignment="Center"><Grid Margin="0,0,5,0" VerticalAlignment="Center">$icoRefSm</Grid><TextBlock x:Name="TxtRefLbl" Foreground="$($T.OnSurface)" FontSize="9.8" VerticalAlignment="Center"/></StackPanel></Button><StackPanel Orientation="Horizontal" VerticalAlignment="Center"><Grid Margin="0,0,6,0" VerticalAlignment="Center">$icoBell</Grid><TextBlock x:Name="LblNotif" Foreground="$($T.OnSurface)" FontSize="11" FontWeight="SemiBold" VerticalAlignment="Center"/></StackPanel></DockPanel>
<Border Background="$($T.ListBg)" CornerRadius="16" BorderBrush="$($T.WinBorder2)" BorderThickness="0.7" MaxHeight="162"><ScrollViewer VerticalScrollBarVisibility="Auto" Padding="6"><ItemsControl x:Name="NotifList"><ItemsControl.ItemTemplate><DataTemplate><Border Background="$($T.SurfaceCont)" CornerRadius="12" Padding="10,7" Margin="0,0,0,5"><StackPanel><DockPanel Margin="0,0,0,2"><Border Background="$($T.SurfaceHigh)" CornerRadius="7" Padding="6,1" DockPanel.Dock="Right" VerticalAlignment="Center" Margin="6,0,0,0"><TextBlock Text="{Binding App}" Foreground="$($T.Primary)" FontSize="8.8" FontWeight="SemiBold"/></Border><TextBlock Text="{Binding Title}" Foreground="$($T.OnSurface)" FontSize="11.2" FontWeight="SemiBold" TextTrimming="CharacterEllipsis" VerticalAlignment="Center"/></DockPanel><TextBlock Text="{Binding Text}" Foreground="$($T.OnSurfaceVar)" FontSize="10" Opacity="0.88" TextWrapping="Wrap" MaxHeight="34" TextTrimming="CharacterEllipsis"/></StackPanel></Border></DataTemplate></ItemsControl.ItemTemplate></ItemsControl></ScrollViewer></Border>
</StackPanel>
</StackPanel>
</Grid>
</Border></Window>
"@
    $w = [Windows.Markup.XamlReader]::Load((New-Object System.Xml.XmlNodeReader $xaml))
    Apply-WindowGlass $w
    $script:SyncCtx = @{ Win = $w; Standalone = $isStandalone; Tokens = $T }
    $w.Add_MouseLeftButtonDown({ Safe-DragWindow $script:SyncCtx.Win $_.OriginalSource })

    (SF "LblPanelTitle").Text = $script:L.SyncPanelTitle; (SF "TxtSyncSt").Text = $script:L.Ready; (SF "TxtBrowseLbl").Text = $script:L.BrowseFiles
    foreach ($sn in @("QuickSec","CallSec","NotifSec")) { (SF $sn).FlowDirection = $script:L.Dir }
    (SF "LblQuickActions").Text = if ($isFa) { "اکشن‌های سریع انتقال" } else { "Quick Transfer Actions" }
    (SF "TxtSendClip").Text = $script:L.SendClip; (SF "TxtSendFile").Text = $script:L.SendFile
    (SF "TxtPullShot").Text = $script:L.PullShot; (SF "TxtPullCam").Text  = $script:L.PullCam
    (SF "LblAutoClip").Text = $script:L.AutoClip; (SF "BtnOpenDir").Content = $script:L.OpenDir
    (SF "LblCallTitle").Text = $script:L.CallBoxTitle; (SF "BtnCallPhone").Content = $script:L.CallModePhone; (SF "BtnCallPC").Content = $script:L.CallModePC
    (SF "LblNotif").Text = $script:L.NotifTitle; (SF "TxtRefLbl").Text = $script:L.Refresh
    Update-CallModeButtons
    (SF "BtnCallPhone").Add_Click({ $script:Cfg.CallMode = "Phone"; Update-CallModeButtons; Save-Config })
    (SF "BtnCallPC").Add_Click({    $script:Cfg.CallMode = "PC";    Update-CallModeButtons; Save-Config })
    (SF "BtnSyncMenu").ToolTip = if ($isFa) { "تغییر حالت‌ها (Mirror / Audio / Desktop / لانچر) و سنجاق" } else { "Switch Modes (Mirror / Audio / Desktop / Launcher) & Pin" }
    (SF "BtnSyncBug").ToolTip  = if ($isFa) { "گزارش سریع مشکل + کپی لاگ امن" } else { "Quick Bug Report + Copy Safe Logs" }
    (SF "BtnSyncBug").Add_Click({ Show-QuickBugReporter "Sync" })
    (SF "BtnMin").ToolTip = $script:L.TipMin; (SF "BtnExit").ToolTip = $script:L.TipExit

    if (-not $isStandalone) {
        $w.ShowInTaskbar = $false
        foreach ($bn in @("BtnSyncMenu","BtnMin")) { (SF $bn).Visibility = "Collapsed" }
        (SF "BtnExit").Add_Click({ $script:SyncCtx.Win.Hide() })
    } else {
        (SF "BtnSyncMenu").Add_Click({
            Show-ModeMenuPopup $script:SyncCtx.Win "Sync" ([bool]$script:SyncCtx.Win.Topmost) {
                param($act)
                if ($act -eq "Pin") { $script:SyncCtx.Win.Topmost = -not $script:SyncCtx.Win.Topmost }
                elseif ($act -in @("Mirror","Audio","Desktop","Reconnect")) {
                    $script:NextAction = $act; Stop-ScrcpySafe; $script:SyncCtx.Win.Close()
                }
            }
        })
        (SF "BtnMin").Add_Click({  $script:SyncCtx.Win.WindowState = "Minimized" })
        (SF "BtnExit").Add_Click({ $script:NextAction = "Exit"; Stop-ScrcpySafe; $script:SyncCtx.Win.Close() })
    }
    (SF "BtnBrowse").Add_Click({   Show-PhoneFileBrowser })
    function script:Refresh-SyncClipHistory {
        try {
            if ($null -eq $script:SyncCtx) { return }
            $cw = SF "ClipHistWrap"
            $cw.Children.Clear()
            if ($null -eq $script:ClipHistory -or $script:ClipHistory.Count -eq 0) { $cw.Visibility = "Collapsed"; return }
            $cw.Visibility = "Visible"
            $cs = $script:SyncCtx.Win.Content.Resources["ChipBtn"]
            foreach ($item in @($script:ClipHistory)) {
                $preview = ($item -replace '\r?\n', ' ').Trim()
                if ($preview.Length -gt 22) { $preview = $preview.Substring(0, 22) + "…" }
                $b = New-Object System.Windows.Controls.Button
                $b.Content = $preview; $b.Tag = $item; $b.Style = $cs; $b.Margin = "0,0,5,4"; $b.ToolTip = $item
                $b.Add_Click({ param($s,$e) (SF "TxtSyncSt").Text = Push-TextToPhone ([string]$s.Tag) })
                [void]$cw.Children.Add($b)
            }
        } catch {}
    }
    Refresh-SyncClipHistory
    (SF "BtnSendClip").Add_Click({ (SF "TxtSyncSt").Text = Push-ClipboardToPhone; Refresh-SyncClipHistory })
    (SF "BtnSendFile").Add_Click({ $r = Push-FilesToPhone "/sdcard/Download"; if ($r) { (SF "TxtSyncSt").Text = $r } })
    (SF "BtnPullShot").Add_Click({ (SF "TxtSyncSt").Text = Pull-LatestMedia "shot" })
    (SF "BtnPullCam").Add_Click({  (SF "TxtSyncSt").Text = Pull-LatestMedia "cam"  })
    (SF "BtnOpenDir").Add_Click({ if (-not (Test-Path $script:SyncDir)) { New-Item -ItemType Directory -Path $script:SyncDir -Force | Out-Null }; Start-Process explorer.exe $script:SyncDir })
    (SF "BtnRefNotif").Add_Click({ Update-SyncNotifsUI })
}
#--- [/SUB-06.1] ---

#--- [SUB-06.2: ASYNC SYNC UPDATER (DIFF/HASH NOTIFS) & ZERO-FREEZE SESSION] ---
function Ensure-SyncDrawer {
    if ($null -eq $script:SyncCtx) {
        Init-SyncPanel $false
        $w  = $script:SyncCtx.Win
        $wa = [System.Windows.SystemParameters]::WorkArea
        $pos = Get-SavedWinPos "Sync" $w.Width 550 ($wa.Right - $w.Width - 14) ([Math]::Max($wa.Top + 14, $wa.Bottom - 565))
        $w.Left = $pos.X; $w.Top = $pos.Y
        $w.Add_IsVisibleChanged({
            if ($script:SyncCtx -and -not $script:SyncCtx.Win.IsVisible -and $script:SyncCtx.Win.WindowState -eq "Normal") {
                Save-WinPos "Sync" $script:SyncCtx.Win.Left $script:SyncCtx.Win.Top
            }
        })
        $w.Add_Closing({
            if ($script:SyncCtx -and $script:SyncCtx.Win.WindowState -eq "Normal") {
                Save-WinPos "Sync" $script:SyncCtx.Win.Left $script:SyncCtx.Win.Top
            }
        })
    }
}

function Update-SyncNotifsUI {
    try {
        $syncVisible = ($script:SyncCtx -ne $null -and $script:SyncCtx.Win.IsVisible)
        if (-not $syncVisible -and -not $script:Cfg.WinNotif) { return }
        $script:LastNotifSig = ""
        $items = Get-PhoneNotifications
        Apply-SyncNotifsItems $items
    } catch {}
}

function Start-SyncSession {
    $script:SyncCtx = $null; $script:LastNotifSig = ""
    Ensure-AdbConnected $script:Target | Out-Null

    $script:NextAction = "Exit"
    Init-SyncPanel $true
    $w = $script:SyncCtx.Win
    $script:SyncCtx.BgJob = $null; $script:SyncCtx.LastPollAt = [DateTime]::MinValue
    $wa = [System.Windows.SystemParameters]::WorkArea
    $pos = Get-SavedWinPos "Sync" $w.Width 560 ([Math]::Max($wa.Left + 10, $wa.Right - $w.Width - 14)) ([Math]::Max($wa.Top + 14, $wa.Bottom - 575))
    $w.Left = $pos.X; $w.Top = $pos.Y

    try {
        $sArg = "--tcpip=$($script:Target) --no-video --no-audio --window-x=-32000 --window-y=-32000 --window-width=1 --window-height=1"
        Start-ScrcpyTracked $sArg "" "Sync" 300 $true $true | Out-Null
    } catch {}

    Update-TrayCallbacks { $script:SyncCtx.Win.Show(); $script:SyncCtx.Win.WindowState = "Normal"; $script:SyncCtx.Win.Activate() } { $script:NextAction = "Exit"; Stop-ScrcpySafe; $script:SyncCtx.Win.Close() }

    $script:HideScTimer = New-Object System.Windows.Threading.DispatcherTimer
    $script:HideScTimer.Interval = [TimeSpan]::FromMilliseconds(200)
    $script:HideScTimer.Add_Tick({
        try {
            if ($null -eq $script:ScProc -or $script:ScProc.HasExited) { $script:HideScTimer.Stop(); return }
            $script:ScProc.Refresh()
            if ($script:ScProc.MainWindowHandle -ne [IntPtr]::Zero) {
                [SyncFrameNative]::HideCompletely($script:ScProc.MainWindowHandle)
                $script:HideScTimer.Stop()
            }
        } catch { $script:HideScTimer.Stop() }
    })

    # Polling 100% پس‌زمینه با الگوریتم سریع Diff/Hash (صفر فریز روی UI)
    $script:PollTimer = New-Object System.Windows.Threading.DispatcherTimer
    $script:PollTimer.Interval = [TimeSpan]::FromMilliseconds(450)
    $script:PollTimer.Add_Tick({
        try {
            if ($null -eq $script:SyncCtx) { return }
            $wd = Test-ScrcpyWatchdog
            if ($wd -eq "Recovered") { $script:HideScTimer.Start() }

            if ($null -ne $script:SyncCtx.BgJob) {
                $col = Try-CollectBgAdb $script:SyncCtx.BgJob
                if (-not $col.Done) { return }
                $script:SyncCtx.BgJob = $null
                if (-not [string]::IsNullOrWhiteSpace($col.Output)) { Apply-DiffNotifRawResult $col.Output }
            }
            if ($null -eq $script:SyncCtx.BgJob -and ([DateTime]::Now - $script:SyncCtx.LastPollAt).TotalSeconds -ge 3.5) {
                $script:SyncCtx.LastPollAt = [DateTime]::Now
                $script:SyncCtx.BgJob = Start-BgAdbShell $script:Target (Build-DiffNotifShellScript $script:LastNotifSig) 3200
            }
        } catch {}
    })

    $w.Add_Loaded({ $script:HideScTimer.Start(); $script:PollTimer.Start() })
    $w.Add_Closing({
        if ($script:SyncCtx -and $script:SyncCtx.Win.WindowState -eq "Normal") {
            Save-WinPos "Sync" $script:SyncCtx.Win.Left $script:SyncCtx.Win.Top
        }
    })
    $w.Add_Closed({
        $script:HideScTimer.Stop(); $script:PollTimer.Stop()
        if ($script:SyncCtx -and $script:SyncCtx.BgJob) { Stop-BgAdbJob $script:SyncCtx.BgJob; $script:SyncCtx.BgJob = $null }
        $script:SyncCtx = $null; Stop-ScrcpySafe
    })
    $w.ShowDialog() | Out-Null
    return $script:NextAction
}
#--- [/SUB-06.2] ---
#=== [/PART-06] ===

#=== [PART-07: MIRROR MODE, PERSIAN TYPER, POSITION MEMORY & SIDE DOCK] ===
#--- [SUB-07.1: QUICK PERSIAN TYPER & MIRROR DOCK UI (SCRCPY 5.1 + CLEAN EXIT)] ---
$script:FaWin = $null
function Show-PersianTyper([IntPtr]$targetHwnd) {
    if ($script:FaWin -ne $null) {
        try {
            if ($script:FaWin.IsVisible) { $script:FaWin.Hide(); return }
            $script:FaTargetHwnd = $targetHwnd
            $script:FaWin.Show(); $script:FaWin.Activate()
            $script:FaWin.FindName("TxtFaInput").Focus() | Out-Null
            return
        } catch { $script:FaWin = $null }
    }
    $script:FaTargetHwnd = $targetHwnd
    $T = Get-ThemeTokens
    $icoFaCl = Get-PhoneHubIconXaml "Close" 10 $T.OnErrCont 2.0
    [xml]$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="Persian Typer" Width="460" SizeToContent="Height" WindowStyle="None"
        AllowsTransparency="True" Background="Transparent" Topmost="True" ShowInTaskbar="False"
        FontFamily="Segoe UI, Tahoma">
    <Border CornerRadius="20" BorderThickness="1.2" Padding="12,10">
        <Border.Background>
            <LinearGradientBrush StartPoint="0,0" EndPoint="1,1">
                <GradientStop Color="$($T.WinBg)" Offset="0"/><GradientStop Color="$($T.WinBg2)" Offset="1"/>
            </LinearGradientBrush>
        </Border.Background>
        <Border.BorderBrush>
            <LinearGradientBrush StartPoint="0,0" EndPoint="1,1">
                <GradientStop Color="$($T.WinBorder)" Offset="0"/><GradientStop Color="$($T.WinBorder2)" Offset="1"/>
            </LinearGradientBrush>
        </Border.BorderBrush>
        <Border.Effect><DropShadowEffect BlurRadius="22" ShadowDepth="5" Opacity="0.55" Color="Black"/></Border.Effect>
        <Border.Resources>
            <Style x:Key="MiniSw" TargetType="CheckBox"><Setter Property="Foreground" Value="$($T.OnSurfaceVar)"/><Setter Property="FontSize" Value="10"/><Setter Property="Margin" Value="0,0,10,0"/><Setter Property="Cursor" Value="Hand"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="CheckBox"><StackPanel Orientation="Horizontal" VerticalAlignment="Center"><Border x:Name="trk" Width="28" Height="15" CornerRadius="7.5" Background="$($T.SurfaceHigh)" Margin="0,0,5,0" VerticalAlignment="Center"><Ellipse x:Name="knb" Width="10" Height="10" Fill="$($T.OnSurfaceVar)" HorizontalAlignment="Left" VerticalAlignment="Center" Margin="2.5,0"/></Border><ContentPresenter VerticalAlignment="Center"/></StackPanel><ControlTemplate.Triggers><Trigger Property="IsChecked" Value="True"><Setter TargetName="trk" Property="Background" Value="$($T.Primary)"/><Setter TargetName="knb" Property="HorizontalAlignment" Value="Right"/><Setter TargetName="knb" Property="Fill" Value="$($T.OnPrimary)"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
        </Border.Resources>
        <StackPanel>
            <Grid Margin="0,0,0,7" Cursor="SizeAll">
                <TextBlock x:Name="LblFaTitle" Foreground="$($T.OnSurface)" FontSize="11.5" FontWeight="SemiBold" VerticalAlignment="Center"/>
                <StackPanel Orientation="Horizontal" HorizontalAlignment="Right">
                    <CheckBox x:Name="ChkAutoEnter" IsChecked="False" Style="{StaticResource MiniSw}" VerticalAlignment="Center"/>
                    <CheckBox x:Name="ChkKeepFocus" IsChecked="True"  Style="{StaticResource MiniSw}" VerticalAlignment="Center"/>
                    <Button x:Name="BtnFaClose" Width="24" Height="24" Background="$($T.ErrCont)" BorderThickness="0" Cursor="Hand">
                        <Button.Resources><Style TargetType="Border"><Setter Property="CornerRadius" Value="12"/></Style></Button.Resources>$icoFaCl
                    </Button>
                </StackPanel>
            </Grid>
            <Grid>
                <Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="8"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
                <TextBox x:Name="TxtFaInput" Grid.Column="0" Height="36" FlowDirection="RightToLeft" Background="$($T.SurfaceLow)" Foreground="$($T.OnSurface)"
                         BorderBrush="$($T.WinBorder)" BorderThickness="1" Padding="10,7" FontSize="13" CaretBrush="$($T.Primary)">
                    <TextBox.Resources><Style TargetType="Border"><Setter Property="CornerRadius" Value="12"/></Style></TextBox.Resources>
                </TextBox>
                <Button x:Name="BtnFaSend" Grid.Column="2" Height="36" Padding="14,0" Background="$($T.Primary)" Foreground="$($T.OnPrimary)" BorderThickness="0" FontSize="11.5" FontWeight="Bold" Cursor="Hand">
                    <Button.Resources><Style TargetType="Border"><Setter Property="CornerRadius" Value="12"/></Style></Button.Resources>
                </Button>
            </Grid>
        </StackPanel>
    </Border>
</Window>
"@
    $fw = [Windows.Markup.XamlReader]::Load((New-Object System.Xml.XmlNodeReader $xaml))
    Apply-WindowGlass $fw
    $wa = [System.Windows.SystemParameters]::WorkArea
    $fw.Left = $wa.Left + (($wa.Width - $fw.Width) / 2); $fw.Top = $wa.Bottom - 160
    $fw.Add_MouseLeftButtonDown({ Safe-DragWindow $script:FaWin $_.OriginalSource })
    $fw.FindName("LblFaTitle").Text      = $script:L.FaTitle
    $fw.FindName("ChkAutoEnter").Content = $script:L.FaAutoEnter
    $fw.FindName("ChkKeepFocus").Content = $script:L.FaKeepFocus
    $fw.FindName("BtnFaSend").Content    = $script:L.FaSend
    $fw.FindName("BtnFaClose").Add_Click({ $script:FaWin.Hide() })

    function script:Send-PersianBuffer {
        $tb = $script:FaWin.FindName("TxtFaInput")
        $txt = $tb.Text
        if ([string]::IsNullOrEmpty($txt)) { return }
        [System.Windows.Clipboard]::SetText($txt)
        $h = $script:FaTargetHwnd
        if ($h -eq [IntPtr]::Zero -and $script:ScProc -and -not $script:ScProc.HasExited) { $h = $script:ScProc.MainWindowHandle }
        if ($h -ne [IntPtr]::Zero) {
            [SyncFrameNative]::SendAltKey($h, 0x56, $false)
            if ($script:FaWin.FindName("ChkAutoEnter").IsChecked) {
                Start-Sleep -Milliseconds 110
                Invoke-AdbAsync "-s $($script:Target) shell input keyevent 66"
            }
        }
        $tb.Text = ""
        if ($script:FaWin.FindName("ChkKeepFocus").IsChecked) {
            Start-Sleep -Milliseconds 130
            $script:FaWin.Activate() | Out-Null
            $tb.Focus() | Out-Null
        }
    }

    $fw.FindName("BtnFaSend").Add_Click({ Send-PersianBuffer })
    $fw.FindName("TxtFaInput").Add_KeyDown({
        param($s,$e)
        if ($e.Key -eq [System.Windows.Input.Key]::Enter) { $e.Handled = $true; Send-PersianBuffer }
        elseif ($e.Key -eq [System.Windows.Input.Key]::Escape) { $script:FaWin.Hide() }
    })

    $script:FaWin = $fw
    $fw.Show(); $fw.Activate(); $fw.FindName("TxtFaInput").Focus() | Out-Null
}

function Start-MirrorSession {
    $T  = Get-ThemeTokens
    $sc = Detect-ScrcpyCapabilities
    $script:AudioCtx = $null; $script:SyncCtx = $null
    Ensure-AdbConnected $script:Target | Out-Null

    $q = Resolve-StreamQuality "Mirror"
    $devName    = if ($script:DeviceCaps -and $script:DeviceCaps.Detected) { $script:DeviceCaps.Model } else { "SyncFrame" }
    $awakeFlag  = if ($sc.HasKeepActive) { "--keep-active" } else { "--stay-awake" }
    $commonTail = "$awakeFlag --window-title=""$devName - SyncFrame"""
    if ($script:Cfg.ScreenOff)  { $commonTail += " --turn-screen-off" }
    if ($script:Cfg.Borderless) { $commonTail += " --window-borderless" }

    try {
        $mp = $script:Cfg.WinPos.Mirror
        if ($null -ne $mp -and [int]$mp.X -ge 0 -and [int]$mp.Y -ge 0) {
            $cl = Get-SavedWinPos "Mirror" 380 700 ([double]$mp.X) ([double]$mp.Y)
            $commonTail += " --window-x=$([int]$cl.X) --window-y=$([int]$cl.Y)"
        }
    } catch {}

    $useUhid = ($script:DeviceCaps -and $script:DeviceCaps.HasUhid)
    $uhidArg = if ($useUhid) { " --keyboard=uhid" } else { "" }

    if ($script:DeviceCaps -and $script:DeviceCaps.IsHyperOS -and -not $script:DeviceCaps.AdbInputOk) {
        $hMsg = if ($script:Cfg.Lang -eq "FA") { "رابط HyperOS/MIUI شناسایی شد: برای کارکرد لمس و کیبورد، در Developer Options گوشی گزینه «USB debugging (Security settings)» را روشن کنید." } else { "HyperOS/MIUI detected: Touch & keyboard control require enabling 'USB debugging (Security settings)' in Developer Options." }
        Write-PhoneHubLog "WARN" "Mirror" "HyperOS AdbInput blocked (persist.security.adbinput != 1)"
        try { $script:TrayIcon.ShowBalloonTip(6500, "SyncFrame — HyperOS Notice", $hMsg, [System.Windows.Forms.ToolTipIcon]::Warning) } catch {}
    }

    $pArg  = "--tcpip=$($script:Target) $($q.Args) $commonTail$uhidArg"
    $fArg  = "--tcpip=$($script:Target) $($q.FallbackArgs) --video-codec=h264 $commonTail"
    $fArg2 = "--tcpip=$($script:Target) --video-bit-rate=4M --max-fps=60 --video-codec=h264 $commonTail"
    Start-ScrcpyTracked $pArg $fArg "Mirror" 420 $false $true $fArg2 | Out-Null

    $icoMAud = Get-PhoneHubIconXaml "Audio"    13.5 $T.OnPrimaryCont 1.9
    $icoMSnc = Get-PhoneHubIconXaml "Sync"     13.5 $T.OnSecCont 1.9
    $icoMKbd = Get-PhoneHubIconXaml "Keyboard" 13.5 $T.Primary 1.85
    $icoMPin = Get-PhoneHubIconXaml "Pin"      13 $T.OnSurface 1.8
    $icoMRec = Get-PhoneHubIconXaml "Record"   13 $T.OnSurface 1.85
    $icoMFul = Get-PhoneHubIconXaml "Expand"   13 $T.OnSurface 1.85
    $icoMRef = Get-PhoneHubIconXaml "Refresh"  13 $T.OnSurface 1.85
    $icoMCl  = Get-PhoneHubIconXaml "Close"    11 $T.OnErrCont 2.0
    $icoMBug = Get-PhoneHubIconXaml "Debug"    13 $T.Primary 1.85
    [xml]$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="SyncFrame Mirror" Width="44" SizeToContent="Height" WindowStyle="None"
        AllowsTransparency="True" Background="Transparent" ShowInTaskbar="True"
        Topmost="False" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets">
    <Border CornerRadius="$($T.DockRadius)" BorderThickness="1.2" Padding="4,7" Background="$($T.DockBg)" BorderBrush="$($T.DockBorder)">
        <Border.Resources>
            <Style TargetType="Button">
                <Setter Property="Width" Value="32"/><Setter Property="Height" Value="28"/><Setter Property="Margin" Value="0,1.5"/>
                <Setter Property="Background" Value="Transparent"/><Setter Property="Foreground" Value="$($T.OnSurface)"/>
                <Setter Property="BorderThickness" Value="0"/><Setter Property="FontSize" Value="13"/><Setter Property="Cursor" Value="Hand"/>
                <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button">
                    <Border Background="{TemplateBinding Background}" CornerRadius="14">
                        <Grid><Border x:Name="hov" Background="#26FFFFFF" CornerRadius="14" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid>
                    </Border>
                    <ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers>
                </ControlTemplate></Setter.Value></Setter>
            </Style>
        </Border.Resources>
        <StackPanel>
            <Button x:Name="BtnToggleAudio" Background="$($T.PrimaryCont)">$icoMAud</Button>
            <Button x:Name="BtnToggleSync"  Background="$($T.SecCont)">$icoMSnc</Button>
            <Button x:Name="BtnFaType">$icoMKbd</Button>
            <Separator Background="$($T.WinBorder)" Margin="5,4"/>
            <Button x:Name="BtnScreenOff"   Content="&#xE708;"/>
            <Button x:Name="BtnScreenOn"    Content="&#xE706;"/>
            <Button x:Name="BtnBack"        Content="&#xE72B;"/>
            <Button x:Name="BtnHome"        Content="&#xE80F;"/>
            <Button x:Name="BtnRecents"     Content="&#xE7C4;"/>
            <Separator Background="$($T.WinBorder)" Margin="5,4"/>
            <Button x:Name="BtnRecord">$icoMRec</Button>
            <Button x:Name="BtnAudioOut"    Content="&#xE7F6;"/>
            <Button x:Name="BtnPin">$icoMPin</Button>
            <Button x:Name="BtnFull">$icoMFul</Button>
            <Button x:Name="BtnMirrorBug">$icoMBug</Button>
            <Separator Background="$($T.WinBorder)" Margin="5,4"/>
            <Button x:Name="BtnMin"         Content="&#xE921;" FontSize="10.5"/>
            <Button x:Name="BtnReconnect">$icoMRef</Button>
            <Button x:Name="BtnExit" Background="$($T.ErrCont)">$icoMCl</Button>
        </StackPanel>
    </Border>
</Window>
"@
    $bar = [Windows.Markup.XamlReader]::Load((New-Object System.Xml.XmlNodeReader $xaml))
    Apply-WindowGlass $bar
    $bar.Left = -2000; $bar.Top = 200
    $script:NextAction = "Exit"

    $script:MirrorCtx = @{ Bar = $bar; Pinned = $false; Tokens = $T; LastFg = [IntPtr]::Zero; ScHwnd = [IntPtr]::Zero; WasIconic = $false; Minimizing = $false; LastPosX = -1; LastPosY = -1 }

    $bar.FindName("BtnToggleAudio").ToolTip = $script:L.TipToggleAudio; $bar.FindName("BtnToggleSync").ToolTip = $script:L.TipToggleSync
    $bar.FindName("BtnFaType").ToolTip      = $script:L.TipFaType
    $bar.FindName("BtnScreenOff").ToolTip   = $script:L.TipScreenOff;   $bar.FindName("BtnScreenOn").ToolTip   = $script:L.TipScreenOn
    $bar.FindName("BtnBack").ToolTip        = $script:L.TipBack;        $bar.FindName("BtnHome").ToolTip       = $script:L.TipHome
    $bar.FindName("BtnRecents").ToolTip     = $script:L.TipRecents;     $bar.FindName("BtnAudioOut").ToolTip   = $script:L.TipAudioOut
    $bar.FindName("BtnPin").ToolTip         = $script:L.TipPin;         $bar.FindName("BtnFull").ToolTip       = $script:L.TipFull
    $bar.FindName("BtnMin").ToolTip         = $script:L.TipMin;         $bar.FindName("BtnReconnect").ToolTip  = $script:L.TipReconnect
    $bar.FindName("BtnExit").ToolTip        = $script:L.TipExit

    $bar.FindName("BtnToggleAudio").Add_Click({
        Ensure-AudioDrawer
        $script:AudioCtx.Win.Topmost = $script:MirrorCtx.Pinned
        if ($script:AudioCtx.Win.IsVisible) { $script:AudioCtx.Win.Hide() } else { $script:AudioCtx.Win.Show(); Update-AudioPanelUI }
    })
    $bar.FindName("BtnToggleSync").Add_Click({
        Ensure-SyncDrawer
        $script:SyncCtx.Win.Topmost = $script:MirrorCtx.Pinned
        if ($script:SyncCtx.Win.IsVisible) { $script:SyncCtx.Win.Hide() } else { $script:SyncCtx.Win.Show(); Update-SyncNotifsUI }
    })
    $bar.FindName("BtnFaType").Add_Click({    Show-PersianTyper $script:MirrorCtx.ScHwnd })
    $bar.FindName("BtnScreenOff").Add_Click({ if ($script:MirrorCtx.ScHwnd -ne [IntPtr]::Zero) { [SyncFrameNative]::SendAltKey($script:MirrorCtx.ScHwnd, 0x4F, $false) } })
    $bar.FindName("BtnScreenOn").Add_Click({  if ($script:MirrorCtx.ScHwnd -ne [IntPtr]::Zero) { [SyncFrameNative]::SendAltKey($script:MirrorCtx.ScHwnd, 0x4F, $true)  } })
    $bar.FindName("BtnBack").Add_Click({      Invoke-AdbAsync "-s $($script:Target) shell input keyevent 4" })
    $bar.FindName("BtnHome").Add_Click({      Invoke-AdbAsync "-s $($script:Target) shell input keyevent 3" })
    $bar.FindName("BtnRecents").Add_Click({   Invoke-AdbAsync "-s $($script:Target) shell input keyevent 187" })
    $bar.FindName("BtnRecord").ToolTip = if ($script:Cfg.Lang -eq "FA") { "شروع / توقف ضبط صفحه (MKV)" } else { "Start / Stop Screen Recording (MKV)" }
    $bar.FindName("BtnRecord").Add_Click({
        $on = Toggle-PhoneHubRecorder "Mirror"
        $bc = [Windows.Media.BrushConverter]::new(); $br = $script:MirrorCtx.Bar.FindName("BtnRecord"); $tk = $script:MirrorCtx.Tokens
        if ($on) { $br.Background = $bc.ConvertFrom("#CCEF4444"); $br.Content = New-PhoneHubIcon "Record" 13 "#FFFFFFFF" 2.0 }
        else     { $br.Background = [Windows.Media.Brushes]::Transparent; $br.Content = New-PhoneHubIcon "Record" 13 $tk.OnSurface 1.85 }
    })
    $bar.FindName("BtnAudioOut").Add_Click({  [SyncFrameNative]::SendWinCtrlV() })
    $bar.FindName("BtnFull").Add_Click({      if ($script:MirrorCtx.ScHwnd -ne [IntPtr]::Zero) { [SyncFrameNative]::SendAltKey($script:MirrorCtx.ScHwnd, 0x46, $false) } })
    $bar.FindName("BtnMirrorBug").ToolTip = if ($script:Cfg.Lang -eq "FA") { "گزارش سریع مشکل + کپی لاگ امن" } else { "Quick Bug Report + Copy Safe Logs" }
    $bar.FindName("BtnMirrorBug").Add_Click({ Show-QuickBugReporter "Mirror" })

    $bar.FindName("BtnPin").Add_Click({
        $script:MirrorCtx.Pinned = -not $script:MirrorCtx.Pinned
        $p = $script:MirrorCtx.Pinned
        $bh = (New-Object System.Windows.Interop.WindowInteropHelper($script:MirrorCtx.Bar)).Handle
        $flag = if ($p) { [SyncFrameNative]::HWND_TOPMOST } else { [SyncFrameNative]::HWND_NOTOPMOST }
        $script:MirrorCtx.Bar.Topmost = $p
        if ($script:AudioCtx) { $script:AudioCtx.Win.Topmost = $p }
        if ($script:SyncCtx)  { $script:SyncCtx.Win.Topmost  = $p }
        if ($bh -ne [IntPtr]::Zero) { [SyncFrameNative]::SetWindowPos($bh, $flag, 0, 0, 0, 0, [SyncFrameNative]::SWP_NOMOVE -bor [SyncFrameNative]::SWP_NOSIZE -bor [SyncFrameNative]::SWP_NOACTIVATE) | Out-Null }
        if ($script:MirrorCtx.ScHwnd -ne [IntPtr]::Zero) { [SyncFrameNative]::SetWindowPos($script:MirrorCtx.ScHwnd, $flag, 0, 0, 0, 0, [SyncFrameNative]::SWP_NOMOVE -bor [SyncFrameNative]::SWP_NOSIZE -bor [SyncFrameNative]::SWP_NOACTIVATE) | Out-Null }
        $bc = [Windows.Media.BrushConverter]::new(); $bp = $script:MirrorCtx.Bar.FindName("BtnPin")
        $tkM = $script:MirrorCtx.Tokens
        if ($p) { $bp.Background = $bc.ConvertFrom($tkM.Primary); $bp.Content = New-PhoneHubIcon "Pin" 13 $tkM.OnPrimary 1.9 }
        else    { $bp.Background = [Windows.Media.Brushes]::Transparent; $bp.Content = New-PhoneHubIcon "Pin" 13 $tkM.OnSurface 1.8 }
    })

    $bar.FindName("BtnReconnect").Add_Click({ $script:NextAction = "Reconnect"; $script:MirrorCtx.Bar.Close() })
    $bar.FindName("BtnExit").Add_Click({      $script:NextAction = "Exit";      $script:MirrorCtx.Bar.Close() })
#--- [/SUB-07.1] ---

#--- [SUB-07.2: MIRROR MINIMIZE STATE MACHINE, WINDOWED POSITION MEMORY & DOCK TIMER] ---
    $bar.FindName("BtnMin").Add_Click({
        $script:MirrorCtx.Minimizing = $true
        if ($script:AudioCtx) { $script:AudioCtx.Win.Hide() }
        if ($script:SyncCtx)  { $script:SyncCtx.Win.Hide()  }
        if ($script:FaWin)    { $script:FaWin.Hide()        }
        if ($script:MirrorCtx.ScHwnd -ne [IntPtr]::Zero) { [SyncFrameNative]::ShowWindow($script:MirrorCtx.ScHwnd, [SyncFrameNative]::SW_MINIMIZE) | Out-Null }
        $script:MirrorCtx.Bar.WindowState = "Minimized"; $script:MirrorCtx.WasIconic = $true; $script:MirrorCtx.Minimizing = $false
    })

    $bar.Add_StateChanged({
        if ($script:MirrorCtx.Minimizing) { return }
        if ($script:MirrorCtx.Bar.WindowState -eq "Normal") {
            $script:MirrorCtx.WasIconic = $false
            if ($script:MirrorCtx.ScHwnd -ne [IntPtr]::Zero -and [SyncFrameNative]::IsIconic($script:MirrorCtx.ScHwnd)) {
                [SyncFrameNative]::ShowWindow($script:MirrorCtx.ScHwnd, [SyncFrameNative]::SW_RESTORE) | Out-Null
                [SyncFrameNative]::SetForegroundWindow($script:MirrorCtx.ScHwnd) | Out-Null
            }
        } elseif ($script:MirrorCtx.Bar.WindowState -eq "Minimized") {
            if ($script:AudioCtx) { $script:AudioCtx.Win.Hide() }
            if ($script:SyncCtx)  { $script:SyncCtx.Win.Hide()  }
            if ($script:FaWin)    { $script:FaWin.Hide()        }
            if ($script:MirrorCtx.ScHwnd -ne [IntPtr]::Zero -and -not [SyncFrameNative]::IsIconic($script:MirrorCtx.ScHwnd)) {
                [SyncFrameNative]::ShowWindow($script:MirrorCtx.ScHwnd, [SyncFrameNative]::SW_MINIMIZE) | Out-Null
            }
            $script:MirrorCtx.WasIconic = $true
        }
    })

    Update-TrayCallbacks {
        $script:MirrorCtx.WasIconic = $false
        $script:MirrorCtx.Bar.Show(); $script:MirrorCtx.Bar.WindowState = "Normal"
        if ($script:MirrorCtx.ScHwnd -ne [IntPtr]::Zero -and [SyncFrameNative]::IsWindow($script:MirrorCtx.ScHwnd)) {
            [SyncFrameNative]::ShowWindow($script:MirrorCtx.ScHwnd, [SyncFrameNative]::SW_RESTORE) | Out-Null
            [SyncFrameNative]::SetForegroundWindow($script:MirrorCtx.ScHwnd) | Out-Null
        }
    } { $script:NextAction = "Exit"; $script:MirrorCtx.Bar.Close() }

    $script:DockTimer = New-Object System.Windows.Threading.DispatcherTimer
    $script:DockTimer.Interval = [TimeSpan]::FromMilliseconds(100)
    $script:DockTimer.Add_Tick({
        try {
            if ($null -eq $script:ScProc -or $script:ScProc.HasExited) {
                $wd = Test-ScrcpyWatchdog
                if ($wd -eq "Recovered") { $script:MirrorCtx.ScHwnd = [IntPtr]::Zero; return }
                $script:DockTimer.Stop(); $script:MirrorCtx.Bar.Close(); return
            }
            if ($script:MirrorCtx.ScHwnd -eq [IntPtr]::Zero -or -not [SyncFrameNative]::IsWindow($script:MirrorCtx.ScHwnd)) {
                $script:ScProc.Refresh()
                if ($script:ScProc.MainWindowHandle -ne [IntPtr]::Zero) { $script:MirrorCtx.ScHwnd = $script:ScProc.MainWindowHandle }
            }
            $h = $script:MirrorCtx.ScHwnd
            if ($h -eq [IntPtr]::Zero) { return }

            if ([SyncFrameNative]::IsIconic($h)) {
                if ($script:MirrorCtx.Bar.WindowState -ne "Minimized") {
                    $script:MirrorCtx.Minimizing = $true; $script:MirrorCtx.Bar.WindowState = "Minimized"; $script:MirrorCtx.Minimizing = $false
                }
                $script:MirrorCtx.WasIconic = $true; return
            } elseif ($script:MirrorCtx.WasIconic) {
                $script:MirrorCtx.WasIconic = $false
                if ($script:MirrorCtx.Bar.WindowState -eq "Minimized") { $script:MirrorCtx.Bar.WindowState = "Normal" }
            }

            $bh = (New-Object System.Windows.Interop.WindowInteropHelper($script:MirrorCtx.Bar)).Handle
            if (-not $script:MirrorCtx.Pinned -and $bh -ne [IntPtr]::Zero) {
                $fg = [SyncFrameNative]::GetForegroundWindow()
                if ($fg -ne $script:MirrorCtx.LastFg) {
                    $script:MirrorCtx.LastFg = $fg
                    $ah = if ($script:AudioCtx) { (New-Object System.Windows.Interop.WindowInteropHelper($script:AudioCtx.Win)).Handle } else { [IntPtr]::Zero }
                    $sh = if ($script:SyncCtx)  { (New-Object System.Windows.Interop.WindowInteropHelper($script:SyncCtx.Win)).Handle }  else { [IntPtr]::Zero }
                    if ($fg -eq $h -or $fg -eq $bh -or ($ah -ne [IntPtr]::Zero -and $fg -eq $ah) -or ($sh -ne [IntPtr]::Zero -and $fg -eq $sh)) {
                        [SyncFrameNative]::SetWindowPos($bh, [SyncFrameNative]::HWND_TOP, 0, 0, 0, 0, [SyncFrameNative]::SWP_NOMOVE -bor [SyncFrameNative]::SWP_NOSIZE -bor [SyncFrameNative]::SWP_NOACTIVATE) | Out-Null
                    } elseif ($fg -ne [IntPtr]::Zero) {
                        [SyncFrameNative]::SetWindowPos($bh, $fg, 0, 0, 0, 0, [SyncFrameNative]::SWP_NOMOVE -bor [SyncFrameNative]::SWP_NOSIZE -bor [SyncFrameNative]::SWP_NOACTIVATE) | Out-Null
                    }
                }
            }

            $rect = New-Object SyncFrameNative+RECT
            if ([SyncFrameNative]::GetWindowRect($h, [ref]$rect)) {
                $src = [System.Windows.PresentationSource]::FromVisual($script:MirrorCtx.Bar)
                $dx = if ($src) { $src.CompositionTarget.TransformFromDevice.M11 } else { 1.0 }
                $dy = if ($src) { $src.CompositionTarget.TransformFromDevice.M22 } else { 1.0 }
                $scrW = [System.Windows.SystemParameters]::PrimaryScreenWidth
                $scrH = [System.Windows.SystemParameters]::PrimaryScreenHeight
                $wW   = ($rect.Right - $rect.Left) * $dx
                $wH   = ($rect.Bottom - $rect.Top) * $dy
                $isFs = ($wW -ge ($scrW - 14) -and $wH -ge ($scrH - 14))

                # فقط موقعیت پنجره‌ای (غیر تمام‌صفحه) ذخیره می‌شود تا مختصات کاربر خراب نشود
                if (-not $isFs -and $rect.Left -ge 0 -and $rect.Top -ge 0) {
                    $script:MirrorCtx.LastPosX = $rect.Left
                    $script:MirrorCtx.LastPosY = $rect.Top
                }
                $tx = [Math]::Max(4, ($rect.Left * $dx) - $script:MirrorCtx.Bar.ActualWidth - 6)
                $ty = [Math]::Max(4, ($rect.Top * $dy) + 10)
                if ([Math]::Abs($script:MirrorCtx.Bar.Left - $tx) -gt 1) { $script:MirrorCtx.Bar.Left = $tx }
                if ([Math]::Abs($script:MirrorCtx.Bar.Top  - $ty) -gt 1) { $script:MirrorCtx.Bar.Top  = $ty }
            }
        } catch {}
    })

    $script:MirrorCtx.BgJob = $null; $script:MirrorCtx.LastPollAt = [DateTime]::MinValue; $script:LastNotifSig = ""
    $script:PollTimer = New-Object System.Windows.Threading.DispatcherTimer
    $script:PollTimer.Interval = [TimeSpan]::FromMilliseconds(500)
    $script:PollTimer.Add_Tick({
        try {
            if ($null -eq $script:MirrorCtx) { return }
            if ($null -ne $script:MirrorCtx.BgJob) {
                $col = Try-CollectBgAdb $script:MirrorCtx.BgJob
                if (-not $col.Done) { return }
                $script:MirrorCtx.BgJob = $null
                $raw = $col.Output
                if (-not [string]::IsNullOrWhiteSpace($raw)) {
                    $pVol = $raw.IndexOf("___PH_VOL___")
                    $pNf  = $raw.IndexOf("___PH_AUDNF___")
                    if ($pVol -ge 0 -and $script:AudioCtx -and $script:AudioCtx.Win.IsVisible) {
                        $msRaw  = $raw.Substring(0, $pVol)
                        $volRaw = if ($pNf -gt $pVol) { $raw.Substring($pVol + 12, $pNf - $pVol - 12) } else { "" }
                        $vObj = $null
                        if ($volRaw -match 'volume is (\d+) in range \[\d+\.\.(\d+)\]') { $vObj = @{ Current = [int]$Matches[1]; Max = [int]$Matches[2] } }
                        Apply-AudioStateToUI (Parse-MediaStateRaw $msRaw) $vObj
                    }
                    $nfRaw = if ($pNf -ge 0) { $raw.Substring($pNf + 14) } else { $raw }
                    if (-not [string]::IsNullOrWhiteSpace($nfRaw)) { Apply-DiffNotifRawResult $nfRaw }
                }
            }
            $needAud = ($script:AudioCtx -ne $null -and $script:AudioCtx.Win.IsVisible)
            $needNf  = ($script:Cfg.WinNotif -or ($script:SyncCtx -ne $null -and $script:SyncCtx.Win.IsVisible))
            if (($needAud -or $needNf) -and $null -eq $script:MirrorCtx.BgJob -and ([DateTime]::Now - $script:MirrorCtx.LastPollAt).TotalSeconds -ge 3.5) {
                $script:MirrorCtx.LastPollAt = [DateTime]::Now
                $sh = if ($needAud) { Build-AudioBgPollScript $needNf } else { Build-DiffNotifShellScript $script:LastNotifSig }
                $script:MirrorCtx.BgJob = Start-BgAdbShell $script:Target $sh 3200
            }
        } catch {}
    })

    $bar.Add_Loaded({ $script:DockTimer.Start(); $script:PollTimer.Start() })
    $bar.Add_Closed({
        $script:DockTimer.Stop(); $script:PollTimer.Stop()
        if ($script:MirrorCtx.BgJob) { Stop-BgAdbJob $script:MirrorCtx.BgJob; $script:MirrorCtx.BgJob = $null }
        if ($script:MirrorCtx.LastPosX -ge 0 -and $script:MirrorCtx.LastPosY -ge 0) {
            Save-WinPos "Mirror" $script:MirrorCtx.LastPosX $script:MirrorCtx.LastPosY
        }
        if ($script:AudioCtx) { try { if ($script:AudioCtx.LrcTimer) { $script:AudioCtx.LrcTimer.Stop() }; if ($script:AudioCtx.AuxTimer) { $script:AudioCtx.AuxTimer.Stop() }; if ($script:AudioCtx.VolTimer) { $script:AudioCtx.VolTimer.Stop() }; $script:AudioCtx.Win.Close() } catch {} }
        if ($script:SyncCtx)  { try { $script:SyncCtx.Win.Close() } catch {} }
        if ($script:FaWin)    { try { $script:FaWin.Close() } catch {} }
        $script:AudioCtx = $null; $script:SyncCtx = $null; $script:FaWin = $null; $script:MirrorCtx = $null
        Stop-ScrcpySafe
    })
    $bar.ShowDialog() | Out-Null
    return $script:NextAction
}
#--- [/SUB-07.2] ---
#=== [/PART-07] ===

#=== [PART-09: DESKTOP MODE (SCRCPY 5.1, WINDOWS-HARMONY DPI, WALLPAPER STUDIO & ASYNC POLL)] ===
#--- [SUB-09.1: DESKTOP CORE, WINDOWS-HARMONY DPI, LIVE DISPLAY TOGGLE & TRACKED SCRCPY] ---
$script:DeskScaleProfiles = @(
    @{ Spec="1920x1080/120"; Fa="1080p • 120 DPI (فشرده ویندوزی)"; En="1080p • 120 DPI (Win Compact)" }
    @{ Spec="1920x1080/160"; Fa="1080p • 160 DPI (استاندارد)";     En="1080p • 160 DPI (Standard)"    }
    @{ Spec="2560x1440/160"; Fa="1440p • 160 DPI (2K فیت‌شده)";    En="1440p • 160 DPI (2K Fitted)"   }
    @{ Spec="1920x1080/200"; Fa="1080p • 200 DPI (بزرگ / لمسی)";   En="1080p • 200 DPI (Large UI)"    }
)

function Get-DeskScaleLabel([string]$spec) {
    $fa = ($script:Cfg.Lang -eq "FA")
    foreach ($p in $script:DeskScaleProfiles) {
        if ($p.Spec -eq $spec) { return $(if ($fa) { $p.Fa } else { $p.En }) }
    }
    return $spec
}

function Get-DeskShortBadge([string]$spec) {
    if ($spec -match '^2560x1440/(\d+)$') { return "2K • $($Matches[1])" }
    if ($spec -match '^\d+x\d+/(\d+)$')   { return "$($Matches[1]) DPI" }
    return "DeX"
}

function Get-DesktopBarStyle([string]$preset, $T) {
    $seed = if ($script:Cfg -and $script:Cfg.SeedHex) { $script:Cfg.SeedHex } else { "#6750A4" }
    $h = ([SyncFrameNative]::HexToHsl($seed))[0]
    switch ($preset) {
        "Aurora"   { return @{ Bg1="#78072638"; Bg2="#8C0D383A"; Brd="#9967E8F9"; Aura1="#C806B6D4"; Aura2="#C810B981"; Aura3="#AA3B82F6" } }
        "Nebula"   { return @{ Bg1="#82190D2E"; Bg2="#942A103D"; Brd="#A8D8B4FE"; Aura1="#C89333EA"; Aura2="#C8EC4899"; Aura3="#AA6366F1" } }
        "Prism"    { return @{ Bg1="#78101C3B"; Bg2="#8C241540"; Brd="#A893C5FD"; Aura1="#C838BDF8"; Aura2="#C8A78BFA"; Aura3="#AAF472B6" } }
        "Sunset"   { return @{ Bg1="#84281214"; Bg2="#94331810"; Brd="#A8FDBA74"; Aura1="#C8F59E0B"; Aura2="#C8F43F5E"; Aura3="#AAFB923C" } }
        "Obsidian" { return @{ Bg1="#B80A0C12"; Bg2="#CC111520"; Brd="#7094A3B8"; Aura1="#8864748B"; Aura2="#88334155"; Aura3="#6694A3B8" } }
        "Tonal"    {
            $c1 = Set-HexAlpha ([SyncFrameNative]::HslToHex($h, 0.35, 0.14)) "84"
            $c2 = Set-HexAlpha ([SyncFrameNative]::HslToHex(($h + 24) % 360, 0.38, 0.11)) "94"
            $br = Set-HexAlpha ([SyncFrameNative]::HslToHex($h, 0.72, 0.78)) "9E"
            $a1 = Set-HexAlpha ([SyncFrameNative]::HslToHex($h, 0.78, 0.56)) "C8"
            $a2 = Set-HexAlpha ([SyncFrameNative]::HslToHex(($h + 36) % 360, 0.72, 0.54)) "C8"
            $a3 = Set-HexAlpha ([SyncFrameNative]::HslToHex(($h + 324) % 360, 0.70, 0.56)) "AA"
            return @{ Bg1=$c1; Bg2=$c2; Brd=$br; Aura1=$a1; Aura2=$a2; Aura3=$a3 }
        }
        default {
            $a1 = Set-HexAlpha ([SyncFrameNative]::HslToHex($h, 0.68, 0.58)) "A8"
            $a2 = Set-HexAlpha ([SyncFrameNative]::HslToHex(($h + 28) % 360, 0.65, 0.54)) "A8"
            return @{ Bg1=$T.WinBg; Bg2=$T.WinBg2; Brd=$T.WinBorder; Aura1=$a1; Aura2=$a2; Aura3=$a1 }
        }
    }
}

function Get-DesktopDimensions {
    if ($script:Cfg.DeskProfile -match '^(\d+)x(\d+)/(\d+)$') {
        return @{ W = [int]$Matches[1]; H = [int]$Matches[2]; Dpi = [int]$Matches[3] }
    }
    return @{ W = 1920; H = 1080; Dpi = 120 }
}

function Get-VirtualDisplayId([bool]$forceRefresh = $false) {
    if (-not $forceRefresh -and $script:DeskCtx -and $script:DeskCtx.VirtDispId -gt 0) {
        return [int]$script:DeskCtx.VirtDispId
    }
    $raw = Invoke-AdbSync "-s $($script:Target) shell `"dumpsys display | grep -iE 'DisplayInfo\{|DisplayDeviceInfo\{|mDisplayId=|displayId=|scrcpy|PhoneHub'`"" 2200
    $foundId = -1
    if ($raw -match 'DisplayInfo\{"[^"]*(?:SyncFrame|PhoneHub|scrcpy)[^"]*",\s*displayId\s+(\d+)') { $foundId = [int]$Matches[1] }
    elseif ($raw -match 'displayId[=\s]+(\d+)[^\r\n]*(?:SyncFrame|PhoneHub|scrcpy)')              { $foundId = [int]$Matches[1] }
    elseif ($raw -match '(?:SyncFrame|PhoneHub|scrcpy)[^\r\n]*displayId[=\s]+(\d+)')              { $foundId = [int]$Matches[1] }
    elseif ($raw -match '(?s)mDisplayId=(\d+)[^\r\n]*[\r\n].{0,500}(?:SyncFrame|PhoneHub|scrcpy)'){ $foundId = [int]$Matches[1] }
    elseif ($raw -match '(?s)(?:SyncFrame|PhoneHub|scrcpy).{0,500}mDisplayId=(\d+)')              { $foundId = [int]$Matches[1] }
    else {
        foreach ($m in [regex]::Matches($raw, 'displayId\s+(\d+)')) {
            $id = [int]$m.Groups[1].Value
            if ($id -gt 0) { $foundId = $id; break }
        }
    }
    if ($foundId -gt 0 -and $script:DeskCtx) { $script:DeskCtx.VirtDispId = $foundId }
    return $foundId
}

function Apply-DesktopTabletProfile {
    [void](Get-VirtualDisplayId $true)
}

function Parse-DesktopStatusRaw([string]$raw) {
    $st = @{ Bat=100; Charging=$false; Wifi=$true; Bt=$false; Bright=128; Dnd=$false; Locked=$false }
    if ([string]::IsNullOrWhiteSpace($raw)) { return $st }
    if ($raw -match 'level:\s*(\d+)')      { $st.Bat      = [int]$Matches[1] }
    if ($raw -match 'status:\s*2\b')       { $st.Charging = $true }
    if ($raw -match '(?m)^W=([01])')       { $st.Wifi     = ($Matches[1] -eq '1') }
    if ($raw -match '(?m)^B=([01])')       { $st.Bt       = ($Matches[1] -eq '1') }
    if ($raw -match '(?m)^BR=(\d+)')       { $st.Bright   = [Math]::Max(1, [Math]::Min(255, [int]$Matches[1])) }
    if ($raw -match '(?m)^DND=(\d+)')      { $st.Dnd      = ([int]$Matches[1] -gt 0) }
    if ($raw -match 'isKeyguardShowing=true|showing=true') { $st.Locked = $true }
    return $st
}

# اسکریپت سبک و یکپارچه برای Polling پس‌زمینه Dynamic Bar (وضعیت گوشی + موزیک زنده + تماس/اعلان بدون dumpsys سنگین تسک‌ها)
function Build-DeskBgPollScript([bool]$wantNotifs) {
    $nfBlock = if ($wantNotifs) { Build-DiffNotifShellScript $script:LastNotifSig } else { "" }
    return @"
dumpsys battery 2>/dev/null | grep -E 'level:|status:'
echo W=`$(settings get global wifi_on 2>/dev/null)
echo B=`$(settings get global bluetooth_on 2>/dev/null)
echo BR=`$(settings get system screen_brightness 2>/dev/null)
echo DND=`$(settings get global zen_mode 2>/dev/null)
dumpsys window policy 2>/dev/null | grep -iE 'isKeyguardShowing|showing=' | head -n 4
echo '___PH_MS___'
cat /proc/uptime 2>/dev/null
echo '___SF_MS___'
dumpsys media_session 2>/dev/null | grep -E 'package=|state=PlaybackState|metadata:|description=' | head -n 70
echo '___PH_DNF___'
$nfBlock
"@
}

# اسکرین‌شات فوری از صفحه دسکتاپ/گوشی: ذخیره PNG در Downloads\SyncFrameSync + کپی مستقیم در کلیپ‌بورد ویندوز
function Invoke-QuickPhoneScreenshot {
    if ([string]::IsNullOrWhiteSpace($script:Target)) { return }
    try {
        if (-not (Test-Path $script:SyncDir)) { New-Item -ItemType Directory -Path $script:SyncDir -Force | Out-Null }
        $did = Get-VirtualDisplayId
        $bytes = $null
        if ($did -gt 0) { $bytes = Invoke-AdbBytes "-s $($script:Target) exec-out `"screencap -p -d $did 2>/dev/null`"" 4000 }
        if (-not $bytes -or $bytes.Length -lt 512) { $bytes = Invoke-AdbBytes "-s $($script:Target) exec-out screencap -p" 4000 }
        if ($bytes -and $bytes.Length -gt 512) {
            $fname = "SyncFrame_Shot_" + (Get-Date -Format "yyyyMMdd_HHmmss") + ".png"
            $outP  = Join-Path $script:SyncDir $fname
            [IO.File]::WriteAllBytes($outP, $bytes)
            try {
                $ms = New-Object System.IO.MemoryStream(,$bytes)
                $bmp = New-Object System.Windows.Media.Imaging.BitmapImage
                $bmp.BeginInit(); $bmp.CacheOption = "OnLoad"; $bmp.StreamSource = $ms; $bmp.EndInit(); $bmp.Freeze()
                $ms.Dispose()
                [System.Windows.Clipboard]::SetImage($bmp)
            } catch {}
            $t1 = if ($script:Cfg.Lang -eq "FA") { "اسکرین‌شات ذخیره و کپی شد" } else { "Screenshot saved & copied" }
            if ($script:DeskCtx -and $script:DeskCtx.Bar -and $script:DeskCtx.Bar.IsVisible) {
                Show-DynBarNotification "Shot" $t1 $fname
            } else {
                try { $script:TrayIcon.ShowBalloonTip(2500, "SyncFrame", "$t1 ($fname)", [System.Windows.Forms.ToolTipIcon]::Info) } catch {}
            }
        }
    } catch { Write-PhoneHubException "QuickShot" $_ $false }
}

function Repair-PhoneWidgetsLayout {
    Invoke-AdbAsync "-s $($script:Target) shell `"wm size reset -d 0 2>/dev/null; wm density reset -d 0 2>/dev/null`""
    try { $script:TrayIcon.ShowBalloonTip(3500, "SyncFrame Desktop", $script:L.FixWidgetDone, [System.Windows.Forms.ToolTipIcon]::Info) } catch {}
}

# کنترل دقیق و قطعی خاموش/روشن نمایشگر فیزیکی گوشی (Display 0) بدون تداخل با --keep-active
function Set-MainDisplayPower([bool]$on) {
    if ([string]::IsNullOrWhiteSpace($script:Target)) { return }
    if ($on) {
        # در اندروید 16/17 دستور power-reset 0 حالت power-off را لغو و پنل را روشن می‌کند
        $r = Invoke-AdbRaw "-s $($script:Target) shell `"cmd display power-reset 0 2>/dev/null; cmd display power-on 0 2>/dev/null; input keyevent 224 2>/dev/null`"" 1800 $false
        if (-not $r.Success -and $r.Output -match 'Unknown|error|Exception|denied') {
            Write-PhoneHubLog "WARN" "DisplayPower" "power-on 0 warning: $($r.Output.Trim())"
        }
    } else {
        $r = Invoke-AdbRaw "-s $($script:Target) shell `"cmd display power-off 0 2>&1`"" 1800 $false
        if ($r.Output -match 'Unknown|error|Exception|denied') {
            Write-PhoneHubLog "WARN" "DisplayPower" "power-off 0 warning: $($r.Output.Trim())"
        }
    }
    $script:ScreenTurnedOff = (-not $on)
    if ($script:DeskCtx) {
        $script:DeskCtx.PhoneScrOff = (-not $on)
        try {
            $btn = $script:DeskCtx.Bar.FindName("BtnScrToggle")
            $btn.Content = if ($on) { [char]0xE708 } else { [char]0xE706 }
            $btn.ToolTip = if ($on) { $script:L.TipScreenOff } else { $script:L.TipScreenOn }
        } catch {}
    }
}

function Toggle-MainDisplayPower {
    $isOff = if ($script:DeskCtx) { [bool]$script:DeskCtx.PhoneScrOff } else { [bool]$script:ScreenTurnedOff }
    Set-MainDisplayPower $isOff
}

# محاسبه دقیق ابعاد پنجره با واحد منطقی WPF (سازگار کامل با اسکیل 125%/150% ویندوز)
function Get-FittedDesktopWindowBounds([string]$profile) {
    $d  = Get-DesktopDimensions
    $wa = [System.Windows.SystemParameters]::WorkArea
    $titleH = if ($script:Cfg.Borderless) { 6 } else { 38 }
    $maxW = [Math]::Max(640, [Math]::Floor($wa.Width  * 0.90))
    $maxH = [Math]::Max(360, [Math]::Floor(($wa.Height - $titleH) * 0.92))
    $aspect = [double]$d.W / [double][Math]::Max(1, $d.H)

    $w = [double][Math]::Min($d.W, $maxW)
    $h = [Math]::Floor($w / $aspect)
    if ($h -gt $maxH) { $h = $maxH; $w = [Math]::Floor($h * $aspect) }
    $x = [int]($wa.Left + (($wa.Width - $w) / 2))
    $y = [int]($wa.Top  + [Math]::Max(4, (($wa.Height - ($h + $titleH)) / 2)))
    return @{ W = [int]$w; H = [int]$h; X = $x; Y = $y; Aspect = $aspect }
}

function Fit-DesktopWindowIfOverflow([IntPtr]$hwnd) {
    if ($hwnd -eq [IntPtr]::Zero -or -not [SyncFrameNative]::IsWindow($hwnd)) { return }
    $d = Get-DesktopDimensions
    $ar = [double]$d.W / [double][Math]::Max(1, $d.H)
    [void][SyncFrameFastDrag]::ClampWindowToWorkArea($hwnd, $ar, [bool]$script:Cfg.Borderless)
}

function Start-DesktopScrcpy([string]$profile, [bool]$isResSwitch = $false) {
    if ($script:DeskSwitching) { return }
    $script:DeskSwitching = $true
    try {
        Stop-ScrcpySafe
        if ($isResSwitch -and -not [string]::IsNullOrWhiteSpace($script:Target)) {
            # انتظار ایمن برای بسته شدن کامل نمایشگر مجازی قبلی پیش از ساخت نمایشگر جدید (جلوگیری از ریست والپیپر گوشی و حذف نوار پایین DeX در Android 17)
            Invoke-AdbRaw "-s $($script:Target) shell `"pkill -INT -f com.genymobile.scrcpy.Server 2>/dev/null || true`"" 1200 $false | Out-Null
            Start-Sleep -Milliseconds 680
        }
        if ($script:DeskCtx) {
            $script:DeskCtx.VirtDispId = -1
            $script:DeskCtx.FitGuardUntil = [DateTime]::Now.AddSeconds(6)
        }
    $sc = Detect-ScrcpyCapabilities
    $q  = Resolve-StreamQuality "Desktop"
    $devName   = if ($script:DeviceCaps -and $script:DeviceCaps.Detected) { $script:DeviceCaps.Model } else { "SyncFrame" }
    $awakeFlag = if ($sc.HasKeepActive) { "--keep-active" } else { "--stay-awake" }
    $extra51   = ""
    if ($script:Cfg.DeskFlex     -and $sc.HasFlexDisplay) { $extra51 += " --flex-display" }
    if ($script:Cfg.DeskKeepApps -and $sc.HasNoVdDestroy) { $extra51 += " --no-vd-destroy-content" }
    if ($sc.HasVdName)                                    { $extra51 += " --vd-name=SyncFrame" }

    # روی مانیتورهای 1080p، محدود کردن استریم 2K به عرض مانیتور از بیرون‌زدگی SDL و مصرف اضافی پهنای باند جلوگیری می‌کند
    $d = Get-DesktopDimensions
    $physW = [SyncFrameFastDrag]::GetSystemMetrics(0)
    $maxSizeArg = ""
    if ($d.W -gt $physW -and $physW -ge 1280) { $maxSizeArg = " --max-size=$physW" }

    $wb = Get-FittedDesktopWindowBounds $profile
    $winBoundsArg = "--window-width=$($wb.W) --window-height=$($wb.H) --window-x=$($wb.X) --window-y=$($wb.Y)"
    $commonTail = "$awakeFlag$maxSizeArg $winBoundsArg --window-title=""$devName Desktop"""
    if ($script:Cfg.Borderless) { $commonTail += " --window-borderless" }
    $uhidArg = if ($script:DeviceCaps -and $script:DeviceCaps.HasUhid) { " --keyboard=uhid" } else { "" }

    $isHyper = ($script:DeviceCaps -and $script:DeviceCaps.IsHyperOS)
    if ($isHyper -and -not $script:DeviceCaps.AdbInputOk) {
        $hMsg = if ($script:Cfg.Lang -eq "FA") { "رابط HyperOS/MIUI: اگر صفحه دسکتاپ سیاه بود یا لمس کار نکرد، گزینه «USB debugging (Security settings)» را روشن کنید." } else { "HyperOS/MIUI detected: Enable 'USB debugging (Security settings)' in Developer Options for Virtual Display & input." }
        try { $script:TrayIcon.ShowBalloonTip(6000, "SyncFrame Desktop", $hMsg, [System.Windows.Forms.ToolTipIcon]::Warning) } catch {}
    }

    # On HyperOS, default to H.264 on fallback and provide a universal 720p/160dpi MediaTek/HyperOS rescue stage!
    $pArg  = "--tcpip=$($script:Target) --new-display=$profile$extra51 $($q.Args) $commonTail$uhidArg"
    $fArg  = "--tcpip=$($script:Target) --new-display=$profile $($q.FallbackArgs) --video-codec=h264 $commonTail"
    $fArg2 = "--tcpip=$($script:Target) --new-display=1280x720/160 --video-bit-rate=4M --max-fps=60 --video-codec=h264 $commonTail"
    Write-PhoneHubLog "INFO" "Desktop" "Launch scrcpy ($($sc.Version)): Profile=$profile | Win=$($wb.W)x$($wb.H) | PhysW=$physW | HyperOS=$isHyper | H265=$($script:Cfg.UseH265)"
    if ($script:DeskCtx) { $script:DeskCtx.DeskLaunchAt = [DateTime]::Now; $script:DeskCtx.NoWinEscalated = $false }
    Start-ScrcpyTracked $pArg $fArg "Desktop" 380 $false $true $fArg2 | Out-Null

    $postT = New-Object System.Windows.Threading.DispatcherTimer
    $postT.Interval = [TimeSpan]::FromMilliseconds(950)
    $postT.Add_Tick({
        param($s,$e)
        $s.Stop()
        try {
            Apply-DesktopTabletProfile
            if ($script:DeskCtx -and $script:DeskCtx.ScHwnd -ne [IntPtr]::Zero) { Fit-DesktopWindowIfOverflow $script:DeskCtx.ScHwnd }
            if ($script:Cfg.ScreenOff) { Set-MainDisplayPower $false }
        } catch {}
    })
    $postT.Start()
    } finally {
        $script:DeskSwitching = $false
    }
}

function Recover-DesktopDisplay([bool]$hardRestart = $false) {
    if ($hardRestart) {
        $script:DeskCtx.ScHwnd = [IntPtr]::Zero
        Start-DesktopScrcpy $script:Cfg.DeskProfile
        return
    }
    if ($script:DeskCtx -and $script:DeskCtx.ScHwnd -ne [IntPtr]::Zero) {
        [SyncFrameNative]::SendAltKey($script:DeskCtx.ScHwnd, 0x52, $true)
    }
    $did = Get-VirtualDisplayId $true
    if ($did -gt 0) {
        Invoke-AdbAsync "-s $($script:Target) shell am start -a android.intent.action.MAIN -c android.intent.category.HOME --display $did"
    } else {
        $script:DeskCtx.ScHwnd = [IntPtr]::Zero
        Start-DesktopScrcpy $script:Cfg.DeskProfile
    }
}
#--- [/SUB-09.1] ---

#--- [SUB-09.2: WINDOWS-ONLY DESKTOP BACKDROP & AMBIENT AURA STUDIO (ZERO PHONE TOUCH)] ---
function script:Load-BackdropImage([string]$path) {
    if ([string]::IsNullOrWhiteSpace($path) -or -not (Test-Path $path)) { return $null }
    try {
        $bmp = New-Object System.Windows.Media.Imaging.BitmapImage
        $bmp.BeginInit()
        $bmp.CacheOption = "OnLoad"
        $bmp.DecodePixelWidth = 1280
        $bmp.UriSource = New-Object System.Uri($path, [System.UriKind]::Absolute)
        $bmp.EndInit()
        $bmp.Freeze()
        return $bmp
    } catch { return $null }
}

function script:Ensure-DeskAuraFrame {
    if ($null -eq $script:DeskCtx -or $null -ne $script:DeskAuraWinRef) { return }
    [xml]$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="SyncFrame Aura" Width="400" Height="300" WindowStyle="None" AllowsTransparency="True"
        Background="Transparent" ShowInTaskbar="False" Topmost="False" IsHitTestVisible="False" ShowActivated="False">
<Grid Margin="10">
    <Border x:Name="AuraOuter" CornerRadius="22" BorderThickness="2" Opacity="0.90" ClipToBounds="True">
        <Border.Effect><DropShadowEffect x:Name="AuraGlow" BlurRadius="26" ShadowDepth="0" Opacity="0.72" Color="#FF38BDF8"/></Border.Effect>
        <Image x:Name="AuraImg" Stretch="UniformToFill" Opacity="0.88" Visibility="Collapsed">
            <Image.Effect><BlurEffect Radius="10"/></Image.Effect>
        </Image>
    </Border>
</Grid>
</Window>
"@
    $aw = [Windows.Markup.XamlReader]::Load((New-Object System.Xml.XmlNodeReader $xaml))
    $aw.Left = -5000; $aw.Top = -5000; $aw.Show()
    $script:DeskAuraWinRef    = $aw
    $script:DeskCtx.AuraWin   = $aw
    $script:DeskCtx.AuraOuter = $aw.FindName("AuraOuter")
    $script:DeskCtx.AuraGlow  = $aw.FindName("AuraGlow")
    $script:DeskCtx.AuraImg   = $aw.FindName("AuraImg")
    Update-DeskAuraColors
}

function script:Update-DeskAuraColors {
    if ($null -eq $script:DeskCtx -or $null -eq $script:DeskCtx.AuraOuter) { return }
    try {
        $st = Get-DesktopBarStyle $script:Cfg.DeskBg $script:DeskCtx.Tokens
        $bc = [Windows.Media.BrushConverter]::new()
        $bg = New-Object System.Windows.Media.LinearGradientBrush; $bg.StartPoint = New-Object System.Windows.Point(0,0); $bg.EndPoint = New-Object System.Windows.Point(1,1)
        $bg.GradientStops.Add((New-Object System.Windows.Media.GradientStop($bc.ConvertFrom($st.Bg1).Color, 0.0)))
        $bg.GradientStops.Add((New-Object System.Windows.Media.GradientStop($bc.ConvertFrom($st.Bg2).Color, 1.0)))

        $br = New-Object System.Windows.Media.LinearGradientBrush; $br.StartPoint = New-Object System.Windows.Point(0,0); $br.EndPoint = New-Object System.Windows.Point(1,1)
        $br.GradientStops.Add((New-Object System.Windows.Media.GradientStop($bc.ConvertFrom($st.Aura1).Color, 0.0)))
        $br.GradientStops.Add((New-Object System.Windows.Media.GradientStop($bc.ConvertFrom($st.Aura2).Color, 0.55)))
        $br.GradientStops.Add((New-Object System.Windows.Media.GradientStop($bc.ConvertFrom($st.Aura3).Color, 1.0)))

        $script:DeskCtx.AuraOuter.Background  = $bg
        $script:DeskCtx.AuraOuter.BorderBrush = $br
        $script:DeskCtx.AuraGlow.Color        = $bc.ConvertFrom($st.Aura1).Color

        if ($script:DeskCtx.AuraImg) {
            $imgP = [string](Get-CfgProp "DeskBackdropImg" "")
            $bmp  = Load-BackdropImage $imgP
            if ($null -ne $bmp) {
                $script:DeskCtx.AuraImg.Source     = $bmp
                $script:DeskCtx.AuraImg.Visibility = "Visible"
            } else {
                $script:DeskCtx.AuraImg.Source     = $null
                $script:DeskCtx.AuraImg.Visibility = "Collapsed"
            }
        }
    } catch {}
}

function script:Sync-DeskAuraFrame {
    try {
        if ($null -eq $script:DeskCtx -or $null -eq $script:DeskAuraWinRef) { return }
        $aw = $script:DeskAuraWinRef; $on = [bool](Get-CfgProp "DeskAura" $true); $h = $script:DeskCtx.ScHwnd
        if (-not $on -or $script:DeskCtx.IsFull -or $script:DeskCtx.WasIconic -or $h -eq [IntPtr]::Zero -or -not [SyncFrameNative]::IsWindow($h) -or [SyncFrameNative]::IsIconic($h)) {
            if ($aw.Opacity -ne 0.0) { $aw.Opacity = 0.0; $script:DeskCtx.LastAuraSig = "" }
            if ($aw.Left -gt -2000)  { $aw.Left = -5000 }
            return
        }
        $rect = New-Object SyncFrameNative+RECT
        if (-not [SyncFrameNative]::GetWindowRect($h, [ref]$rect)) { return }
        $sig = "$($rect.Left),$($rect.Top),$($rect.Right),$($rect.Bottom)"
        if ($sig -eq $script:DeskCtx.LastAuraSig -and $aw.Opacity -eq 1.0) { return }
        $script:DeskCtx.LastAuraSig = $sig

        $pad = 16
        $x = $rect.Left - $pad; $y = $rect.Top - $pad
        $w = ($rect.Right - $rect.Left) + ($pad * 2); $ht = ($rect.Bottom - $rect.Top) + ($pad * 2)
        if ($aw.Opacity -ne 1.0) { $aw.Opacity = 1.0 }
        $ah = Get-WinHwnd $aw
        if ($ah -ne [IntPtr]::Zero) { [SyncFrameFastDrag]::PlaceBehindFast($ah, $h, $x, $y, $w, $ht) }
    } catch {}
}

function script:Toggle-DeskWallStudio {
    if ($null -eq $script:DeskCtx) { return }
    if ($script:DeskWallWinRef -ne $null -and $script:DeskWallWinRef.IsVisible) { $script:DeskWallWinRef.Hide(); return }
    Hide-AllDeskPopups

    if ($null -eq $script:DeskWallWinRef) {
        $T = $script:DeskCtx.Tokens; $fa = ($script:Cfg.Lang -eq "FA")
        $icoW   = Get-PhoneHubIconXaml "Wallpaper" 15 $T.Primary 1.9
        $icoCl  = Get-PhoneHubIconXaml "Close"     11 $T.OnErrCont 2.0
        $icoFld = Get-PhoneHubIconXaml "Folder"    13 $T.OnPrimary 1.9

        [xml]$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="Desktop Studio" Width="382" SizeToContent="Height" WindowStyle="None"
        AllowsTransparency="True" Background="Transparent" Topmost="True" ShowInTaskbar="False" FontFamily="Segoe UI, Tahoma">
<Border CornerRadius="$($T.CardRadius)" BorderThickness="1.2" Padding="15">
<Border.Background><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBg)" Offset="0"/><GradientStop Color="$($T.WinBg2)" Offset="1"/></LinearGradientBrush></Border.Background>
<Border.BorderBrush><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBorder)" Offset="0"/><GradientStop Color="$($T.WinBorder2)" Offset="1"/></LinearGradientBrush></Border.BorderBrush>
<Border.Effect><DropShadowEffect BlurRadius="26" ShadowDepth="6" Opacity="0.58" Color="Black"/></Border.Effect>
<Border.Resources>
<Style x:Key="WallCard" TargetType="Button"><Setter Property="Height" Value="50"/><Setter Property="BorderThickness" Value="1.2"/><Setter Property="BorderBrush" Value="#55FFFFFF"/><Setter Property="Cursor" Value="Hand"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border x:Name="bd" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="13" Padding="8,6"><Grid><Border x:Name="hov" Background="#20FFFFFF" CornerRadius="12" Margin="-8,-6" Opacity="0"/><ContentPresenter VerticalAlignment="Bottom" HorizontalAlignment="Left"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/><Setter TargetName="bd" Property="BorderBrush" Value="White"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key="ActBtn" TargetType="Button"><Setter Property="Height" Value="35"/><Setter Property="BorderThickness" Value="0"/><Setter Property="FontSize" Value="10.5"/><Setter Property="FontWeight" Value="SemiBold"/><Setter Property="Cursor" Value="Hand"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" CornerRadius="12" Padding="10,0"><Grid><Border x:Name="hov" Background="#22FFFFFF" CornerRadius="12" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key="SwOpt" TargetType="CheckBox"><Setter Property="Foreground" Value="$($T.OnSurface)"/><Setter Property="FontSize" Value="10.8"/><Setter Property="Cursor" Value="Hand"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="CheckBox"><Border Background="Transparent" CornerRadius="10" Padding="4,4"><DockPanel LastChildFill="True"><Border x:Name="trk" DockPanel.Dock="Right" Width="34" Height="18" CornerRadius="9" Background="$($T.SurfaceHigh)" VerticalAlignment="Center" Margin="8,0,0,0"><Ellipse x:Name="knb" Width="12" Height="12" Fill="$($T.OnSurfaceVar)" HorizontalAlignment="Left" VerticalAlignment="Center" Margin="2.5,0"/></Border><ContentPresenter VerticalAlignment="Center" HorizontalAlignment="Left"/></DockPanel></Border><ControlTemplate.Triggers><Trigger Property="IsChecked" Value="True"><Setter TargetName="trk" Property="Background" Value="$($T.Primary)"/><Setter TargetName="knb" Property="HorizontalAlignment" Value="Right"/><Setter TargetName="knb" Property="Fill" Value="$($T.OnPrimary)"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
</Border.Resources>
<StackPanel x:Name="WallRoot">
<Grid Margin="0,0,0,10" Cursor="SizeAll"><StackPanel Orientation="Horizontal" VerticalAlignment="Center"><Grid Margin="0,0,7,0" VerticalAlignment="Center">$icoW</Grid><TextBlock x:Name="LblWsTitle" Foreground="$($T.OnSurface)" FontSize="13.5" FontWeight="Bold" VerticalAlignment="Center"/></StackPanel><Button x:Name="BtnWsClose" HorizontalAlignment="Right" Width="26" Height="26" Background="$($T.ErrCont)" Style="{StaticResource ActBtn}" Padding="0">$icoCl</Button></Grid>
<TextBlock x:Name="LblWsSub" Foreground="$($T.OnSurfaceVar)" FontSize="9.8" Opacity="0.86" Margin="2,0,2,9" TextWrapping="Wrap"/>
<Grid Margin="0,0,0,10"><Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="7"/><ColumnDefinition Width="*"/><ColumnDefinition Width="7"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions><Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="7"/><RowDefinition Height="Auto"/></Grid.RowDefinitions>
<Button x:Name="WsAurora" Grid.Row="0" Grid.Column="0" Style="{StaticResource WallCard}"><Button.Background><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="#FF072638" Offset="0"/><GradientStop Color="#FF06B6D4" Offset="0.55"/><GradientStop Color="#FF10B981" Offset="1"/></LinearGradientBrush></Button.Background><TextBlock Text="Aurora" Foreground="White" FontSize="10.5" FontWeight="Bold"/></Button>
<Button x:Name="WsNebula" Grid.Row="0" Grid.Column="2" Style="{StaticResource WallCard}"><Button.Background><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="#FF160B28" Offset="0"/><GradientStop Color="#FF9333EA" Offset="0.55"/><GradientStop Color="#FFEC4899" Offset="1"/></LinearGradientBrush></Button.Background><TextBlock Text="Nebula" Foreground="White" FontSize="10.5" FontWeight="Bold"/></Button>
<Button x:Name="WsPrism"  Grid.Row="0" Grid.Column="4" Style="{StaticResource WallCard}"><Button.Background><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="#FF0D1B3E" Offset="0"/><GradientStop Color="#FF38BDF8" Offset="0.5"/><GradientStop Color="#FFA78BFA" Offset="1"/></LinearGradientBrush></Button.Background><TextBlock Text="Prism" Foreground="White" FontSize="10.5" FontWeight="Bold"/></Button>
<Button x:Name="WsSunset" Grid.Row="2" Grid.Column="0" Style="{StaticResource WallCard}"><Button.Background><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="#FF240F12" Offset="0"/><GradientStop Color="#FFF59E0B" Offset="0.52"/><GradientStop Color="#FFF43F5E" Offset="1"/></LinearGradientBrush></Button.Background><TextBlock Text="Sunset" Foreground="White" FontSize="10.5" FontWeight="Bold"/></Button>
<Button x:Name="WsTonal"  Grid.Row="2" Grid.Column="2" Style="{StaticResource WallCard}" Background="$($T.PrimaryCont)"><TextBlock Text="Tonal" Foreground="$($T.OnPrimaryCont)" FontSize="10.5" FontWeight="Bold"/></Button>
<Button x:Name="WsObsid"  Grid.Row="2" Grid.Column="4" Style="{StaticResource WallCard}"><Button.Background><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="#FF080B10" Offset="0"/><GradientStop Color="#FF1E293B" Offset="1"/></LinearGradientBrush></Button.Background><TextBlock Text="Obsidian" Foreground="#E2E8F0" FontSize="10.5" FontWeight="Bold"/></Button>
</Grid>
<Border Background="$($T.SurfaceCont)" CornerRadius="13" Padding="8,5" Margin="0,0,0,9"><CheckBox x:Name="ChkDeskAura" Style="{StaticResource SwOpt}"/></Border>
<Grid Margin="0,0,0,6"><Grid.ColumnDefinitions><ColumnDefinition Width="1.35*"/><ColumnDefinition Width="7"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
<Button x:Name="BtnPickBackdrop"  Grid.Column="0" Background="$($T.Primary)" Foreground="$($T.OnPrimary)" Style="{StaticResource ActBtn}"><StackPanel Orientation="Horizontal" VerticalAlignment="Center"><Grid Margin="0,0,7,0" VerticalAlignment="Center">$icoFld</Grid><TextBlock x:Name="TxtPickBackdrop" VerticalAlignment="Center"/></StackPanel></Button>
<Button x:Name="BtnClearBackdrop" Grid.Column="2" Background="$($T.SurfaceHigh)" Foreground="$($T.OnSurface)" Style="{StaticResource ActBtn}"/>
</Grid>
<TextBlock x:Name="TxtWsStatus" Foreground="$($T.Primary)" FontSize="10" TextWrapping="Wrap"/>
</StackPanel>
</Border></Window>
"@
        $ww = [Windows.Markup.XamlReader]::Load((New-Object System.Xml.XmlNodeReader $xaml))
        Apply-WindowGlass $ww
        $ww.Add_MouseLeftButtonDown({ Safe-DragWindow $script:DeskWallWinRef $_.OriginalSource })
        $ww.Add_Deactivated({ try { $script:DeskWallWinRef.Hide() } catch {} })

        $ww.FindName("WallRoot").FlowDirection = $script:L.Dir
        $ww.FindName("LblWsTitle").Text       = if ($fa) { "ظاهر و قاب دسکتاپ (فقط روی ویندوز)" } else { "Desktop Frame & Style (Windows-Only)" }
        $ww.FindName("LblWsSub").Text         = if ($fa) { "تغییرات فقط روی Dynamic Bar و قاب شیشه‌ای ویندوز اعمال می‌شوند و هیچ تماسی با والپیپر یا لاک‌اسکرین گوشی ندارند:" } else { "Changes style only the Windows Dynamic Bar & ambient frame — zero contact with your phone's wallpaper or lock screen:" }
        $ww.FindName("ChkDeskAura").Content   = if ($fa) { "هاله نوری و قاب شیشه‌ای پشت پنجره دسکتاپ" } else { "Ambient Glass Aura Frame behind Desktop window" }
        $ww.FindName("ChkDeskAura").IsChecked = [bool](Get-CfgProp "DeskAura" $true)
        $ww.FindName("TxtPickBackdrop").Text  = if ($fa) { "انتخاب عکس قاب (از wallpapers)..." } else { "Pick Frame Image..." }
        $ww.FindName("BtnClearBackdrop").Content = if ($fa) { "حذف عکس قاب" } else { "Clear Image" }

        $ww.FindName("BtnWsClose").Add_Click({ $script:DeskWallWinRef.Hide() })
        $ww.FindName("ChkDeskAura").Add_Click({ Set-CfgProp "DeskAura" ([bool]$script:DeskWallWinRef.FindName("ChkDeskAura").IsChecked); Sync-DeskAuraFrame })

        function script:Pick-DeskVisual([string]$p) {
            $script:Cfg.DeskBg = $p; Save-Config; Apply-DeskTaskbarPreset; Update-DeskAuraColors
            $script:DeskWallWinRef.FindName("TxtWsStatus").Text = if ($script:Cfg.Lang -eq "FA") { "✓ تم قاب و نوار به $p تغییر یافت (بدون تغییر روی گوشی)." } else { "✓ Windows bar & frame styled to $p." }
        }
        $ww.FindName("WsAurora").Add_Click({ Pick-DeskVisual "Aurora"   })
        $ww.FindName("WsNebula").Add_Click({ Pick-DeskVisual "Nebula"   })
        $ww.FindName("WsPrism").Add_Click({  Pick-DeskVisual "Prism"    })
        $ww.FindName("WsSunset").Add_Click({ Pick-DeskVisual "Sunset"   })
        $ww.FindName("WsTonal").Add_Click({  Pick-DeskVisual "Tonal"    })
        $ww.FindName("WsObsid").Add_Click({  Pick-DeskVisual "Obsidian" })

        $ww.FindName("BtnPickBackdrop").Add_Click({
            try {
                if (-not (Test-Path $script:WallpaperDir)) { New-Item -ItemType Directory -Path $script:WallpaperDir -Force | Out-Null }
                $dlg = New-Object Microsoft.Win32.OpenFileDialog
                $dlg.InitialDirectory = $script:WallpaperDir
                $dlg.Filter = "Images (*.png;*.jpg;*.jpeg;*.webp)|*.png;*.jpg;*.jpeg;*.webp"
                if ($dlg.ShowDialog() -eq $true) {
                    Set-CfgProp "DeskBackdropImg" $dlg.FileName
                    Set-CfgProp "DeskAura" $true
                    $script:DeskWallWinRef.FindName("ChkDeskAura").IsChecked = $true
                    Update-DeskAuraColors; Sync-DeskAuraFrame
                    $fn = [IO.Path]::GetFileName($dlg.FileName)
                    $script:DeskWallWinRef.FindName("TxtWsStatus").Text = if ($script:Cfg.Lang -eq "FA") { "✓ تصویر $fn روی قاب ویندوزی دسکتاپ اعمال شد (بدون تغییر روی گوشی)." } else { "✓ Applied $fn to Windows frame only." }
                }
            } catch { Write-PhoneHubException "BackdropPick" $_ $false }
        })
        $ww.FindName("BtnClearBackdrop").Add_Click({
            Set-CfgProp "DeskBackdropImg" ""
            Update-DeskAuraColors
            $script:DeskWallWinRef.FindName("TxtWsStatus").Text = if ($script:Cfg.Lang -eq "FA") { "✓ قاب به حالت گرادیان شیشه‌ای برگشت." } else { "✓ Restored glass gradient frame." }
        })
        $script:DeskWallWinRef  = $ww
        $script:DeskCtx.WallWin = $ww
    }

    $ww = $script:DeskWallWinRef
    $ww.Left = [Math]::Max(8, $script:DeskCtx.Bar.Left + 18)
    $ww.Top  = Get-DeskPopupTop 330
    $ww.Show(); $ww.Activate() | Out-Null
}
#--- [/SUB-09.2] ---

#--- [SUB-09.3: DESKTOP DYNAMIC BAR (MINI MUSIC PLAYER + SYNCED LYRICS PILL + QUICK SETTINGS)] ---
function script:Get-WinHwnd($win) {
    if ($null -eq $win) { return [IntPtr]::Zero }
    try { return (New-Object System.Windows.Interop.WindowInteropHelper($win)).Handle } catch { return [IntPtr]::Zero }
}

function script:Set-WinZOrder([IntPtr]$hwnd, [IntPtr]$insertAfter) {
    if ($hwnd -eq [IntPtr]::Zero) { return }
    [SyncFrameNative]::SetWindowPos($hwnd, $insertAfter, 0, 0, 0, 0, [SyncFrameNative]::SWP_NOMOVE -bor [SyncFrameNative]::SWP_NOSIZE -bor [SyncFrameNative]::SWP_NOACTIVATE) | Out-Null
}

function script:Apply-DeskTaskbarPreset {
    if ($null -eq $script:DeskCtx) { return }
    $st = Get-DesktopBarStyle $script:Cfg.DeskBg $script:DeskCtx.Tokens
    $bc = [Windows.Media.BrushConverter]::new()
    $bd = $script:DeskCtx.Bar.FindName("TaskbarBorder")
    $bd.Background  = New-Object System.Windows.Media.LinearGradientBrush($bc.ConvertFrom($st.Bg1).Color, $bc.ConvertFrom($st.Bg2).Color, 0)
    $bd.BorderBrush = $bc.ConvertFrom($st.Brd)
    if ($script:DeskCtx.LyricsWin) {
        try {
            $lbd = $script:DeskCtx.LyricsWin.FindName("LrcPillBorder")
            if ($lbd) {
                $lbd.Background  = New-Object System.Windows.Media.LinearGradientBrush($bc.ConvertFrom($st.Bg1).Color, $bc.ConvertFrom($st.Bg2).Color, 0)
                $lbd.BorderBrush = $bc.ConvertFrom($st.Brd)
            }
        } catch {}
    }
    Update-DeskAuraColors
}

function script:Get-DeskPopupTop([double]$popH) {
    $scrH = [System.Windows.SystemParameters]::PrimaryScreenHeight
    $bar  = $script:DeskCtx.Bar
    if ($bar.Top -lt ($scrH / 2)) { return [Math]::Min($scrH - $popH - 8, $bar.Top + $bar.Height + 6) }
    return [Math]::Max(8, $bar.Top - $popH - 6)
}

function script:Hide-AllDeskPopups {
    if ($null -eq $script:DeskCtx) { return }
    foreach ($pw in @($script:DeskCtx.QsWin, $script:DeskCtx.ResWin, $script:DeskWallWinRef)) {
        if ($pw) { try { $pw.Hide() } catch {} }
    }
}

# پنجره سبک و شناور متن همگام آهنگ (چسبیده زیر/بالای Dynamic Bar)
function script:Ensure-DeskLyricsPill {
    if ($null -eq $script:DeskCtx -or $null -ne $script:DeskCtx.LyricsWin) { return }
    $T = $script:DeskCtx.Tokens
    [xml]$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="SyncFrame Lyrics Pill" Width="440" SizeToContent="Height" WindowStyle="None" AllowsTransparency="True"
        Background="Transparent" ShowInTaskbar="False" Topmost="False" ShowActivated="False" FontFamily="Segoe UI, Tahoma">
<Border x:Name="LrcPillBorder" CornerRadius="15" BorderThickness="1" Padding="14,6" Background="$($T.WinBg)" BorderBrush="$($T.WinBorder)">
    <StackPanel>
        <TextBlock x:Name="TxtDynLrc1" Text="♪ ..." Foreground="$($T.Lyric1Color)" FontSize="11.5" FontWeight="SemiBold" HorizontalAlignment="Center" TextAlignment="Center" TextWrapping="Wrap"/>
        <TextBlock x:Name="TxtDynLrc2" Text="" Foreground="$($T.Lyric2Color)" FontSize="10.2" HorizontalAlignment="Center" TextAlignment="Center" TextWrapping="Wrap" Margin="0,2,0,0" Visibility="Collapsed"/>
    </StackPanel>
</Border></Window>
"@
    $lw = [Windows.Markup.XamlReader]::Load((New-Object System.Xml.XmlNodeReader $xaml))
    Apply-WindowGlass $lw
    $lw.Left = -5000; $lw.Top = -5000
    $lw.Show()
    $script:DeskCtx.LyricsWin   = $lw
    $script:DeskCtx.TxtDynLrc1  = $lw.FindName("TxtDynLrc1")
    $script:DeskCtx.TxtDynLrc2  = $lw.FindName("TxtDynLrc2")
    Apply-DeskTaskbarPreset
}

function script:Update-DynLyricsBtnVisual {
    if ($null -eq $script:DeskCtx) { return }
    $bc = [Windows.Media.BrushConverter]::new(); $T = $script:DeskCtx.Tokens
    $bl = $script:DeskCtx.Bar.FindName("BtnDynLyrics")
    if ($null -eq $bl) { return }
    if ($script:Cfg.DeskShowLyrics) {
        $bl.Background = $bc.ConvertFrom($T.PrimaryCont)
        $bl.Content    = New-PhoneHubIcon "Lyrics" 13 $T.OnPrimaryCont 1.9
    } else {
        $bl.Background = [Windows.Media.Brushes]::Transparent
        $bl.Content    = New-PhoneHubIcon "Lyrics" 13 $T.OnSurfaceVar 1.8
    }
}

function script:Apply-DynMediaState($ms) {
    if ($null -eq $script:DeskCtx -or $null -eq $ms) { return }
    $c = $script:DeskCtx
    $hasSong = (-not [string]::IsNullOrWhiteSpace($ms.Title))
    $c.MediaPosMs    = $ms.PositionMs
    $c.MediaPlaying  = $ms.IsPlaying
    $c.MediaLastSync = [DateTime]::Now
    $c.HasActiveSong = $hasSong

    if ($hasSong) {
        $c.TxtDynTitle.Text  = $ms.Title
        $c.TxtDynArtist.Text = if ($ms.Artist) { $ms.Artist } else { $script:L.Offline }
        $c.BtnDynPlay.Content = if ($ms.IsPlaying) { [char]0xE769 } else { [char]0xE768 }

        $songKey = "$($ms.Title)|$($ms.Artist)"
        if ($songKey -ne $c.LastSongKey) {
            $c.LastSongKey = $songKey
            $meta = Get-OfflineCoverAndLyrics $ms.Title $ms.Artist
            if ($meta.Cover) {
                $c.DynCoverImg.Source     = $meta.Cover
                $c.DynCoverIco.Visibility = "Collapsed"
            } else {
                $c.DynCoverImg.Source     = $null
                $c.DynCoverIco.Visibility = "Visible"
            }
            $c.MediaLyrics = $meta.Lyrics
            if ($c.TxtDynLrc1) {
                $c.TxtDynLrc1.Text = if ($c.MediaLyrics.Count -gt 0) { "♪ ..." } else { $script:L.NoLyrics }
                $c.TxtDynLrc2.Visibility = "Collapsed"
            }
        }
    } else {
        $c.MediaLyrics = @()
        $c.LastSongKey = ""
    }
    Sync-DynCapsuleView
}

function script:Sync-DynCapsuleView {
    if ($null -eq $script:DeskCtx) { return }
    $c = $script:DeskCtx
    $now = [DateTime]::Now
    if ($now -lt $c.VolHudUntil) {
        $c.DynIdlePanel.Visibility  = "Collapsed"
        $c.DynMusicPanel.Visibility = "Collapsed"
        $c.DynNotifPanel.Visibility = "Collapsed"
        $c.DynVolPanel.Visibility   = "Visible"
    } elseif ($now -lt $c.NotifMorphUntil) {
        $c.DynIdlePanel.Visibility  = "Collapsed"
        $c.DynMusicPanel.Visibility = "Collapsed"
        $c.DynVolPanel.Visibility   = "Collapsed"
        $c.DynNotifPanel.Visibility = "Visible"
    } elseif ($c.HasActiveSong) {
        $c.DynIdlePanel.Visibility  = "Collapsed"
        $c.DynVolPanel.Visibility   = "Collapsed"
        $c.DynNotifPanel.Visibility = "Collapsed"
        $c.DynMusicPanel.Visibility = "Visible"
    } else {
        $c.DynMusicPanel.Visibility = "Collapsed"
        $c.DynVolPanel.Visibility   = "Collapsed"
        $c.DynNotifPanel.Visibility = "Collapsed"
        $c.DynIdlePanel.Visibility  = "Visible"
    }
}

function Show-DynBarNotification([string]$appName, [string]$title, [string]$body) {
    if ($null -eq $script:DeskCtx) { return }
    try {
        $c = $script:DeskCtx
        $c.TxtDynNotifApp.Text   = if ($appName) { $appName } else { "Phone" }
        $c.TxtDynNotifTitle.Text = if ($title) { $title } else { $appName }
        $c.TxtDynNotifBody.Text  = if ($body) { $body } else { "" }
        $c.NotifMorphUntil       = [DateTime]::Now.AddSeconds(4.5)
        Sync-DynCapsuleView
    } catch {}
}

function script:Step-DynBarVolume([int]$delta) {
    if ($null -eq $script:DeskCtx) { return }
    $c = $script:DeskCtx
    $maxV = [Math]::Max(1, [int]$c.VolMax)
    $curV = [Math]::Max(0, [Math]::Min($maxV, ([int]$c.VolCur + $delta)))
    $c.VolCur = $curV
    $pct = [int][Math]::Round(($curV / $maxV) * 100)
    $c.PrgDynVol.Maximum    = $maxV
    $c.PrgDynVol.Value      = $curV
    $c.TxtDynVolPct.Text    = "$pct%"
    $c.VolHudUntil          = [DateTime]::Now.AddMilliseconds(1500)
    Sync-DynCapsuleView
    if ($c.VolSendTimer) { $c.VolSendTimer.Stop(); $c.VolSendTimer.Start() }
}



function script:Select-DesktopProfile([string]$spec) {
    if ([string]::IsNullOrWhiteSpace($spec) -or $null -eq $script:DeskCtx) { return }
    Hide-AllDeskPopups
    if ($script:Cfg.DeskProfile -eq $spec) { return }
    $script:Cfg.DeskProfile = $spec
    Save-Config
    if ($script:DeskCtx.TxtDynBadge) { $script:DeskCtx.TxtDynBadge.Text = Get-DeskShortBadge $spec }
    Update-DeskQsVisuals
    $script:DeskCtx.ScHwnd = [IntPtr]::Zero
    Start-DesktopScrcpy $spec $true
}

# منوی انتخاب مستقیم رزولوشن و DPI روی Dynamic Bar (بدون نیاز به چرخیدن بین پروفایل‌ها)
function script:Toggle-DeskResPicker {
    if ($null -eq $script:DeskCtx) { return }
    if ($script:DeskCtx.ResWin -ne $null -and $script:DeskCtx.ResWin.IsVisible) { $script:DeskCtx.ResWin.Hide(); return }
    Hide-AllDeskPopups

    if ($null -eq $script:DeskCtx.ResWin) {
        $T = $script:DeskCtx.Tokens; $fa = ($script:Cfg.Lang -eq "FA")
        [xml]$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="SyncFrame Resolution" Width="256" SizeToContent="Height" WindowStyle="None" AllowsTransparency="True"
        Background="Transparent" Topmost="True" ShowInTaskbar="False" FontFamily="Segoe UI, Tahoma">
<Border CornerRadius="18" BorderThickness="1.2" Padding="10">
    <Border.Background><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBg)" Offset="0"/><GradientStop Color="$($T.WinBg2)" Offset="1"/></LinearGradientBrush></Border.Background>
    <Border.BorderBrush><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBorder)" Offset="0"/><GradientStop Color="$($T.WinBorder2)" Offset="1"/></LinearGradientBrush></Border.BorderBrush>
    <Border.Effect><DropShadowEffect BlurRadius="22" ShadowDepth="5" Opacity="0.58" Color="Black"/></Border.Effect>
    <Border.Resources>
        <Style x:Key="ResOptBtn" TargetType="Button">
            <Setter Property="Height" Value="34"/><Setter Property="Margin" Value="0,2.5"/><Setter Property="HorizontalContentAlignment" Value="Left"/>
            <Setter Property="Background" Value="$($T.SurfaceHigh)"/><Setter Property="Foreground" Value="$($T.OnSurface)"/><Setter Property="BorderThickness" Value="0"/><Setter Property="FontSize" Value="10.4"/><Setter Property="FontWeight" Value="SemiBold"/><Setter Property="Cursor" Value="Hand"/>
            <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" CornerRadius="11" Padding="11,0"><Grid><Border x:Name="hov" Background="#24FFFFFF" CornerRadius="11" Opacity="0"/><ContentPresenter VerticalAlignment="Center" HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
        </Style>
    </Border.Resources>
    <StackPanel x:Name="ResPickRoot">
        <TextBlock x:Name="LblResPickTitle" Foreground="$($T.OnSurfaceVar)" FontSize="10" FontWeight="SemiBold" Margin="4,0,4,6"/>
        <StackPanel x:Name="ResPickItems"/>
    </StackPanel>
</Border></Window>
"@
        $rw = [Windows.Markup.XamlReader]::Load((New-Object System.Xml.XmlNodeReader $xaml))
        Apply-WindowGlass $rw
        $rw.FindName("ResPickRoot").FlowDirection = $script:L.Dir
        $rw.FindName("LblResPickTitle").Text = if ($fa) { "انتخاب مستقیم رزولوشن و DPI دسکتاپ:" } else { "Select Desktop Resolution & DPI:" }
        $rw.Add_Deactivated({ try { $script:DeskCtx.ResWin.Hide() } catch {} })
        $script:DeskCtx.ResWin = $rw
    }

    $rw = $script:DeskCtx.ResWin
    $sp = $rw.FindName("ResPickItems")
    $sp.Children.Clear()
    $bc = [Windows.Media.BrushConverter]::new(); $tk = $script:DeskCtx.Tokens
    $optStyle = $rw.Content.Resources["ResOptBtn"]
    foreach ($pr in $script:DeskScaleProfiles) {
        $b = New-Object System.Windows.Controls.Button
        $isAct = ($script:Cfg.DeskProfile -eq $pr.Spec)
        $lbl   = Get-DeskScaleLabel $pr.Spec
        $b.Content = if ($isAct) { "✓  $lbl" } else { $lbl }
        $b.Tag     = $pr.Spec
        $b.Style   = $optStyle
        if ($isAct) { $b.Background = $bc.ConvertFrom($tk.PrimaryCont); $b.Foreground = $bc.ConvertFrom($tk.OnPrimaryCont) }
        else        { $b.Background = $bc.ConvertFrom($tk.SurfaceHigh); $b.Foreground = $bc.ConvertFrom($tk.OnSurface) }
        $b.Add_Click({ param($s,$e) Select-DesktopProfile ([string]$s.Tag) })
        [void]$sp.Children.Add($b)
    }

    $bar = $script:DeskCtx.Bar
    $rw.Left = [Math]::Max(8, $bar.Left + (($bar.Width - $rw.Width) / 2))
    $rw.Top  = Get-DeskPopupTop 195
    $rw.Show(); $rw.Activate() | Out-Null
}

function script:Update-DeskQsVisuals {
    if ($null -eq $script:DeskCtx -or $null -eq $script:DeskCtx.QsWin) { return }
    $qw = $script:DeskCtx.QsWin; $tk = $script:DeskCtx.Tokens; $st = $script:DeskCtx.Status
    $sc = Detect-ScrcpyCapabilities; $bc = [Windows.Media.BrushConverter]::new()
    $onBg = $bc.ConvertFrom($tk.PrimaryCont); $onFg = $bc.ConvertFrom($tk.OnPrimaryCont)
    $offBg = $bc.ConvertFrom($tk.SurfaceHigh); $offFg = $bc.ConvertFrom($tk.OnSurface)

    $paint = { param($btn,$on) if ($btn) { if ($on) { $btn.Background = $onBg; $btn.Foreground = $onFg } else { $btn.Background = $offBg; $btn.Foreground = $offFg } } }
    & $paint ($qw.FindName("QsWifi")) $st.Wifi
    & $paint ($qw.FindName("QsBt"))   $st.Bt
    & $paint ($qw.FindName("QsDnd"))  $st.Dnd


    $row51 = $qw.FindName("QsRow51")
    if ($sc.HasFlexDisplay -or $sc.HasNoVdDestroy) {
        $row51.Visibility = "Visible"
        $fx = $qw.FindName("QsFlexDisp"); $ka = $qw.FindName("QsKeepApps")
        $fx.Visibility = if ($sc.HasFlexDisplay) { "Visible" } else { "Collapsed" }
        $ka.Visibility = if ($sc.HasNoVdDestroy) { "Visible" } else { "Collapsed" }
        & $paint $fx $script:Cfg.DeskFlex
        & $paint $ka $script:Cfg.DeskKeepApps
    } else { $row51.Visibility = "Collapsed" }

    $bp = $qw.FindName("QsBarPos")
    $bp.Content = if ($script:Cfg.DeskBarPos -eq "Top") { $script:L.QsBarPosTop } else { $script:L.QsBarPosBot }
    $bp.Background = $onBg; $bp.Foreground = $onFg
    foreach ($pair in @(@("QsRes120","1920x1080/120"),@("QsRes160","1920x1080/160"),@("QsRes2K","2560x1440/160"),@("QsRes200","1920x1080/200"))) {
        $rb = $qw.FindName($pair[0])
        if ($rb) { & $paint $rb ($script:Cfg.DeskProfile -eq $pair[1]) }
    }
    $qw.FindName("SldBright").Value  = $st.Bright
    $v = Get-PhoneVolume; $mx = [Math]::Max(1, $v.Max)
    $qw.FindName("SldDeskVol").Maximum = $mx; $qw.FindName("SldDeskVol").Value = [Math]::Min($v.Current, $mx)
}

function script:Toggle-DeskQuickSettings {
    if ($script:DeskCtx.QsWin -ne $null -and $script:DeskCtx.QsWin.IsVisible) { $script:DeskCtx.QsWin.Hide(); return }
    Hide-AllDeskPopups

    if ($null -eq $script:DeskCtx.QsWin) {
        $T = $script:DeskCtx.Tokens; $fa = ($script:Cfg.Lang -eq "FA")
        [xml]$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Width="358" SizeToContent="Height" WindowStyle="None" AllowsTransparency="True" Background="Transparent" Topmost="True" ShowInTaskbar="False" FontFamily="Segoe UI, Tahoma">
<Border CornerRadius="$($T.CardRadius)" BorderThickness="1.2" Padding="14">
    <Border.Background><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBg)" Offset="0"/><GradientStop Color="$($T.WinBg2)" Offset="1"/></LinearGradientBrush></Border.Background>
    <Border.BorderBrush><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBorder)" Offset="0"/><GradientStop Color="$($T.WinBorder2)" Offset="1"/></LinearGradientBrush></Border.BorderBrush>
    <Border.Effect><DropShadowEffect BlurRadius="26" ShadowDepth="6" Opacity="0.6" Color="Black"/></Border.Effect>
    <Border.Resources>
        <Style x:Key="TileBtn" TargetType="Button">
            <Setter Property="Height" Value="44"/><Setter Property="Background" Value="$($T.SurfaceHigh)"/><Setter Property="Foreground" Value="$($T.OnSurface)"/><Setter Property="BorderThickness" Value="0.8"/><Setter Property="BorderBrush" Value="$($T.WinBorder)"/><Setter Property="Cursor" Value="Hand"/>
            <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="13"><Grid><Border x:Name="hov" Background="#22FFFFFF" CornerRadius="13" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
        </Style>
        <Style x:Key="BgChip" TargetType="Button">
            <Setter Property="Height" Value="24"/><Setter Property="Padding" Value="8,0"/><Setter Property="Margin" Value="0,0,4,0"/><Setter Property="Background" Value="$($T.SurfaceHigh)"/><Setter Property="Foreground" Value="$($T.OnSurface)"/><Setter Property="BorderThickness" Value="0"/><Setter Property="FontSize" Value="9.5"/><Setter Property="Cursor" Value="Hand"/>
            <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" CornerRadius="12" Padding="{TemplateBinding Padding}"><Grid><Border x:Name="hov" Background="#22FFFFFF" CornerRadius="12" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
        </Style>
    </Border.Resources>
    <StackPanel>
        <Grid Margin="0,0,0,6"><Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="6"/><ColumnDefinition Width="*"/><ColumnDefinition Width="6"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
            <Button x:Name="QsWifi" Grid.Column="0" Style="{StaticResource TileBtn}"><StackPanel HorizontalAlignment="Center"><TextBlock Text="&#xE701;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" FontSize="14.5" HorizontalAlignment="Center"/><TextBlock x:Name="LblQsWifi" FontSize="9.5" Margin="0,2,0,0" HorizontalAlignment="Center"/></StackPanel></Button>
            <Button x:Name="QsBt"   Grid.Column="2" Style="{StaticResource TileBtn}"><StackPanel HorizontalAlignment="Center"><TextBlock Text="&#xE702;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" FontSize="14.5" HorizontalAlignment="Center"/><TextBlock x:Name="LblQsBt" FontSize="9.5" Margin="0,2,0,0" HorizontalAlignment="Center"/></StackPanel></Button>
            <Button x:Name="QsDnd"  Grid.Column="4" Style="{StaticResource TileBtn}"><StackPanel HorizontalAlignment="Center"><TextBlock Text="&#xE708;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" FontSize="14.5" HorizontalAlignment="Center"/><TextBlock x:Name="LblQsDnd" FontSize="9.5" Margin="0,2,0,0" HorizontalAlignment="Center"/></StackPanel></Button>
        </Grid>
        <Button x:Name="QsBarPos"  Height="30" Style="{StaticResource TileBtn}" FontSize="10" FontWeight="SemiBold" Margin="0,0,0,6"/>
        <Grid x:Name="QsRow51" Margin="0,0,0,6"><Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="6"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
            <Button x:Name="QsFlexDisp" Grid.Column="0" Height="30" Style="{StaticResource TileBtn}" FontSize="9.8"/>
            <Button x:Name="QsKeepApps" Grid.Column="2" Height="30" Style="{StaticResource TileBtn}" FontSize="9.8"/>
        </Grid>
        <Border Background="$($T.SurfaceCont)" CornerRadius="13" Padding="6,5" Margin="0,0,0,6">
            <StackPanel>
                <TextBlock x:Name="LblQsResHdr" Foreground="$($T.OnSurfaceVar)" FontSize="9.4" FontWeight="SemiBold" Margin="2,0,2,4"/>
                <Grid>
                    <Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="5"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
                    <Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="5"/><RowDefinition Height="Auto"/></Grid.RowDefinitions>
                    <Button x:Name="QsRes120" Grid.Row="0" Grid.Column="0" Height="27" Style="{StaticResource TileBtn}" FontSize="9.3" Content="1080p • 120 DPI"/>
                    <Button x:Name="QsRes160" Grid.Row="0" Grid.Column="2" Height="27" Style="{StaticResource TileBtn}" FontSize="9.3" Content="1080p • 160 DPI"/>
                    <Button x:Name="QsRes2K"  Grid.Row="2" Grid.Column="0" Height="27" Style="{StaticResource TileBtn}" FontSize="9.3" Content="2K • 1440p"/>
                    <Button x:Name="QsRes200" Grid.Row="2" Grid.Column="2" Height="27" Style="{StaticResource TileBtn}" FontSize="9.3" Content="1080p • 200 DPI"/>
                </Grid>
            </StackPanel>
        </Border>
        <Grid Margin="0,0,0,6"><Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="6"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
            <Button x:Name="QsRecover"   Grid.Column="0" Height="29" Style="{StaticResource TileBtn}" FontSize="9.6"/>
            <Button x:Name="QsFixWidget" Grid.Column="2" Height="29" Style="{StaticResource TileBtn}" FontSize="9.6"/>
        </Grid>
        <Grid Margin="0,0,0,6"><Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="6"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
            <Button x:Name="QsKbdCfg"     Grid.Column="0" Height="28" Style="{StaticResource TileBtn}" FontSize="9.6"/>
            <Button x:Name="QsPhonePanel" Grid.Column="2" Height="28" Style="{StaticResource TileBtn}" FontSize="9.6"/>
        </Grid>
        <Border Background="$($T.SurfaceCont)" CornerRadius="14" Padding="10,8" Margin="0,0,0,8">
            <StackPanel>
                <Grid Margin="0,0,0,6"><Grid.ColumnDefinitions><ColumnDefinition Width="24"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
                    <TextBlock Grid.Column="0" Text="&#xE706;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" Foreground="$($T.Primary)" FontSize="13" VerticalAlignment="Center"/>
                    <Slider x:Name="SldBright" Grid.Column="1" Minimum="5" Maximum="255" IsMoveToPointEnabled="True" VerticalAlignment="Center" Cursor="Hand"/>
                </Grid>
                <Grid><Grid.ColumnDefinitions><ColumnDefinition Width="24"/><ColumnDefinition Width="*"/><ColumnDefinition Width="26"/></Grid.ColumnDefinitions>
                    <TextBlock Grid.Column="0" Text="&#xE767;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" Foreground="$($T.Primary)" FontSize="13" VerticalAlignment="Center"/>
                    <Slider x:Name="SldDeskVol" Grid.Column="1" Minimum="0" Maximum="15" IsSnapToTickEnabled="True" TickFrequency="1" IsMoveToPointEnabled="True" VerticalAlignment="Center" Cursor="Hand"/>
                    <Button x:Name="BtnQsOut" Grid.Column="2" Content="&#xE7F6;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" Height="22" Background="Transparent" Foreground="$($T.OnSurface)" BorderThickness="0" Cursor="Hand"/>
                </Grid>
            </StackPanel>
        </Border>
        <TextBlock x:Name="LblDeskBg" Foreground="$($T.OnSurfaceVar)" FontSize="10" Margin="2,0,2,5"/>
        <WrapPanel>
            <Button x:Name="BgAuto"     Content="Auto"     Style="{StaticResource BgChip}"/>
            <Button x:Name="BgAurora"   Content="Aurora"   Style="{StaticResource BgChip}" Background="#AA0E7490" Foreground="White"/>
            <Button x:Name="BgNebula"   Content="Nebula"   Style="{StaticResource BgChip}" Background="#AA7E22CE" Foreground="White"/>
            <Button x:Name="BgPrism"    Content="Prism"    Style="{StaticResource BgChip}" Background="#AA2563EB" Foreground="White"/>
            <Button x:Name="BgSunset"   Content="Sunset"   Style="{StaticResource BgChip}" Background="#AAC2410C" Foreground="White"/>
            <Button x:Name="BgObsidian" Content="Obsidian" Style="{StaticResource BgChip}" Background="#DD181B24" Foreground="White"/>
            <Button x:Name="BgTonal"    Content="Tonal"    Style="{StaticResource BgChip}" Background="$($T.PrimaryCont)" Foreground="$($T.OnPrimaryCont)"/>
        </WrapPanel>
    </StackPanel>
</Border></Window>
"@
        $qw = [Windows.Markup.XamlReader]::Load((New-Object System.Xml.XmlNodeReader $xaml))
        Apply-WindowGlass $qw
        $qw.FindName("LblQsWifi").Text       = $script:L.QsWifi; $qw.FindName("LblQsBt").Text = $script:L.QsBt; $qw.FindName("LblQsDnd").Text = $script:L.QsDnd
        $qw.FindName("QsFlexDisp").Content   = $script:L.QsFlexDisp; $qw.FindName("QsKeepApps").Content = $script:L.QsKeepApps
        $qw.FindName("LblQsResHdr").Text     = if ($fa) { "رزولوشن و مقیاس دسکتاپ (انتخاب مستقیم):" } else { "Desktop Resolution & Scale (Direct Pick):" }
        $qw.FindName("LblQsResHdr").FlowDirection = $script:L.Dir
        $qw.FindName("QsRecover").Content    = if ($fa) { "بازیابی دسکتاپ" } else { "Recover Desktop" }
        $qw.FindName("QsFixWidget").Content  = $script:L.QsFixWidget
        $qw.FindName("QsKbdCfg").Content     = $script:L.QsKbdCfg
        $qw.FindName("QsPhonePanel").Content = $script:L.QsPanel
        $qw.FindName("LblDeskBg").Text       = $script:L.DeskBgTitle; $qw.FindName("LblDeskBg").FlowDirection = $script:L.Dir
        $qw.Add_Deactivated({ try { $script:DeskCtx.QsWin.Hide() } catch {} })

        $qw.FindName("QsBarPos").Add_Click({ $script:Cfg.DeskBarPos = if ($script:Cfg.DeskBarPos -eq "Top") { "Bottom" } else { "Top" }; Save-Config; Update-DeskQsVisuals; $script:DeskCtx.QsWin.Hide() })
        $qw.FindName("QsFlexDisp").Add_Click({ $script:Cfg.DeskFlex = -not $script:Cfg.DeskFlex; Save-Config; Update-DeskQsVisuals; $script:DeskCtx.QsWin.Hide(); $script:DeskCtx.ScHwnd = [IntPtr]::Zero; Start-DesktopScrcpy $script:Cfg.DeskProfile $true })
        $qw.FindName("QsKeepApps").Add_Click({ $script:Cfg.DeskKeepApps = -not $script:Cfg.DeskKeepApps; Save-Config; Update-DeskQsVisuals; $script:DeskCtx.QsWin.Hide(); $script:DeskCtx.ScHwnd = [IntPtr]::Zero; Start-DesktopScrcpy $script:Cfg.DeskProfile $true })
        $qw.FindName("QsWifi").Add_Click({ $script:DeskCtx.Status.Wifi = -not $script:DeskCtx.Status.Wifi; Invoke-AdbAsync "-s $($script:Target) shell svc wifi $(if ($script:DeskCtx.Status.Wifi) {'enable'} else {'disable'})"; Update-DeskQsVisuals })
        $qw.FindName("QsBt").Add_Click({   $script:DeskCtx.Status.Bt   = -not $script:DeskCtx.Status.Bt;   Invoke-AdbAsync "-s $($script:Target) shell svc bluetooth $(if ($script:DeskCtx.Status.Bt) {'enable'} else {'disable'})"; Update-DeskQsVisuals })
        $qw.FindName("QsDnd").Add_Click({  $script:DeskCtx.Status.Dnd  = -not $script:DeskCtx.Status.Dnd;  Invoke-AdbAsync "-s $($script:Target) shell cmd notification set_dnd $(if ($script:DeskCtx.Status.Dnd) {'on'} else {'off'})"; Update-DeskQsVisuals })
        $qw.FindName("QsRecover").Add_Click({ $script:DeskCtx.QsWin.Hide(); Recover-DesktopDisplay $true; try { $script:TrayIcon.ShowBalloonTip(2500, "SyncFrame Desktop", $script:L.DeskRecoverMsg, [System.Windows.Forms.ToolTipIcon]::Info) } catch {} })
        $qw.FindName("QsFixWidget").Add_Click({ Repair-PhoneWidgetsLayout; $script:DeskCtx.QsWin.Hide() })
        $qw.FindName("QsRes120").Add_Click({ Select-DesktopProfile "1920x1080/120" })
        $qw.FindName("QsRes160").Add_Click({ Select-DesktopProfile "1920x1080/160" })
        $qw.FindName("QsRes2K").Add_Click({  Select-DesktopProfile "2560x1440/160" })
        $qw.FindName("QsRes200").Add_Click({ Select-DesktopProfile "1920x1080/200" })
        $qw.FindName("QsKbdCfg").Add_Click({
            $did = Get-VirtualDisplayId
            if ($did -gt 0) { Invoke-AdbAsync "-s $($script:Target) shell am start --display $did -a android.settings.HARD_KEYBOARD_SETTINGS" }
            else { Invoke-AdbAsync "-s $($script:Target) shell am start -a android.settings.HARD_KEYBOARD_SETTINGS" }
            $script:DeskCtx.QsWin.Hide()
        })
        $qw.FindName("QsPhonePanel").Add_Click({ Invoke-AdbAsync "-s $($script:Target) shell cmd statusbar expand-settings"; $script:DeskCtx.QsWin.Hide() })
        $qw.FindName("BtnQsOut").Add_Click({ [SyncFrameNative]::SendWinCtrlV() })
        $qw.FindName("SldBright").Add_PreviewMouseLeftButtonUp({ Invoke-AdbAsync "-s $($script:Target) shell settings put system screen_brightness $([int]$script:DeskCtx.QsWin.FindName('SldBright').Value)" })
        $qw.FindName("SldDeskVol").Add_PreviewMouseLeftButtonUp({ Set-PhoneVolume ([int]$script:DeskCtx.QsWin.FindName("SldDeskVol").Value) })
        $qw.FindName("BgAuto").Add_Click({     $script:Cfg.DeskBg = "Auto";     Save-Config; Apply-DeskTaskbarPreset })
        $qw.FindName("BgAurora").Add_Click({   $script:Cfg.DeskBg = "Aurora";   Save-Config; Apply-DeskTaskbarPreset })
        $qw.FindName("BgNebula").Add_Click({   $script:Cfg.DeskBg = "Nebula";   Save-Config; Apply-DeskTaskbarPreset })
        $qw.FindName("BgPrism").Add_Click({    $script:Cfg.DeskBg = "Prism";    Save-Config; Apply-DeskTaskbarPreset })
        $qw.FindName("BgSunset").Add_Click({   $script:Cfg.DeskBg = "Sunset";   Save-Config; Apply-DeskTaskbarPreset })
        $qw.FindName("BgObsidian").Add_Click({ $script:Cfg.DeskBg = "Obsidian"; Save-Config; Apply-DeskTaskbarPreset })
        $qw.FindName("BgTonal").Add_Click({    $script:Cfg.DeskBg = "Tonal";    Save-Config; Apply-DeskTaskbarPreset })
        $script:DeskCtx.QsWin = $qw
    }

    $qw = $script:DeskCtx.QsWin
    $qw.Left = [Math]::Max(8, ($script:DeskCtx.Bar.Left + $script:DeskCtx.Bar.ActualWidth) - $qw.Width)
    $qw.Top  = Get-DeskPopupTop 465
    Update-DeskQsVisuals; $qw.Show(); $qw.Activate() | Out-Null
}

function Start-DesktopSession {
    $T = Get-ThemeTokens
    $script:AudioCtx = $null; $script:SyncCtx = $null; $script:LastNotifSig = ""
    Ensure-AdbConnected $script:Target | Out-Null

    # شروع سریع بدون مسدود کردن UI: مقادیر اولیه فوری تنظیم و بلافاصله در BgPoll غیرهمگام به‌روز می‌شوند
    $initSt = @{ Bat=100; Charging=$false; Wifi=$true; Bt=$false; Bright=128; Dnd=$false; Locked=$false }

    $icoExp   = Get-PhoneHubIconXaml "Folder"    14 $T.Primary 1.9
    $icoSync  = Get-PhoneHubIconXaml "Sync"      13.5 $T.OnSurface 1.85
    $icoBell  = Get-PhoneHubIconXaml "Bell"      13 $T.Primary 1.9
    $icoVol   = Get-PhoneHubIconXaml "Volume"    13.5 $T.Primary 1.9
    $icoWall  = Get-PhoneHubIconXaml "Wallpaper" 14 $T.Primary 1.9
    $icoRec   = Get-PhoneHubIconXaml "Record"    13.5 $T.OnSurface 1.85
    $icoMus   = Get-PhoneHubIconXaml "Audio"     13 $T.Primary 1.9
    $icoLrc   = Get-PhoneHubIconXaml "Lyrics"    13 $T.OnSurfaceVar 1.8
    $icoShot  = Get-PhoneHubIconXaml "Shot"      13.5 $T.Primary 1.85
    $icoPin   = Get-PhoneHubIconXaml "Pin"       13 $T.OnSurface 1.8
    $icoFull  = Get-PhoneHubIconXaml "Expand"    13 $T.OnSurface 1.85
    $icoClose = Get-PhoneHubIconXaml "Close"     11 $T.OnErrCont 2.0
    $icoDBug  = Get-PhoneHubIconXaml "Debug"     13 $T.Primary 1.85
    $devTitle = if ($script:DeviceCaps -and $script:DeviceCaps.Detected) { $script:DeviceCaps.Model } else { "SyncFrame" }
    $dpiBadge = Get-DeskShortBadge $script:Cfg.DeskProfile

    [xml]$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="SyncFrame Desktop" Width="622" Height="46" WindowStyle="None" AllowsTransparency="True" Background="Transparent" ShowInTaskbar="False" Topmost="True" FontFamily="Segoe UI, Tahoma">
<Border x:Name="TaskbarBorder" CornerRadius="22" BorderThickness="1.2" Padding="8,4" Background="$($T.WinBg)" BorderBrush="$($T.WinBorder)">
    <Border.Effect><DropShadowEffect BlurRadius="20" ShadowDepth="4" Opacity="0.52" Color="Black"/></Border.Effect>
    <Border.Resources>
        <Style x:Key="DockBtn" TargetType="Button">
            <Setter Property="Width" Value="30"/><Setter Property="Height" Value="30"/><Setter Property="Margin" Value="1.5,0"/><Setter Property="Background" Value="Transparent"/><Setter Property="Foreground" Value="$($T.OnSurface)"/><Setter Property="BorderThickness" Value="0"/><Setter Property="FontSize" Value="12.5"/><Setter Property="FontFamily" Value="Segoe Fluent Icons, Segoe MDL2 Assets"/><Setter Property="Cursor" Value="Hand"/>
            <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" CornerRadius="15"><Grid><Border x:Name="hov" Background="#28FFFFFF" CornerRadius="15" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
        </Style>
        <Style x:Key="MicroMediaBtn" TargetType="Button">
            <Setter Property="Width" Value="24"/><Setter Property="Height" Value="24"/><Setter Property="Margin" Value="1,0"/><Setter Property="Background" Value="Transparent"/><Setter Property="Foreground" Value="$($T.OnSurface)"/><Setter Property="BorderThickness" Value="0"/><Setter Property="FontSize" Value="10.5"/><Setter Property="FontFamily" Value="Segoe Fluent Icons, Segoe MDL2 Assets"/><Setter Property="Cursor" Value="Hand"/>
            <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" CornerRadius="12"><Grid><Border x:Name="hov" Background="#28FFFFFF" CornerRadius="12" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
        </Style>
    </Border.Resources>
    <Grid>
        <Grid.ColumnDefinitions><ColumnDefinition Width="Auto"/><ColumnDefinition Width="*"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>

        <!-- چپ: ۳ ابزار ضروری با آیکون برداری -->
        <StackPanel Grid.Column="0" Orientation="Horizontal" VerticalAlignment="Center">
            <Button x:Name="BtnExplorer"   Style="{StaticResource DockBtn}">$icoExp</Button>
            <Button x:Name="BtnToggleSync" Style="{StaticResource DockBtn}">$icoSync</Button>
            <Button x:Name="BtnWallStudio" Style="{StaticResource DockBtn}">$icoWall</Button>
            <Button x:Name="BtnRecord"     Style="{StaticResource DockBtn}">$icoRec</Button>
            <Border x:Name="RecBadge" Visibility="Collapsed" Background="#CCDC2626" CornerRadius="9" Padding="6,1.5" Margin="3,0" VerticalAlignment="Center"><TextBlock x:Name="TxtRecTime" Text="● 00:00" Foreground="White" FontSize="9.2" FontWeight="Bold"/></Border>
        </StackPanel>

        <!-- مرکز: کپسول هوشمند Dynamic Island (حالت آماده / مینی‌پلیر زنده + لایریکس) -->
        <Border x:Name="DynCenterBorder" Grid.Column="1" Background="$($T.SurfaceLow)" BorderBrush="$($T.WinBorder2)" BorderThickness="0.8" CornerRadius="16" Margin="7,0" Padding="8,2" VerticalAlignment="Center" Height="34">
            <Grid>
                <!-- حالت آماده (وقتی آهنگی پخش نمی‌شود) -->
                <Grid x:Name="DynIdlePanel" Visibility="Visible">
                    <StackPanel Orientation="Horizontal" HorizontalAlignment="Center" VerticalAlignment="Center">
                        <Ellipse Width="7" Height="7" Fill="$($T.Primary)" VerticalAlignment="Center" Margin="0,0,7,0"/>
                        <TextBlock x:Name="TxtDynDev" Text="$devTitle" Foreground="$($T.OnSurface)" FontSize="11.2" FontWeight="SemiBold" VerticalAlignment="Center" MaxWidth="115" TextTrimming="CharacterEllipsis"/>
                        <Button x:Name="BtnDynDpi" Height="21" Padding="7,0" Margin="7,0,0,0" Background="$($T.SurfaceHigh)" BorderThickness="0" Cursor="Hand" VerticalAlignment="Center">
                            <Button.Template><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" CornerRadius="8" Padding="{TemplateBinding Padding}"><Grid><Border x:Name="hov" Background="#24FFFFFF" CornerRadius="8" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Button.Template>
                            <StackPanel Orientation="Horizontal" VerticalAlignment="Center"><TextBlock x:Name="TxtDynBadge" Text="$dpiBadge" Foreground="$($T.Primary)" FontSize="9" FontWeight="Bold" VerticalAlignment="Center"/><TextBlock Text=" ▾" Foreground="$($T.OnSurfaceVar)" FontSize="8.5" VerticalAlignment="Center"/></StackPanel>
                        </Button>
                        <Button x:Name="BtnDynPlayIdle" Content="&#xE768;" Width="24" Height="24" Margin="7,0,0,0" Background="$($T.PrimaryCont)" Foreground="$($T.OnPrimaryCont)" Style="{StaticResource MicroMediaBtn}" FontSize="9.5"/>
                        <Button x:Name="BtnOpenAudioIdle" Width="24" Height="24" Margin="3,0,0,0" Style="{StaticResource MicroMediaBtn}">$icoMus</Button>
                    </StackPanel>
                </Grid>

                <!-- حالت مینی موزیک‌پلیر زنده (خودکار هنگام پخش یا توقف آهنگ) -->
                <Grid x:Name="DynMusicPanel" Visibility="Collapsed">
                    <Grid.ColumnDefinitions><ColumnDefinition Width="Auto"/><ColumnDefinition Width="*"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
                    <Button x:Name="BtnOpenAudioLive" Grid.Column="0" Width="26" Height="26" Padding="0" Background="Transparent" BorderThickness="0" Cursor="Hand" Margin="0,0,7,0">
                        <Border Width="26" Height="26" CornerRadius="7" ClipToBounds="True" Background="$($T.PrimaryCont)">
                            <Grid>
                                <Grid x:Name="DynCoverIco" HorizontalAlignment="Center" VerticalAlignment="Center">$icoMus</Grid>
                                <Image x:Name="DynCoverImg" Stretch="UniformToFill"/>
                            </Grid>
                        </Border>
                    </Button>
                    <StackPanel Grid.Column="1" VerticalAlignment="Center" Margin="0,0,6,0">
                        <TextBlock x:Name="TxtDynTitle"  Text="..." Foreground="$($T.OnSurface)" FontSize="10.8" FontWeight="Bold" TextTrimming="CharacterEllipsis"/>
                        <TextBlock x:Name="TxtDynArtist" Text="..." Foreground="$($T.OnSurfaceVar)" FontSize="8.8" Opacity="0.82" TextTrimming="CharacterEllipsis"/>
                    </StackPanel>
                    <StackPanel Grid.Column="2" Orientation="Horizontal" VerticalAlignment="Center">
                        <Button x:Name="BtnDynPrev"   Content="&#xE892;" Style="{StaticResource MicroMediaBtn}"/>
                        <Button x:Name="BtnDynPlay"   Content="&#xE768;" Width="26" Height="26" Background="$($T.Primary)" Foreground="$($T.OnPrimary)" Style="{StaticResource MicroMediaBtn}" Margin="2,0"/>
                        <Button x:Name="BtnDynNext"   Content="&#xE893;" Style="{StaticResource MicroMediaBtn}"/>
                        <Button x:Name="BtnDynLyrics" Width="26" Height="26" Margin="4,0,0,0" Style="{StaticResource MicroMediaBtn}">$icoLrc</Button>
                    </StackPanel>
                </Grid>

                <!-- حالت اعلان زنده (Notification Morph — 4.5 ثانیه) -->
                <Grid x:Name="DynNotifPanel" Visibility="Collapsed" Cursor="Hand">
                    <Grid.ColumnDefinitions><ColumnDefinition Width="Auto"/><ColumnDefinition Width="Auto"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
                    <Border Grid.Column="0" Width="24" Height="24" CornerRadius="8" Background="$($T.PrimaryCont)" Margin="0,0,6,0" VerticalAlignment="Center">
                        <Grid HorizontalAlignment="Center" VerticalAlignment="Center">$icoBell</Grid>
                    </Border>
                    <Border Grid.Column="1" Background="$($T.SurfaceHigh)" CornerRadius="7" Padding="6,1.5" Margin="0,0,6,0" VerticalAlignment="Center">
                        <TextBlock x:Name="TxtDynNotifApp" Text="App" Foreground="$($T.Primary)" FontSize="8.8" FontWeight="Bold" MaxWidth="68" TextTrimming="CharacterEllipsis"/>
                    </Border>
                    <StackPanel Grid.Column="2" VerticalAlignment="Center">
                        <TextBlock x:Name="TxtDynNotifTitle" Text="" Foreground="$($T.OnSurface)" FontSize="10.4" FontWeight="Bold" TextTrimming="CharacterEllipsis"/>
                        <TextBlock x:Name="TxtDynNotifBody"  Text="" Foreground="$($T.OnSurfaceVar)" FontSize="8.8" Opacity="0.86" TextTrimming="CharacterEllipsis"/>
                    </StackPanel>
                </Grid>

                <!-- حالت ولوم سریع (اسکرول موس روی نوار — 1.5 ثانیه) -->
                <Grid x:Name="DynVolPanel" Visibility="Collapsed">
                    <Grid.ColumnDefinitions><ColumnDefinition Width="Auto"/><ColumnDefinition Width="*"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
                    <Grid Grid.Column="0" Margin="2,0,8,0" VerticalAlignment="Center">$icoVol</Grid>
                    <ProgressBar x:Name="PrgDynVol" Grid.Column="1" Minimum="0" Maximum="15" Value="10" Height="7" Background="$($T.SurfaceHigh)" Foreground="$($T.Primary)" BorderThickness="0" VerticalAlignment="Center"/>
                    <TextBlock x:Name="TxtDynVolPct" Grid.Column="2" Text="70%" Foreground="$($T.Primary)" FontSize="10.2" FontWeight="Bold" Margin="8,0,2,0" VerticalAlignment="Center"/>
                </Grid>
            </Grid>
        </Border>

        <!-- راست: کنترل پنجره + نمایشگر وضعیت + بستن -->
        <StackPanel Grid.Column="2" Orientation="Horizontal" VerticalAlignment="Center">
            <Button x:Name="BtnDeskShot"  Style="{StaticResource DockBtn}">$icoShot</Button>
            <Button x:Name="BtnDeskBug"   Style="{StaticResource DockBtn}">$icoDBug</Button>
            <Button x:Name="BtnScrToggle" Content="&#xE708;" Style="{StaticResource DockBtn}"/>
            <Button x:Name="BtnPin"       Style="{StaticResource DockBtn}">$icoPin</Button>
            <Button x:Name="BtnFull"      Style="{StaticResource DockBtn}">$icoFull</Button>
            <Button x:Name="BtnStatusTray" Height="32" Padding="9,0" Margin="3,0" Background="$($T.SurfaceHigh)" BorderThickness="0" Cursor="Hand">
                <Button.Template><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" CornerRadius="14" Padding="{TemplateBinding Padding}"><Grid><Border x:Name="hov" Background="#24FFFFFF" CornerRadius="14" Opacity="0"/><ContentPresenter VerticalAlignment="Center"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Button.Template>
                <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                    <TextBlock x:Name="TxtWifiIco" Text="&#xE701;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" Foreground="$($T.OnSurface)" FontSize="11.5" VerticalAlignment="Center" Margin="0,0,6,0"/>
                    <TextBlock x:Name="TxtBatPct"  Text="100%" Foreground="$($T.Primary)" FontSize="10.2" FontWeight="Bold" VerticalAlignment="Center" Margin="0,0,7,0"/>
                    <TextBlock x:Name="TxtClock"   Text="12:00" Foreground="$($T.OnSurface)" FontSize="11" FontWeight="Bold" VerticalAlignment="Center"/>
                </StackPanel>
            </Button>
            <Button x:Name="BtnMin"  Content="&#xE921;" FontSize="9.5" Style="{StaticResource DockBtn}" Width="26" Height="26"/>
            <Button x:Name="BtnExit" Background="$($T.ErrCont)" Style="{StaticResource DockBtn}" Width="26" Height="26" Margin="2,0,0,0">$icoClose</Button>
        </StackPanel>
    </Grid>
</Border></Window>
"@
    $bar = [Windows.Markup.XamlReader]::Load((New-Object System.Xml.XmlNodeReader $xaml))
    Apply-WindowGlass $bar
    $wa = [System.Windows.SystemParameters]::WorkArea
    $bar.Left = $wa.Left + (($wa.Width - $bar.Width) / 2); $bar.Top = $wa.Top + 10
    $script:NextAction = "Exit"

    $lrcTimer = New-Object System.Windows.Threading.DispatcherTimer
    $lrcTimer.Interval = [TimeSpan]::FromMilliseconds(150)
    $volSendTimer = New-Object System.Windows.Threading.DispatcherTimer
    $volSendTimer.Interval = [TimeSpan]::FromMilliseconds(140)
    $volSendTimer.Add_Tick({ try { $script:DeskCtx.VolSendTimer.Stop(); Set-PhoneVolume ([int]$script:DeskCtx.VolCur) } catch {} })
    $initVol = @{ Current = 10; Max = 15 }

    $script:DeskCtx = @{
        Bar = $bar; Pinned = $false; Tokens = $T; LastFg = [IntPtr]::Zero; ScHwnd = [IntPtr]::Zero; DeskLaunchAt = [DateTime]::Now; NoWinEscalated = $false
        WasIconic = $false; WasLocked = $initSt.Locked; PhoneScrOff = $false
        VirtDispId = -1; Status = $initSt; QsWin = $null; ResWin = $null; WallWin = $null; AuraWin = $null
        AuraOuter = $null; AuraGlow = $null; LastAuraSig = ""
        LyricsWin = $null; TxtDynLrc1 = $null; TxtDynLrc2 = $null; LrcTimer = $lrcTimer
        IsFull = $false; FsReveal = $false; FsTransitionUntil = [DateTime]::MinValue; SnapIdx = 0
        TxtClockCtrl = $bar.FindName("TxtClock"); TxtBatCtrl = $bar.FindName("TxtBatPct"); TxtWifiCtrl = $bar.FindName("TxtWifiIco")
        TxtDynBadge  = $bar.FindName("TxtDynBadge")
        DynIdlePanel = $bar.FindName("DynIdlePanel"); DynMusicPanel = $bar.FindName("DynMusicPanel")
        DynCoverIco  = $bar.FindName("DynCoverIco");  DynCoverImg   = $bar.FindName("DynCoverImg")
        TxtDynTitle  = $bar.FindName("TxtDynTitle");  TxtDynArtist  = $bar.FindName("TxtDynArtist")
        BtnDynPlay       = $bar.FindName("BtnDynPlay")
        DynNotifPanel    = $bar.FindName("DynNotifPanel"); DynVolPanel = $bar.FindName("DynVolPanel")
        TxtDynNotifApp   = $bar.FindName("TxtDynNotifApp"); TxtDynNotifTitle = $bar.FindName("TxtDynNotifTitle"); TxtDynNotifBody = $bar.FindName("TxtDynNotifBody")
        PrgDynVol        = $bar.FindName("PrgDynVol"); TxtDynVolPct = $bar.FindName("TxtDynVolPct")
        NotifMorphUntil  = [DateTime]::MinValue; VolHudUntil = [DateTime]::MinValue
        VolCur           = [int]$initVol.Current; VolMax = [Math]::Max(1, [int]$initVol.Max); VolSendTimer = $volSendTimer
        FitGuardUntil = [DateTime]::Now.AddSeconds(6); RecBadge = $bar.FindName("RecBadge"); TxtRecTime = $bar.FindName("TxtRecTime")
        HasActiveSong = $false; LastSongKey = ""; MediaLyrics = @(); MediaPosMs = 0L; MediaPlaying = $false; MediaLastSync = [DateTime]::Now
        LastClockMin = ""; DpiX = 1.0; DpiY = 1.0; LastDpiAt = [DateTime]::MinValue
        BgPollJob = $null; LastBgPollAt = [DateTime]::MinValue; BarJustRevealed = $false
    }
    Apply-DeskTaskbarPreset
    Update-DynLyricsBtnVisual
    Start-DesktopScrcpy $script:Cfg.DeskProfile $false

    $fa = ($script:Cfg.Lang -eq "FA")
    $tips = @{
        BtnExplorer      = $script:L.TipExplorer
        BtnToggleSync    = $script:L.TipToggleSync
        BtnWallStudio    = if ($fa) { "ظاهر نوار و قاب شیشه‌ای دسکتاپ (فقط روی ویندوز)" } else { "Desktop Bar & Frame Style (Windows-Only)" }
        BtnDynDpi        = if ($fa) { "انتخاب مستقیم رزولوشن / DPI (و اسکرول موس برای صدا)" } else { "Select Desktop Resolution/DPI (Scroll bar for volume)" }
        BtnRecord        = if ($fa) { "شروع / توقف ضبط صفحه دسکتاپ (MKV)" } else { "Start / Stop Desktop Recording (MKV)" }
        BtnDynPlayIdle   = if ($fa) { "پخش هوشمند موسیقی (حتی بدون نوتیف پخش)" } else { "Smart Play Music (auto-wakes player)" }
        BtnOpenAudioIdle = $script:L.TipToggleAudio
        BtnOpenAudioLive = $script:L.TipToggleAudio
        BtnDynLyrics     = if ($fa) { "نمایش / مخفی کردن متن همگام آهنگ روی Dynamic Bar" } else { "Toggle Live Synced Lyrics Pill" }
        BtnDeskShot      = $script:L.TipWinSnap
        BtnDeskBug       = if ($fa) { "گزارش سریع مشکل + کپی لاگ امن" } else { "Quick Bug Report + Copy Safe Logs" }
        BtnScrToggle     = $script:L.TipScreenOff
        BtnPin           = $script:L.TipPin
        BtnFull          = $script:L.TipFull
        BtnMin           = $script:L.TipMin
        BtnExit          = $script:L.TipExit
    }
    foreach ($kv in $tips.GetEnumerator()) { $bar.FindName($kv.Key).ToolTip = $kv.Value }

    $openAudio = {
        Ensure-AudioDrawer; $script:AudioCtx.Win.Topmost = $true
        if ($script:AudioCtx.Win.IsVisible) { $script:AudioCtx.Win.Hide() } else { $script:AudioCtx.Win.Show(); Update-AudioPanelUI }
    }
    $bar.FindName("BtnExplorer").Add_Click({ Show-PhoneFileBrowser })
    $bar.FindName("BtnToggleSync").Add_Click({ Ensure-SyncDrawer; $script:SyncCtx.Win.Topmost = $true; if ($script:SyncCtx.Win.IsVisible) { $script:SyncCtx.Win.Hide() } else { $script:SyncCtx.Win.Show(); Update-SyncNotifsUI } })
    $bar.FindName("BtnWallStudio").Add_Click({ Toggle-DeskWallStudio })
    $bar.FindName("BtnRecord").Add_Click({
        $on = Toggle-PhoneHubRecorder "Desktop"
        $bc = [Windows.Media.BrushConverter]::new(); $br = $script:DeskCtx.Bar.FindName("BtnRecord"); $tk = $script:DeskCtx.Tokens
        if ($on) {
            $br.Background = $bc.ConvertFrom("#CCEF4444"); $br.Content = New-PhoneHubIcon "Record" 13.5 "#FFFFFFFF" 2.0
            $script:DeskCtx.RecBadge.Visibility = "Visible"
        } else {
            $br.Background = [Windows.Media.Brushes]::Transparent; $br.Content = New-PhoneHubIcon "Record" 13.5 $tk.OnSurface 1.85
            $script:DeskCtx.RecBadge.Visibility = "Collapsed"
        }
    })
    $bar.FindName("BtnDynPlayIdle").Add_Click({ Invoke-SmartMediaToggle $false; $script:DeskCtx.LastBgPollAt = [DateTime]::Now.AddSeconds(-2.0) })
    $bar.FindName("BtnOpenAudioIdle").Add_Click($openAudio)
    $bar.FindName("BtnOpenAudioLive").Add_Click($openAudio)

    $bar.FindName("BtnDynPrev").Add_Click({ Invoke-AdbAsync "-s $($script:Target) shell input keyevent 88"; $script:DeskCtx.LastBgPollAt = [DateTime]::MinValue })
    $bar.FindName("BtnDynPlay").Add_Click({
        $wasPl = [bool]$script:DeskCtx.MediaPlaying
        Invoke-SmartMediaToggle $wasPl
        $script:DeskCtx.MediaPlaying  = (-not $wasPl)
        $script:DeskCtx.MediaLastSync = [DateTime]::Now
        $script:DeskCtx.BtnDynPlay.Content = if ($script:DeskCtx.MediaPlaying) { [char]0xE769 } else { [char]0xE768 }
        $script:DeskCtx.LastBgPollAt = [DateTime]::Now.AddSeconds(-2.0)
    })
    $bar.FindName("BtnDynNext").Add_Click({ Invoke-AdbAsync "-s $($script:Target) shell input keyevent 87"; $script:DeskCtx.LastBgPollAt = [DateTime]::MinValue })
    $bar.FindName("BtnDynLyrics").Add_Click({
        $script:Cfg.DeskShowLyrics = -not [bool]$script:Cfg.DeskShowLyrics
        Save-Config
        Update-DynLyricsBtnVisual
        if ($script:Cfg.DeskShowLyrics) { Ensure-DeskLyricsPill }
    })

    $bar.FindName("BtnDeskShot").Add_Click({ Invoke-QuickPhoneScreenshot })
    $bar.FindName("BtnDeskBug").Add_Click({ Show-QuickBugReporter "Desktop" })
    $bar.FindName("BtnScrToggle").Add_Click({ Toggle-MainDisplayPower })
    $bar.FindName("BtnScrToggle").Add_MouseRightButtonUp({ param($s,$e) $e.Handled = $true; Set-MainDisplayPower $true })
    $bar.FindName("BtnDynDpi").Add_Click({ Toggle-DeskResPicker })
    $bar.FindName("DynNotifPanel").Add_MouseLeftButtonUp({
        $script:DeskCtx.NotifMorphUntil = [DateTime]::MinValue; Sync-DynCapsuleView
        Ensure-SyncDrawer; $script:SyncCtx.Win.Topmost = $true; $script:SyncCtx.Win.Show(); Update-SyncNotifsUI
    })
    $bar.Add_PreviewMouseWheel({
        param($s,$e)
        $e.Handled = $true
        Step-DynBarVolume $(if ($e.Delta -gt 0) { 1 } else { -1 })
    })
    $bar.FindName("BtnStatusTray").Add_Click({ Toggle-DeskQuickSettings })
    $bar.FindName("BtnFull").Add_Click({
        $script:DeskCtx.FsTransitionUntil = [DateTime]::Now.AddMilliseconds(750); $script:DeskCtx.FsReveal = $false; Hide-AllDeskPopups
        if ($script:DeskCtx.ScHwnd -ne [IntPtr]::Zero -and [SyncFrameNative]::IsWindow($script:DeskCtx.ScHwnd)) {
            $script:DeskCtx.Bar.Dispatcher.BeginInvoke([Action]{ try { [SyncFrameNative]::SendAltKey($script:DeskCtx.ScHwnd, 0x46, $false) } catch {} }) | Out-Null
        }
    })
    $bar.FindName("BtnPin").Add_Click({
        $script:DeskCtx.Pinned = -not $script:DeskCtx.Pinned; $p = $script:DeskCtx.Pinned
        $flag = if ($p) { [SyncFrameNative]::HWND_TOPMOST } else { [SyncFrameNative]::HWND_NOTOPMOST }
        Set-WinZOrder $script:DeskCtx.ScHwnd $flag
        [SyncFrameFastDrag]::SyncOverlayZOrder((Get-WinHwnd $script:DeskCtx.Bar), $script:DeskCtx.ScHwnd, [bool]$p, $true, $false)
        $bc = [Windows.Media.BrushConverter]::new(); $bp = $script:DeskCtx.Bar.FindName("BtnPin"); $tk = $script:DeskCtx.Tokens
        if ($p) { $bp.Background = $bc.ConvertFrom($tk.Primary); $bp.Content = New-PhoneHubIcon "Pin" 13 $tk.OnPrimary 1.9 }
        else    { $bp.Background = [Windows.Media.Brushes]::Transparent; $bp.Content = New-PhoneHubIcon "Pin" 13 $tk.OnSurface 1.8 }
    })
    $bar.FindName("BtnMin").Add_Click({
        Hide-AllDeskPopups
        if ($script:AudioCtx) { $script:AudioCtx.Win.Hide() }; if ($script:SyncCtx) { $script:SyncCtx.Win.Hide() }; if ($script:FaWin) { $script:FaWin.Hide() }
        if ($script:DeskCtx.ScHwnd -ne [IntPtr]::Zero) { [SyncFrameNative]::ShowWindow($script:DeskCtx.ScHwnd, [SyncFrameNative]::SW_MINIMIZE) | Out-Null }
    })
    $bar.FindName("BtnExit").Add_Click({ $script:NextAction = "Exit"; $script:DeskCtx.Bar.Close() })

    Update-TrayCallbacks {
        $script:DeskCtx.WasIconic = $false; $script:DeskCtx.BarJustRevealed = $true
        $script:DeskCtx.Bar.Opacity = 1.0; $script:DeskCtx.Bar.IsHitTestVisible = $true
        if ($script:DeskCtx.ScHwnd -ne [IntPtr]::Zero -and [SyncFrameNative]::IsWindow($script:DeskCtx.ScHwnd)) {
            [SyncFrameNative]::ShowWindow($script:DeskCtx.ScHwnd, [SyncFrameNative]::SW_RESTORE) | Out-Null
            [SyncFrameNative]::SetForegroundWindow($script:DeskCtx.ScHwnd) | Out-Null
        }
        $bhT = Get-WinHwnd $script:DeskCtx.Bar
        if ($bhT -ne [IntPtr]::Zero) { Set-WinZOrder $bhT ([SyncFrameNative]::HWND_TOPMOST) }
    } { $script:NextAction = "Exit"; $script:DeskCtx.Bar.Close() }

    # تایمر همگام‌سازی متن آهنگ روی Dynamic Lyrics Pill (150ms)
    $lrcTimer.Add_Tick({
        try {
            $c = $script:DeskCtx
            if ($null -eq $c -or -not $script:Cfg.DeskShowLyrics -or -not $c.HasActiveSong -or $null -eq $c.TxtDynLrc1) { return }
            if ($c.MediaLyrics.Count -gt 0) {
                $curMs = $c.MediaPosMs
                if ($c.MediaPlaying) { $curMs += [long]([DateTime]::Now - $c.MediaLastSync).TotalMilliseconds }
                $active = $null
                foreach ($item in $c.MediaLyrics) { if ($item.Ms -le ($curMs + 150)) { $active = $item } else { break } }
                if ($null -ne $active) {
                    $c.TxtDynLrc1.Text = $active.Line1
                    $c.TxtDynLrc1.FlowDirection = if ($active.Line1 -match '[\u0600-\u06FF]') { "RightToLeft" } else { "LeftToRight" }
                    if (-not [string]::IsNullOrWhiteSpace($active.Line2)) {
                        $c.TxtDynLrc2.Text = $active.Line2
                        $c.TxtDynLrc2.FlowDirection = if ($active.Line2 -match '[\u0600-\u06FF]') { "RightToLeft" } else { "LeftToRight" }
                        $c.TxtDynLrc2.Visibility = "Visible"
                    } else { $c.TxtDynLrc2.Visibility = "Collapsed" }
                } else { $c.TxtDynLrc1.Text = "♪ ..."; $c.TxtDynLrc2.Visibility = "Collapsed" }
            }
        } catch {}
    })

    # تایمر 25ms برای چسبندگی Dynamic Bar + Lyrics Pill + Aura Frame + Watchdog
    $script:DockTimer = New-Object System.Windows.Threading.DispatcherTimer
    $script:DockTimer.Interval = [TimeSpan]::FromMilliseconds(25)
    $script:DockTimer.Add_Tick({
        try {
            $now = [DateTime]::Now; $minSig = $now.ToString("HH:mm")
            if ($minSig -ne $script:DeskCtx.LastClockMin) {
                $script:DeskCtx.LastClockMin = $minSig; $script:DeskCtx.TxtClockCtrl.Text = $minSig
            }
            if ($null -eq $script:ScProc -or $script:ScProc.HasExited) {
                $wd = Test-ScrcpyWatchdog
                if ($wd -eq "Recovered") {
                    $script:DeskCtx.ScHwnd = [IntPtr]::Zero; $script:DeskCtx.VirtDispId = -1
                    $rt = New-Object System.Windows.Threading.DispatcherTimer; $rt.Interval = [TimeSpan]::FromMilliseconds(850)
                    $rt.Add_Tick({ param($s,$e) $s.Stop(); try { Apply-DesktopTabletProfile; if ($script:Cfg.ScreenOff) { Set-MainDisplayPower $false } } catch {} })
                    $rt.Start(); return
                }
                $script:DockTimer.Stop(); $script:DeskCtx.Bar.Close(); return
            }
            if ($now -lt $script:DeskCtx.FsTransitionUntil) { return }

            if ($script:DeskCtx.ScHwnd -eq [IntPtr]::Zero -or -not [SyncFrameNative]::IsWindow($script:DeskCtx.ScHwnd)) {
                $script:ScProc.Refresh()
                if ($script:ScProc.MainWindowHandle -ne [IntPtr]::Zero) {
                    $script:DeskCtx.ScHwnd = $script:ScProc.MainWindowHandle
                    $script:DeskCtx.BarJustRevealed = $true
                }
            }
            $h = $script:DeskCtx.ScHwnd
            if ($h -eq [IntPtr]::Zero) {
                $elapsedNoWin = ([DateTime]::Now - $script:DeskCtx.DeskLaunchAt).TotalSeconds
                if ($elapsedNoWin -ge 7.0 -and -not $script:DeskCtx.NoWinEscalated -and -not $script:DeskSwitching) {
                    $script:DeskCtx.NoWinEscalated = $true
                    $script:DeskCtx.DeskLaunchAt   = [DateTime]::Now
                    Write-PhoneHubLog "WARN" "Desktop" "No scrcpy Desktop window appeared after 7s -> escalating to safe H.264 720p fallback"
                    $mMsg = if ($script:Cfg.Lang -eq "FA") { "پنجره دسکتاپ ظاهر نشد — در حال تلاش خودکار با حالت سازگار (H.264 / 720p)..." } else { "Desktop window did not appear — auto-retrying in Safe H.264 720p mode..." }
                    try { $script:TrayIcon.ShowBalloonTip(4000, "SyncFrame Desktop", $mMsg, [System.Windows.Forms.ToolTipIcon]::Warning) } catch {}
                    $metaD = $script:ScLaunchMeta
                    if ($metaD -and -not [string]::IsNullOrWhiteSpace($metaD.FallbackArgs2)) {
                        Start-ScrcpyTracked $metaD.FallbackArgs2 "" "Desktop" 380 $false $false "" | Out-Null
                    }
                } elseif ($elapsedNoWin -ge 9.0 -and $script:DeskCtx.NoWinEscalated) {
                    $script:DeskCtx.DeskLaunchAt = [DateTime]::Now.AddMinutes(30)
                    $fMsg = if ($script:Cfg.Lang -eq "FA") { "رام این گوشی نمایشگر مجازی (DeX) را مسدود کرده است. برای گزارش مشکل از دیباگر «Save & Copy Safe Report» بگیرید یا از حالت Mirror استفاده کنید." } else { "This ROM blocked Virtual Display creation. Use Mirror mode, or export a Safe Report from Debugger to report an issue." }
                    try { $script:TrayIcon.ShowBalloonTip(7000, "SyncFrame Desktop", $fMsg, [System.Windows.Forms.ToolTipIcon]::Error) } catch {}
                }
                return
            }

            $lw = $script:DeskCtx.LyricsWin
            if ([SyncFrameNative]::IsIconic($h)) {
                if (-not $script:DeskCtx.WasIconic) { Hide-AllDeskPopups; if ($script:AudioCtx) { $script:AudioCtx.Win.Hide() }; if ($script:SyncCtx) { $script:SyncCtx.Win.Hide() }; if ($script:FaWin) { $script:FaWin.Hide() } }
                if ($script:DeskCtx.Bar.Opacity -ne 0.0) { $script:DeskCtx.Bar.Opacity = 0.0; $script:DeskCtx.Bar.IsHitTestVisible = $false; $script:DeskCtx.Bar.Left = -4000 }
                if ($lw -and $lw.Opacity -ne 0.0) { $lw.Opacity = 0.0; $lw.Left = -4000 }
                $script:DeskCtx.WasIconic = $true; Sync-DeskAuraFrame; return
            } elseif ($script:DeskCtx.WasIconic) {
                $script:DeskCtx.WasIconic = $false
            }

            $rect = New-Object SyncFrameNative+RECT
            if (-not [SyncFrameNative]::GetWindowRect($h, [ref]$rect)) { return }
            if (($now - $script:DeskCtx.LastDpiAt).TotalSeconds -ge 2.0) {
                $script:DeskCtx.LastDpiAt = $now; $src = [System.Windows.PresentationSource]::FromVisual($script:DeskCtx.Bar)
                if ($src) { $script:DeskCtx.DpiX = $src.CompositionTarget.TransformFromDevice.M11; $script:DeskCtx.DpiY = $src.CompositionTarget.TransformFromDevice.M22 }
            }
            $dx = $script:DeskCtx.DpiX; $dy = $script:DeskCtx.DpiY
            $scrW = [System.Windows.SystemParameters]::PrimaryScreenWidth; $scrH = [System.Windows.SystemParameters]::PrimaryScreenHeight; $wa = [System.Windows.SystemParameters]::WorkArea
            $winL = $rect.Left * $dx; $winT = $rect.Top * $dy; $winR = $rect.Right * $dx; $winB = $rect.Bottom * $dy
            $winW = [Math]::Max(200, $winR - $winL); $winH = [Math]::Max(150, $winB - $winT)
            $isFs = [SyncFrameFastDrag]::IsTrueFullscreen($h); $script:DeskCtx.IsFull = $isFs

            $popupOpen = (($script:DeskCtx.QsWin -and $script:DeskCtx.QsWin.IsVisible) -or ($script:DeskCtx.ResWin -and $script:DeskCtx.ResWin.IsVisible) -or ($script:DeskWallWinRef -and $script:DeskWallWinRef.IsVisible))
            $posTop = ($script:Cfg.DeskBarPos -eq "Top"); $bh = Get-WinHwnd $script:DeskCtx.Bar; $lh = Get-WinHwnd $lw
            $fg = [SyncFrameNative]::GetForegroundWindow()
            $ownHwnds = @($h, $bh, $lh, (Get-WinHwnd $script:DeskCtx.QsWin), (Get-WinHwnd $script:DeskCtx.ResWin), (Get-WinHwnd $script:DeskWallWinRef), $(if($script:AudioCtx){Get-WinHwnd $script:AudioCtx.Win}else{[IntPtr]::Zero}), $(if($script:SyncCtx){Get-WinHwnd $script:SyncCtx.Win}else{[IntPtr]::Zero}), (Get-WinHwnd $script:FaWin))
            $isDeskActive = ($script:DeskCtx.BarJustRevealed -or ($fg -ne [IntPtr]::Zero -and ($ownHwnds -contains $fg)))
            if ($script:DeskCtx.BarJustRevealed) { $script:DeskCtx.BarJustRevealed = $false }
            if ($now -lt $script:DeskCtx.FitGuardUntil -and -not $isFs) {
                Fit-DesktopWindowIfOverflow $h
            }
            if ($null -ne $script:RecProc -and -not $script:RecProc.HasExited) {
                $el = [DateTime]::Now - $script:RecStartedAt
                $script:DeskCtx.TxtRecTime.Text = "● " + $el.ToString("mm\:ss")
                if ($script:DeskCtx.RecBadge.Visibility -ne "Visible") { $script:DeskCtx.RecBadge.Visibility = "Visible" }
            } elseif ($script:DeskCtx.RecBadge.Visibility -eq "Visible") {
                $script:DeskCtx.RecBadge.Visibility = "Collapsed"
            }
            Sync-DynCapsuleView

            Sync-DeskAuraFrame

            # عرض پویا مانند Dynamic Island (وقتی موزیک پخش می‌شود عریض‌تر، وقتی بیکار است جمع‌وجورتر)
            $idealW = if ($now -lt $script:DeskCtx.NotifMorphUntil) { 690 } elseif ($now -lt $script:DeskCtx.VolHudUntil) { 560 } elseif ($script:DeskCtx.HasActiveSong) { 715 } else { 535 }
            $showLyricsNow = ($script:Cfg.DeskShowLyrics -and $script:DeskCtx.HasActiveSong -and $null -ne $lw)

            if ($isFs) {
                $my = ([System.Windows.Forms.Cursor]::Position).Y * $dy
                if ($script:DeskCtx.Pinned -or $popupOpen) { $script:DeskCtx.FsReveal = $true }
                elseif ($posTop) { if ($my -le 8) { $script:DeskCtx.FsReveal = $true } elseif ($script:DeskCtx.FsReveal -and $my -gt ($script:DeskCtx.Bar.Height + 24)) { $script:DeskCtx.FsReveal = $false } }
                else { if ($my -ge ($scrH - 10)) { $script:DeskCtx.FsReveal = $true } elseif ($script:DeskCtx.FsReveal -and $my -lt ($scrH - $script:DeskCtx.Bar.Height - 84)) { $script:DeskCtx.FsReveal = $false } }

                if ($script:DeskCtx.FsReveal -and ($isDeskActive -or $script:DeskCtx.Pinned)) {
                    $barW = [Math]::Max(480, [Math]::Min($idealW, $scrW - 24))
                    if ([Math]::Abs($script:DeskCtx.Bar.Width - $barW) -gt 4) { $script:DeskCtx.Bar.Width = $barW }
                    $script:DeskCtx.Bar.Left = ($scrW - $barW) / 2
                    $script:DeskCtx.Bar.Top  = if ($posTop) { 6 } else { $scrH - $script:DeskCtx.Bar.Height - 66 }
                    Set-WinZOrder $bh ([SyncFrameNative]::HWND_TOPMOST)
                    if (-not $script:DeskCtx.Bar.IsHitTestVisible) { $script:DeskCtx.Bar.IsHitTestVisible = $true }
                    if ($script:DeskCtx.Bar.Opacity -ne 1.0) { $script:DeskCtx.Bar.Opacity = 1.0 }
                } else {
                    if ($script:DeskCtx.Bar.Opacity -ne 0.0) { $script:DeskCtx.Bar.Opacity = 0.0 }
                    if ($script:DeskCtx.Bar.IsHitTestVisible) { $script:DeskCtx.Bar.IsHitTestVisible = $false }
                    if ($script:DeskCtx.Bar.Left -gt -2000) { $script:DeskCtx.Bar.Left = -4000 }
                }
                if ($showLyricsNow -and ($isDeskActive -or $script:DeskCtx.Pinned)) {
                    $lrcW = [Math]::Min(460, $scrW - 40)
                    if ([Math]::Abs($lw.Width - $lrcW) -gt 4) { $lw.Width = $lrcW }
                    $lw.Left = ($scrW - $lrcW) / 2
                    $lw.Top  = if ($script:DeskCtx.FsReveal) { if ($posTop) { $script:DeskCtx.Bar.Top + $script:DeskCtx.Bar.Height + 6 } else { $script:DeskCtx.Bar.Top - [Math]::Max(42,$lw.ActualHeight) - 6 } } else { if ($posTop) { 10 } else { $scrH - [Math]::Max(42,$lw.ActualHeight) - 18 } }
                    Set-WinZOrder $lh ([SyncFrameNative]::HWND_TOPMOST)
                    if ($lw.Opacity -ne 1.0) { $lw.Opacity = 1.0 }
                } elseif ($lw -and $lw.Opacity -ne 0.0) { $lw.Opacity = 0.0; $lw.Left = -4000 }
                return
            }

            if ($script:DeskCtx.Bar.Opacity -ne 1.0) { $script:DeskCtx.Bar.Opacity = 1.0 }
            if (-not $script:DeskCtx.Bar.IsHitTestVisible) { $script:DeskCtx.Bar.IsHitTestVisible = $true }
            if ($bh -ne [IntPtr]::Zero) {
                [SyncFrameFastDrag]::SyncOverlayZOrder($bh, $h, [bool]$script:DeskCtx.Pinned, [bool]$isDeskActive, [bool]$popupOpen)
                $script:DeskCtx.LastFg = $fg
            }

            $barW = [Math]::Max(450, [Math]::Min($winW - 14, [Math]::Min($idealW, $wa.Width - 16)))
            if ([Math]::Abs($script:DeskCtx.Bar.Width - $barW) -gt 3) { $script:DeskCtx.Bar.Width = $barW }
            $barH = 46

            $tx = [Math]::Max($wa.Left + 4, [Math]::Min($wa.Right - $barW - 4, $winL + (($winW - $barW) / 2)))
            $safeBot = if ($wa.Bottom -ge ($scrH - 4)) { $scrH - $barH - 56 } else { $wa.Bottom - $barH - 6 }
            $ty = if ($posTop) { $off = if ($script:Cfg.Borderless) { 6 } else { 34 }; [Math]::Max($wa.Top + 4, [Math]::Min($wa.Bottom - $barH - 4, $winT + $off)) } else { [Math]::Max($wa.Top + 4, [Math]::Min($safeBot, $winB - $barH - 8)) }
            if ([Math]::Abs($script:DeskCtx.Bar.Left - $tx) -gt 1) { $script:DeskCtx.Bar.Left = $tx }
            if ([Math]::Abs($script:DeskCtx.Bar.Top  - $ty) -gt 1) { $script:DeskCtx.Bar.Top  = $ty }

            # همگام‌سازی موقعیت و Z-Order کپسول متن آهنگ
            if ($showLyricsNow) {
                $lrcW = [Math]::Max(280, [Math]::Min(440, $barW - 40))
                if ([Math]::Abs($lw.Width - $lrcW) -gt 3) { $lw.Width = $lrcW }
                $lx = $tx + (($barW - $lrcW) / 2)
                $lH = if ($lw.ActualHeight -gt 10) { $lw.ActualHeight } else { 40 }
                $ly = if ($posTop) { $ty + $barH + 5 } else { $ty - $lH - 5 }
                if ([Math]::Abs($lw.Left - $lx) -gt 1) { $lw.Left = $lx }
                if ([Math]::Abs($lw.Top  - $ly) -gt 1) { $lw.Top  = $ly }
                if ($lw.Opacity -ne 1.0) { $lw.Opacity = 1.0 }
                if ($lh -ne [IntPtr]::Zero) { [SyncFrameFastDrag]::SyncOverlayZOrder($lh, $h, [bool]$script:DeskCtx.Pinned, [bool]$isDeskActive, [bool]$popupOpen) }
            } elseif ($lw -and $lw.Opacity -ne 0.0) {
                $lw.Opacity = 0.0; $lw.Left = -4000
            }
        } catch {}
    })

    # Polling یکپارچه و سبک پس‌زمینه (باتری + وای‌فای + موزیک زنده + تماس/اعلان)
    $script:PollTimer = New-Object System.Windows.Threading.DispatcherTimer
    $script:PollTimer.Interval = [TimeSpan]::FromMilliseconds(550)
    $script:PollTimer.Add_Tick({
        try {
            if ($null -eq $script:DeskCtx) { return }
            if ($null -ne $script:DeskCtx.BgPollJob) {
                $col = Try-CollectBgAdb $script:DeskCtx.BgPollJob
                if (-not $col.Done) { return }
                $script:DeskCtx.BgPollJob = $null; $raw = $col.Output
                if (-not [string]::IsNullOrWhiteSpace($raw)) {
                    $pMs  = $raw.IndexOf("___PH_MS___")
                    $pDnf = $raw.IndexOf("___PH_DNF___")
                    $stRaw  = if ($pMs  -gt 0) { $raw.Substring(0, $pMs) } else { $raw }
                    $msRaw  = if ($pMs  -ge 0 -and $pDnf -gt $pMs) { $raw.Substring($pMs + 11, $pDnf - $pMs - 11) } else { "" }
                    $dnfRaw = if ($pDnf -ge 0) { $raw.Substring($pDnf + 12) } else { "" }

                    $st = Parse-DesktopStatusRaw $stRaw; $script:DeskCtx.Status = $st
                    $script:DeskCtx.TxtBatCtrl.Text     = "$(if($st.Charging){'⚡'}else{''})$($st.Bat)%"
                    $script:DeskCtx.TxtWifiCtrl.Opacity = if ($st.Wifi) { 1.0 } else { 0.35 }
                    if ($script:DeskCtx.WasLocked -and -not $st.Locked) { Recover-DesktopDisplay $false }
                    $script:DeskCtx.WasLocked = $st.Locked

                    if (-not [string]::IsNullOrWhiteSpace($msRaw)) {
                        $msObj = Parse-MediaStateRaw $msRaw
                        Apply-DynMediaState $msObj
                        if ($script:AudioCtx -and $script:AudioCtx.Win.IsVisible) { Apply-AudioStateToUI $msObj $null }
                    }
                    if (-not [string]::IsNullOrWhiteSpace($dnfRaw)) { Apply-DiffNotifRawResult $dnfRaw }
                }
            }
            if ($null -eq $script:DeskCtx.BgPollJob -and ([DateTime]::Now - $script:DeskCtx.LastBgPollAt).TotalSeconds -ge 3.5) {
                $script:DeskCtx.LastBgPollAt = [DateTime]::Now
                $wantNf = ($script:Cfg.WinNotif -or ($script:SyncCtx -ne $null -and $script:SyncCtx.Win.IsVisible))
                $script:DeskCtx.BgPollJob = Start-BgAdbShell $script:Target (Build-DeskBgPollScript $wantNf) 3500
            }
        } catch {}
    })

    $bar.Add_Loaded({
        $script:DeskCtx.TxtBatCtrl.Text = "$(if($initSt.Charging){'⚡'}else{''})$($initSt.Bat)%"
        Ensure-DeskAuraFrame
        if ($script:Cfg.DeskShowLyrics) { Ensure-DeskLyricsPill }
        $script:DeskCtx.LrcTimer.Start()
        $script:DockTimer.Start(); $script:PollTimer.Start()
    })
    $bar.Add_Closed({
        $script:DockTimer.Stop(); $script:PollTimer.Stop()
        if ($script:DeskCtx.LrcTimer)     { try { $script:DeskCtx.LrcTimer.Stop() } catch {} }
        if ($script:DeskCtx.VolSendTimer) { try { $script:DeskCtx.VolSendTimer.Stop() } catch {} }
        if ($script:DeskCtx.BgPollJob) { Stop-BgAdbJob $script:DeskCtx.BgPollJob; $script:DeskCtx.BgPollJob = $null }

        $hadScrOff = ($script:DeskCtx.PhoneScrOff -or $script:ScreenTurnedOff)

        foreach ($w in @($script:DeskCtx.QsWin, $script:DeskCtx.ResWin, $script:DeskCtx.LyricsWin, $script:DeskWallWinRef, $script:DeskAuraWinRef, $script:FaWin)) {
            if ($w) { try { $w.Close() } catch {} }
        }
        $script:DeskWallWinRef = $null; $script:DeskAuraWinRef = $null
        if ($script:AudioCtx) { try { if ($script:AudioCtx.LrcTimer) { $script:AudioCtx.LrcTimer.Stop() }; if ($script:AudioCtx.AuxTimer) { $script:AudioCtx.AuxTimer.Stop() }; if ($script:AudioCtx.VolTimer) { $script:AudioCtx.VolTimer.Stop() }; $script:AudioCtx.Win.Close() } catch {} }
        if ($script:SyncCtx)  { try { $script:SyncCtx.Win.Close() } catch {} }
        $script:AudioCtx = $null; $script:SyncCtx = $null; $script:LastNotifSig = ""; $script:FaWin = $null; $script:DeskCtx = $null

        Stop-ScrcpySafe
        if ($hadScrOff) { Restore-PhoneScreenSync; $script:ScreenTurnedOff = $false }
    })
    $bar.ShowDialog() | Out-Null
    return $script:NextAction
}
#--- [/SUB-09.3] ---
#=== [/PART-09] ===

#=== [PART-10: INTERACTIVE SETUP WIZARD & AI HANDOFF GUIDE] ===
#--- [SUB-10.1: REDESIGNED INTERACTIVE SETUP WIZARD (1-CLICK AUTO USB + CUSTOM PORT)] ---
function Show-SetupWizard([string]$curIp) {
    $T = Get-ThemeTokens; $fa = ($script:Cfg.Lang -eq "FA")
    $script:WizSelectedIp = ""
    $sc = Detect-ScrcpyCapabilities
    $adbOk = (Test-Path $script:AdbPath)
    $scrOk = (Test-Path $script:ScrcpyPath)
    $defPort = if ($script:Cfg -and $script:Cfg.DefaultPort -ge 1024 -and $script:Cfg.DefaultPort -le 65535) { [int]$script:Cfg.DefaultPort } else { 5555 }

    $icoWiz  = Get-PhoneHubIconXaml "Wizard"  16 $T.Primary 1.9
    $icoUsb  = Get-PhoneHubIconXaml "Usb"     18 $T.OnPrimary 2.0
    $icoScan = Get-PhoneHubIconXaml "Scan"    14 $T.Primary 1.9
    $icoCl   = Get-PhoneHubIconXaml "Close"   11 $T.OnErrCont 2.0

    [xml]$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="SyncFrame Setup Wizard" Width="540" SizeToContent="Height"
        WindowStartupLocation="CenterScreen" WindowStyle="None"
        AllowsTransparency="True" Background="Transparent" Topmost="True"
        FontFamily="Segoe UI, Tahoma">
    <Border CornerRadius="$($T.CardRadius)" BorderThickness="1.3" Padding="18">
        <Border.Background>
            <LinearGradientBrush StartPoint="0,0" EndPoint="1,1">
                <GradientStop Color="$($T.WinBg)" Offset="0"/><GradientStop Color="$($T.WinBg2)" Offset="1"/>
            </LinearGradientBrush>
        </Border.Background>
        <Border.BorderBrush>
            <LinearGradientBrush StartPoint="0,0" EndPoint="1,1">
                <GradientStop Color="$($T.WinBorder)" Offset="0"/><GradientStop Color="$($T.WinBorder2)" Offset="1"/>
            </LinearGradientBrush>
        </Border.BorderBrush>
        <Border.Effect><DropShadowEffect BlurRadius="28" ShadowDepth="6" Opacity="0.6" Color="Black"/></Border.Effect>
        <Border.Resources>
            <Style x:Key="WBtn" TargetType="Button">
                <Setter Property="Height" Value="35"/><Setter Property="BorderThickness" Value="0"/><Setter Property="FontSize" Value="10.8"/><Setter Property="FontWeight" Value="SemiBold"/><Setter Property="Cursor" Value="Hand"/>
                <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button">
                    <Border Background="{TemplateBinding Background}" CornerRadius="12" Padding="12,0">
                        <Grid><Border x:Name="hov" Background="#22FFFFFF" CornerRadius="12" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid>
                    </Border>
                    <ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers>
                </ControlTemplate></Setter.Value></Setter>
            </Style>
            <Style x:Key="ChipBtn" TargetType="Button">
                <Setter Property="Height" Value="27"/><Setter Property="Padding" Value="10,0"/><Setter Property="Margin" Value="0,0,6,6"/>
                <Setter Property="Background" Value="$($T.SurfaceHigh)"/><Setter Property="Foreground" Value="$($T.OnSurface)"/>
                <Setter Property="BorderThickness" Value="0.8"/><Setter Property="BorderBrush" Value="$($T.WinBorder)"/><Setter Property="FontSize" Value="10.2"/><Setter Property="Cursor" Value="Hand"/>
                <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button">
                    <Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="11" Padding="{TemplateBinding Padding}">
                        <Grid><Border x:Name="hov" Background="#22FFFFFF" CornerRadius="11" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid>
                    </Border>
                    <ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers>
                </ControlTemplate></Setter.Value></Setter>
            </Style>
        </Border.Resources>
        <StackPanel x:Name="WizRoot">
            <!-- هدر ویزارد + وضعیت ابزارها -->
            <Grid Margin="0,0,0,12" Cursor="SizeAll">
                <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                    <Border Width="32" Height="32" CornerRadius="11" Background="$($T.SurfaceHigh)" Margin="0,0,9,0"><Grid HorizontalAlignment="Center" VerticalAlignment="Center">$icoWiz</Grid></Border>
                    <StackPanel VerticalAlignment="Center">
                        <TextBlock x:Name="LblWizTitle" Foreground="$($T.OnSurface)" FontSize="14.5" FontWeight="Bold"/>
                        <StackPanel Orientation="Horizontal" Margin="0,2,0,0">
                            <TextBlock x:Name="BdgAdb"  Foreground="$($T.Primary)" FontSize="9.2" FontWeight="SemiBold" Margin="0,0,8,0"/>
                            <TextBlock x:Name="BdgScr"  Foreground="$($T.Primary)" FontSize="9.2" FontWeight="SemiBold" Margin="0,0,8,0"/>
                            <TextBlock x:Name="BdgCaps" Foreground="$($T.OnSurfaceVar)" FontSize="9" Opacity="0.82"/>
                        </StackPanel>
                    </StackPanel>
                </StackPanel>
                <Button x:Name="BtnClose" HorizontalAlignment="Right" Width="28" Height="28" Background="$($T.ErrCont)" Style="{StaticResource WBtn}" Padding="0">$icoCl</Button>
            </Grid>

            <!-- کارت ۱ (اصلی): اتصال تمام‌خودکار با کابل USB + انتخاب پورت سفارشی -->
            <Border x:Name="BoxUsb" Background="$($T.SurfaceCont)" BorderBrush="$($T.WinBorder2)" BorderThickness="1" CornerRadius="16" Padding="14,12" Margin="0,0,0,10">
                <StackPanel>
                    <TextBlock x:Name="LblSecUsb" Foreground="$($T.Primary)" FontSize="11.5" FontWeight="Bold" Margin="0,0,0,4"/>
                    <TextBlock x:Name="LblWizGuide" Foreground="$($T.OnSurfaceVar)" FontSize="9.8" TextWrapping="Wrap" Margin="0,0,0,10" Opacity="0.9"/>

                    <Grid Margin="0,0,0,8">
                        <Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="8"/><ColumnDefinition Width="118"/></Grid.ColumnDefinitions>
                        <Button x:Name="BtnUsbAuto" Grid.Column="0" Height="42" Background="$($T.Primary)" Foreground="$($T.OnPrimary)" Style="{StaticResource WBtn}">
                            <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                                <Grid Margin="0,0,8,0" VerticalAlignment="Center">$icoUsb</Grid>
                                <TextBlock x:Name="TxtUsbAutoLbl" FontSize="11.5" FontWeight="Bold" VerticalAlignment="Center"/>
                            </StackPanel>
                        </Button>
                        <Border Grid.Column="2" Background="$($T.SurfaceLow)" BorderBrush="$($T.WinBorder2)" BorderThickness="0.9" CornerRadius="12" Padding="8,3">
                            <StackPanel VerticalAlignment="Center">
                                <TextBlock x:Name="LblPortTag" Foreground="$($T.OnSurfaceVar)" FontSize="8.5" Opacity="0.8"/>
                                <TextBox x:Name="TxtUsbPort" Text="$defPort" Background="Transparent" Foreground="$($T.Primary)" BorderThickness="0" FontSize="13" FontWeight="Bold" CaretBrush="$($T.Primary)" Padding="0"/>
                            </StackPanel>
                        </Border>
                    </Grid>

                    <!-- نشانگر مراحل خودکار -->
                    <Border Background="$($T.SurfaceLow)" CornerRadius="10" Padding="9,6" Margin="0,0,0,6">
                        <TextBlock x:Name="TxtAutoSteps" Foreground="$($T.OnSurfaceVar)" FontSize="9.5" TextWrapping="Wrap"/>
                    </Border>

                    <StackPanel x:Name="FoundBox" Visibility="Collapsed" Margin="0,4,0,0">
                        <TextBlock x:Name="LblFoundList" Foreground="$($T.OnSurfaceVar)" FontSize="9.5" Margin="0,0,0,4"/>
                        <WrapPanel x:Name="FoundChips"/>
                    </StackPanel>
                </StackPanel>
            </Border>

            <!-- کارت ۲: اتصال بی‌سیم بدون کابل (Android 11+ Pair) + اسکن شبکه -->
            <Border x:Name="BoxPair" Background="$($T.SurfaceCont)" BorderBrush="$($T.WinBorder2)" BorderThickness="0.8" CornerRadius="15" Padding="12,10" Margin="0,0,0,10">
                <StackPanel>
                    <DockPanel Margin="0,0,0,7">
                        <Button x:Name="BtnLanScan" DockPanel.Dock="Right" Height="27" Background="$($T.SurfaceHigh)" Foreground="$($T.OnSurface)" Style="{StaticResource WBtn}" Padding="9,0">
                            <StackPanel Orientation="Horizontal"><Grid Margin="0,0,5,0" VerticalAlignment="Center">$icoScan</Grid><TextBlock x:Name="TxtLanScanLbl" FontSize="9.8" VerticalAlignment="Center"/></StackPanel>
                        </Button>
                        <TextBlock x:Name="LblSecPair" Foreground="$($T.OnSurface)" FontSize="10.8" FontWeight="SemiBold" VerticalAlignment="Center"/>
                    </DockPanel>
                    <Grid>
                        <Grid.ColumnDefinitions><ColumnDefinition Width="1.5*"/><ColumnDefinition Width="6"/><ColumnDefinition Width="0.9*"/><ColumnDefinition Width="6"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
                        <TextBox x:Name="TxtPairAddr" Grid.Column="0" Height="32" Background="$($T.SurfaceLow)" Foreground="$($T.OnSurface)" BorderBrush="$($T.WinBorder2)" BorderThickness="0.9" Padding="9,5" FontSize="11" VerticalContentAlignment="Center"><TextBox.Resources><Style TargetType="Border"><Setter Property="CornerRadius" Value="10"/></Style></TextBox.Resources></TextBox>
                        <TextBox x:Name="TxtPairCode" Grid.Column="2" Height="32" Background="$($T.SurfaceLow)" Foreground="$($T.OnSurface)" BorderBrush="$($T.WinBorder2)" BorderThickness="0.9" Padding="9,5" FontSize="11" VerticalContentAlignment="Center"><TextBox.Resources><Style TargetType="Border"><Setter Property="CornerRadius" Value="10"/></Style></TextBox.Resources></TextBox>
                        <Button  x:Name="BtnDoPair"   Grid.Column="4" Height="32" Background="$($T.PrimaryCont)" Foreground="$($T.OnPrimaryCont)" Style="{StaticResource WBtn}"/>
                    </Grid>
                </StackPanel>
            </Border>

            <!-- کارت ۳: آدرس نهایی اتصال + تست و تایید -->
            <Border Background="$($T.SurfaceCont)" BorderBrush="$($T.WinBorder2)" BorderThickness="0.8" CornerRadius="15" Padding="12,10">
                <StackPanel>
                    <TextBlock x:Name="LblConnAddr" Foreground="$($T.OnSurfaceVar)" FontSize="10" Margin="2,0,2,5"/>
                    <Grid Margin="0,0,0,8">
                        <Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="7"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
                        <TextBox x:Name="TxtConnAddr" Grid.Column="0" Height="34" Background="$($T.SurfaceLow)" Foreground="$($T.Primary)" BorderBrush="$($T.WinBorder2)" BorderThickness="1" Padding="10,6" FontSize="12.5" FontWeight="SemiBold" VerticalContentAlignment="Center"><TextBox.Resources><Style TargetType="Border"><Setter Property="CornerRadius" Value="11"/></Style></TextBox.Resources></TextBox>
                        <Button  x:Name="BtnTestConn" Grid.Column="2" Height="34" Background="$($T.SurfaceHigh)" Foreground="$($T.OnSurface)" Style="{StaticResource WBtn}"/>
                    </Grid>
                    <TextBlock x:Name="TxtWizOut" Foreground="$($T.Primary)" FontSize="10" TextWrapping="Wrap" Margin="2,0,2,8"/>
                    <Button x:Name="BtnUseAndClose" Height="36" Background="$($T.Primary)" Foreground="$($T.OnPrimary)" Style="{StaticResource WBtn}" FontSize="11.2" FontWeight="Bold"/>
                </StackPanel>
            </Border>
        </StackPanel>
    </Border>
</Window>
"@
    $ww = [Windows.Markup.XamlReader]::Load((New-Object System.Xml.XmlNodeReader $xaml))
    Apply-WindowGlass $ww
    $script:WizWin = $ww
    $ww.Add_MouseLeftButtonDown({ Safe-DragWindow $script:WizWin $_.OriginalSource })

    $ww.FindName("LblWizTitle").Text       = $script:L.WizTitle
    $ww.FindName("BdgAdb").Text            = if ($adbOk) { "✓ ADB" } else { "✕ ADB" }
    $ww.FindName("BdgScr").Text            = if ($scrOk) { "✓ scrcpy $($sc.Version)" } else { "✕ scrcpy" }
    $ww.FindName("BdgCaps").Text           = "UHID=$($sc.HasUhid) • DeX=$($sc.HasNewDisplay)"
    foreach ($bn in @("BoxUsb","BoxPair")) { $ww.FindName($bn).FlowDirection = $script:L.Dir }
    $ww.FindName("LblSecUsb").Text         = if ($fa) { "راه‌اندازی تمام‌خودکار با کابل USB (فقط کابل را وصل کن)" } else { "1-Click Automatic USB Setup (Just Plug Cable)" }
    $ww.FindName("LblWizGuide").Text       = $script:L.WizGuide
    $ww.FindName("TxtUsbAutoLbl").Text     = if ($fa) { "راه‌اندازی خودکار با کابل USB" } else { "Auto-Setup Over USB Cable" }
    $ww.FindName("LblPortTag").Text        = if ($fa) { "پورت شبکه (TCP)" } else { "TCP Port" }
    $ww.FindName("TxtAutoSteps").Text      = if ($fa) { "مراحل خودکار: ۱) شناسایی USB  ➔  ۲) خواندن IP گوشی  ➔  ۳) فعال‌سازی پورت انتخابی  ➔  ۴) اتصال بی‌سیم و بررسی سازگاری" } else { "Auto Steps: 1) Detect USB  ->  2) Read Phone Wi-Fi IP  ->  3) Enable Custom Port  ->  4) Connect Wirelessly & Verify" }
    $ww.FindName("TxtLanScanLbl").Text     = $script:L.WizScanBtn
    $ww.FindName("LblFoundList").Text      = $script:L.WizFoundList
    $ww.FindName("LblSecPair").Text        = $script:L.WizSecPair
    $ww.FindName("TxtPairAddr").ToolTip    = $script:L.WizPairAddr
    $ww.FindName("TxtPairCode").ToolTip    = $script:L.WizPairCode
    $ww.FindName("BtnDoPair").Content      = $script:L.WizPairBtn
    $ww.FindName("LblConnAddr").Text       = $script:L.WizConnLbl
    $ww.FindName("BtnTestConn").Content    = $script:L.WizConnBtn
    $ww.FindName("BtnUseAndClose").Content = $script:L.WizUseBtn
    $ww.FindName("TxtConnAddr").Text       = $curIp
    $ww.FindName("TxtWizOut").FlowDirection = $script:L.Dir
    $ww.FindName("TxtWizOut").Text         = if ($script:DeviceCaps.Detected) { Get-DeviceCapsSummary } else { $script:L.Ready }

    $ww.FindName("BtnClose").Add_Click({ $script:WizWin.Close() })

    function script:Get-WizardPort {
        $rawP = $script:WizWin.FindName("TxtUsbPort").Text.Trim()
        if ($rawP -match '^\d{4,5}$') {
            $pv = [int]$rawP
            if ($pv -ge 1024 -and $pv -le 65535) {
                $script:Cfg.DefaultPort = $pv; Save-ConfigDebounced
                return $pv
            }
        }
        $script:WizWin.FindName("TxtUsbPort").Text = "5555"
        return 5555
    }

    function script:Populate-WizDevices($devs) {
        $fb = $script:WizWin.FindName("FoundBox")
        $fc = $script:WizWin.FindName("FoundChips")
        $fc.Children.Clear()
        if ($null -eq $devs -or $devs.Count -eq 0) { $fb.Visibility = "Collapsed"; return }
        $fb.Visibility = "Visible"
        $chipStyle = $script:WizWin.Content.Resources["ChipBtn"]
        foreach ($d in $devs) {
            $b = New-Object System.Windows.Controls.Button
            $b.Content = $d.Display; $b.Tag = $d.Addr; $b.Style = $chipStyle
            $b.Add_Click({
                param($s,$e)
                $script:WizWin.FindName("TxtConnAddr").Text = [string]$s.Tag
                $script:WizWin.FindName("TxtWizOut").Text   = "$($script:L.ScanFound) $($s.Tag)"
            })
            [void]$fc.Children.Add($b)
        }
    }

    # راه‌اندازی کامل و خودکار تنها با اتصال کابل USB و پورت دلخواه کاربر
    $ww.FindName("BtnUsbAuto").Add_Click({
        try {
            $port = Get-WizardPort
            $faW  = ($script:Cfg.Lang -eq "FA")
            $stT  = $script:WizWin.FindName("TxtAutoSteps")
            $outT = $script:WizWin.FindName("TxtWizOut")
            $stT.Text = if ($faW) { "⏳ مرحله ۱/۴: در حال بررسی اتصال کابل USB..." } else { "⏳ Step 1/4: Checking USB connection..." }
            $outT.Text = $script:L.ScanBusy
            [System.Windows.Forms.Application]::DoEvents()

            $rawDev = Invoke-AdbSync "devices" 2500
            if ($rawDev -match 'unauthorized') {
                $stT.Text = if ($faW) { "⚠ روی صفحه گوشی پیام Allow USB Debugging را تأیید (Always allow) کنید و دوباره بزنید." } else { "⚠ Tap Allow USB Debugging on your phone screen and try again." }
                $outT.Text = $script:L.WizNoUsb
                return
            }

            $usbSer = ""
            foreach ($line in ($rawDev -split "`r?`n")) {
                $l = $line.Trim()
                if ($l -match '^([A-Za-z0-9._-]+)\s+device$' -and $l -notmatch 'emulator-' -and $l -notmatch ':') {
                    $usbSer = $Matches[1]; break
                }
            }
            if ([string]::IsNullOrWhiteSpace($usbSer)) {
                $devs = Find-LanDevices; Populate-WizDevices $devs
                $stT.Text = if ($faW) { "✕ گوشی با کابل USB شناسایی نشد (کابل دیتا و روشن بودن USB Debugging را چک کنید)." } else { "✕ No USB device found (check data cable & USB Debugging)." }
                $outT.Text = $script:L.WizNoUsb
                return
            }

            $stT.Text = if ($faW) { "⏳ مرحله ۲/۴: در حال خواندن آی‌پی وای‌فای گوشی..." } else { "⏳ Step 2/4: Reading phone Wi-Fi IP..." }
            [System.Windows.Forms.Application]::DoEvents()
            $ipOut = Invoke-AdbSync "-s $usbSer shell `"ip route 2>/dev/null; ip addr show wlan0 2>/dev/null`"" 2000
            $foundIp = ""
            if ($ipOut -match 'src\s+(\d{1,3}(?:\.\d{1,3}){3})')      { $foundIp = $Matches[1] }
            elseif ($ipOut -match 'inet\s+(\d{1,3}(?:\.\d{1,3}){3})/') { $foundIp = $Matches[1] }
            if ([string]::IsNullOrWhiteSpace($foundIp)) {
                $stT.Text = if ($faW) { "✕ آی‌پی وای‌فای گوشی پیدا نشد — مطمئن شوید گوشی به همان وای‌فای سیستم متصل است." } else { "✕ Phone Wi-Fi IP not found — connect phone to the same Wi-Fi network." }
                return
            }

            $stT.Text = if ($faW) { "⏳ مرحله ۳/۴: فعال‌سازی ADB بی‌سیم روی پورت $port..." } else { "⏳ Step 3/4: Enabling Wireless ADB on port $port..." }
            [System.Windows.Forms.Application]::DoEvents()
            Invoke-AdbSync "-s $usbSer tcpip $port" 3000 | Out-Null
            Start-Sleep -Milliseconds 850

            $targetAddr = if ($port -eq 5555) { $foundIp } else { "${foundIp}:${port}" }
            $fullTgt    = "${foundIp}:${port}"
            $stT.Text = if ($faW) { "⏳ مرحله ۴/۴: اتصال بی‌سیم به $fullTgt و تست سازگاری..." } else { "⏳ Step 4/4: Connecting wirelessly to $fullTgt..." }
            [System.Windows.Forms.Application]::DoEvents()

            $connOk = Ensure-AdbConnected $fullTgt
            $script:WizWin.FindName("TxtConnAddr").Text = $targetAddr
            if ($connOk) {
                Detect-DeviceCapabilities $fullTgt $true | Out-Null
                $stT.Text = if ($faW) { "✓ همه‌چیز آماده است! اکنون می‌توانید کابل USB را جدا کنید و روی «استفاده از این آدرس» بزنید." } else { "✓ Ready! You can unplug the USB cable now and click Use This Address." }
                $outT.Text = "✓ $fullTgt`r`n$(Get-DeviceCapsSummary)"
            } else {
                $stT.Text = if ($faW) { "⚠ پورت $port فعال شد اما اتصال وای‌فای برقرار نشد — فایروال ویندوز و یکسان بودن شبکه وای‌فای را چک کنید." } else { "⚠ Port $port enabled, but Wi-Fi connect failed — check same Wi-Fi & firewall." }
                $outT.Text = "Target: $fullTgt"
            }
            Populate-WizDevices (Find-LanDevices)
        } catch { Write-PhoneHubException "WizUsb" $_ $false; $script:WizWin.FindName("TxtWizOut").Text = $_.Exception.Message }
    })

    $ww.FindName("BtnLanScan").Add_Click({
        try {
            $script:WizWin.FindName("TxtWizOut").Text = $script:L.ScanBusy
            [System.Windows.Forms.Application]::DoEvents()
            $devs = Find-LanDevices
            Populate-WizDevices $devs
            if ($devs.Count -gt 0) {
                $script:WizWin.FindName("TxtConnAddr").Text = $devs[0].Addr
                $script:WizWin.FindName("TxtWizOut").Text   = "$($script:L.ScanFound) $($devs[0].Display)"
            } else { $script:WizWin.FindName("TxtWizOut").Text = $script:L.ScanNone }
        } catch { Write-PhoneHubException "WizScan" $_ $false; $script:WizWin.FindName("TxtWizOut").Text = $_.Exception.Message }
    })

    $ww.FindName("BtnDoPair").Add_Click({
        try {
            $pAddr = $script:WizWin.FindName("TxtPairAddr").Text.Trim()
            $pCode = $script:WizWin.FindName("TxtPairCode").Text.Trim()
            if ([string]::IsNullOrWhiteSpace($pAddr) -or [string]::IsNullOrWhiteSpace($pCode)) {
                $script:WizWin.FindName("TxtWizOut").Text = $script:L.WizPairNeed; return
            }
            $script:WizWin.FindName("TxtWizOut").Text = "..."
            [System.Windows.Forms.Application]::DoEvents()
            $res = (Invoke-AdbSync "pair $pAddr $pCode" 5000).Trim()
            $script:WizWin.FindName("TxtWizOut").Text = if ($res) { $res } else { "Pair finished — enter Connect IP:Port below." }
            $devs = Find-LanDevices
            if ($devs.Count -gt 0) {
                Populate-WizDevices $devs
                $script:WizWin.FindName("TxtConnAddr").Text = $devs[0].Addr
            }
        } catch { Write-PhoneHubException "WizPair" $_ $false; $script:WizWin.FindName("TxtWizOut").Text = $_.Exception.Message }
    })

    $ww.FindName("BtnTestConn").Add_Click({
        try {
            $a = $script:WizWin.FindName("TxtConnAddr").Text.Trim()
            if ($a -notmatch '^\d{1,3}(?:\.\d{1,3}){3}(?::\d{1,5})?$') { $script:WizWin.FindName("TxtWizOut").Text = $script:L.BadIp; return }
            $port = Get-WizardPort
            $tgt = if ($a -match ':\d+$') { $a } else { "${a}:${port}" }
            $script:WizWin.FindName("TxtWizOut").Text = "..."
            [System.Windows.Forms.Application]::DoEvents()
            $cRes = (Invoke-AdbSync "connect $tgt" 3000).Trim()
            Detect-DeviceCapabilities $tgt $true | Out-Null
            $script:WizWin.FindName("TxtWizOut").Text = "$cRes`r`n$(Get-DeviceCapsSummary)"
        } catch { Write-PhoneHubException "WizTest" $_ $false; $script:WizWin.FindName("TxtWizOut").Text = $_.Exception.Message }
    })

    $ww.FindName("BtnUseAndClose").Add_Click({
        $a = $script:WizWin.FindName("TxtConnAddr").Text.Trim()
        if ($a -match '^\d{1,3}(?:\.\d{1,3}){3}(?::\d{1,5})?$') {
            $script:WizSelectedIp = $a
            $script:WizWin.Close()
        } else { $script:WizWin.FindName("TxtWizOut").Text = $script:L.BadIp }
    })

    $ww.ShowDialog() | Out-Null
    $script:WizWin = $null
    return $script:WizSelectedIp
}
#--- [/SUB-10.1] ---

#--- [SUB-10.2: AI HANDOFF GUIDE GENERATOR (ID-BASED MODULE MAP)] ---
function Get-PhoneHubLiveCodeMap {
    $sb = New-Object System.Text.StringBuilder
    try {
        if (-not (Test-Path $global:ScriptFile)) { return "(Script file not found)" }
        $lines = [IO.File]::ReadAllLines($global:ScriptFile, [Text.Encoding]::UTF8)
        $maxPart = 0; $fnTotal = 0
        for ($i = 0; $i -lt $lines.Length; $i++) {
            $ln = $lines[$i]
            if ($ln -match '^\s*#===\s*\[(PART-(\d{2})(?:[^]]*))\]\s*===') {
                $num = [int]$Matches[2]; if ($num -gt $maxPart) { $maxPart = $num }
                [void]$sb.AppendLine(("  - [{0}]" -f $Matches[1].Trim()))
            } elseif ($ln -match '^\s*#---\s*\[(SUB-\d{2}\.\d+(?:[^]]*))\]\s*---') {
                [void]$sb.AppendLine(("      * [{0}]" -f $Matches[1].Trim()))
            } elseif ($ln -match '^\s*#===\s*\[EXTENSION-SLOT\]\s*===\s*$') {
                [void]$sb.AppendLine("  - [EXTENSION-SLOT] <-- new PART-XX blocks auto-insert here")
            } elseif ($ln -match '^function\s+(?:script:)?[A-Za-z0-9_-]+') {
                $fnTotal++
            }
        }
        [void]$sb.AppendLine(("  -> Functions: {0} | Next Available Module ID: PART-{1:D2}" -f $fnTotal, ($maxPart + 1)))
    } catch {
        [void]$sb.AppendLine("  (Code map scan error: $($_.Exception.Message))")
    }
    return $sb.ToString().TrimEnd()
}

function Build-PhoneHubAiGuide([bool]$includeDiag = $false) {
    $sc = Detect-ScrcpyCapabilities
    $codeMap = Get-PhoneHubLiveCodeMap
    $fileName = [IO.Path]::GetFileName($global:ScriptFile)
    $sb = New-Object System.Text.StringBuilder

    [void]$sb.AppendLine("======================================================================")
    [void]$sb.AppendLine("  SYNCFRAME $($script:AppVersion) — AI DEVELOPER & DEBUG HANDOFF GUIDE")
    [void]$sb.AppendLine("  Send this prompt TOGETHER with $fileName to any AI assistant.")
    [void]$sb.AppendLine("======================================================================")
    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("## 1. ROLE & GOAL")
    [void]$sb.AppendLine("You are helping the user debug, improve, or add features to **SyncFrame $($script:AppVersion) (Clean Core)** (attached file: $fileName).")
    [void]$sb.AppendLine("Read the attached script carefully before writing code, reply in the user's language (Persian or English),")
    [void]$sb.AppendLine("and output **ready-to-paste self-patcher blocks** that apply cleanly via PhoneHub's built-in Debugger/Patcher.")
    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("## 2. ARCHITECTURE & RUNTIME ENVIRONMENT")
    [void]$sb.AppendLine("- **Single-File Hybrid Script (Zero Duplicate Functions):** Windows Batch (.bat) header + PowerShell 5.1 WPF GUI + ONE unified compiled C# DLL.")
    [void]$sb.AppendLine("- **Unified Native DLL:** SyncFrameCoreV1_1.dll containing SyncFrameNative (Win32, KnownFolders Downloads, hotkeys, HSL, cover art), SyncFrameGlass (DWM rounded BlurBehind), and SyncFrameFastDrag (60FPS Win32 MoveFast/PlaceBehindFast/ClampWindowToWorkArea), and SyncFrameVirtualDrag (IDataObjectAsyncCapability + MTA IStream + direct ADB TCP sync:RECV 8MB ring buffer).")
    [void]$sb.AppendLine("- **External Binaries:** adb.exe + scrcpy.exe (Detected scrcpy: '$($sc.Version)' | H265=$($sc.HasH265) | Flex=$($sc.HasFlexDisplay) | KeepActive=$($sc.HasKeepActive) | NoVdDestroy=$($sc.HasNoVdDestroy) | VdName=$($sc.HasVdName)).")
    [void]$sb.AppendLine("- **Silent Zero-CMD Launcher:** Launch via SyncFrame.vbs (WScript.Shell SW_HIDE) + DetachConsole() + New-HiddenPsi (no CMD window flash on startup, modes, or restart).")
    [void]$sb.AppendLine("- **Persistent Files:** syncframe_config.json (ConfigVersion=11), syncframe_error.log, logs\syncframe_YYYYMMDD.jsonl (structured 7-day rotating JSONL), backups\, wallpapers\, dev\ (Split-Modules.ps1, Build.ps1, Run-PhoneHubTests.ps1).")
    [void]$sb.AppendLine("- **4 Core Modes:** Mirror, Pro Audio Hub (Bitrate/Codec/SampleRate specs, Seek bar, Phone Stream vs PC Direct Cache, Up Next & Session Playlist, cover + bilingual LRC), Sync (modern dashboard + guarded two-way Drag&Drop File Explorer), Desktop (scrcpy 5.1, Dynamic Bar with live mini music player + floating bilingual synced lyrics pill, Windows-Harmony DPI 120/160/1440p/200 (Direct Selector), Windows-Only Backdrop & Ambient Aura Frame (Zero Phone Wallpaper Touch)).")
    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("## 3. LIVE MODULE MAP (ID-BASED — NO DRIFTING LINE NUMBERS)")
    [void]$sb.AppendLine($codeMap)
    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("## 4. BUILT-IN SELF-PATCHER FORMAT (MANDATORY)")
    [void]$sb.AppendLine("1. To **replace an existing block**, wrap the COMPLETE updated block in its exact markers (#--- [SUB-XX.Y: ...] --- ... #--- [/SUB-XX.Y] --- or #=== [PART-XX: ...] === ... #=== [/PART-XX] ===).")
    [void]$sb.AppendLine("2. To **add a new feature**, create a NEW part using the Next Available Module ID from Section 3 (auto-inserts at the extension slot before PART-08).")
    [void]$sb.AppendLine("3. **FORBIDDEN INSIDE PATCHES:** Never emit the literal extension-slot tag or the batch-to-PS separator line inside a patch. Never introduce duplicate function definitions.")
    [void]$sb.AppendLine("4. **KEEP PATCHES COMPACT:** Split large updates into sequential, self-contained patches so output never truncates.")
    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("## 5. CRITICAL ENGINEERING RULES & CONVENTIONS")
    [void]$sb.AppendLine("- **PowerShell 5.1 Only:** No PS7-only operators (no ??, ?., ternary ? :).")
    [void]$sb.AppendLine("- **WPF Event Scope Trap:** Store shared state in `$script:...` or lookup via helpers (`LF`, `SF`).")
    [void]$sb.AppendLine("- **Phase 3 Full Async Engine, FSM & Watchdog:** All 4 modes + File Explorer use RunspacePool (`Start-BgAdbShell`, cancellable `Start-BgAdbCmd` with progress bar) + Diff/Hash notification polling (`Build-DiffNotifShellScript`). Also uses Use `Invoke-AdbRaw` (Success/ExitCode/Output/Error/TimedOut/DurationMs), `Start-BgAdbShell`+`Try-CollectBgAdb` (RunspacePool), `Set-SessionState`, `Start-ScrcpyTracked`, and `Test-ScrcpyWatchdog` (1-retry auto-recovery + stderr capture).")
    [void]$sb.AppendLine("- **Zero-Footprint & Phone Safety (Phase -1):** NEVER mutate global Android settings (`enable_freeform_support`, `lineagesettings`, `show_ime_with_hard_keyboard`, `wm density`, `CONFIGURATION_CHANGED`). Always validate file paths via `Test-SafePhonePath`/`Test-SafeDeletePath` and clean up via `Invoke-ZeroFootprintPhoneCleanup` (cancels status notif, deletes `/data/local/tmp/clip*`, restores display power, kills ADB cleanly).")
    [void]$sb.AppendLine("- **UI Consistency:** Use `Get-ThemeTokens`, `Apply-WindowGlass`, `Get-PhoneHubIconXaml`/`New-PhoneHubIcon`, and FA (RTL) + EN (LTR) strings via `$script:L`.")

    if ($includeDiag) {
        [void]$sb.AppendLine("")
        [void]$sb.AppendLine("## 6. ATTACHED SAFE DIAGNOSTIC SNAPSHOT (MASKED)")
        [void]$sb.AppendLine((Build-SafeDiagnosticReport "").TrimEnd())
    }

    [void]$sb.AppendLine("")
    [void]$sb.AppendLine("======================================================================")
    [void]$sb.AppendLine("MY REQUEST (edit before sending to AI):")
    [void]$sb.AppendLine("[Describe the bug to fix OR the new feature you want to add here]")
    [void]$sb.AppendLine("======================================================================")
    return (Mask-SensitiveText ($sb.ToString()))
}

function Show-AiGuideWindow {
    if ($script:AiGuideWin -ne $null) {
        try {
            if ($script:AiGuideWin.IsVisible) { $script:AiGuideWin.Activate() | Out-Null; return }
            $script:AiGuideWin.Close()
        } catch {}
        $script:AiGuideWin = $null
    }

    $T  = Get-ThemeTokens; $fa = ($script:Cfg.Lang -eq "FA")
    $icoWiz = Get-PhoneHubIconXaml "Wizard"    16 $T.Primary 1.9
    $icoCp  = Get-PhoneHubIconXaml "Clipboard" 14 $T.OnPrimary 1.9
    $icoFld = Get-PhoneHubIconXaml "Folder"    14 $T.OnSurface 1.8
    $icoCl  = Get-PhoneHubIconXaml "Close"     12 $T.OnErrCont 2.0

    [xml]$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="SyncFrame AI Guide" Width="620" Height="560" WindowStartupLocation="CenterScreen" WindowStyle="None"
        AllowsTransparency="True" Background="Transparent" Topmost="True" ShowInTaskbar="False" FontFamily="Segoe UI, Tahoma">
<Border CornerRadius="$($T.CardRadius)" BorderThickness="1.2" Padding="18,15">
<Border.Background><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBg)" Offset="0"/><GradientStop Color="$($T.WinBg2)" Offset="1"/></LinearGradientBrush></Border.Background>
<Border.BorderBrush><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBorder)" Offset="0"/><GradientStop Color="$($T.WinBorder2)" Offset="1"/></LinearGradientBrush></Border.BorderBrush>
<Border.Effect><DropShadowEffect BlurRadius="28" ShadowDepth="6" Opacity="0.58" Color="Black"/></Border.Effect>
<Border.Resources>
<Style x:Key="ABtn" TargetType="Button"><Setter Property="Height" Value="36"/><Setter Property="BorderThickness" Value="0"/><Setter Property="FontSize" Value="11"/><Setter Property="FontWeight" Value="SemiBold"/><Setter Property="Cursor" Value="Hand"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" CornerRadius="13" Padding="12,0"><Grid><Border x:Name="hov" Background="#22FFFFFF" CornerRadius="13" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key="SwOpt" TargetType="CheckBox"><Setter Property="Foreground" Value="$($T.OnSurface)"/><Setter Property="FontSize" Value="10.8"/><Setter Property="Cursor" Value="Hand"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="CheckBox"><Border Background="Transparent" CornerRadius="10" Padding="4,3"><DockPanel LastChildFill="True"><Border x:Name="trk" DockPanel.Dock="Right" Width="34" Height="18" CornerRadius="9" Background="$($T.SurfaceHigh)" VerticalAlignment="Center" Margin="8,0,0,0"><Ellipse x:Name="knb" Width="12" Height="12" Fill="$($T.OnSurfaceVar)" HorizontalAlignment="Left" VerticalAlignment="Center" Margin="2.5,0"/></Border><ContentPresenter VerticalAlignment="Center" HorizontalAlignment="Left"/></DockPanel></Border><ControlTemplate.Triggers><Trigger Property="IsChecked" Value="True"><Setter TargetName="trk" Property="Background" Value="$($T.Primary)"/><Setter TargetName="knb" Property="HorizontalAlignment" Value="Right"/><Setter TargetName="knb" Property="Fill" Value="$($T.OnPrimary)"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
</Border.Resources>
<Grid>
<Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/><RowDefinition Height="*"/><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/></Grid.RowDefinitions>
<Grid Grid.Row="0" Margin="0,0,0,8" Cursor="SizeAll">
<StackPanel Orientation="Horizontal" VerticalAlignment="Center">
<Border Width="32" Height="32" CornerRadius="11" Background="$($T.SurfaceHigh)" Margin="0,0,9,0"><Grid HorizontalAlignment="Center" VerticalAlignment="Center">$icoWiz</Grid></Border>
<TextBlock x:Name="LblAiTitle" Foreground="$($T.OnSurface)" FontSize="15" FontWeight="Bold" VerticalAlignment="Center"/>
</StackPanel>
<Button x:Name="BtnAiClose" HorizontalAlignment="Right" Width="28" Height="28" Background="$($T.ErrCont)" Style="{StaticResource ABtn}" Padding="0">$icoCl</Button>
</Grid>
<TextBlock x:Name="LblAiDesc" Grid.Row="1" Foreground="$($T.OnSurfaceVar)" FontSize="10.5" TextWrapping="Wrap" Margin="2,0,2,8"/>
<Border x:Name="AiOptBar" Grid.Row="2" Background="$($T.SurfaceCont)" CornerRadius="13" Padding="10,4" Margin="0,0,0,9"><CheckBox x:Name="ChkAiDiag" Style="{StaticResource SwOpt}"/></Border>
<TextBox x:Name="TxtAiPrompt" Grid.Row="3" IsReadOnly="True" AcceptsReturn="True" TextWrapping="Wrap" VerticalScrollBarVisibility="Auto"
         Background="$($T.SurfaceLow)" Foreground="$($T.OnSurface)" BorderBrush="$($T.WinBorder2)" BorderThickness="1"
         Padding="11,9" FontFamily="Consolas, Segoe UI" FontSize="10.8" Margin="0,0,0,10">
<TextBox.Resources><Style TargetType="Border"><Setter Property="CornerRadius" Value="14"/></Style></TextBox.Resources>
</TextBox>
<Grid Grid.Row="4" Margin="0,0,0,6"><Grid.ColumnDefinitions><ColumnDefinition Width="1.25*"/><ColumnDefinition Width="8"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
<Button x:Name="BtnAiCopy" Grid.Column="0" Background="$($T.Primary)" Foreground="$($T.OnPrimary)" Style="{StaticResource ABtn}"><StackPanel Orientation="Horizontal" VerticalAlignment="Center"><Grid Margin="0,0,7,0" VerticalAlignment="Center">$icoCp</Grid><TextBlock x:Name="TxtAiCopy" VerticalAlignment="Center"/></StackPanel></Button>
<Button x:Name="BtnAiSave" Grid.Column="2" Background="$($T.SurfaceHigh)" Foreground="$($T.OnSurface)" Style="{StaticResource ABtn}"><StackPanel Orientation="Horizontal" VerticalAlignment="Center"><Grid Margin="0,0,7,0" VerticalAlignment="Center">$icoFld</Grid><TextBlock x:Name="TxtAiSave" VerticalAlignment="Center"/></StackPanel></Button>
</Grid>
<TextBlock x:Name="TxtAiSt" Grid.Row="5" Foreground="$($T.Primary)" FontSize="10.2" HorizontalAlignment="Center" TextWrapping="Wrap"/>
</Grid>
</Border></Window>
"@
    $aw = [Windows.Markup.XamlReader]::Load((New-Object System.Xml.XmlNodeReader $xaml))
    Apply-WindowGlass $aw
    $script:AiGuideWin = $aw
    $aw.Add_MouseLeftButtonDown({ Safe-DragWindow $script:AiGuideWin $_.OriginalSource })
    $aw.Add_Closed({ $script:AiGuideWin = $null })

    $aw.FindName("LblAiTitle").Text  = if ($fa) { "راهنمای هوش مصنوعی (AI Handoff Guide)" } else { "AI Developer & Debug Handoff Guide" }
    $aw.FindName("LblAiDesc").Text   = if ($fa) { "این متن به‌صورت زنده از ساختار فعلی SyncFrame.bat ساخته شده است. کافیست آن را کپی کرده و همراه با فایل SyncFrame.bat برای هر هوش مصنوعی بفرستی:" } else { "Auto-generated from your live SyncFrame.bat structure. Copy this prompt and send it together with SyncFrame.bat to any AI assistant:" }
    $aw.FindName("LblAiDesc").FlowDirection = $script:L.Dir; $aw.FindName("AiOptBar").FlowDirection = $script:L.Dir; $aw.FindName("TxtAiSt").FlowDirection = $script:L.Dir
    $aw.FindName("ChkAiDiag").Content = if ($fa) { "ضمیمه کردن گزارش سلامت و آخرین خطاها (مناسب برای دیباگ — بدون اطلاعات شخصی)" } else { "Include masked self-check & recent error logs (best for debugging)" }
    $aw.FindName("TxtAiCopy").Text    = if ($fa) { "کپی کامل راهنمای هوش مصنوعی" } else { "Copy Full AI Prompt" }
    $aw.FindName("TxtAiSave").Text    = if ($fa) { "ذخیره فایل متنی + باز کردن پوشه" } else { "Save .txt & Open Folder" }

    function script:Refresh-AiGuidePreview {
        if ($null -eq $script:AiGuideWin) { return }
        $inc = [bool]$script:AiGuideWin.FindName("ChkAiDiag").IsChecked
        $script:AiGuideWin.FindName("TxtAiPrompt").Text = Build-PhoneHubAiGuide $inc
    }
    Refresh-AiGuidePreview

    $aw.FindName("ChkAiDiag").Add_Click({ Refresh-AiGuidePreview })
    $aw.FindName("BtnAiClose").Add_Click({ $script:AiGuideWin.Close() })
    $aw.FindName("BtnAiCopy").Add_Click({
        try {
            [System.Windows.Clipboard]::SetText($script:AiGuideWin.FindName("TxtAiPrompt").Text)
            $script:AiGuideWin.FindName("TxtAiSt").Text = if ($script:Cfg.Lang -eq "FA") { "✓ در کلیپ‌بورد کپی شد — همراه با فایل SyncFrame.bat برای هوش مصنوعی بفرست." } else { "✓ Copied to clipboard — paste alongside SyncFrame.bat in any AI chat." }
        } catch { Write-PhoneHubException "AiGuideCopy" $_ $false }
    })
    $aw.FindName("BtnAiSave").Add_Click({
        try {
            $txt = $script:AiGuideWin.FindName("TxtAiPrompt").Text
            [IO.File]::WriteAllText($script:AiGuideFile, $txt, [Text.Encoding]::UTF8)
            [System.Windows.Clipboard]::SetText($txt)
            $script:AiGuideWin.FindName("TxtAiSt").Text = if ($script:Cfg.Lang -eq "FA") { "✓ در SyncFrame_AI_Guide.txt ذخیره و کپی شد." } else { "✓ Saved to SyncFrame_AI_Guide.txt & copied." }
            Start-Process explorer.exe "/select,`"$($script:AiGuideFile)`""
        } catch { Write-PhoneHubException "AiGuideSave" $_ $false }
    })

    $aw.ShowDialog() | Out-Null
}
#--- [/SUB-10.2] ---
#=== [/PART-10] ===

#=== [EXTENSION-SLOT] ===
#=== [PART-08: LAUNCHER, PATCH STUDIO & MAIN] ===
#--- [SUB-08.1: SYSTEM TRAY] ---
$script:TrayIcon = New-Object System.Windows.Forms.NotifyIcon
$script:TrayIcon.Icon = [System.Drawing.SystemIcons]::Application
try {
    if ($script:BrandLogoIco -and (Test-Path $script:BrandLogoIco)) {
        $script:TrayIcon.Icon = New-Object System.Drawing.Icon($script:BrandLogoIco)
    }
} catch {}
$script:TrayIcon.Text = "$($script:AppName) ($($script:AppVersion))"
$script:TrayMenu = New-Object System.Windows.Forms.ContextMenuStrip
$script:MiShow = $script:TrayMenu.Items.Add("Show")
$script:MiExit = $script:TrayMenu.Items.Add("Exit")
$script:MiShow.Add_Click({ try { if ($script:TrayOnShow) { & $script:TrayOnShow } } catch {} })
$script:MiExit.Add_Click({ try { if ($script:TrayOnExit) { & $script:TrayOnExit } } catch {} })
$script:TrayIcon.ContextMenuStrip = $script:TrayMenu
$script:TrayIcon.add_MouseClick({
    param($s,$e)
    try { if ($e.Button -eq [System.Windows.Forms.MouseButtons]::Left -and $script:TrayOnShow) { & $script:TrayOnShow } } catch {}
})
$script:TrayIcon.Visible = $true

function Update-TrayCallbacks([scriptblock]$onShow, [scriptblock]$onExit) {
    $script:TrayOnShow = $onShow; $script:TrayOnExit = $onExit
    $script:MiShow.Text = $script:L.TrayShow; $script:MiExit.Text = $script:L.TrayExit
}
#--- [/SUB-08.1] ---

#--- [SUB-08.2: NEXT-GEN ATOMIC PATCH STUDIO (DIFF PREVIEW, XAML & DUPLICATE GUARD)] ---
function Test-PhoneHubPatchCandidate([string]$rawPatch) {
    $res = [PSCustomObject]@{ Ok = $false; ErrorMsg = ""; DiffSummary = ""; NewCode = ""; Applied = @() }
    if ([string]::IsNullOrWhiteSpace($rawPatch)) { $res.ErrorMsg = "کادر پچ خالی است."; return $res }

    $psMarker = '#---' + 'PS---'
    $slotLit  = '#=== ' + '[EXTENSION-SLOT]' + ' ==='
    if ($rawPatch.Contains($psMarker) -or ($rawPatch -match '(?m)^#===\s*\[EXTENSION-SLOT\]\s*===\s*$')) {
        $res.ErrorMsg = "پچ حاوی مارکر سیستمی ممنوعه است و برای حفظ سلامت فایل رد شد."
        return $res
    }

    $blockRx = '(?s)(?:#===\s*\[(PART-\d{2})[^\]]*\]\s*===.*?#===\s*\[/\1\]\s*===|#---\s*\[(SUB-\d{2}\.\d+)[^\]]*\]\s*---.*?#---\s*\[/\2\]\s*---)'
    $matches = [regex]::Matches($rawPatch, $blockRx)
    if ($matches.Count -eq 0) {
        $res.ErrorMsg = "هیچ بلوک پچ معتبری پیدا نشد (باید دارای تگ PART-XX یا SUB-XX.Y باشد)."
        return $res
    }

    # اعتبارسنجی XAML / XML داخل بلوک‌های پچ
    $xamlChecked = 0
    foreach ($m in $matches) {
        $xMatches = [regex]::Matches($m.Value, '\[xml\]\$xaml\s*=\s*@"\r?\n(.*?)\r?\n"@', [System.Text.RegularExpressions.RegexOptions]::Singleline)
        foreach ($xm in $xMatches) {
            $xamlChecked++
            $xc = $xm.Groups[1].Value
            $xc = $xc.Replace('$tilesXaml', '<Button/>').Replace('$cardsXaml', '<Button/>').Replace('$thumbXaml', '<Thumb/>').Replace('$sbStyle', '<Style TargetType="ScrollBar"/>')
            $xc = [regex]::Replace($xc, '\$ico[A-Za-z0-9]+', '<Path/>')
            $xc = [regex]::Replace($xc, '\$\([^)]+\)', '10')
            $xc = [regex]::Replace($xc, '\$(?:palVis|setVis|playRad|trackH|devTitle|dpiBadge|defPort)\b', '10')
            try {
                $xd = New-Object System.Xml.XmlDocument
                $xd.LoadXml($xc)
            } catch {
                $res.ErrorMsg = "❌ خطای XAML در بلوک پچ (#$xamlChecked): $($_.Exception.Message)"
                return $res
            }
        }
    }

    $curCode = [IO.File]::ReadAllText($global:ScriptFile, [Text.Encoding]::UTF8)
    $newCode = $curCode
    $applied = New-Object System.Collections.Generic.List[string]
    $diffSb  = New-Object System.Text.StringBuilder
    $slotRx  = '(?m)^#===\s*\[EXTENSION-SLOT\]\s*===\s*$'

    foreach ($m in $matches) {
        $script:PatchBlk = $m.Value.Trim()
        $isPart = $m.Groups[1].Success
        $tagId  = if ($isPart) { $m.Groups[1].Value } else { $m.Groups[2].Value }
        $rx = if ($isPart) {
            "(?s)#===\s*\[" + [regex]::Escape($tagId) + "[^\]]*\]\s*===.*?#===\s*\[/" + [regex]::Escape($tagId) + "\]\s*==="
        } else {
            "(?s)#---\s*\[" + [regex]::Escape($tagId) + "[^\]]*\]\s*---.*?#---\s*\[/" + [regex]::Escape($tagId) + "\]\s*---"
        }
        $newLnCnt = ($script:PatchBlk -split "`r?`n").Count
        $hit = [regex]::Match($newCode, $rx)
        if ($hit.Success) {
            $oldLnCnt = ($hit.Value -split "`r?`n").Count
            $delta    = $newLnCnt - $oldLnCnt
            $dStr     = if ($delta -ge 0) { "+$delta" } else { "$delta" }
            $newCode  = [regex]::Replace($newCode, $rx, { param($rm) $script:PatchBlk }, 1)
            $applied.Add($tagId)
            [void]$diffSb.AppendLine("  * REPLACE [$tagId]: $oldLnCnt -> $newLnCnt lines ($dStr)")
        } elseif ($isPart -and ($newCode -match $slotRx)) {
            $script:SlotRepl = "$($script:PatchBlk)`r`n`r`n$slotLit"
            $newCode = [regex]::Replace($newCode, $slotRx, { param($rm) $script:SlotRepl }, 1)
            $applied.Add("$tagId (جدید)")
            [void]$diffSb.AppendLine("  * INSERT  [$tagId]: +$newLnCnt lines at EXTENSION-SLOT")
        } else {
            $res.ErrorMsg = "بخش $tagId در فایل پیدا نشد."
            return $res
        }
    }

    $psIdx = $newCode.IndexOf($psMarker)
    if ($psIdx -lt 0) { $res.ErrorMsg = "ساختار هدر فایل خراب شده است."; return $res }
    $psOnly = $newCode.Substring($psIdx)
    $tokens = $null; $errs = $null
    [void][System.Management.Automation.Language.Parser]::ParseInput($psOnly, [ref]$tokens, [ref]$errs)
    if ($errs -and $errs.Count -gt 0) {
        $e0   = $errs[0]; $eLn = $e0.Extent.StartLineNumber
        $eTxt = ($e0.Extent.Text -replace '\r?\n', ' ').Trim()
        if ($eTxt.Length -gt 80) { $eTxt = $eTxt.Substring(0, 80) + "..." }
        Write-PhoneHubLog "ERR" "Patcher" "AST validation failed ($($errs.Count) errors)" "Line $($eLn): $($e0.Message) [$eTxt]"
        $res.ErrorMsg = "❌ خطای سینتاکس (خط $eLn - اعمال نشد): $($e0.Message) [$eTxt]"
        return $res
    }

    $fnCounts = @{}
    foreach ($fm in [regex]::Matches($psOnly, '(?m)^function\s+(?:script:)?([A-Za-z0-9_-]+)')) {
        $fn = $fm.Groups[1].Value
        $fnCounts[$fn] = if ($fnCounts.ContainsKey($fn)) { $fnCounts[$fn] + 1 } else { 1 }
    }
    $dups = @($fnCounts.GetEnumerator() | Where-Object { $_.Value -gt 1 } | ForEach-Object { "$($_.Key)($($_.Value))" })
    if ($dups.Count -gt 0) {
        $res.ErrorMsg = "❌ تداخل توابع تکراری تشخیص داده شد (اعمال نشد): $($dups -join ', ')"
        return $res
    }

    $oldTot = ($curCode -split "`r?`n").Count
    $newTot = ($newCode -split "`r?`n").Count
    $totD   = $newTot - $oldTot
    $totDStr = if ($totD -ge 0) { "+$totD" } else { "$totD" }
    $res.Ok          = $true
    $res.NewCode     = $newCode
    $res.Applied     = @($applied)
    $res.DiffSummary = "✓ پیش‌بررسی موفق: AST=OK | XAML=$xamlChecked OK | Duplicates=0 | کل خطوط: $oldTot -> $newTot ($totDStr)`r`n$($diffSb.ToString().TrimEnd())"
    return $res
}

function Show-DebugPatcher([string]$curIp) {
    $T = Get-ThemeTokens; $fa = ($script:Cfg.Lang -eq "FA")
    [xml]$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="SyncFrame Debugger" Width="640" Height="600" WindowStartupLocation="CenterScreen" WindowStyle="None"
        AllowsTransparency="True" Background="Transparent" Topmost="True" FontFamily="Segoe UI, Tahoma">
    <Border CornerRadius="$($T.CardRadius)" BorderThickness="1.2" Padding="16">
        <Border.Background><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBg)" Offset="0"/><GradientStop Color="$($T.WinBg2)" Offset="1"/></LinearGradientBrush></Border.Background>
        <Border.BorderBrush><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBorder)" Offset="0"/><GradientStop Color="$($T.WinBorder2)" Offset="1"/></LinearGradientBrush></Border.BorderBrush>
        <Border.Effect><DropShadowEffect BlurRadius="24" ShadowDepth="5" Opacity="0.55" Color="Black"/></Border.Effect>
        <Border.Resources>
            <Style TargetType="Button">
                <Setter Property="BorderThickness" Value="0"/><Setter Property="Cursor" Value="Hand"/>
                <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" CornerRadius="12" Padding="6,0"><Grid><Border x:Name="hov" Background="#22FFFFFF" CornerRadius="12" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
            </Style>
        </Border.Resources>
        <Grid>
            <Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/><RowDefinition Height="*"/><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/></Grid.RowDefinitions>
            <Grid Grid.Row="0" Margin="0,0,0,10" Cursor="SizeAll">
                <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                    <TextBlock Text="&#xEBE8;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" Foreground="$($T.Primary)" FontSize="16" VerticalAlignment="Center" Margin="0,0,8,0"/>
                    <TextBlock x:Name="LblDbgTitle" Foreground="$($T.OnSurface)" FontSize="15" FontWeight="Bold" VerticalAlignment="Center"/>
                </StackPanel>
                <Button x:Name="BtnClose" Content="&#xE8BB;" FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets" FontSize="11" HorizontalAlignment="Right" Width="28" Height="28" Background="$($T.ErrCont)" Foreground="$($T.OnErrCont)"/>
            </Grid>
            <TextBlock x:Name="LblDbgHint" Grid.Row="1" Foreground="$($T.OnSurfaceVar)" FontSize="10.8" Margin="0,0,0,7" TextWrapping="Wrap"/>
            <TextBox x:Name="TxtPatch" Grid.Row="2" AcceptsReturn="True" VerticalScrollBarVisibility="Auto" HorizontalScrollBarVisibility="Auto"
                     FontFamily="Consolas, Courier New" FontSize="11.2" Background="$($T.SurfaceLow)" Foreground="$($T.OnSurface)"
                     BorderBrush="$($T.WinBorder)" BorderThickness="1" Padding="10" Margin="0,0,0,9">
                <TextBox.Resources><Style TargetType="Border"><Setter Property="CornerRadius" Value="12"/></Style></TextBox.Resources>
            </TextBox>
            <Grid Grid.Row="3" Margin="0,0,0,6">
                <Grid.ColumnDefinitions><ColumnDefinition Width="1.25*"/><ColumnDefinition Width="6"/><ColumnDefinition Width="1.05*"/><ColumnDefinition Width="6"/><ColumnDefinition Width="0.95*"/><ColumnDefinition Width="6"/><ColumnDefinition Width="0.65*"/></Grid.ColumnDefinitions>
                <Button x:Name="BtnApply"    Grid.Column="0" Height="34" Background="$($T.Primary)"     Foreground="$($T.OnPrimary)"     FontSize="10.2" FontWeight="SemiBold"/>
                <Button x:Name="BtnPreview"  Grid.Column="2" Height="34" Background="$($T.PrimaryCont)" Foreground="$($T.OnPrimaryCont)" FontSize="10.2" FontWeight="SemiBold"/>
                <Button x:Name="BtnRollback" Grid.Column="4" Height="34" Background="$($T.SecCont)"     Foreground="$($T.OnSecCont)"     FontSize="10.2" FontWeight="SemiBold"/>
                <Button x:Name="BtnClearBox" Grid.Column="6" Height="34" Background="$($T.SurfaceHigh)" Foreground="$($T.OnSurface)"     FontSize="10.2"/>
            </Grid>
            <Grid Grid.Row="4" Margin="0,0,0,7">
                <Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="6"/><ColumnDefinition Width="*"/><ColumnDefinition Width="6"/><ColumnDefinition Width="1.4*"/><ColumnDefinition Width="6"/><ColumnDefinition Width="0.8*"/></Grid.ColumnDefinitions>
                <Button x:Name="BtnSelfCheck" Grid.Column="0" Height="32" Background="$($T.SurfaceHigh)" Foreground="$($T.OnSurface)"     FontSize="10" FontWeight="SemiBold"/>
                <Button x:Name="BtnViewLog"   Grid.Column="2" Height="32" Background="$($T.SurfaceHigh)" Foreground="$($T.OnSurface)"     FontSize="10" FontWeight="SemiBold"/>
                <Button x:Name="BtnExport"    Grid.Column="4" Height="32" Background="$($T.PrimaryCont)" Foreground="$($T.OnPrimaryCont)" FontSize="10" FontWeight="SemiBold"/>
                <Button x:Name="BtnClearLog"  Grid.Column="6" Height="32" Background="$($T.ErrCont)"     Foreground="$($T.OnErrCont)"     FontSize="10"/>
            </Grid>
            <Button x:Name="BtnAiGuide" Grid.Row="5" Height="34" Margin="0,0,0,7" Background="$($T.PrimaryCont)" Foreground="$($T.OnPrimaryCont)" FontSize="10.8" FontWeight="Bold"/>
            <TextBlock x:Name="TxtDbgStatus" Grid.Row="6" Foreground="$($T.Primary)" FontSize="10.4" TextWrapping="Wrap"/>
        </Grid>
    </Border>
</Window>
"@
    $dw = [Windows.Markup.XamlReader]::Load((New-Object System.Xml.XmlNodeReader $xaml))
    Apply-WindowGlass $dw
    $dw.Add_MouseLeftButtonDown({ Safe-DragWindow $dw $_.OriginalSource })
    $dw.FindName("LblDbgTitle").Text     = $script:L.DbgTitle
    $dw.FindName("LblDbgHint").Text      = $script:L.DbgHint; $dw.FindName("LblDbgHint").FlowDirection = $script:L.Dir
    $dw.FindName("BtnApply").Content     = $script:L.DbgApply
    $dw.FindName("BtnPreview").Content   = if ($fa) { "پیش‌نمایش و تست Diff" } else { "Preview & Validate" }
    $dw.FindName("BtnRollback").Content  = $script:L.DbgRollback
    $dw.FindName("BtnClearBox").Content  = $script:L.DbgClearBox
    $dw.FindName("BtnSelfCheck").Content = $script:L.DbgSelfCheck
    $dw.FindName("BtnViewLog").Content   = $script:L.DbgViewLog
    $dw.FindName("BtnExport").Content    = $script:L.DbgExport
    $dw.FindName("BtnClearLog").Content  = $script:L.DbgClearLog
    $dw.FindName("BtnAiGuide").Content   = if ($fa) { "✨ راهنمای هوش مصنوعی (کپی کامل اطلاعات پروژه برای AI)" } else { "✨ AI Guide (Copy Full Project Handoff Prompt)" }
    $dw.FindName("BtnAiGuide").Add_Click({ Show-AiGuideWindow })
    $st = $dw.FindName("TxtDbgStatus"); $st.FlowDirection = $script:L.Dir
    $tb = $dw.FindName("TxtPatch")
    if ($script:LastErrMsg) { $st.Text = "آخرین خطای ثبت‌شده: $($script:LastErrMsg)" }

    $dw.FindName("BtnClose").Add_Click({ $dw.Close() })
    $dw.FindName("BtnClearBox").Add_Click({ $tb.Text = ""; $st.Text = "" })
    $dw.FindName("BtnPreview").Add_Click({
        try {
            $chk = Test-PhoneHubPatchCandidate ($tb.Text.Trim())
            if ($chk.Ok) { $st.Text = $chk.DiffSummary } else { $st.Text = $chk.ErrorMsg }
        } catch { $st.Text = "❌ خطای پیش‌بررسی: $($_.Exception.Message)" }
    })

    $dw.FindName("BtnApply").Add_Click({
        $tmpFile = "$($global:ScriptFile).tmp"
        try {
            $chk = Test-PhoneHubPatchCandidate ($tb.Text.Trim())
            if (-not $chk.Ok) { $st.Text = $chk.ErrorMsg; return }

            if (-not (Test-Path $script:BackupDir)) { New-Item -ItemType Directory -Path $script:BackupDir -Force | Out-Null }
            $curCode = [IO.File]::ReadAllText($global:ScriptFile, [Text.Encoding]::UTF8)
            $bk = Join-Path $script:BackupDir ("SyncFrame_" + (Get-Date -Format "yyyyMMdd_HHmmss") + ".bat")
            [IO.File]::WriteAllText($bk, $curCode, [Text.Encoding]::UTF8)
            if (-not (Test-Path $bk) -or (Get-Item $bk).Length -lt 1024) { $st.Text = "❌ ساخت بکاپ امن ناموفق بود — پچ اعمال نشد."; return }

            [IO.File]::WriteAllText($tmpFile, $chk.NewCode, [Text.Encoding]::UTF8)
            if (-not (Test-Path $tmpFile) -or (Get-Item $tmpFile).Length -lt 1024) { $st.Text = "❌ نوشتن فایل موقت ناموفق بود — فایل اصلی دست‌نخورده ماند."; return }
            try { [IO.File]::Replace($tmpFile, $global:ScriptFile, $null) } catch { Copy-Item $tmpFile $global:ScriptFile -Force }

            Write-PhoneHubLog "INFO" "Patcher" "Atomic apply OK: $($chk.Applied -join ', ') | Backup: $([IO.Path]::GetFileName($bk))"
            $st.Text = "✓ پچ اتمیک اعمال شد ($($chk.Applied -join ', ')). اجرای مجدد..."
            Restart-PhoneHubSilent
            $dw.Close()
            if ($script:LaunchWin) { $script:LaunchWin.Close() }
        } catch {
            Write-PhoneHubException "Patcher" $_ $false
            $st.Text = "❌ خطا هنگام اعمال پچ: $($_.Exception.Message)"
        } finally {
            if (Test-Path $tmpFile) { try { Remove-Item $tmpFile -Force -ErrorAction SilentlyContinue } catch {} }
        }
    })

    $dw.FindName("BtnRollback").Add_Click({
        if (-not (Test-Path $script:BackupDir)) { $st.Text = "بکاپی وجود ندارد."; return }
        $latest = Get-ChildItem $script:BackupDir -Filter "*.bat" | Where-Object { $_.Name -match '^(SyncFrame|PhoneHub)_' } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if (-not $latest) { $st.Text = "فایل بکاپی پیدا نشد."; return }
        Copy-Item $latest.FullName $global:ScriptFile -Force
        Write-PhoneHubLog "INFO" "Rollback" "Restored backup: $($latest.Name)"
        $st.Text = "✓ بکاپ $($latest.Name) بازگردانی شد. برنامه مجدداً اجرا می‌شود..."
        Restart-PhoneHubSilent
        $dw.Close()
        if ($script:LaunchWin) { $script:LaunchWin.Close() }
    })

    $dw.FindName("BtnSelfCheck").Add_Click({ $tb.Text = Mask-SensitiveText (Test-PhoneHubSelfCheck); $st.Text = "✓ تست سلامت داخلی انجام شد." })
    $dw.FindName("BtnViewLog").Add_Click({
        if (Test-Path $script:LogFile) {
            $rawLog = (Get-Content $script:LogFile -Tail 80 -Encoding UTF8) -join "`r`n"
            $tb.Text = if ($rawLog) { Mask-SensitiveText $rawLog } else { "(فایل لاگ خالی است)" }
            $st.Text = "✓ آخرین خطاها و رویدادها بارگذاری شد (فایل: syncframe_error.log)."
        } else { $tb.Text = "(هنوز خطایی ثبت نشده است)"; $st.Text = "فایل لاگ هنوز ایجاد نشده است." }
    })
    $dw.FindName("BtnExport").Add_Click({
        $st.Text = "در حال تولید گزارش امن..."; [System.Windows.Forms.Application]::DoEvents()
        $res = Export-SafeDiagnosticReport $curIp; $tb.Text = $res.Text
        $st.Text = "✓ گزارش امن در کلیپ‌بورد کپی و در فایل ذخیره شد: $($res.Path)"
    })
    $dw.FindName("BtnClearLog").Add_Click({
        try {
            if (Test-Path $script:LogFile) { Clear-Content $script:LogFile -Encoding UTF8 }
            if ($script:DiagEvents) { $script:DiagEvents.Clear() }
            $script:LastErrMsg = ""; $tb.Text = ""; $st.Text = "✓ فایل لاگ پاکسازی شد."
        } catch { $st.Text = "خطا در پاکسازی لاگ: $($_.Exception.Message)" }
    })

    $dw.ShowDialog() | Out-Null
}
#--- [/SUB-08.2] ---

#--- [SUB-08.3: POLISHED LAUNCHER, DEDICATED SETTINGS WINDOW & MAIN LOOP] ---
function script:LF([string]$n) { return $script:LaunchWin.FindName($n) }
function script:SETF([string]$n) { return $script:SettingsWin.FindName($n) }

# پنجره مستقل و وسط‌چین تنظیمات (جایگزین کشوی قبلی تا هرگز بخش پایینی زیر صفحه نرود!)
function Show-SettingsWindow([string]$curIp) {
    $themeChanged = $false
    while ($true) {
        $T = Get-ThemeTokens; $fa = ($script:Cfg.Lang -eq "FA")
        $icoSet = Get-PhoneHubIconXaml "Settings" 15 $T.Primary 1.9
        $icoCl  = Get-PhoneHubIconXaml "Close"    11 $T.OnErrCont 2.0
        $sbStyle = Get-ModernScrollBarStyleXaml $T

        [xml]$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="SyncFrame Settings" Width="444" SizeToContent="Height" WindowStartupLocation="CenterScreen" WindowStyle="None"
        AllowsTransparency="True" Background="Transparent" Topmost="True" ShowInTaskbar="False" FontFamily="Segoe UI, Tahoma">
<Border CornerRadius="$($T.CardRadius)" BorderThickness="1.3" Padding="18,16">
    <Border.Background><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBg)" Offset="0"/><GradientStop Color="$($T.WinBg2)" Offset="1"/></LinearGradientBrush></Border.Background>
    <Border.BorderBrush><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBorder)" Offset="0"/><GradientStop Color="$($T.WinBorder2)" Offset="1"/></LinearGradientBrush></Border.BorderBrush>
    <Border.Effect><DropShadowEffect BlurRadius="28" ShadowDepth="7" Opacity="0.58" Color="Black"/></Border.Effect>
    <Border.Resources>
        $sbStyle
        <Style x:Key="PillBtn" TargetType="Button"><Setter Property="BorderThickness" Value="0"/><Setter Property="Cursor" Value="Hand"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="13" Padding="{TemplateBinding Padding}"><Grid><Border x:Name="hov" Background="#24FFFFFF" CornerRadius="13" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
        <Style x:Key="SegBtn" TargetType="Button"><Setter Property="Height" Value="30"/><Setter Property="BorderThickness" Value="0"/><Setter Property="Cursor" Value="Hand"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" CornerRadius="10" Padding="6,0"><Grid><Border x:Name="hov" Background="#1CFFFFFF" CornerRadius="10" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
        <Style x:Key="SwatchBtn" TargetType="Button"><Setter Property="Width" Value="24"/><Setter Property="Height" Value="24"/><Setter Property="Margin" Value="0,0,7,0"/><Setter Property="BorderBrush" Value="#CCFFFFFF"/><Setter Property="BorderThickness" Value="1.3"/><Setter Property="Cursor" Value="Hand"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border x:Name="bd" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="12"/><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="bd" Property="BorderThickness" Value="2.4"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
        <Style x:Key="SwitchOpt" TargetType="CheckBox"><Setter Property="Foreground" Value="$($T.OnSurface)"/><Setter Property="FontSize" Value="11"/><Setter Property="Margin" Value="0,3.5"/><Setter Property="Cursor" Value="Hand"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="CheckBox"><Border x:Name="rowBd" Background="Transparent" CornerRadius="10" Padding="7,5"><DockPanel LastChildFill="True"><Border x:Name="trk" DockPanel.Dock="Right" Width="36" Height="19" CornerRadius="9.5" Background="$($T.SurfaceHigh)" BorderBrush="$($T.WinBorder2)" BorderThickness="0.8" VerticalAlignment="Center" Margin="10,0,0,0"><Ellipse x:Name="knb" Width="13" Height="13" Fill="$($T.OnSurfaceVar)" HorizontalAlignment="Left" VerticalAlignment="Center" Margin="2.5,0"/></Border><ContentPresenter VerticalAlignment="Center" HorizontalAlignment="Left"/></DockPanel></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="rowBd" Property="Background" Value="#16FFFFFF"/></Trigger><Trigger Property="IsChecked" Value="True"><Setter TargetName="trk" Property="Background" Value="$($T.Primary)"/><Setter TargetName="trk" Property="BorderBrush" Value="$($T.Primary)"/><Setter TargetName="knb" Property="HorizontalAlignment" Value="Right"/><Setter TargetName="knb" Property="Fill" Value="$($T.OnPrimary)"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
    </Border.Resources>
    <StackPanel x:Name="SetRoot">
        <!-- هدر پنجره تنظیمات -->
        <Grid Margin="0,0,0,12" Cursor="SizeAll">
            <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                <Border Width="30" Height="30" CornerRadius="10" Background="$($T.SurfaceHigh)" Margin="0,0,8,0"><Grid HorizontalAlignment="Center" VerticalAlignment="Center">$icoSet</Grid></Border>
                <TextBlock x:Name="LblSetWinTitle" Foreground="$($T.OnSurface)" FontSize="15" FontWeight="Bold" VerticalAlignment="Center"/>
            </StackPanel>
            <Button x:Name="BtnSetClose" HorizontalAlignment="Right" Width="28" Height="28" Background="$($T.ErrCont)" Style="{StaticResource PillBtn}">$icoCl</Button>
        </Grid>

        <!-- بخش ۱: پوسته ظاهری و هارمونی رنگ -->
        <Border Background="$($T.SurfaceCont)" BorderBrush="$($T.WinBorder2)" BorderThickness="0.85" CornerRadius="16" Padding="12,10" Margin="0,0,0,10">
            <StackPanel>
                <TextBlock x:Name="LblSkin" Foreground="$($T.OnSurfaceVar)" FontSize="10" FontWeight="SemiBold" Margin="2,0,2,5"/>
                <Border Background="$($T.SurfaceLow)" CornerRadius="12" Padding="3" Margin="0,0,0,10">
                    <Grid>
                        <Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="4"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
                        <Button x:Name="BtnSkinGlass" Grid.Column="0" FontSize="10.8" FontWeight="SemiBold" Style="{StaticResource SegBtn}"/>
                        <Button x:Name="BtnSkinM3"    Grid.Column="2" FontSize="10.8" FontWeight="SemiBold" Style="{StaticResource SegBtn}"/>
                    </Grid>
                </Border>
                <TextBlock x:Name="LblPalette" Foreground="$($T.OnSurfaceVar)" FontSize="10" FontWeight="SemiBold" Margin="2,0,2,6"/>
                <DockPanel>
                    <StackPanel Orientation="Horizontal" DockPanel.Dock="Right" VerticalAlignment="Center">
                        <Button x:Name="BtnWinPal"   Height="26" Padding="10,0" Margin="0,0,5,0" Background="$($T.SurfaceHigh)" Foreground="$($T.OnSurface)" FontSize="9.8" FontWeight="SemiBold" Style="{StaticResource PillBtn}"/>
                        <Button x:Name="BtnPhonePal" Height="26" Padding="10,0" Background="$($T.PrimaryCont)" Foreground="$($T.OnPrimaryCont)" FontSize="9.8" FontWeight="SemiBold" Style="{StaticResource PillBtn}"/>
                    </StackPanel>
                    <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                        <Button x:Name="PalPurple" Background="#FF7C4DFF" Style="{StaticResource SwatchBtn}"/>
                        <Button x:Name="PalBlue"   Background="#FF2979FF" Style="{StaticResource SwatchBtn}"/>
                        <Button x:Name="PalGreen"  Background="#FF00C853" Style="{StaticResource SwatchBtn}"/>
                        <Button x:Name="PalRose"   Background="#FFFF4081" Style="{StaticResource SwatchBtn}"/>
                        <Button x:Name="PalAmber"  Background="#FFFFAB00" Style="{StaticResource SwatchBtn}"/>
                    </StackPanel>
                </DockPanel>
            </StackPanel>
        </Border>

        <!-- بخش ۲: کلیدهای تنظیمات (قابل اسکرول برای مانیتورهای کوچک) -->
        <Border Background="$($T.SurfaceCont)" BorderBrush="$($T.WinBorder2)" BorderThickness="0.85" CornerRadius="16" Padding="10,8" Margin="0,0,0,12">
            <ScrollViewer MaxHeight="290" VerticalScrollBarVisibility="Auto" HorizontalScrollBarVisibility="Disabled">
                <StackPanel x:Name="OptPanel">
                    <CheckBox x:Name="ChkSyncCoverColor" Style="{StaticResource SwitchOpt}" Foreground="$($T.Primary)" FontWeight="SemiBold"/>
                    <CheckBox x:Name="ChkUseH265"        Style="{StaticResource SwitchOpt}" Foreground="$($T.Primary)" FontWeight="SemiBold"/>
                    <CheckBox x:Name="ChkScreenOff"      Style="{StaticResource SwitchOpt}"/>
                    <CheckBox x:Name="ChkBorderless"     Style="{StaticResource SwitchOpt}"/>
                    <CheckBox x:Name="ChkWinNotif"       Style="{StaticResource SwitchOpt}"/>
                    <CheckBox x:Name="ChkPhoneNotif"     Style="{StaticResource SwitchOpt}"/>
                    <CheckBox x:Name="ChkKillAdb"        Style="{StaticResource SwitchOpt}"/>
                    <CheckBox x:Name="ChkQuietLog"       Style="{StaticResource SwitchOpt}"/>
                </StackPanel>
            </ScrollViewer>
        </Border>

        <TextBlock x:Name="TxtSetMsg" Foreground="$($T.Primary)" FontSize="9.8" HorizontalAlignment="Center" Margin="0,0,0,6" TextWrapping="Wrap"/>
        <Button x:Name="BtnSetSave" Height="36" Background="$($T.Primary)" Foreground="$($T.OnPrimary)" FontSize="11.2" FontWeight="Bold" Style="{StaticResource PillBtn}"/>
    </StackPanel>
</Border></Window>
"@
        $sw = [Windows.Markup.XamlReader]::Load((New-Object System.Xml.XmlNodeReader $xaml))
        Apply-WindowGlass $sw
        $script:SettingsWin = $sw
        $script:SetReload   = $false
        $sw.Add_MouseLeftButtonDown({ Safe-DragWindow $script:SettingsWin $_.OriginalSource })

        (SETF "SetRoot").FlowDirection   = $script:L.Dir
        (SETF "LblSetWinTitle").Text     = if ($fa) { "تنظیمات SyncFrame" } else { "SyncFrame Settings" }
        (SETF "LblSkin").Text            = $script:L.SkinLabel
        (SETF "BtnSkinGlass").Content    = $script:L.SkinGlass
        (SETF "BtnSkinM3").Content       = $script:L.SkinM3
        (SETF "LblPalette").Text         = if ($fa) { "هارمونی رنگ (برای گلس و متریال):" } else { "Color Harmony (Glass & Material):" }
        (SETF "BtnWinPal").Content       = if ($fa) { "رنگ ویندوز" } else { "Windows" }
        (SETF "BtnPhonePal").Content     = if ($fa) { "رنگ گوشی" } else { "Phone" }
        (SETF "BtnSetSave").Content      = if ($fa) { "✓  ذخیره و بستن" } else { "✓  Save & Close" }

        (SETF "ChkSyncCoverColor").Content = if ($fa) { "هماهنگی پویا رنگ اسکین با رنگ کاور موزیک" } else { "Sync UI theme color dynamically with Album Cover" }
        (SETF "ChkUseH265").Content        = if ($fa) { "کدک H.265 با شتاب‌دهنده گرافیکی (GPU)" } else { "H.265 Hardware Codec (GPU)" }
        (SETF "ChkScreenOff").Content      = $script:L.ScreenOff
        (SETF "ChkBorderless").Content     = $script:L.Borderless
        (SETF "ChkWinNotif").Content       = $script:L.WinNotif
        (SETF "ChkPhoneNotif").Content     = $script:L.PhoneNotifOpt
        (SETF "ChkKillAdb").Content        = $script:L.KillAdbOpt
        (SETF "ChkQuietLog").Content       = if ($fa) { "لاگ کم‌صدا (مخفی‌سازی هشدارهای گذرای شبکه)" } else { "Quiet Log Mode (suppress transient ADB warnings)" }

        (SETF "ChkSyncCoverColor").IsChecked = $script:Cfg.SyncCoverColor
        (SETF "ChkUseH265").IsChecked        = $script:Cfg.UseH265
        (SETF "ChkScreenOff").IsChecked      = $script:Cfg.ScreenOff
        (SETF "ChkBorderless").IsChecked     = $script:Cfg.Borderless
        (SETF "ChkWinNotif").IsChecked       = $script:Cfg.WinNotif
        (SETF "ChkPhoneNotif").IsChecked     = $script:Cfg.PhoneNotif
        (SETF "ChkKillAdb").IsChecked        = $script:Cfg.KillAdbOnExit
        (SETF "ChkQuietLog").IsChecked       = $script:Cfg.QuietLog

        $bc = [Windows.Media.BrushConverter]::new(); $bGlass = SETF "BtnSkinGlass"; $bM3 = SETF "BtnSkinM3"
        if ($script:Cfg.Theme -eq "Glass") {
            $bGlass.Background = $bc.ConvertFrom($T.PrimaryCont); $bGlass.Foreground = $bc.ConvertFrom($T.OnPrimaryCont)
            $bM3.Background = [Windows.Media.Brushes]::Transparent; $bM3.Foreground = $bc.ConvertFrom($T.OnSurfaceVar)
        } else {
            $bGlass.Background = [Windows.Media.Brushes]::Transparent; $bGlass.Foreground = $bc.ConvertFrom($T.OnSurfaceVar)
            $bM3.Background = $bc.ConvertFrom($T.Primary); $bM3.Foreground = $bc.ConvertFrom($T.OnPrimary)
        }

        function script:Save-SettingsFields {
            $script:Cfg.SyncCoverColor = [bool](SETF "ChkSyncCoverColor").IsChecked
            $script:Cfg.UseH265        = [bool](SETF "ChkUseH265").IsChecked
            $script:Cfg.ScreenOff      = [bool](SETF "ChkScreenOff").IsChecked
            $script:Cfg.Borderless     = [bool](SETF "ChkBorderless").IsChecked
            $script:Cfg.WinNotif       = [bool](SETF "ChkWinNotif").IsChecked
            $script:Cfg.PhoneNotif     = [bool](SETF "ChkPhoneNotif").IsChecked
            $script:Cfg.KillAdbOnExit  = [bool](SETF "ChkKillAdb").IsChecked
            $script:Cfg.QuietLog       = [bool](SETF "ChkQuietLog").IsChecked
            Save-Config
        }
        function script:Apply-SettingsThemeSeed([string]$hex) {
            Save-SettingsFields
            $script:Cfg.SeedHex = $hex; Save-Config
            $script:SetReload = $true
            $script:SettingsWin.Close()
        }

        $bGlass.Add_Click({ if ($script:Cfg.Theme -ne "Glass")    { Save-SettingsFields; $script:Cfg.Theme = "Glass";    Save-Config; $script:SetReload = $true; $script:SettingsWin.Close() } })
        $bM3.Add_Click({    if ($script:Cfg.Theme -ne "Material") { Save-SettingsFields; $script:Cfg.Theme = "Material"; Save-Config; $script:SetReload = $true; $script:SettingsWin.Close() } })
        (SETF "PalPurple").Add_Click({ Apply-SettingsThemeSeed "#6750A4" })
        (SETF "PalBlue").Add_Click({   Apply-SettingsThemeSeed "#2979FF" })
        (SETF "PalGreen").Add_Click({  Apply-SettingsThemeSeed "#00A859" })
        (SETF "PalRose").Add_Click({   Apply-SettingsThemeSeed "#E91E63" })
        (SETF "PalAmber").Add_Click({  Apply-SettingsThemeSeed "#F59E0B" })
        (SETF "BtnWinPal").Add_Click({
            $wh = Get-WindowsAccentHex
            if ($wh) { Apply-SettingsThemeSeed $wh }
            else { (SETF "TxtSetMsg").Text = if ($script:Cfg.Lang -eq "FA") { "رنگ تم ویندوز خوانده نشد." } else { "Could not read Windows accent color." } }
        })
        (SETF "BtnPhonePal").Add_Click({
            try {
                $hex = Get-PhoneMonetSeed $curIp
                if ($hex) { Apply-SettingsThemeSeed $hex }
                else { (SETF "TxtSetMsg").Text = if ($script:Cfg.Lang -eq "FA") { "پالت سفارشی روی گوشی پیدا نشد؛ یکی از رنگ‌های آماده را انتخاب کن." } else { "No custom Monet palette found on phone; pick a preset." } }
            } catch { Write-PhoneHubException "BtnPhonePal" $_ $false }
        })
        (SETF "BtnSetSave").Add_Click({  Save-SettingsFields; $script:SettingsWin.Close() })
        (SETF "BtnSetClose").Add_Click({ Save-SettingsFields; $script:SettingsWin.Close() })

        $sw.ShowDialog() | Out-Null
        $script:SettingsWin = $null
        if ($script:SetReload) { $themeChanged = $true }
        else { return $themeChanged }
    }
}

function Show-Launcher {
    while ($true) {
        $T = Get-ThemeTokens
        $icoBrand = Get-PhoneHubIconXaml "SyncFrame" 18 $T.OnPrimary 1.8
        $icoSet   = Get-PhoneHubIconXaml "Settings"  13 $T.OnSurface 1.8
        $icoWiz   = Get-PhoneHubIconXaml "Wizard"    13 $T.OnPrimaryCont 1.8
        $icoDbg   = Get-PhoneHubIconXaml "Debug"     13 $T.Primary 1.8
        $icoClose = Get-PhoneHubIconXaml "Close"     12 $T.OnErrCont 2.0
        $icoScan  = Get-PhoneHubIconXaml "Scan"      15 $T.Primary 1.9

        function _MCard([string]$btnN, [string]$tN, [string]$sN, [string]$icoN, [string]$bg, [string]$fg, [string]$brd, [int]$r, [int]$c, [string]$bdg = "") {
            $ic = Get-PhoneHubIconXaml $icoN 16 $fg 1.85
            $hd = if ($bdg) { "<StackPanel Orientation=""Horizontal"" VerticalAlignment=""Center""><TextBlock x:Name=""$tN"" Foreground=""$($T.OnSurface)"" FontSize=""12.2"" FontWeight=""Bold"" VerticalAlignment=""Center""/><Border Background=""$($T.SurfaceHigh)"" CornerRadius=""6"" Padding=""5,1"" Margin=""6,0,0,0"" VerticalAlignment=""Center""><TextBlock Text=""$bdg"" FontSize=""8.2"" FontWeight=""Bold"" Foreground=""$($T.Primary)""/></Border></StackPanel>" }
                  else      { "<TextBlock x:Name=""$tN"" Foreground=""$($T.OnSurface)"" FontSize=""12.2"" FontWeight=""Bold"" TextTrimming=""CharacterEllipsis""/>" }
            return "<Button x:Name=""$btnN"" Grid.Row=""$r"" Grid.Column=""$c"" Style=""{StaticResource ModeCardBtn}""><Grid><Grid.ColumnDefinitions><ColumnDefinition Width=""Auto""/><ColumnDefinition Width=""*""/></Grid.ColumnDefinitions><Border Grid.Column=""0"" Width=""36"" Height=""36"" CornerRadius=""12"" Background=""$bg"" BorderBrush=""$brd"" BorderThickness=""0.9"" Margin=""0,0,10,0"" VerticalAlignment=""Center""><Grid HorizontalAlignment=""Center"" VerticalAlignment=""Center"">$ic</Grid></Border><StackPanel Grid.Column=""1"" VerticalAlignment=""Center"">$hd<TextBlock x:Name=""$sN"" Foreground=""$($T.OnSurfaceVar)"" FontSize=""9.6"" Opacity=""0.84"" Margin=""0,2,0,0"" TextWrapping=""Wrap""/></StackPanel></Grid></Button>"
        }
        $cardsXaml = (_MCard "BtnMirror" "TxtModeMirror" "TxtModeMirrorSub" "Mirror" $T.Mode1Bg $T.Mode1Fg $T.Mode1Brd 0 0) +
                     (_MCard "BtnAudio"  "TxtModeAudio"  "TxtModeAudioSub"  "Audio"  $T.Mode2Bg $T.Mode2Fg $T.Mode2Brd 0 2) +
                     (_MCard "BtnSync"   "TxtModeSync"   "TxtModeSyncSub"   "Sync"   $T.Mode3Bg $T.Mode3Fg $T.Mode3Brd 2 0) +
                     (_MCard "BtnDesktop" "TxtModeDesk"  "TxtModeDeskSub"   "Desktop" $T.Mode4Bg $T.Mode4Fg $T.Mode4Brd 2 2 "5.1")

        [xml]$xaml = @"
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="SyncFrame" Width="468" SizeToContent="Height" WindowStartupLocation="CenterScreen" WindowStyle="None"
        AllowsTransparency="True" Background="Transparent" Topmost="True" FontFamily="Segoe UI, Tahoma">
<Border CornerRadius="$($T.CardRadius)" BorderThickness="1.2">
<Border.Background><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBg)" Offset="0"/><GradientStop Color="$($T.WinBg2)" Offset="1"/></LinearGradientBrush></Border.Background>
<Border.BorderBrush><LinearGradientBrush StartPoint="0,0" EndPoint="1,1"><GradientStop Color="$($T.WinBorder)" Offset="0"/><GradientStop Color="$($T.WinBorder2)" Offset="1"/></LinearGradientBrush></Border.BorderBrush>
<Border.Effect><DropShadowEffect BlurRadius="28" ShadowDepth="7" Opacity="0.54" Color="Black"/></Border.Effect>
<Border.Resources>
<Style x:Key="PillBtn" TargetType="Button"><Setter Property="BorderThickness" Value="0"/><Setter Property="Cursor" Value="Hand"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="14" Padding="{TemplateBinding Padding}"><Grid><Border x:Name="hov" Background="#24FFFFFF" CornerRadius="14" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger><Trigger Property="IsPressed" Value="True"><Setter TargetName="hov" Property="Opacity" Value="0.6"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key="SegBtn" TargetType="Button"><Setter Property="Height" Value="29"/><Setter Property="BorderThickness" Value="0"/><Setter Property="Cursor" Value="Hand"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border Background="{TemplateBinding Background}" CornerRadius="10" Padding="6,0"><Grid><Border x:Name="hov" Background="#1CFFFFFF" CornerRadius="10" Opacity="0"/><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style x:Key="ModeCardBtn" TargetType="Button"><Setter Property="MinHeight" Value="64"/><Setter Property="Background" Value="$($T.SurfaceCont)"/><Setter Property="BorderBrush" Value="$($T.WinBorder2)"/><Setter Property="BorderThickness" Value="0.9"/><Setter Property="HorizontalContentAlignment" Value="Stretch"/><Setter Property="Cursor" Value="Hand"/><Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Button"><Border x:Name="cardBd" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="16" Padding="11,10"><Grid><Border x:Name="hov" Background="#1CFFFFFF" CornerRadius="15" Margin="-11,-10" Opacity="0"/><ContentPresenter VerticalAlignment="Center"/></Grid></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hov" Property="Opacity" Value="1"/><Setter TargetName="cardBd" Property="BorderBrush" Value="$($T.WinBorder)"/></Trigger><Trigger Property="IsPressed" Value="True"><Setter TargetName="hov" Property="Opacity" Value="0.5"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
</Border.Resources>
<Grid>
<Border CornerRadius="25,25,48,48" Height="64" VerticalAlignment="Top" IsHitTestVisible="False" Visibility="$($T.SheenVis)"><Border.Background><LinearGradientBrush StartPoint="0,0" EndPoint="0,1"><GradientStop Color="#3EFFFFFF" Offset="0"/><GradientStop Color="#00FFFFFF" Offset="1"/></LinearGradientBrush></Border.Background></Border>
<StackPanel Margin="20,18,20,15">
<Grid Margin="0,0,0,14" Cursor="SizeAll">
<StackPanel Orientation="Horizontal" VerticalAlignment="Center">
<Border Width="34" Height="34" CornerRadius="10" Background="Transparent" ClipToBounds="True" Margin="0,0,9,0"><Grid><Border x:Name="BrandVecFallback" CornerRadius="10" Background="$($T.Primary)"><Grid HorizontalAlignment="Center" VerticalAlignment="Center">$icoBrand</Grid></Border><Image x:Name="ImgBrandLogo" Stretch="Uniform" RenderOptions.BitmapScalingMode="HighQuality" Visibility="Collapsed"/></Grid></Border>
<TextBlock Text="SyncFrame" Foreground="$($T.OnSurface)" FontSize="17.5" FontWeight="Bold" VerticalAlignment="Center"/>
<Border Background="$($T.SurfaceHigh)" CornerRadius="9" Padding="6,2" Margin="7,0,0,0" VerticalAlignment="Center"><TextBlock Text="$($script:AppVersion)" Foreground="$($T.Primary)" FontSize="9.2" FontWeight="Bold"/></Border>
</StackPanel>
<StackPanel Orientation="Horizontal" HorizontalAlignment="Right" VerticalAlignment="Center">
<Button x:Name="BtnSettings" Height="30" Padding="9,0" Margin="0,0,5,0" Background="$($T.SurfaceHigh)" Foreground="$($T.OnSurface)" Style="{StaticResource PillBtn}"><StackPanel Orientation="Horizontal" VerticalAlignment="Center"><Grid Margin="0,0,5,0" VerticalAlignment="Center">$icoSet</Grid><TextBlock x:Name="TxtBtnSettings" FontSize="10" FontWeight="SemiBold" VerticalAlignment="Center"/></StackPanel></Button>
<Button x:Name="BtnHelp"  Width="28" Height="28" Margin="0,0,4,0" Background="$($T.PrimaryCont)" Style="{StaticResource PillBtn}">$icoWiz</Button>
<Button x:Name="BtnDebug" Width="28" Height="28" Margin="0,0,4,0" Background="$($T.SurfaceHigh)" Style="{StaticResource PillBtn}">$icoDbg</Button>
<Button x:Name="BtnLang"  Content="EN" Width="32" Height="28" Margin="0,0,4,0" Background="$($T.SurfaceHigh)" Foreground="$($T.OnSurface)" FontSize="10" FontWeight="Bold" Style="{StaticResource PillBtn}"/>
<Button x:Name="BtnClose" Width="28" Height="28" Background="$($T.ErrCont)" Style="{StaticResource PillBtn}">$icoClose</Button>
</StackPanel>
</Grid>
<TextBlock x:Name="LblIp" Foreground="$($T.OnSurfaceVar)" FontSize="10.5" FontWeight="SemiBold" Margin="2,0,2,5"/>
<Grid Margin="0,0,0,6"><Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="7"/><ColumnDefinition Width="40"/></Grid.ColumnDefinitions>
<TextBox x:Name="TxtIp" Grid.Column="0" Height="40" Background="$($T.SurfaceLow)" Foreground="$($T.OnSurface)" BorderBrush="$($T.WinBorder2)" BorderThickness="1" Padding="13,9" FontSize="13.5" CaretBrush="$($T.Primary)" VerticalContentAlignment="Center"><TextBox.Resources><Style TargetType="Border"><Setter Property="CornerRadius" Value="14"/></Style></TextBox.Resources></TextBox>
<Button x:Name="BtnScan" Grid.Column="2" Height="40" Background="$($T.SurfaceHigh)" Style="{StaticResource PillBtn}">$icoScan</Button>
</Grid>
<StackPanel x:Name="HistoryPanel" Orientation="Horizontal" Margin="0,2,0,12"/>
<StackPanel x:Name="QualBox" Margin="0,0,0,13">
<DockPanel Margin="2,0,2,5"><TextBlock x:Name="LblQualSub" Foreground="$($T.Primary)" FontSize="9.4" DockPanel.Dock="Right" VerticalAlignment="Center" Opacity="0.92"/><TextBlock x:Name="LblQual" Foreground="$($T.OnSurfaceVar)" FontSize="10.2" FontWeight="SemiBold" VerticalAlignment="Center"/></DockPanel>
<Border Background="$($T.SurfaceLow)" CornerRadius="13" Padding="3"><Grid><Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="3"/><ColumnDefinition Width="*"/><ColumnDefinition Width="3"/><ColumnDefinition Width="*"/><ColumnDefinition Width="3"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
<Button x:Name="BtnQAuto" Grid.Column="0" FontSize="10.2" FontWeight="SemiBold" Style="{StaticResource SegBtn}"/>
<Button x:Name="BtnQLow"  Grid.Column="2" FontSize="10.2" FontWeight="SemiBold" Style="{StaticResource SegBtn}"/>
<Button x:Name="BtnQBal"  Grid.Column="4" FontSize="10.2" FontWeight="SemiBold" Style="{StaticResource SegBtn}"/>
<Button x:Name="BtnQHigh" Grid.Column="6" FontSize="10.2" FontWeight="SemiBold" Style="{StaticResource SegBtn}"/>
</Grid></Border>
</StackPanel>
<Grid x:Name="ModeGrid"><Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="9"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions><Grid.RowDefinitions><RowDefinition Height="Auto"/><RowDefinition Height="9"/><RowDefinition Height="Auto"/></Grid.RowDefinitions>$cardsXaml</Grid>
<TextBlock x:Name="TxtStatus" Text="" Foreground="$($T.Primary)" FontSize="10.8" Margin="0,7,0,0" HorizontalAlignment="Center" TextWrapping="Wrap"/>
</StackPanel>
</Grid>
</Border></Window>
"@
        $script:LaunchWin = [Windows.Markup.XamlReader]::Load((New-Object System.Xml.XmlNodeReader $xaml))
        Apply-WindowGlass $script:LaunchWin
        try {
            if ($script:BrandLogoPng -and (Test-Path $script:BrandLogoPng)) {
                $lbmp = New-Object System.Windows.Media.Imaging.BitmapImage
                $lbmp.BeginInit(); $lbmp.CacheOption = "OnLoad"; $lbmp.DecodePixelWidth = 128
                $lbmp.UriSource = New-Object System.Uri($script:BrandLogoPng, [System.UriKind]::Absolute)
                $lbmp.EndInit(); $lbmp.Freeze()
                (LF "ImgBrandLogo").Source = $lbmp; (LF "ImgBrandLogo").Visibility = "Visible"
                (LF "BrandVecFallback").Visibility = "Collapsed"
            }
        } catch {}
        $script:LaunchRes = @{ Mode = "Exit"; IP = ""; Reload = $false }
        $script:LaunchWin.Add_MouseLeftButtonDown({ Safe-DragWindow $script:LaunchWin $_.OriginalSource })

        function script:Set-LaunchStatus([string]$msg) { (LF "TxtStatus").Text = $msg }
        (LF "TxtIp").Text = if ($script:Cfg.History.Count -gt 0) { $script:Cfg.History[0] } else { "" }

        function script:Update-LaunchQualUI {
            $bcQ = [Windows.Media.BrushConverter]::new(); $tkQ = Get-ThemeTokens
            foreach ($it in @(@{N="BtnQAuto";K="Auto";S=$script:L.QualAutoSub},@{N="BtnQLow";K="Low";S=$script:L.QualLowSub},@{N="BtnQBal";K="Balanced";S=$script:L.QualBalSub},@{N="BtnQHigh";K="High";S=$script:L.QualHighSub})) {
                $btn = LF $it.N
                if ($script:Cfg.Quality -eq $it.K) { $btn.Background = $bcQ.ConvertFrom($tkQ.Primary); $btn.Foreground = $bcQ.ConvertFrom($tkQ.OnPrimary); (LF "LblQualSub").Text = $it.S }
                else { $btn.Background = [Windows.Media.Brushes]::Transparent; $btn.Foreground = $bcQ.ConvertFrom($tkQ.OnSurfaceVar) }
            }
        }

        function script:Apply-LaunchLang {
            $script:L = $script:Strings[$script:Cfg.Lang]; $fa = ($script:Cfg.Lang -eq "FA")
            (LF "TxtBtnSettings").Text = if ($fa) { "تنظیمات" } else { "Settings" }
            (LF "BtnSettings").ToolTip = if ($fa) { "پنجره تنظیمات، پوسته، پالت رنگ و گزینه‌ها" } else { "Open Settings Window (Theme, Palette & Options)" }
            (LF "BtnHelp").ToolTip = $script:L.TipHelp; (LF "BtnScan").ToolTip = $script:L.TipScan; (LF "BtnDebug").ToolTip = $script:L.TipDebug
            (LF "BtnLang").Content = if ($fa) { "EN" } else { "فا" }
            foreach ($dn in @("QualBox","LblIp","TxtStatus","ModeGrid")) { (LF $dn).FlowDirection = $script:L.Dir }
            (LF "LblIp").Text = $script:L.IpLabel; (LF "LblQual").Text = $script:L.QualLabel
            (LF "BtnQAuto").Content = $script:L.QualAuto; (LF "BtnQLow").Content = $script:L.QualLow; (LF "BtnQBal").Content = $script:L.QualBal; (LF "BtnQHigh").Content = $script:L.QualHigh
            Update-LaunchQualUI
            (LF "TxtModeMirror").Text = $script:L.ModeMirror; (LF "TxtModeMirrorSub").Text = $script:L.ModeMirrorSub
            (LF "TxtModeAudio").Text  = $script:L.ModeAudio;  (LF "TxtModeAudioSub").Text  = $script:L.ModeAudioSub
            (LF "TxtModeSync").Text   = $script:L.ModeSync;   (LF "TxtModeSyncSub").Text   = $script:L.ModeSyncSub
            (LF "TxtModeDesk").Text   = $script:L.ModeDesk;   (LF "TxtModeDeskSub").Text   = $script:L.ModeDeskSub
        }
        Apply-LaunchLang

        (LF "BtnSettings").Add_Click({
            try {
                $changedTheme = Show-SettingsWindow ((LF "TxtIp").Text.Trim())
                if ($changedTheme) { $script:LaunchRes.Reload = $true; $script:LaunchWin.Close() }
            } catch { Write-PhoneHubException "BtnSettings" $_ $true }
        })
        (LF "BtnQAuto").Add_Click({ $script:Cfg.Quality = "Auto"; Save-Config; Update-LaunchQualUI })
        (LF "BtnQLow").Add_Click({  $script:Cfg.Quality = "Low";  Save-Config; Update-LaunchQualUI })
        (LF "BtnQBal").Add_Click({  $script:Cfg.Quality = "Balanced"; Save-Config; Update-LaunchQualUI })
        (LF "BtnQHigh").Add_Click({ $script:Cfg.Quality = "High"; Save-Config; Update-LaunchQualUI })
        if ($script:RemoteDisconnected) { Set-LaunchStatus $script:L.RemoteDiscMsg; $script:RemoteDisconnected = $false }

        (LF "BtnHelp").Add_Click({ try { $p = Show-SetupWizard ((LF "TxtIp").Text.Trim()); if ($p) { (LF "TxtIp").Text = $p; Set-LaunchStatus "$($script:L.ScanFound) $p" } } catch { Write-PhoneHubException "BtnHelp" $_ $true } })
        (LF "BtnScan").Add_Click({
            try {
                Set-LaunchStatus $script:L.ScanBusy; [System.Windows.Forms.Application]::DoEvents()
                $devs = Find-LanDevices
                if ($devs -and $devs.Count -gt 0) {
                    $f = $devs[0]
                    if ($f.Source -eq "USB") { Invoke-AdbSync "-s $($f.Serial) tcpip 5555" 2000 | Out-Null; Start-Sleep -Milliseconds 500; Invoke-AdbSync "connect $($f.Addr):5555" 2500 | Out-Null }
                    (LF "TxtIp").Text = $f.Addr; Set-LaunchStatus "$($script:L.ScanFound) $($f.Display)"
                } else { Set-LaunchStatus $script:L.ScanNone }
            } catch { Write-PhoneHubException "BtnScan" $_ $true }
        })
        (LF "BtnDebug").Add_Click({ try { Show-DebugPatcher ((LF "TxtIp").Text.Trim()) } catch { Write-PhoneHubException "BtnDebug" $_ $true } })
        (LF "BtnLang").Add_Click({ $script:Cfg.Lang = if ($script:Cfg.Lang -eq "FA") { "EN" } else { "FA" }; Save-Config; Apply-LaunchLang })

        $bc = [Windows.Media.BrushConverter]::new()
        $pillStyle = $script:LaunchWin.Content.Resources["PillBtn"]; $hp = LF "HistoryPanel"
        if ($script:Cfg.History.Count -eq 0) { $hp.Visibility = "Collapsed" }
        else {
            foreach ($hip in $script:Cfg.History) {
                $b = New-Object System.Windows.Controls.Button
                $b.Content = (Get-DeviceChipLabel $hip); $b.Margin = "0,0,6,0"; $b.Padding = "10,3.5"; $b.FontSize = 10.2
                $b.Background = $bc.ConvertFrom($T.SurfaceHigh); $b.Foreground = $bc.ConvertFrom($T.OnSurface); $b.Style = $pillStyle; $b.Tag = $hip
                $b.Add_Click({
                    param($s,$e)
                    $a = [string]$s.Tag
                    (LF "TxtIp").Text = $a
                    if (Apply-DeviceProfile $a) {
                        Update-LaunchQualUI
                        Set-LaunchStatus $(if($script:Cfg.Lang -eq "FA"){"✓ پروفایل اختصاصی $(Get-DeviceChipLabel $a) بارگذاری شد"}else{"✓ Loaded profile for $(Get-DeviceChipLabel $a)"})
                    }
                })
                $hp.Children.Add($b) | Out-Null
            }
        }

        function script:Launch-Go([string]$mode) {
            try {
                $ip = (LF "TxtIp").Text.Trim()
                if ($ip -notmatch '^\d{1,3}(?:\.\d{1,3}){3}(?::\d{1,5})?$') { Set-LaunchStatus $script:L.BadIp; return }
                $script:Cfg.History = @($ip) + ($script:Cfg.History | Where-Object { $_ -ne $ip }) | Select-Object -First 3
                Set-LaunchStatus $(if($script:Cfg.Lang -eq "FA"){"در حال اتصال و سنجش شبکه..."}else{"Connecting & probing LAN..."}); [System.Windows.Forms.Application]::DoEvents()
                Save-Config; Write-PhoneHubLog "INFO" "Launcher" "Starting mode: $mode | Quality=$($script:Cfg.Quality) | H265=$($script:Cfg.UseH265)"
                $script:LaunchRes.Mode = $mode; $script:LaunchRes.IP = $ip; $script:LaunchWin.Close()
            } catch { Write-PhoneHubException "Launch-Go" $_ $true }
        }
        (LF "BtnClose").Add_Click({ $script:LaunchWin.Close() })
        (LF "BtnMirror").Add_Click({ Launch-Go "Mirror" }); (LF "BtnAudio").Add_Click({ Launch-Go "Audio" })
        (LF "BtnSync").Add_Click({   Launch-Go "Sync"   }); (LF "BtnDesktop").Add_Click({ Launch-Go "Desktop" })
        $script:LaunchWin.ShowDialog() | Out-Null
        if (-not $script:LaunchRes.Reload) { return $script:LaunchRes }
    }
}

try {
    if ($script:TrayIcon) { $script:TrayIcon.Text = "SyncFrame ($($script:AppVersion))" }
    $script:Cfg = Load-Config; $script:L = $script:Strings[$script:Cfg.Lang]
    Write-PhoneHubLog "INFO" "Startup" "SyncFrame $($script:AppVersion) started | Theme=$($script:Cfg.Theme) | Lang=$($script:Cfg.Lang) | Quality=$($script:Cfg.Quality) | H265=$($script:Cfg.UseH265)"
    Set-SessionState "Idle" "Launcher ready"
    $sel = Show-Launcher
    while ($sel.Mode -ne "Exit") {
        $dp = if ($script:Cfg -and $script:Cfg.DefaultPort -ge 1024 -and $script:Cfg.DefaultPort -le 65535) { [int]$script:Cfg.DefaultPort } else { 5555 }
        $script:Target = if ($sel.IP -match ':\d+$') { $sel.IP } else { "$($sel.IP):$dp" }
        $script:AudioIndex = $null
        Set-SessionState "Connecting" "Connecting ADB" $sel.Mode
        Ensure-AdbConnected $script:Target | Out-Null
        $capsNow = Detect-DeviceCapabilities $script:Target
        Save-DeviceProfile $sel.IP $(if($capsNow -and $capsNow.Detected){$capsNow.Model}else{""})
        Write-PhoneHubLog "INFO" "Session" "Entering $($sel.Mode) | $(Get-DeviceCapsSummary)"
        Set-PhoneStatusNotification $sel.Mode; Start-PhoneNotifWatchdog; $lastMode = $sel.Mode
        $next = switch ($sel.Mode) { "Mirror" { Start-MirrorSession } "Audio" { Start-AudioSession } "Sync" { Start-SyncSession } "Desktop" { Start-DesktopSession } default { "Exit" } }
        Set-SessionState "Disconnecting" "Leaving $lastMode -> $next"
        Stop-PhoneNotifWatchdog; Stop-ScrcpySafe
        if ($lastMode -eq "Desktop" -and $script:ScreenTurnedOff) { Restore-PhoneScreenSync; $script:ScreenTurnedOff = $false }
        if ($next -in @("Mirror","Audio","Sync","Desktop")) { $sel.Mode = $next }
        elseif ($next -eq "Reconnect") {
            Invoke-ZeroFootprintPhoneCleanup $false
            Set-SessionState "Idle" "Returned to launcher"
            $sel = Show-Launcher
        }
        else { break }
    }
} catch { Write-PhoneHubException "MainLoop" $_ $true }
finally {
    Set-SessionState "Cleanup" "Final shutdown"
    Invoke-ZeroFootprintPhoneCleanup $true
    Write-PhoneHubLog "INFO" "Shutdown" "SyncFrame closed cleanly (zero-footprint)"
    foreach ($auxW in @($script:CallWin,$script:ModeMenuWin,$script:SettingsWin,$script:BugWin,$script:ConfirmWin,$script:DacWin,$script:MusicFolderWin)) { try { if ($auxW) { $auxW.Close() } } catch {} }
    try { $script:TrayIcon.Visible = $false; $script:TrayIcon.Dispose() } catch {}
}
#--- [/SUB-08.3] ---
#=== [/PART-08] ===
