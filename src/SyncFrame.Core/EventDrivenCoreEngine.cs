using System.Text.Encodings.Web;
using System.Text.Json;

namespace SyncFrame.Core;

public enum CallAnswerRoute { Phone, PcBluetoothHfp }
public sealed record TelemetryEvent(int BatteryLevel, double TempC, string ChargeSource, bool IsCharging);
public sealed record CallStateEvent(string State, string Caller, string Number, bool BluetoothHfpActive);

public sealed record CoreWorkspaceState(
    string ProtocolVersion,
    string AppVersion,
    string Target,
    bool Connected,
    bool IsEncrypted,
    string SixDigitSas,
    string ActiveWorkspaceProfile,
    string CallAnswerMode,
    bool LayoutLocked,
    int GlassBlurRadius,
    double GlassOpacity,
    string GlassBackdropStyle,
    string ThemeSkin,
    bool PureBlackAmoled,
    bool PrivacyShieldActive,
    bool GamingGamepadUhid,
    bool MagicAbsoluteMode,
    bool MagicCalibrated,
    int MagicCalibrationStep,
    bool LiveInkActive,
    bool SpotlightDimmerActive,
    string ActiveEqPresetId,
    bool WasapiExclusiveBitPerfect,
    int SuperHubCount,
    string SecuritySuite,
    TelemetryEvent Telemetry,
    CallStateEvent CallState,
    DynamicGlassPalette Palette);

public sealed class EventDrivenCoreEngine
{
    private static readonly JsonSerializerOptions CleanUtf8Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly Lock _sync = new();
    private CoreWorkspaceState _state;

    public ConfigSyncEngine ConfigSync { get; } = new();
    public MagicInputHomography MagicHomography { get; } = new();
    public SuperHubStore SuperHub { get; } = new();
    public AdbClient Adb { get; } = new();
    public QuaternionD LastPhoneQuaternion { get; private set; } = QuaternionD.Identity;

    public event Action<CoreWorkspaceState>? StateChanged;
    public event Action<bool>? PrivacyShieldStateChanged;
    public event Action? LockPcRequested;

    public EventDrivenCoreEngine(string initialSeedHex = "#38BDF8")
    {
        var c = ConfigSync.Current;
        _state = new CoreWorkspaceState(
            ProtocolVersion: "2.1",
            AppVersion: "v0.5.1",
            Target: "",
            Connected: false,
            IsEncrypted: false,
            SixDigitSas: "",
            ActiveWorkspaceProfile: c.ActiveWorkspaceProfile,
            CallAnswerMode: c.CallAnswerMode,
            LayoutLocked: false,
            GlassBlurRadius: c.DexGlassBlurRadius,
            GlassOpacity: c.DexGlassOpacity,
            GlassBackdropStyle: c.GlassBackdropStyle,
            ThemeSkin: c.ThemeSkin,
            PureBlackAmoled: c.PureBlackAmoled,
            PrivacyShieldActive: false,
            GamingGamepadUhid: c.GamingGamepadUhid,
            MagicAbsoluteMode: c.MagicAbsoluteMode,
            MagicCalibrated: false,
            MagicCalibrationStep: -1,
            LiveInkActive: false,
            SpotlightDimmerActive: false,
            ActiveEqPresetId: c.ActiveEqPresetId,
            WasapiExclusiveBitPerfect: c.WasapiExclusiveBitPerfect,
            SuperHubCount: 0,
            SecuritySuite: SecureSessionV2.SuiteLabel,
            Telemetry: new TelemetryEvent(96, 28.0, "Battery", false),
            CallState: new CallStateEvent("IDLE", "", "", false),
            Palette: DynamicGlassPalette.FromSeedHex(initialSeedHex));

        ConfigSync.ConfigChanged += (cfg, _) => UpdateState(s => s with
        {
            ActiveWorkspaceProfile = cfg.ActiveWorkspaceProfile,
            CallAnswerMode = cfg.CallAnswerMode,
            GlassBlurRadius = cfg.DexGlassBlurRadius,
            GlassOpacity = cfg.DexGlassOpacity,
            GlassBackdropStyle = cfg.GlassBackdropStyle,
            ThemeSkin = cfg.ThemeSkin,
            PureBlackAmoled = cfg.PureBlackAmoled,
            GamingGamepadUhid = cfg.GamingGamepadUhid,
            MagicAbsoluteMode = cfg.MagicAbsoluteMode,
            ActiveEqPresetId = cfg.ActiveEqPresetId,
            WasapiExclusiveBitPerfect = cfg.WasapiExclusiveBitPerfect
        });
        SuperHub.Changed += () => UpdateState(s => s with { SuperHubCount = SuperHub.Count });
    }

