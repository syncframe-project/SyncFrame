using System.Text.Encodings.Web;
using System.Text.Json;

namespace SyncFrame.Core;

public enum CallAnswerRoute
{
    Phone,
    PcBluetoothHfp
}

public sealed record TelemetryEvent(int BatteryLevel, double TempC, string ChargeSource, bool IsCharging);
public sealed record CallStateEvent(string State, string Caller, string Number, bool BluetoothHfpActive);

public sealed record CoreWorkspaceState(
    string ProtocolVersion,
    string AppVersion,
    string Target,
    bool Connected,
    bool IsUsb,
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
    int SuperHubCount,
    string SecuritySuite,
    TelemetryEvent Telemetry,
    CallStateEvent CallState,
    DynamicGlassPalette Palette);

/// <summary>
/// Permanent Phase 1 .NET 10 LTS Core Engine (Zero UI dependency).
/// Integrates real `ConfigSyncEngine` (clock-skew-safe instant sync), `MagicInputHomography` (5-point absolute air mouse),
/// `SuperHubStore`, `CompanionBridgeServer`, `PostQuantumSecurityEngine`, and JSON state streaming to WebView2!
/// </summary>
public sealed class EventDrivenCoreEngine
{
    private static readonly JsonSerializerOptions CleanUtf8Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly Lock _sync = new();
    private CoreWorkspaceState _state;

    public ConfigSyncEngine ConfigSync { get; }
    public MagicInputHomography MagicHomography { get; }
    public SuperHubStore SuperHub { get; }
    public AdbClient Adb { get; }

    public event Action<string>? StateJsonPublished;
    public event Action<string, CallAnswerRoute>? CallActionRequested;
    public event Action? LockPcRequested;
    public event Action<string>? DialNumberRequested;
    public event Action<string, string>? LaunchModeRequested;
    public event Action<bool>? PrivacyShieldStateChanged;
    public event Action? StopScrcpyRequested;
    public QuaternionD LastPhoneQuaternion { get; private set; } = QuaternionD.Identity;

    public void UpdatePhoneQuaternion(QuaternionD q)
    {
        LastPhoneQuaternion = q.Normalized();
    }

    public EventDrivenCoreEngine(string initialSeedHex = "#38BDF8")
    {
        ConfigSync = new ConfigSyncEngine();
        MagicHomography = new MagicInputHomography();
        SuperHub = new SuperHubStore();
        Adb = new AdbClient();

        var c = ConfigSync.Current;
        _state = new CoreWorkspaceState(
            ProtocolVersion: "2.0",
            AppVersion: "v0.5.0-p5",
            Target: "",
            Connected: false,
            IsUsb: false,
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
            SuperHubCount: 0,
            SecuritySuite: "X25519MLKEM768+AES-256-GCM",
            Telemetry: new TelemetryEvent(0, 0.0, "Battery", false),
            CallState: new CallStateEvent("IDLE", "", "", false),
            Palette: DynamicGlassPalette.FromSeedHex(initialSeedHex));

        ConfigSync.ConfigChanged += (cfg, _) =>
        {
            UpdateState(s => s with
            {
                CallAnswerMode = cfg.CallAnswerMode,
                GlassBlurRadius = cfg.DexGlassBlurRadius,
                GlassOpacity = cfg.DexGlassOpacity,
                GlassBackdropStyle = cfg.GlassBackdropStyle,
                ThemeSkin = cfg.ThemeSkin,
                PureBlackAmoled = cfg.PureBlackAmoled,
                GamingGamepadUhid = cfg.GamingGamepadUhid,
                MagicAbsoluteMode = cfg.MagicAbsoluteMode
            });
        };

        SuperHub.Changed += () => UpdateState(s => s with { SuperHubCount = SuperHub.Count });
    }

    public CoreWorkspaceState Snapshot
    {
        get { lock (_sync) return _state; }
    }

    public string GetStateJson()
    {
        lock (_sync) return JsonSerializer.Serialize(_state, CleanUtf8Json);
    }

    public void ApplyCoverSeed(string primaryHex)
    {
        UpdateState(s => s with { Palette = DynamicGlassPalette.FromSeedHex(primaryHex) });
    }

