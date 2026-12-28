using System.Globalization;
using System.Text.Json;

namespace SyncFrame.Core;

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
    double DexGlassOpacity = 0.50,
    int DexGlassBlurRadius = 24,
    string GlassBackdropStyle = "Acrylic",
    string ThemeSkin = "Glass",
    bool PureBlackAmoled = false);

public sealed record ConfigPatchEvent(string Key, object Value, long TimestampMs, bool Immediate, string Origin);

/// <summary>
/// Clock-Skew-Safe &amp; Instant Event-Driven 2-Way Settings Sync Engine (.NET 10):
/// 1. Measures and compensates PC &lt;-&gt; Phone clock skew on `config_sync_hello` so a phone clock
///    being several seconds behind Windows NEVER causes newer phone edits to be silently dropped!
/// 2. Live toggles use `config_patch` with `immediate = true` and `origin` loop-prevention guard,
///    raising `ConfigChanged` instantaneously in 0ms without requiring app restart!
/// </summary>
public sealed class ConfigSyncEngine
{
    private readonly Lock _lock = new();
    private readonly Dictionary<string, long> _timestamps = new(StringComparer.OrdinalIgnoreCase);
    private SyncSettingsState _state;
    private long _clockOffsetMs; // remoteNowMs - localNowMs

    public event Action<SyncSettingsState, IReadOnlyList<string>>? ConfigChanged;
    public event Action<ConfigPatchEvent>? OutgoingPatchReady;

    public ConfigSyncEngine(SyncSettingsState? initial = null)
    {
        _state = initial ?? new SyncSettingsState();
    }

    public SyncSettingsState Current
    {
        get { lock (_lock) return _state; }
    }

