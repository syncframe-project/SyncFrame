using System.Text.Encodings.Web;
using System.Text.Json;

namespace SyncFrame.Core;

public sealed record PersistedAppConfig
{
    public string Lang { get; init; } = "FA";
    public string ThemeSkin { get; init; } = "Glass";
    public double GlassOpacity { get; init; } = 0.42;
    public int GlassBlurRadius { get; init; } = 24;
    public string GlassBackdropStyle { get; init; } = "Acrylic";
    public string AccentSeedHex { get; init; } = "#38BDF8";
    public string DexWallpaper { get; init; } = "dex_wp_logo.png";
    public double DexWallpaperDim { get; init; } = 0.22;
    public double DexGlassLightIntensity { get; init; } = 0.72;
    public bool DexGlassLightMotion { get; init; } = true;
    public bool DexGlassFloorReflection { get; init; } = true;
    public bool GlobalMusicColorSync { get; init; } = true;
    public bool DockAtTop { get; init; } = false;
    public bool DexLayoutLocked { get; init; } = false;
    public bool DexTaskbarAutoHide { get; init; } = false;
    public string DexCalendarMode { get; init; } = "Jalali";
    public int DexAppDpi { get; init; } = 160;
    public bool DeskVdDesktopMode { get; init; } = true;
    public bool MtkAutoFix { get; init; } = true;
    public bool ThermalGuard { get; init; } = true;
    public bool Borderless { get; init; } = false;
    public bool WinNotifBridge { get; init; } = true;
    public bool AutoClipSync { get; init; } = true;
    public bool KillAdbOnExit { get; init; } = true;
    public bool MagicInputInDex { get; init; } = false;
    public bool MagicVolumeSlides { get; init; } = true;
    public bool GamingGamepadUhid { get; init; } = false;
    public string EncryptionMode { get; init; } = "Standard";
    public List<string> EnabledWidgets { get; init; } = ["AnalogClock", "Calendar", "BatteryRing", "MusicCard", "TodoList", "FocusTimer"];
    public string ActiveWorkspaceProfile { get; init; } = "Work";
    public string LastConnectedTarget { get; init; } = "";
    public string AudioRoute { get; init; } = "PC";
    public string CallAnswerMode { get; init; } = "Phone";
    public string KeyboardMode { get; init; } = "UHID";
    public bool ScreenOff { get; init; } = true;
    public bool UseH265 { get; init; } = true;
    public bool SensitiveClipboardFilter { get; init; } = true;
    public int OtpAutoClearSec { get; init; } = 60;
    public double MagicSensitivity { get; init; } = 1.0;
    public string ActiveEqPresetId { get; init; } = "iem_harman";
    public bool WasapiExclusiveBitPerfect { get; init; } = false;
    public double AudioVolumePercent { get; init; } = 85.0;
    public string DownloadsFolder { get; init; } = "";
    public string ScansFolder { get; init; } = "";
    public string AudioCacheFolder { get; init; } = "";
    public string MonitorCalibrationProfilesJson { get; init; } = "";
}

public sealed record CacheBreakdown(
    long UpdatesBytes,
    long AudioCacheBytes,
    long ThumbsAndLogsBytes,
    long LegacyTempBytes)
{
    public long TotalBytes => UpdatesBytes + AudioCacheBytes + ThumbsAndLogsBytes + LegacyTempBytes;
    public double TotalMegaBytes => TotalBytes / 1048576.0;
}

/// <summary>
/// Atomic JSON Config Store &amp; Drive C: Cache Cleaner (%LocalAppData%\SyncFrame\config.json).
/// </summary>
public static class ConfigStore
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string GetDataRoot()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(local))
            local = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(local, "SyncFrame");
    }

    public static string GetConfigPath() => Path.Combine(GetDataRoot(), "config.json");
    public static string GetDefaultAudioCacheDir() => Path.Combine(GetDataRoot(), "audio_cache");
    public static string GetDefaultThumbsDir() => Path.Combine(GetDataRoot(), "thumbs");

    public static PersistedAppConfig Load(string? path = null)
    {
        string fp = string.IsNullOrWhiteSpace(path) ? GetConfigPath() : path;
        try
        {
            if (File.Exists(fp))
            {
                string json = File.ReadAllText(fp);
                var loaded = JsonSerializer.Deserialize<PersistedAppConfig>(json);
                if (loaded is not null) return loaded;
            }
        }
        catch (Exception ex) { AppLogger.Exception("ConfigStore", ex); }
        return new PersistedAppConfig();
    }

    public static void SaveAtomic(PersistedAppConfig cfg, string? path = null)
    {
        string fp = string.IsNullOrWhiteSpace(path) ? GetConfigPath() : path;
        try
        {
            string? dir = Path.GetDirectoryName(fp);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = fp + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(cfg, JsonOpts));
            File.Move(tmp, fp, overwrite: true);
        }
        catch (Exception ex) { AppLogger.Exception("ConfigStore", ex); }
    }
}

