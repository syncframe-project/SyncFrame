using System.Net.Sockets;
using System.Text;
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
    bool PrivacyShieldActive,
    bool GamingGamepadUhid,
    int SuperHubCount,
    string SecuritySuite,
    TelemetryEvent Telemetry,
    CallStateEvent CallState,
    DynamicGlassPalette Palette);

/// <summary>
/// Permanent Phase 1 .NET 10 LTS Core Engine (Zero UI dependency).
/// Handles Push v2 telemetry/call events, direct ADB port 5037 framing,
/// Dynamic Tinted Glass palette derivation, and JSON state streaming to any frontend (WebView2 / Avalonia / CLI).
/// </summary>
public sealed class EventDrivenCoreEngine
{
    private readonly Lock _sync = new();
    private CoreWorkspaceState _state;

    public event Action<string>? StateJsonPublished;
    public event Action<string, CallAnswerRoute>? CallActionRequested;

    public EventDrivenCoreEngine(string initialSeedHex = "#38BDF8")
    {
        _state = new CoreWorkspaceState(
            ProtocolVersion: "2.0",
            AppVersion: "v0.4.0-rc1",
            Target: "",
            Connected: false,
            IsUsb: false,
            CallAnswerMode: "Phone",
            LayoutLocked: false,
            GlassBlurRadius: 24,
            GlassOpacity: 0.50,
            PrivacyShieldActive: false,
            GamingGamepadUhid: false,
            SuperHubCount: 0,
            SecuritySuite: "X25519MLKEM768+AES-256-GCM",
            Telemetry: new TelemetryEvent(0, 0.0, "Battery", false),
            CallState: new CallStateEvent("IDLE", "", "", false),
            Palette: DynamicGlassPalette.FromSeedHex(initialSeedHex));
    }

    public CoreWorkspaceState Snapshot
    {
        get { lock (_sync) return _state; }
    }

    public string GetStateJson()
    {
        lock (_sync)
        {
            return JsonSerializer.Serialize(_state);
        }
    }

    public void ApplyCoverSeed(string primaryHex)
    {
        UpdateState(s => s with { Palette = DynamicGlassPalette.FromSeedHex(primaryHex) });
    }

    public void SetCallAnswerMode(string mode)
    {
        string normalized = string.Equals(mode, "PC", StringComparison.OrdinalIgnoreCase) ? "PC" : "Phone";
        UpdateState(s => s with { CallAnswerMode = normalized });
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
                    UpdateState(s => s with { GlassBlurRadius = blur });
                    return """{"ok":true,"cmd":"set_glass_blur"}""";
                case "set_gamepad_uhid":
                    bool gp = root.TryGetProperty("enabled", out var gpEl) && gpEl.GetBoolean();
                    UpdateState(s => s with { GamingGamepadUhid = gp });
                    return """{"ok":true,"cmd":"set_gamepad_uhid"}""";
                case "superhub_add":
                    UpdateState(s => s with { SuperHubCount = s.SuperHubCount + 1 });
                    return """{"ok":true,"cmd":"superhub_add"}""";
                case "find_my_phone":
                    return """{"ok":true,"cmd":"find_my_phone"}""";
                case "set_glass_opacity":
                    double op = root.TryGetProperty("opacity", out var opEl) ? Math.Clamp(opEl.GetDouble(), 0.15, 1.0) : 0.50;
                    UpdateState(s => s with { GlassOpacity = Math.Round(op, 2) });
                    return """{"ok":true,"cmd":"set_glass_opacity"}""";
                case "privacy_shield":
                    bool priv = root.TryGetProperty("active", out var prEl) && prEl.GetBoolean();
                    UpdateState(s => s with { PrivacyShieldActive = priv });
                    return """{"ok":true,"cmd":"privacy_shield"}""";
                case "lock_pc":
                    return """{"ok":true,"cmd":"lock_pc"}""";
                case "dial_number":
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

    /// <summary>
    /// Formats a native ADB Server TCP protocol packet (4-char uppercase hex length prefix + ASCII payload).
    /// </summary>
    public static byte[] FrameAdbPacket(string command)
    {
        byte[] payload = Encoding.UTF8.GetBytes(command);
        string prefix = payload.Length.ToString("X4");
        byte[] framed = new byte[4 + payload.Length];
        Encoding.ASCII.GetBytes(prefix, framed.AsSpan(0, 4));
        payload.CopyTo(framed.AsSpan(4));
        return framed;
    }

    public static async Task<string?> QueryAdbServerAsync(string command, CancellationToken ct = default)
    {
        using var tcp = new TcpClient { NoDelay = true };
        await tcp.ConnectAsync("127.0.0.1", 5037, ct);
        await using var stream = tcp.GetStream();
        await stream.WriteAsync(FrameAdbPacket(command), ct);

        byte[] status = new byte[4];
        int read = await stream.ReadAsync(status, ct);
        if (read < 4 || Encoding.ASCII.GetString(status) != "OKAY") return null;

        byte[] lenBuf = new byte[4];
        if (await stream.ReadAsync(lenBuf, ct) < 4) return "";
        int len = Convert.ToInt32(Encoding.ASCII.GetString(lenBuf), 16);
        if (len <= 0) return "";
        byte[] body = new byte[len];
        int offset = 0;
        while (offset < len)
        {
            int n = await stream.ReadAsync(body.AsMemory(offset, len - offset), ct);
            if (n <= 0) break;
            offset += n;
        }
        return Encoding.UTF8.GetString(body, 0, offset);
    }

    private void UpdateState(Func<CoreWorkspaceState, CoreWorkspaceState> transform)
    {
        string json;
        lock (_sync)
        {
            _state = transform(_state);
            json = JsonSerializer.Serialize(_state);
        }
        StateJsonPublished?.Invoke(json);
    }
}