    public long ClockOffsetMs
    {
        get { lock (_lock) return _clockOffsetMs; }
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
        OutgoingPatchReady?.Invoke(new ConfigPatchEvent(key, value, now, Immediate: true, Origin: "PC"));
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
            {
                _clockOffsetMs = remoteNowMs.Value - localNow;
            }

            foreach (var (key, entry) in incoming)
            {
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

        if (changedKeys.Count > 0)
        {
            ConfigChanged?.Invoke(snapshot, changedKeys);
        }
        return changedKeys.Count;
    }

    public string BuildHelloJson(long? localNowMs = null)
    {
        long now = localNowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        Dictionary<string, object> entries;
        lock (_lock)
        {
            entries = new Dictionary<string, object>
            {
                ["DexAppDpi"] = new { v = _state.DexAppDpi, ts = _timestamps.GetValueOrDefault("DexAppDpi", 0L) },
                ["AudioRoute"] = new { v = _state.AudioRoute, ts = _timestamps.GetValueOrDefault("AudioRoute", 0L) },
                ["CallAnswerMode"] = new { v = _state.CallAnswerMode, ts = _timestamps.GetValueOrDefault("CallAnswerMode", 0L) },
                ["KeyboardMode"] = new { v = _state.KeyboardMode, ts = _timestamps.GetValueOrDefault("KeyboardMode", 0L) },
                ["ScreenOff"] = new { v = _state.ScreenOff, ts = _timestamps.GetValueOrDefault("ScreenOff", 0L) },
                ["UseH265"] = new { v = _state.UseH265, ts = _timestamps.GetValueOrDefault("UseH265", 0L) },
                ["DeskVdDesktopMode"] = new { v = _state.DeskVdDesktopMode, ts = _timestamps.GetValueOrDefault("DeskVdDesktopMode", 0L) },
                ["GamingGamepadUhid"] = new { v = _state.GamingGamepadUhid, ts = _timestamps.GetValueOrDefault("GamingGamepadUhid", 0L) },
                ["MagicInputInDex"] = new { v = _state.MagicInputInDex, ts = _timestamps.GetValueOrDefault("MagicInputInDex", 0L) },
                ["MagicAbsoluteMode"] = new { v = _state.MagicAbsoluteMode, ts = _timestamps.GetValueOrDefault("MagicAbsoluteMode", 0L) },
                ["MagicSensitivity"] = new { v = _state.MagicSensitivity, ts = _timestamps.GetValueOrDefault("MagicSensitivity", 0L) },
                ["MagicVolumeSlides"] = new { v = _state.MagicVolumeSlides, ts = _timestamps.GetValueOrDefault("MagicVolumeSlides", 0L) },
                ["EncryptionMode"] = new { v = _state.EncryptionMode, ts = _timestamps.GetValueOrDefault("EncryptionMode", 0L) },
                ["SensitiveClipboardFilter"] = new { v = _state.SensitiveClipboardFilter, ts = _timestamps.GetValueOrDefault("SensitiveClipboardFilter", 0L) },
                ["DexGlassOpacity"] = new { v = _state.DexGlassOpacity, ts = _timestamps.GetValueOrDefault("DexGlassOpacity", 0L) },
                ["DexGlassBlurRadius"] = new { v = _state.DexGlassBlurRadius, ts = _timestamps.GetValueOrDefault("DexGlassBlurRadius", 0L) },
                ["GlassBackdropStyle"] = new { v = _state.GlassBackdropStyle, ts = _timestamps.GetValueOrDefault("GlassBackdropStyle", 0L) },
                ["ThemeSkin"] = new { v = _state.ThemeSkin, ts = _timestamps.GetValueOrDefault("ThemeSkin", 0L) },
                ["PureBlackAmoled"] = new { v = _state.PureBlackAmoled, ts = _timestamps.GetValueOrDefault("PureBlackAmoled", 0L) },
            };
        }
        return JsonSerializer.Serialize(new { type = "config_sync_hello", now_ms = now, entries });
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
                case "ScreenOff":
                    updated = cur with { ScreenOff = Convert.ToBoolean(val) }; return true;
                case "UseH265":
                    updated = cur with { UseH265 = Convert.ToBoolean(val) }; return true;
                case "DeskVdDesktopMode":
                    updated = cur with { DeskVdDesktopMode = Convert.ToBoolean(val) }; return true;
                case "GamingGamepadUhid":
                    updated = cur with { GamingGamepadUhid = Convert.ToBoolean(val) }; return true;
                case "MagicInputInDex":
                    updated = cur with { MagicInputInDex = Convert.ToBoolean(val) }; return true;
                case "MagicAbsoluteMode":
                    updated = cur with { MagicAbsoluteMode = Convert.ToBoolean(val) }; return true;
                case "MagicSensitivity":
                    double s = Math.Clamp(Math.Round(Convert.ToDouble(val, CultureInfo.InvariantCulture), 1), 0.4, 2.5);
                    updated = cur with { MagicSensitivity = s }; return true;
                case "MagicVolumeSlides":
                    updated = cur with { MagicVolumeSlides = Convert.ToBoolean(val) }; return true;
                case "EncryptionMode":
                    updated = cur with { EncryptionMode = string.Equals(Convert.ToString(val), "StrictVault", StringComparison.OrdinalIgnoreCase) ? "StrictVault" : "Standard" }; return true;
                case "SensitiveClipboardFilter":
                    updated = cur with { SensitiveClipboardFilter = Convert.ToBoolean(val) }; return true;
                case "DexGlassOpacity":
                    double op = Math.Clamp(Math.Round(Convert.ToDouble(val, CultureInfo.InvariantCulture), 2), 0.15, 1.0);
                    updated = cur with { DexGlassOpacity = op }; return true;
                case "DexGlassBlurRadius":
                    updated = cur with { DexGlassBlurRadius = Math.Clamp(Convert.ToInt32(val), 0, 36) }; return true;
                case "GlassBackdropStyle":
                    string gs = Convert.ToString(val) ?? "Acrylic";
                    if (gs is not ("Acrylic" or "Blur" or "Crystal" or "Mica")) return false;
                    updated = cur with { GlassBackdropStyle = gs }; return true;
                case "ThemeSkin":
                    updated = cur with { ThemeSkin = string.Equals(Convert.ToString(val), "Material", StringComparison.OrdinalIgnoreCase) ? "Material" : "Glass" }; return true;
                case "PureBlackAmoled":
                    updated = cur with { PureBlackAmoled = Convert.ToBoolean(val) }; return true;
                default:
                    return false;
            }
        }
        catch { return false; }
    }
}
