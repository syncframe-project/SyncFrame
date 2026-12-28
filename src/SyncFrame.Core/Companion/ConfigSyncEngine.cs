using System.Globalization;
using System.Text.Json;

namespace SyncFrame.Core;

public sealed record WorkspaceProfilePreset(
    string Id,
    string Name,
    string WallpaperFile,
    string AudioRoute,
    bool GamingGamepadUhid,
    bool PureBlackAmoled,
    bool EnableDnd,
    string EqPresetId);

public sealed record RegisteredMeshDevice(
    string DeviceId,
    string DisplayName,
    string LastEndpoint,
    int PreferredDpi,
    string PreferredAudioRoute,
    string MonitorCalibrationKey,
    DateTime LastSeenUtc);

public sealed record SyncSettingsState(
    int DexAppDpi = 160,
    string AudioRoute = "PC",
    string CallAnswerMode = "Phone",
    string KeyboardMode = "UHID",
    bool ScreenOff = true,
    bool UseH265 = true,
    bool DeskVdDesktopMode = true,
    bool GamingGamepadUhid = false,
    bool MagicInputInDex = false,
    bool MagicAbsoluteMode = false,
    double MagicSensitivity = 1.0,
    bool MagicVolumeSlides = true,
    string EncryptionMode = "Standard",
    bool SensitiveClipboardFilter = true,
    double DexGlassOpacity = 0.42,
    int DexGlassBlurRadius = 24,
    string GlassBackdropStyle = "Acrylic",
    string ThemeSkin = "Glass",
    bool PureBlackAmoled = false,
    bool AutoAmoledNightOrLowBattery = true,
    string ActiveWorkspaceProfile = "Work",
    string DexWallpaper = "dex_wp_logo.png",
    string ActiveEqPresetId = "iem_harman",
    bool WasapiExclusiveBitPerfect = false,
    string SharedFilesSaveFolder = "");

public sealed record ConfigPatchEvent(string Key, object Value, long TimestampMs, bool Immediate, string Origin);

/// <summary>
/// Clock-Skew-Safe Instant 2-Way Config Sync + Workspace Profiles + Auto-AMOLED Rule + Multi-Device Mesh!
/// </summary>
public sealed class ConfigSyncEngine
{
    public static readonly IReadOnlyList<WorkspaceProfilePreset> BuiltInProfiles =
    [
        new("Work", "Work & Presentation", "dex_wp_logo.png", "PC", GamingGamepadUhid: false, PureBlackAmoled: false, EnableDnd: true, EqPresetId: "vocal_persian"),
        new("Gaming", "Low-Latency Gaming", "dex_wp_owl.jpg", "PC", GamingGamepadUhid: true, PureBlackAmoled: true, EnableDnd: true, EqPresetId: "deep_bass"),
        new("Media", "Audiophile & Media", "dex_wp_rose.jpg", "PC", GamingGamepadUhid: false, PureBlackAmoled: false, EnableDnd: false, EqPresetId: "iem_harman"),
    ];

    private readonly Lock _lock = new();
    private readonly Dictionary<string, long> _timestamps = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, RegisteredMeshDevice> _meshDevices = new(StringComparer.OrdinalIgnoreCase);
    private SyncSettingsState _state;
    private long _clockOffsetMs;

    public event Action<SyncSettingsState, IReadOnlyList<string>>? ConfigChanged;
    public event Action<ConfigPatchEvent>? OutgoingPatchReady;

    public ConfigSyncEngine(SyncSettingsState? initial = null)
    {
        _state = initial ?? new SyncSettingsState();
    }

    public SyncSettingsState Current { get { lock (_lock) return _state; } }
    public long ClockOffsetMs { get { lock (_lock) return _clockOffsetMs; } }

    public IReadOnlyList<RegisteredMeshDevice> ListMeshDevices() { lock (_lock) return [.. _meshDevices.Values.OrderByDescending(d => d.LastSeenUtc)]; }