public static class CacheCleanerService
{
    public static CacheBreakdown MeasureCache(string? customAudioCacheDir = null)
    {
        string root = ConfigStore.GetDataRoot();
        string audioDir = string.IsNullOrWhiteSpace(customAudioCacheDir) ? ConfigStore.GetDefaultAudioCacheDir() : customAudioCacheDir;

        long updates = ComputeDirBytes(Path.Combine(root, "updates"));
        long audio = ComputeDirBytes(audioDir);
        long thumbsAndLogs = ComputeDirBytes(Path.Combine(root, "thumbs"))
                           + ComputeDirBytes(Path.Combine(root, "logs"))
                           + ComputeDirBytes(Path.Combine(root, "EBWebView"));
        long legacyTemp = MeasureLegacyTempSyncFrameBytes();

        return new CacheBreakdown(updates, audio, thumbsAndLogs, legacyTemp);
    }

    /// <summary>
    /// Safely reclaims disk space from updates, audio cache, thumbnails, legacy WebView2 cache, and %TEMP%\SyncFrame*
    /// while strictly preserving config.json and user downloads!
    /// </summary>
    public static (long ReclaimedBytes, int DeletedEntries) CleanAllCaches(string? customAudioCacheDir = null)
    {
        var before = MeasureCache(customAudioCacheDir);
        int count = 0;
        string root = ConfigStore.GetDataRoot();
        string audioDir = string.IsNullOrWhiteSpace(customAudioCacheDir) ? ConfigStore.GetDefaultAudioCacheDir() : customAudioCacheDir;

        string[] safeDirs =
        [
            Path.Combine(root, "updates"),
            Path.Combine(root, "thumbs"),
            Path.Combine(root, "EBWebView"),
            audioDir
        ];

        foreach (string d in safeDirs)
        {
            if (Directory.Exists(d))
            {
                count += ClearDirectoryContentsSafe(d);
            }
        }

        // Clean legacy %TEMP%\SyncFrame* staging folders left over from v0.4 / v0.5.0
        try
        {
            string tempRoot = Path.GetTempPath();
            foreach (string dir in Directory.GetDirectories(tempRoot, "SyncFrame*"))
            {
                try { Directory.Delete(dir, recursive: true); count++; } catch { }
            }
            foreach (string file in Directory.GetFiles(tempRoot, "syncframe_*"))
            {
                try { File.Delete(file); count++; } catch { }
            }
        }
        catch { }

        var after = MeasureCache(customAudioCacheDir);
        long reclaimed = Math.Max(0, before.TotalBytes - after.TotalBytes);
        AppLogger.Info("CacheCleaner", $"Reclaimed {reclaimed / 1048576.0:F1} MB across {count} entries.");
        return (reclaimed, count);
    }

    private static long MeasureLegacyTempSyncFrameBytes()
    {
        long sum = 0;
        try
        {
            string tempRoot = Path.GetTempPath();
            foreach (string dir in Directory.GetDirectories(tempRoot, "SyncFrame*"))
                sum += ComputeDirBytes(dir);
            foreach (string file in Directory.GetFiles(tempRoot, "syncframe_*"))
                try { sum += new FileInfo(file).Length; } catch { }
        }
        catch { }
        return sum;
    }

    private static long ComputeDirBytes(string dir)
    {
        if (!Directory.Exists(dir)) return 0;
        long sum = 0;
        try
        {
            foreach (string f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                try { sum += new FileInfo(f).Length; } catch { }
        }
        catch { }
        return sum;
    }

    private static int ClearDirectoryContentsSafe(string dir)
    {
        int n = 0;
        try
        {
            foreach (string f in Directory.GetFiles(dir))
            {
                try { File.Delete(f); n++; } catch { }
            }
            foreach (string sub in Directory.GetDirectories(dir))
            {
                try { Directory.Delete(sub, recursive: true); n++; } catch { }
            }
        }
        catch { }
        return n;
    }
}