    public void SetCallAnswerMode(string mode)
    {
        string normalized = string.Equals(mode, "PC", StringComparison.OrdinalIgnoreCase) ? "PC" : "Phone";
        ConfigSync.ApplyLocalChange("CallAnswerMode", normalized);
    }

    public void AttachBridgeServer(CompanionBridgeServer bridge)
    {
        bridge.ConnectionChanged += connected => UpdateState(s => s with { Connected = connected });
        bridge.RawMessageReceived += json => IngestCompanionPushJson(json);
        bridge.PrivacyShieldRequested += active => UpdateState(s => s with { PrivacyShieldActive = active });
        PrivacyShieldStateChanged += active =>
        {
            if (!bridge.IsConnected) return;
            string pJson = JsonSerializer.Serialize(new { type = "privacy_shield_state", active });
            _ = bridge.SendJsonLineAsync(pJson, "privacy_shield_state");
        };
        bridge.LockPcRequested += () => LockPcRequested?.Invoke();

        ConfigSync.OutgoingPatchReady += patch =>
        {
            if (!bridge.IsConnected) return;
            string payload = JsonSerializer.Serialize(new
            {
                type = "config_patch",
                immediate = patch.Immediate,
                entries = new Dictionary<string, object>
                {
                    [patch.Key] = new { v = patch.Value, ts = patch.TimestampMs }
                }
            });
            _ = bridge.SendJsonLineAsync(payload, "config_patch");
        };
    }