    public void RegisterOrUpdateMeshDevice(string deviceId, string name, string endpoint)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return;
        lock (_lock)
        {
            var prev = _meshDevices.GetValueOrDefault(deviceId);
            _meshDevices[deviceId] = new RegisteredMeshDevice(
                deviceId,
                string.IsNullOrWhiteSpace(name) ? deviceId : name,
                endpoint ?? "",
                prev?.PreferredDpi ?? _state.DexAppDpi,
                prev?.PreferredAudioRoute ?? _state.AudioRoute,
                prev?.MonitorCalibrationKey ?? "1920x1080",
                DateTime.UtcNow);
        }
    }

    public bool ApplyWorkspaceProfile(string profileId)
    {
        var preset = BuiltInProfiles.FirstOrDefault(p => string.Equals(p.Id, profileId, StringComparison.OrdinalIgnoreCase));
        if (preset is null) return false;
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        SyncSettingsState next;
        lock (_lock)
        {
            _state = _state with
            {
                ActiveWorkspaceProfile = preset.Id,
                AudioRoute = preset.AudioRoute,
                GamingGamepadUhid = preset.GamingGamepadUhid,
                PureBlackAmoled = preset.PureBlackAmoled,
                ActiveEqPresetId = preset.EqPresetId
            };
            _timestamps["AudioRoute"] = now;
            _timestamps["GamingGamepadUhid"] = now;
            _timestamps["PureBlackAmoled"] = now;
            next = _state;
        }
        ConfigChanged?.Invoke(next, ["ActiveWorkspaceProfile", "AudioRoute", "GamingGamepadUhid", "PureBlackAmoled", "ActiveEqPresetId"]);
        OutgoingPatchReady?.Invoke(new ConfigPatchEvent("DexWallpaper", preset.WallpaperFile, now, true, "PC"));
        return true;
    }

    /// <summary>
    /// Evaluates Smart Auto-AMOLED rule: turns on true #000000 Pure Black automatically at night (22:00..06:59) or when phone battery &lt;= 20%!
    /// </summary>
    public bool ShouldActivateEffectivePureBlack(int phoneBatteryPct, int localHour0To23)
    {
        var s = Current;
        if (s.PureBlackAmoled) return true;
        if (!s.AutoAmoledNightOrLowBattery) return false;
        bool isNight = localHour0To23 >= 22 || localHour0To23 < 7;
        bool isLowBat = phoneBatteryPct is > 0 and <= 20;
        return isNight || isLowBat;
    }

    public bool ApplyLocalChange(string key, object value, long? utcNowMs = null)
    {
        long now = utcNowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        SyncSettingsState next;
        lock (_lock)
        {
            if (!TryApplyKey(_state, key, value, out next)) return false;
            _state = next;
            _timestamps[key] = now;
        }
        ConfigChanged?.Invoke(next, [key]);
        // PureBlackAmoled & AutoAmoled are strictly device-local (e.g. AMOLED Phone ON while IPS Laptop OFF)!
        if (!string.Equals(key, "PureBlackAmoled", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(key, "AutoAmoledNightOrLowBattery", StringComparison.OrdinalIgnoreCase))
        {
            OutgoingPatchReady?.Invoke(new ConfigPatchEvent(key, value, now, Immediate: true, Origin: "PC"));
        }
        return true;
    }

    public int IngestRemoteSync(
        IReadOnlyDictionary<string, (object Value, long TimestampMs)> incoming,
        bool immediateLivePatch = false,
        long? remoteNowMs = null,
        long? localNowMs = null)
    {
        long localNow = localNowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var changedKeys = new List<string>();
        SyncSettingsState snapshot;

        lock (_lock)
        {
            if (remoteNowMs.HasValue && remoteNowMs.Value > 0)
                _clockOffsetMs = remoteNowMs.Value - localNow;

            foreach (var (key, entry) in incoming)
            {
                // Device-local display panel settings MUST NEVER be overwritten by remote peer!
                if (string.Equals(key, "PureBlackAmoled", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(key, "AutoAmoledNightOrLowBattery", StringComparison.OrdinalIgnoreCase))
                    continue;
                long normalizedRemoteTs = entry.TimestampMs - _clockOffsetMs;
                long localTs = _timestamps.GetValueOrDefault(key, 0L);

                if (immediateLivePatch || normalizedRemoteTs > localTs)
                {
                    if (TryApplyKey(_state, key, entry.Value, out var updated))
                    {
                        _state = updated;
                        _timestamps[key] = immediateLivePatch ? Math.Max(localNow, normalizedRemoteTs) : normalizedRemoteTs;
                        changedKeys.Add(key);
                    }
                }
            }
            snapshot = _state;
        }

        if (changedKeys.Count > 0) ConfigChanged?.Invoke(snapshot, changedKeys);
        return changedKeys.Count;
    }

    public static bool TryApplyKey(SyncSettingsState cur, string key, object val, out SyncSettingsState updated)
    {
        updated = cur;
        try
        {
            switch (key)
            {
                case "DexAppDpi":
                    int dpi = Convert.ToInt32(val);
                    if (dpi is < 100 or > 280) return false;
                    updated = cur with { DexAppDpi = dpi }; return true;
                case "AudioRoute":
                    string ar = Convert.ToString(val) ?? "PC";
                    if (ar is not ("PC" or "Phone" or "Both")) return false;
                    updated = cur with { AudioRoute = ar }; return true;
                case "CallAnswerMode":
                    updated = cur with { CallAnswerMode = string.Equals(Convert.ToString(val), "PC", StringComparison.OrdinalIgnoreCase) ? "PC" : "Phone" }; return true;
                case "KeyboardMode":
                    updated = cur with { KeyboardMode = string.Equals(Convert.ToString(val), "SDK", StringComparison.OrdinalIgnoreCase) ? "SDK" : "UHID" }; return true;
                case "ScreenOff": updated = cur with { ScreenOff = Convert.ToBoolean(val) }; return true;
                case "UseH265": updated = cur with { UseH265 = Convert.ToBoolean(val) }; return true;
                case "DeskVdDesktopMode": updated = cur with { DeskVdDesktopMode = Convert.ToBoolean(val) }; return true;
                case "GamingGamepadUhid": updated = cur with { GamingGamepadUhid = Convert.ToBoolean(val) }; return true;
                case "MagicInputInDex": updated = cur with { MagicInputInDex = Convert.ToBoolean(val) }; return true;
                case "MagicAbsoluteMode": updated = cur with { MagicAbsoluteMode = Convert.ToBoolean(val) }; return true;
                case "MagicSensitivity":
                    updated = cur with { MagicSensitivity = Math.Clamp(Math.Round(Convert.ToDouble(val, CultureInfo.InvariantCulture), 1), 0.4, 2.5) }; return true;
                case "MagicVolumeSlides": updated = cur with { MagicVolumeSlides = Convert.ToBoolean(val) }; return true;
                case "SensitiveClipboardFilter": updated = cur with { SensitiveClipboardFilter = Convert.ToBoolean(val) }; return true;
                case "DexGlassOpacity":
                    updated = cur with { DexGlassOpacity = Math.Clamp(Math.Round(Convert.ToDouble(val, CultureInfo.InvariantCulture), 2), 0.15, 1.0) }; return true;
                case "DexGlassBlurRadius":
                    updated = cur with { DexGlassBlurRadius = Math.Clamp(Convert.ToInt32(val), 0, 36) }; return true;
                case "GlassBackdropStyle":
                    string gs = Convert.ToString(val) ?? "Acrylic";
                    if (gs is not ("Acrylic" or "Blur" or "Crystal" or "Mica")) return false;
                    updated = cur with { GlassBackdropStyle = gs }; return true;
                case "ThemeSkin":
                    updated = cur with { ThemeSkin = string.Equals(Convert.ToString(val), "Material", StringComparison.OrdinalIgnoreCase) ? "Material" : "Glass" }; return true;
                case "PureBlackAmoled": updated = cur with { PureBlackAmoled = Convert.ToBoolean(val) }; return true;
                case "DexWallpaper": updated = cur with { DexWallpaper = Convert.ToString(val) ?? "dex_wp_logo.png" }; return true;
                case "AutoAmoledNightOrLowBattery": updated = cur with { AutoAmoledNightOrLowBattery = Convert.ToBoolean(val) }; return true;
                case "ActiveEqPresetId": updated = cur with { ActiveEqPresetId = Convert.ToString(val) ?? "flat" }; return true;
                case "WasapiExclusiveBitPerfect": updated = cur with { WasapiExclusiveBitPerfect = Convert.ToBoolean(val) }; return true;
                case "SharedFilesSaveFolder": updated = cur with { SharedFilesSaveFolder = Convert.ToString(val) ?? "" }; return true;
                default: return false;
            }
        }
        catch { return false; }
    }
}