    public CoreWorkspaceState Snapshot { get { lock (_sync) return _state; } }
    public string GetStateJson() => JsonSerializer.Serialize(Snapshot, CleanUtf8Json);
    public void UpdatePhoneQuaternion(QuaternionD q) => LastPhoneQuaternion = q.Normalized();
    public void ApplyCoverSeed(string primaryHex) => UpdateState(s => s with { Palette = DynamicGlassPalette.FromSeedHex(primaryHex) });

    public void SetPrivacyShield(bool active, bool notifyRemote = true)
    {
        UpdateState(s => s with { PrivacyShieldActive = active });
        if (notifyRemote) PrivacyShieldStateChanged?.Invoke(active);
    }

    public void SetTargetDevice(string serial) => UpdateState(s => s with { Target = serial ?? "" });

    public void AttachBridgeAndTransfer(CompanionBridgeServer bridge, ChunkedTransferEngine? transfer = null)
    {
        bridge.ConnectionChanged += connected => UpdateState(s => s with
        {
            Connected = connected,
            IsEncrypted = connected && bridge.IsEncrypted,
            SixDigitSas = connected ? bridge.SixDigitSas : ""
        });
        bridge.SessionKeyEstablished += key =>
        {
            transfer?.UpdateSessionKey(key);
            UpdateState(s => s with { IsEncrypted = true, SixDigitSas = bridge.SixDigitSas });
        };
        bridge.PrivacyShieldRequested += active => SetPrivacyShield(active, notifyRemote: false);
        bridge.LockPcRequested += () => LockPcRequested?.Invoke();
        bridge.RawMessageReceived += IngestPushJson;

        PrivacyShieldStateChanged += active =>
        {
            if (bridge.IsConnected)
                _ = bridge.SendJsonLineAsync(JsonSerializer.Serialize(new { type = "privacy_shield_state", active }), "privacy_shield_state");
        };

        ConfigSync.OutgoingPatchReady += patch =>
        {
            if (!bridge.IsConnected) return;
            string payload = JsonSerializer.Serialize(new
            {
                type = "config_patch",
                immediate = patch.Immediate,
                entries = new Dictionary<string, object> { [patch.Key] = new { v = patch.Value, ts = patch.TimestampMs } }
            }, CleanUtf8Json);
            _ = bridge.SendJsonLineAsync(payload, "config_patch");
        };
    }

    public void IngestPushJson(string jsonLine)
    {
        if (string.IsNullOrWhiteSpace(jsonLine)) return;
        try
        {
            using var doc = JsonDocument.Parse(jsonLine);
            var root = doc.RootElement;
            if (!root.TryGetProperty("type", out var tEl)) return;
            string type = tEl.GetString() ?? "";

            if (type == "telemetry_push")
            {
                var tel = new TelemetryEvent(
                    root.TryGetProperty("level", out var lv) ? lv.GetInt32() : 0,
                    root.TryGetProperty("temp_c", out var tc) ? tc.GetDouble() : 0.0,
                    root.TryGetProperty("source", out var sr) ? (sr.GetString() ?? "Battery") : "Battery",
                    root.TryGetProperty("charging", out var ch) && ch.GetBoolean());
                UpdateState(s => s with { Telemetry = tel, Connected = true });
            }
            else if (type is "config_sync_hello" or "config_patch")
            {
                if (!root.TryGetProperty("entries", out var entriesEl) || entriesEl.ValueKind != JsonValueKind.Object) return;
                bool imm = type == "config_patch" || (root.TryGetProperty("immediate", out var imEl) && imEl.ValueKind == JsonValueKind.True);
                long? remoteNow = root.TryGetProperty("now_ms", out var nEl) && nEl.TryGetInt64(out long rn) ? rn : null;
                var dict = new Dictionary<string, (object Value, long TimestampMs)>(StringComparer.OrdinalIgnoreCase);
                foreach (var prop in entriesEl.EnumerateObject())
                {
                    if (prop.Value.ValueKind != JsonValueKind.Object || !prop.Value.TryGetProperty("v", out var vEl)) continue;
                    long ts = prop.Value.TryGetProperty("ts", out var tsEl) && tsEl.TryGetInt64(out long tVal) ? tVal : 0L;
                    object? val = vEl.ValueKind switch
                    {
                        JsonValueKind.True => true,
                        JsonValueKind.False => false,
                        JsonValueKind.Number => vEl.TryGetInt32(out int iv) ? iv : vEl.GetDouble(),
                        JsonValueKind.String => vEl.GetString() ?? "",
                        _ => null
                    };
                    if (val is not null) dict[prop.Name] = (val, ts);
                }
                ConfigSync.IngestRemoteSync(dict, immediateLivePatch: imm, remoteNowMs: remoteNow);
            }
        }
        catch { }
    }

    private void UpdateState(Func<CoreWorkspaceState, CoreWorkspaceState> transform)
    {
        CoreWorkspaceState snap;
        lock (_sync) { _state = transform(_state); snap = _state; }
        StateChanged?.Invoke(snap);
    }
}