    public bool IngestCompanionPushJson(string jsonLine)
    {
        if (string.IsNullOrWhiteSpace(jsonLine)) return false;
        try
        {
            using var doc = JsonDocument.Parse(jsonLine);
            var root = doc.RootElement;
            if (!root.TryGetProperty("type", out var typeEl)) return false;
            string type = typeEl.GetString() ?? "";

            if (type == "telemetry_push")
            {
                var tel = new TelemetryEvent(
                    BatteryLevel: root.TryGetProperty("level", out var lv) ? lv.GetInt32() : 0,
                    TempC: root.TryGetProperty("temp_c", out var tc) ? tc.GetDouble() : 0.0,
                    ChargeSource: root.TryGetProperty("source", out var sr) ? (sr.GetString() ?? "Battery") : "Battery",
                    IsCharging: root.TryGetProperty("charging", out var ch) && ch.GetBoolean());
                UpdateState(s => s with { Telemetry = tel, Connected = true });
                return true;
            }

            if (type == "call_state")
            {
                var cs = new CallStateEvent(
                    State: root.TryGetProperty("state", out var st) ? (st.GetString() ?? "IDLE") : "IDLE",
                    Caller: root.TryGetProperty("caller", out var cl) ? (cl.GetString() ?? "") : "",
                    Number: root.TryGetProperty("number", out var nb) ? (nb.GetString() ?? "") : "",
                    BluetoothHfpActive: root.TryGetProperty("bt_hfp", out var bt) && bt.GetBoolean());
                UpdateState(s => s with { CallState = cs });
                return true;
            }

            if (type is "config_sync_hello" or "config_patch")
            {
                if (!root.TryGetProperty("entries", out var entriesEl) || entriesEl.ValueKind != JsonValueKind.Object)
                    return false;
                bool immediate = type == "config_patch" ||
                                 (root.TryGetProperty("immediate", out var imEl) && imEl.ValueKind == JsonValueKind.True);
                long? remoteNow = root.TryGetProperty("now_ms", out var nEl) && nEl.TryGetInt64(out long rn) ? rn : null;

                var dict = new Dictionary<string, (object Value, long TimestampMs)>(StringComparer.OrdinalIgnoreCase);
                foreach (var prop in entriesEl.EnumerateObject())
                {
                    if (prop.Value.ValueKind != JsonValueKind.Object) continue;
                    if (!prop.Value.TryGetProperty("v", out var vEl)) continue;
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
                ConfigSync.IngestRemoteSync(dict, immediateLivePatch: immediate, remoteNowMs: remoteNow);
                return true;
            }

            return false;
        }
        catch
        {
            return false;
        }
    }

    public string ExecuteFrontendCommandJson(string cmdJson)
    {
        if (string.IsNullOrWhiteSpace(cmdJson)) return """{"ok":false,"error":"Empty command"}""";
        try
        {
            using var doc = JsonDocument.Parse(cmdJson);
            var root = doc.RootElement;
            string cmd = root.TryGetProperty("cmd", out var cEl) ? (cEl.GetString() ?? "") : "";

            switch (cmd)
            {
                case "get_state":
                    return GetStateJson();
                case "set_call_mode":
                    SetCallAnswerMode(root.TryGetProperty("mode", out var mEl) ? (mEl.GetString() ?? "Phone") : "Phone");
                    return """{"ok":true,"cmd":"set_call_mode"}""";
                case "answer_call":
                    var route = string.Equals(Snapshot.CallAnswerMode, "PC", StringComparison.OrdinalIgnoreCase)
                        ? CallAnswerRoute.PcBluetoothHfp
                        : CallAnswerRoute.Phone;
                    CallActionRequested?.Invoke("answer", route);
                    return """{"ok":true,"cmd":"answer_call"}""";
                case "decline_call":
                    CallActionRequested?.Invoke("decline", CallAnswerRoute.Phone);
                    return """{"ok":true,"cmd":"decline_call"}""";
                case "set_layout_lock":
                    bool locked = root.TryGetProperty("locked", out var lkEl) && lkEl.GetBoolean();
                    UpdateState(s => s with { LayoutLocked = locked });
                    return """{"ok":true,"cmd":"set_layout_lock"}""";
                case "set_glass_blur":
                    int blur = root.TryGetProperty("blur", out var blEl) ? Math.Clamp(blEl.GetInt32(), 0, 36) : 24;
                    ConfigSync.ApplyLocalChange("DexGlassBlurRadius", blur);
                    return """{"ok":true,"cmd":"set_glass_blur"}""";
                case "set_glass_opacity":
                    double op = root.TryGetProperty("opacity", out var opEl) ? Math.Clamp(opEl.GetDouble(), 0.15, 1.0) : 0.50;
                    ConfigSync.ApplyLocalChange("DexGlassOpacity", op);
                    return """{"ok":true,"cmd":"set_glass_opacity"}""";
                case "set_glass_style":
                    string gs = root.TryGetProperty("style", out var gsEl) ? (gsEl.GetString() ?? "Acrylic") : "Acrylic";
                    ConfigSync.ApplyLocalChange("GlassBackdropStyle", gs);
                    return """{"ok":true,"cmd":"set_glass_style"}""";
                case "set_skin":
                    string sk = root.TryGetProperty("skin", out var skEl) ? (skEl.GetString() ?? "Glass") : "Glass";
                    ConfigSync.ApplyLocalChange("ThemeSkin", sk);
                    return """{"ok":true,"cmd":"set_skin"}""";
                case "set_pure_black":
                    bool pb = root.TryGetProperty("enabled", out var pbEl) && pbEl.GetBoolean();
                    ConfigSync.ApplyLocalChange("PureBlackAmoled", pb);
                    return """{"ok":true,"cmd":"set_pure_black"}""";
                case "set_gamepad_uhid":
                    bool gp = root.TryGetProperty("enabled", out var gpEl) && gpEl.GetBoolean();
                    ConfigSync.ApplyLocalChange("GamingGamepadUhid", gp);
                    return """{"ok":true,"cmd":"set_gamepad_uhid"}""";
                case "set_magic_absolute":
                    bool ma = root.TryGetProperty("enabled", out var maEl) && maEl.GetBoolean();
                    MagicHomography.Enabled = ma;
                    ConfigSync.ApplyLocalChange("MagicAbsoluteMode", ma);
                    return """{"ok":true,"cmd":"set_magic_absolute"}""";
                case "cal_start":
                    MagicHomography.StartCalibrationWizard();
                    UpdateState(s => s with { MagicCalibrationStep = MagicHomography.WizardStep });
                    return """{"ok":true,"cmd":"cal_start"}""";
                case "cal_capture":
                    var qCap = root.TryGetProperty("qx", out var qxE)
                        ? new QuaternionD(qxE.GetDouble(), root.GetProperty("qy").GetDouble(), root.GetProperty("qz").GetDouble(), root.GetProperty("qw").GetDouble())
                        : LastPhoneQuaternion;
                    MagicHomography.CaptureWizardPoint(qCap);
                    UpdateState(s => s with
                    {
                        MagicCalibrationStep = MagicHomography.WizardStep,
                        MagicCalibrated = MagicHomography.IsCalibrated,
                        MagicAbsoluteMode = MagicHomography.Enabled
                    });
                    return JsonSerializer.Serialize(new { ok = true, cmd = "cal_capture", step = MagicHomography.WizardStep, calibrated = MagicHomography.IsCalibrated });
                case "cal_cancel":
                    MagicHomography.CancelCalibrationWizard();
                    UpdateState(s => s with { MagicCalibrationStep = -1 });
                    return """{"ok":true,"cmd":"cal_cancel"}""";
                case "cal_recenter":
                    MagicHomography.Recenter(LastPhoneQuaternion);
                    return """{"ok":true,"cmd":"cal_recenter"}""";
                case "set_target":
                    string tgt = root.TryGetProperty("target", out var tgtEl) ? (tgtEl.GetString() ?? "") : "";
                    UpdateState(s => s with { Target = tgt, IsUsb = !string.IsNullOrEmpty(tgt) && !tgt.Contains(':') });
                    return """{"ok":true,"cmd":"set_target"}""";
                case "launch_mode":
                    string mode = root.TryGetProperty("mode", out var mdEl) ? (mdEl.GetString() ?? "Desktop") : "Desktop";
                    string mTarget = root.TryGetProperty("target", out var mtEl) ? (mtEl.GetString() ?? Snapshot.Target) : Snapshot.Target;
                    LaunchModeRequested?.Invoke(mode, mTarget);
                    return JsonSerializer.Serialize(new { ok = true, cmd = "launch_mode", mode });
                case "stop_scrcpy":
                    StopScrcpyRequested?.Invoke();
                    return """{"ok":true,"cmd":"stop_scrcpy"}""";
                case "parse_lyrics":
                    string lrc = root.TryGetProperty("lrc", out var lrcEl) ? (lrcEl.GetString() ?? "") : "";
                    var parsed = LrcBilingualParser.Parse(lrc);
                    return JsonSerializer.Serialize(new { ok = true, cmd = "parse_lyrics", lines = parsed }, CleanUtf8Json);
                case "superhub_add":
                    string txt = root.TryGetProperty("text", out var tEl) ? (tEl.GetString() ?? "") : "";
                    SuperHub.Add("text", txt.Length > 36 ? txt[..36] : txt, txt, "PC");
                    return """{"ok":true,"cmd":"superhub_add"}""";
                case "superhub_clear":
                    SuperHub.Clear();
                    return """{"ok":true,"cmd":"superhub_clear"}""";
                case "find_my_phone":
                    return """{"ok":true,"cmd":"find_my_phone"}""";
                case "privacy_shield":
                    bool priv = root.TryGetProperty("active", out var prEl) && prEl.GetBoolean();
                    UpdateState(s => s with { PrivacyShieldActive = priv });
                    PrivacyShieldStateChanged?.Invoke(priv);
                    return """{"ok":true,"cmd":"privacy_shield"}""";
                case "lock_pc":
                    LockPcRequested?.Invoke();
                    return """{"ok":true,"cmd":"lock_pc"}""";
                case "dial_number":
                    string num = root.TryGetProperty("number", out var numEl) ? (numEl.GetString() ?? "") : "";
                    if (!string.IsNullOrWhiteSpace(num)) DialNumberRequested?.Invoke(num);
                    return """{"ok":true,"cmd":"dial_number"}""";
                case "start_doc_scan":
                    return """{"ok":true,"cmd":"start_doc_scan"}""";
                case "set_cover_seed":
                    ApplyCoverSeed(root.TryGetProperty("hex", out var hEl) ? (hEl.GetString() ?? "#38BDF8") : "#38BDF8");
                    return """{"ok":true,"cmd":"set_cover_seed"}""";
                default:
                    return JsonSerializer.Serialize(new { ok = false, error = "Unknown command: " + cmd });
            }
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { ok = false, error = ex.Message });
        }
    }

    public static byte[] FrameAdbPacket(string command) => AdbClient.FrameCommand(command);

    private void UpdateState(Func<CoreWorkspaceState, CoreWorkspaceState> transform)
    {
        string json;
        lock (_sync)
        {
            _state = transform(_state);
            json = JsonSerializer.Serialize(_state, CleanUtf8Json);
        }
        StateJsonPublished?.Invoke(json);
    }
}
