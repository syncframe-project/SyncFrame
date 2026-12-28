using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace SyncFrame.Core;

public sealed record MagicInputPacket(
    string Kind,
    double Dx = 0, double Dy = 0,
    double NormX = 0.5, double NormY = 0.5,
    double Qx = 0, double Qy = 0, double Qz = 0, double Qw = 1,
    long TimestampMs = 0,
    string Button = "left",
    string Action = "click",
    int ScrollX = 0, int ScrollY = 0,
    string Text = "",
    bool Active = false);

public sealed record CompanionMediaSnapshot(
    bool Active,
    bool IsPlaying,
    string Title,
    string Artist,
    string PackageName,
    long PositionMs,
    long DurationMs,
    byte[]? ArtBytes,
    string AccentHex);

public sealed record CompanionAppIconItem(string PackageName, string Label, byte[]? IconPngBytes);

public sealed record CompanionNotificationItem(
    string Key,
    string PackageName,
    string AppName,
    string Title,
    string Body,
    bool CanReply,
    long PostedMs,
    bool IsLive = false,
    int Prog = 0,
    int MaxProg = 0);

public sealed record CompanionWidgetEntry(
    string Provider,
    string PackageName,
    string AppName,
    string Label,
    int MinW,
    int MinH,
    byte[]? PreviewBytes);

public sealed record CompanionRecentPhoto(
    string RemotePath,
    string FileName,
    long SizeBytes,
    byte[]? ThumbBytes);

public sealed record CompanionSharePayload(
    string Kind,
    string NameOrText,
    string RemotePath,
    long SizeBytes,
    byte[]? InlineFileBytes);

public sealed class CompanionBridgeServer : IAsyncDisposable, IDisposable
{
    private readonly int _requestedPort;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly SecureSessionV2 _session = new();

    private TcpListener? _listener;
    private TcpClient? _activeClient;
    private StreamWriter? _writer;
    private CancellationTokenSource? _cts;
    private Task? _acceptTask;

    public int ListeningPort { get; private set; }
    public bool IsConnected { get; private set; }
    public bool IsEncrypted => _session.IsEstablished;
    public string LocalFingerprint => _session.LocalFingerprint;
    public string PeerFingerprint => _session.PeerFingerprint;
    public string SixDigitSas => _session.SixDigitSas;
    public TrustPinStore TrustStore { get; } = new();

    public event Action<bool>? ConnectionChanged;
    public event Action<string>? RawMessageReceived;
    public event Action<MagicInputPacket>? MagicInputReceived;
    public event Action<bool>? PrivacyShieldRequested;
    public event Action? LockPcRequested;
    public event Action<byte[]>? SessionKeyEstablished;
    public event Action<CompanionMediaSnapshot>? MediaStateReceived;
    public event Action<IReadOnlyList<CompanionAppIconItem>>? AppsIconsBatchReceived;
    public event Action<IReadOnlyList<CompanionNotificationItem>>? NotificationsReceived;
    public event Action<CallStateEvent>? CallStateReceived;
    public event Action<string>? PhoneClipboardReceived;
    public event Action<int, int>? PhoneVolumeChanged;
    public event Action<string>? MonetPaletteReceived;
    public event Action<IReadOnlyList<CompanionWidgetEntry>, bool>? WidgetsCatalogReceived;
    public event Action<int, byte[]>? WidgetFrameReceived;
    public event Action<IReadOnlyDictionary<string, byte[]>>? ThumbsBatchReceived;
    public event Action<IReadOnlyList<CompanionRecentPhoto>>? RecentPhotosReceived;
    public event Action<CompanionSharePayload>? ShareToPcReceived;
    public event Action<string>? ScrcpyDropFileReceived;

    public CompanionBridgeServer(int port = 27189) => _requestedPort = port;

    public void Start()
    {
        if (_listener is not null) return;
        _cts = new CancellationTokenSource();
        try
        {
            _listener = new TcpListener(IPAddress.Any, _requestedPort);
            _listener.Start();
        }
        catch
        {
            _listener = new TcpListener(IPAddress.Loopback, _requestedPort);
            _listener.Start();
        }
        ListeningPort = ((IPEndPoint)_listener.LocalEndpoint).Port;
        AppLogger.Info("Companion", $"Bridge TCP server listening on port {ListeningPort}");
        _acceptTask = AcceptLoopAsync(_cts.Token);
    }

    public async Task<bool> SendJsonLineAsync(string rawJson, string msgType, CancellationToken ct = default)
    {
        await _writeLock.WaitAsync(ct);
        try
        {
            if (_writer is null || !IsConnected) return false;
            string wire = rawJson;
            if (_session.IsEstablished && msgType is not ("sec_handshake" or "ping" or "pong"))
            {
                string enc = _session.EncryptGcmFrame(rawJson, "ctrl");
                wire = JsonSerializer.Serialize(new { type = "enc_gcm", data = enc });
            }
            await _writer.WriteLineAsync(wire.AsMemory(), ct);
            await _writer.FlushAsync(ct);
            return true;
        }
        catch { return false; }
        finally { _writeLock.Release(); }
    }

    public Task<bool> SendMediaControlAsync(string action) =>
        SendJsonLineAsync(JsonSerializer.Serialize(new { type = "media_control", action }), "media_control");

    public Task<bool> SendMediaSeekAsync(long posMs) =>
        SendJsonLineAsync(JsonSerializer.Serialize(new { type = "media_seek", pos_ms = Math.Max(0L, posMs) }), "media_seek");

    public Task<bool> SendRequestMediaAsync() =>
        SendJsonLineAsync(JsonSerializer.Serialize(new { type = "get_media" }), "get_media");

    public Task<bool> SendRequestAppsIconsAsync(IEnumerable<string>? knownPkgs = null) =>
        SendJsonLineAsync(JsonSerializer.Serialize(new { type = "get_apps_icons", known_pkgs = knownPkgs?.ToArray() ?? [] }), "get_apps_icons");

    public Task<bool> SendRequestWidgetsAsync() =>
        SendJsonLineAsync(JsonSerializer.Serialize(new { type = "get_widgets" }), "get_widgets");

    public Task<bool> SendBindWidgetAsync(int clientWidgetId, string provider, int widthPx = 320, int heightPx = 220) =>
        SendJsonLineAsync(JsonSerializer.Serialize(new { type = "bind_widget", widget_id = clientWidgetId, provider, width = widthPx, height = heightPx }), "bind_widget");

    public Task<bool> SendUnbindWidgetAsync(int clientWidgetId) =>
        SendJsonLineAsync(JsonSerializer.Serialize(new { type = "unbind_widget", widget_id = clientWidgetId }), "unbind_widget");

    public Task<bool> SendRefreshWidgetAsync(int clientWidgetId) =>
        SendJsonLineAsync(JsonSerializer.Serialize(new { type = "refresh_widget", widget_id = clientWidgetId }), "refresh_widget");

    public Task<bool> SendRequestThumbsBatchAsync(IEnumerable<string> remotePaths) =>
        SendJsonLineAsync(JsonSerializer.Serialize(new { type = "get_thumbs_batch", paths = remotePaths.Take(24).ToArray() }), "get_thumbs_batch");

    public Task<bool> SendRequestRecentPhotosAsync(int maxCount = 18) =>
        SendJsonLineAsync(JsonSerializer.Serialize(new { type = "get_recent_photos", max = Math.Clamp(maxCount, 6, 36) }), "get_recent_photos");

    public Task<bool> SendShareFileToAppAsync(string remotePath, string targetPkg = "") =>
        SendJsonLineAsync(JsonSerializer.Serialize(new { type = "share_file_to_app", path = remotePath, pkg = targetPkg }), "share_file_to_app");

    public Task<bool> SendSetPhoneVolumeAsync(int level) =>
        SendJsonLineAsync(JsonSerializer.Serialize(new { type = "set_volume", level = Math.Max(0, level) }), "set_volume");

    public Task<bool> SendFindMyPhoneAsync(bool active = true) =>
        SendJsonLineAsync(JsonSerializer.Serialize(new { type = "find_my_phone", active }), "find_my_phone");

    public Task<bool> SendCallActionAsync(string action, string route = "Phone") =>
        SendJsonLineAsync(JsonSerializer.Serialize(new { type = "call_control", action, route }), "call_control");

    public Task<bool> SendReplyNotificationAsync(string key, string text) =>
        SendJsonLineAsync(JsonSerializer.Serialize(new { type = "reply_notification", key, text }), "reply_notification");

    public Task<bool> SendDismissNotificationAsync(string key) =>
        SendJsonLineAsync(JsonSerializer.Serialize(new { type = "dismiss_notification", key }), "dismiss_notification");

    public Task<bool> SendPcTelemetryAsync(int ramPct, int batPct, bool onAc, bool privacyActive) =>
        SendJsonLineAsync(JsonSerializer.Serialize(new { type = "pc_telemetry", ram_pct = ramPct, bat_pct = batPct, on_ac = onAc, privacy = privacyActive }), "pc_telemetry");

    public Task<bool> SendStartDocScanAsync() =>
        SendJsonLineAsync(JsonSerializer.Serialize(new { type = "start_doc_scan" }), "start_doc_scan");

    public Task<bool> SendConfigSyncHelloAsync(ConfigSyncEngine cfg)
    {
        var s = cfg.Current;
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var entries = new Dictionary<string, object>
        {
            ["ThemeSkin"] = new { v = s.ThemeSkin, ts = now },
            ["AudioRoute"] = new { v = s.AudioRoute, ts = now },
            ["CallAnswerMode"] = new { v = s.CallAnswerMode, ts = now },
            ["KeyboardMode"] = new { v = s.KeyboardMode, ts = now },
            ["DexAppDpi"] = new { v = s.DexAppDpi, ts = now },
            ["DexWallpaper"] = new { v = s.DexWallpaper, ts = now },
            ["MagicInputInDex"] = new { v = s.MagicInputInDex, ts = now },
            ["SensitiveClipboardFilter"] = new { v = s.SensitiveClipboardFilter, ts = now },
        };
        return SendJsonLineAsync(JsonSerializer.Serialize(new { type = "config_sync_hello", now_ms = now, entries }), "config_sync_hello");
    }

    public void SendPcDisconnectSync()
    {
        if (!IsConnected || _writer is null) return;
        try
        {
            if (_writeLock.Wait(450))
            {
                try
                {
                    string raw = """{"type":"pc_disconnect","reason":"PC closed cleanly"}""";
                    string wire = _session.IsEstablished
                        ? JsonSerializer.Serialize(new { type = "enc_gcm", data = _session.EncryptGcmFrame(raw, "ctrl") })
                        : raw;
                    _writer.WriteLine(wire);
                    _writer.Flush();
                    AppLogger.Info("Companion", "Sent clean pc_disconnect to Android companion");
                }
                finally { _writeLock.Release(); }
            }
        }
        catch { }
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener is not null)
        {
            try
            {
                TcpClient cli = await _listener.AcceptTcpClientAsync(ct);
                cli.NoDelay = true;
                _ = HandleClientAsync(cli, ct);
            }
            catch (OperationCanceledException) { break; }
            catch { await Task.Delay(120, ct); }
        }
    }

    private async Task HandleClientAsync(TcpClient cli, CancellationToken ct)
    {
        TcpClient? prev;
        await _writeLock.WaitAsync(ct);
        try
        {
            prev = _activeClient;
            _session.RegenerateKeyPair();
            _activeClient = cli;
            _writer = new StreamWriter(cli.GetStream(), new UTF8Encoding(false)) { AutoFlush = true };
            IsConnected = true;
        }
        finally { _writeLock.Release(); }

        try { prev?.Close(); } catch { }
        AppLogger.Info("Companion", "SyncFrame Link Android Companion CONNECTED");
        ConnectionChanged?.Invoke(true);

        try
        {
            using var reader = new StreamReader(cli.GetStream(), Encoding.UTF8);
            while (!ct.IsCancellationRequested)
            {
                string? line = await reader.ReadLineAsync(ct);
                if (line is null) break;
                if (!string.IsNullOrWhiteSpace(line)) await ProcessIncomingLineAsync(line, ct);
            }
        }
        catch { }
        finally
        {
            bool wasCurrent = false;
            await _writeLock.WaitAsync();
            try
            {
                if (_activeClient == cli)
                {
                    wasCurrent = true;
                    _activeClient = null;
                    _writer = null;
                    IsConnected = false;
                    _session.RegenerateKeyPair();
                }
            }
            finally { _writeLock.Release(); }
            try { cli.Close(); } catch { }
            if (wasCurrent)
            {
                AppLogger.Info("Companion", "SyncFrame Link Android Companion DISCONNECTED");
                ConnectionChanged?.Invoke(false);
            }
        }
    }

    private async Task ProcessIncomingLineAsync(string line, CancellationToken ct)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (!root.TryGetProperty("type", out var tEl)) return;
            string type = tEl.GetString() ?? "";

            if (type == "enc_gcm")
            {
                string encData = GetStr(root, "data");
                if (_session.TryDecryptGcmFrame(encData, out string inner, "ctrl") && !string.IsNullOrWhiteSpace(inner))
                    await ProcessIncomingLineAsync(inner, ct);
                return;
            }
            if (type == "enc_frame")
            {
                string encData = GetStr(root, "data");
                if (_session.TryDecryptLegacyFrame(encData, out string inner) && !string.IsNullOrWhiteSpace(inner))
                    await ProcessIncomingLineAsync(inner, ct);
                return;
            }

            if (type == "hello" && root.TryGetProperty("ecdh_pub", out var pubEl))
            {
                string peerPub = pubEl.GetString() ?? "";
                if (!string.IsNullOrWhiteSpace(peerPub))
                {
                    string hs = JsonSerializer.Serialize(new { type = "sec_handshake", proto_ver = 2, suite = SecureSessionV2.SuiteLabel, ecdh_pub = _session.LocalPublicKeyBase64 });
                    await SendJsonLineAsync(hs, "sec_handshake", ct);
                    if (_session.EstablishWithPeer(peerPub, preferGcm: true))
                    {
                        string devId = GetStr(root, "device_id", "phone");
                        string devName = GetStr(root, "model", "Android");
                        if (!TrustStore.HasConflictingKey(devId, _session.PeerFingerprint))
                            TrustStore.PinPeer(devId, devName, _session.LocalFingerprint, _session.PeerFingerprint);
                        AppLogger.Info("Security", $"E2E AES-256-GCM Channel ACTIVE (SAS={_session.SixDigitSas}, peer={_session.PeerFingerprint})");
                        SessionKeyEstablished?.Invoke(_session.ExportSessionKeyCopy());

                        await SendRequestMediaAsync();
                        await SendRequestAppsIconsAsync();
                        await SendRequestWidgetsAsync();
                        await SendRequestRecentPhotosAsync(18);
                    }
                }
                return;
            }

            if (type == "ping")
            {
                long ts = GetLong(root, "ts");
                await SendJsonLineAsync(JsonSerializer.Serialize(new { type = "pong", ts }), "pong", ct);
                return;
            }
            if (type == "pong") return;

            if (type == "client_disconnect")
            {
                AppLogger.Info("Companion", $"Safe disconnect requested by phone: {GetStr(root, "reason")}");
                return;
            }

            if (type == "lock_pc") { AppLogger.Info("Security", "Remote Lock PC requested from phone"); LockPcRequested?.Invoke(); return; }

            if (type == "privacy_shield")
            {
                bool active = GetBool(root, "active");
                PrivacyShieldRequested?.Invoke(active);
                await SendJsonLineAsync(JsonSerializer.Serialize(new { type = "privacy_shield_state", active }), "privacy_shield_state", ct);
                return;
            }

            if (type == "call_state")
            {
                var ev = new CallStateEvent(
                    State: GetStr(root, "state", "IDLE"),
                    Caller: GetStr(root, "caller"),
                    Number: GetStr(root, "number"),
                    BluetoothHfpActive: GetBool(root, "bt_hfp"));
                AppLogger.Info("Call", $"Phone call state={ev.State}");
                CallStateReceived?.Invoke(ev);
                RawMessageReceived?.Invoke(line);
                return;
            }

            if (type == "media_state")
            {
                string b64 = GetStr(root, "art");
                if (string.IsNullOrEmpty(b64)) b64 = GetStr(root, "art_b64");
                byte[]? artBytes = TryDecodeB64(b64, 64);
                string accent = GetStr(root, "accent");
                if (string.IsNullOrEmpty(accent)) accent = GetStr(root, "accent_hex");

                MediaStateReceived?.Invoke(new CompanionMediaSnapshot(
                    Active: GetBool(root, "active"),
                    IsPlaying: GetBool(root, "playing"),
                    Title: GetStr(root, "title"),
                    Artist: GetStr(root, "artist"),
                    PackageName: GetStr(root, "pkg"),
                    PositionMs: GetLong(root, "pos_ms"),
                    DurationMs: GetLong(root, "dur_ms"),
                    ArtBytes: artBytes,
                    AccentHex: accent));
                return;
            }

            if (type == "apps_icons" && root.TryGetProperty("apps", out var appsArr) && appsArr.ValueKind == JsonValueKind.Array)
            {
                var batch = new List<CompanionAppIconItem>();
                foreach (var it in appsArr.EnumerateArray())
                {
                    string pkg = GetStr(it, "pkg");
                    string lbl = GetStr(it, "label", pkg);
                    string b64 = GetStr(it, "icon");
                    if (string.IsNullOrEmpty(b64)) b64 = GetStr(it, "icon_b64");
                    if (!string.IsNullOrWhiteSpace(pkg))
                        batch.Add(new CompanionAppIconItem(pkg, lbl, TryDecodeB64(b64, 32)));
                }
                if (batch.Count > 0) AppsIconsBatchReceived?.Invoke(batch);
                return;
            }

            if (type == "notifications_push" && root.TryGetProperty("items", out var nArr) && nArr.ValueKind == JsonValueKind.Array)
            {
                var notifs = new List<CompanionNotificationItem>();
                foreach (var it in nArr.EnumerateArray())
                {
                    string body = GetStr(it, "text");
                    if (string.IsNullOrEmpty(body)) body = GetStr(it, "body");
                    notifs.Add(new CompanionNotificationItem(
                        Key: GetStr(it, "key"),
                        PackageName: GetStr(it, "pkg"),
                        AppName: GetStr(it, "app"),
                        Title: GetStr(it, "title"),
                        Body: body,
                        CanReply: GetBool(it, "can_reply"),
                        PostedMs: GetLong(it, "when"),
                        IsLive: GetBool(it, "is_live"),
                        Prog: GetInt(it, "prog"),
                        MaxProg: GetInt(it, "max")));
                }
                NotificationsReceived?.Invoke(notifs);
                return;
            }

            if (type == "phone_clipboard")
            {
                string txt = GetStr(root, "text");
                if (!string.IsNullOrEmpty(txt)) PhoneClipboardReceived?.Invoke(txt);
                return;
            }

            if (type == "phone_volume_changed")
            {
                PhoneVolumeChanged?.Invoke(GetInt(root, "level"), Math.Max(1, GetInt(root, "max", 15)));
                return;
            }

            if (type == "monet_palette")
            {
                string hex = GetStr(root, "primary_hex");
                if (string.IsNullOrEmpty(hex)) hex = GetStr(root, "primary");
                if (!string.IsNullOrWhiteSpace(hex)) MonetPaletteReceived?.Invoke(hex);
                return;
            }

            if (type == "widgets_list" && root.TryGetProperty("widgets", out var wArr) && wArr.ValueKind == JsonValueKind.Array)
            {
                bool append = GetBool(root, "append");
                var wList = new List<CompanionWidgetEntry>();
                foreach (var w in wArr.EnumerateArray())
                {
                    wList.Add(new CompanionWidgetEntry(
                        Provider: GetStr(w, "provider"),
                        PackageName: GetStr(w, "pkg"),
                        AppName: GetStr(w, "app"),
                        Label: GetStr(w, "label"),
                        MinW: GetInt(w, "minW", GetInt(w, "w", 160)),
                        MinH: GetInt(w, "minH", GetInt(w, "h", 120)),
                        PreviewBytes: TryDecodeB64(GetStr(w, "preview"), 32)));
                }
                WidgetsCatalogReceived?.Invoke(wList, append);
                return;
            }

            if (type == "widget_frame")
            {
                int wid = GetInt(root, "widget_id", GetInt(root, "id"));
                string b64 = GetStr(root, "png");
                if (string.IsNullOrEmpty(b64)) b64 = GetStr(root, "png_b64");
                byte[]? bytes = TryDecodeB64(b64, 32);
                if (wid > 0 && bytes is not null) WidgetFrameReceived?.Invoke(wid, bytes);
                return;
            }

            if (type == "thumbs_batch" && root.TryGetProperty("items", out var thObj) && thObj.ValueKind == JsonValueKind.Object)
            {
                var map = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
                foreach (var prop in thObj.EnumerateObject())
                {
                    byte[]? b = TryDecodeB64(prop.Value.GetString() ?? "", 32);
                    if (b is not null) map[prop.Name] = b;
                }
                if (map.Count > 0) ThumbsBatchReceived?.Invoke(map);
                return;
            }

            if (type == "recent_photos" && root.TryGetProperty("items", out var rpArr) && rpArr.ValueKind == JsonValueKind.Array)
            {
                var photos = new List<CompanionRecentPhoto>();
                foreach (var it in rpArr.EnumerateArray())
                {
                    string path = GetStr(it, "path");
                    string name = GetStr(it, "name", Path.GetFileName(path));
                    long size = GetLong(it, "size");
                    byte[]? thumb = TryDecodeB64(GetStr(it, "thumb"), 32);
                    if (!string.IsNullOrWhiteSpace(path))
                        photos.Add(new CompanionRecentPhoto(path, name, size, thumb));
                }
                RecentPhotosReceived?.Invoke(photos);
                return;
            }

            if (type == "share_to_pc")
            {
                string kind = GetStr(root, "kind", "text");
                string nameOrText = kind == "text" ? GetStr(root, "text") : GetStr(root, "name", "shared.bin");
                string remotePath = GetStr(root, "remote_path");
                long sz = GetLong(root, "size");
                byte[]? inlineBytes = kind == "file" ? TryDecodeB64(GetStr(root, "data"), 4) : null;
                ShareToPcReceived?.Invoke(new CompanionSharePayload(kind, nameOrText, remotePath, sz, inlineBytes));
                return;
            }

            if (type == "scrcpy_drop_file")
            {
                string name = GetStr(root, "name");
                if (!string.IsNullOrWhiteSpace(name)) ScrcpyDropFileReceived?.Invoke(name);
                return;
            }

            if (type == "magic_input")
            {
                var pkt = new MagicInputPacket(
                    Kind: GetStr(root, "kind"),
                    Dx: GetDouble(root, "dx"),
                    Dy: GetDouble(root, "dy"),
                    NormX: GetDouble(root, "nx", 0.5),
                    NormY: GetDouble(root, "ny", 0.5),
                    Qx: GetDouble(root, "qx"),
                    Qy: GetDouble(root, "qy"),
                    Qz: GetDouble(root, "qz"),
                    Qw: GetDouble(root, "qw", 1.0),
                    TimestampMs: GetLong(root, "ts"),
                    Button: GetStr(root, "button", "left"),
                    Action: GetStr(root, "action", "click"),
                    ScrollX: GetInt(root, "dx_scroll"),
                    ScrollY: GetInt(root, "dy_scroll"),
                    Text: GetStr(root, "text"),
                    Active: GetBool(root, "active"));
                MagicInputReceived?.Invoke(pkt);
                return;
            }

            RawMessageReceived?.Invoke(line);
        }
        catch (Exception ex)
        {
            AppLogger.Exception("CompanionParse", ex);
        }
    }

    private static string GetStr(JsonElement el, string key, string def = "")
        => el.TryGetProperty(key, out var p) && p.ValueKind == JsonValueKind.String ? (p.GetString() ?? def) : def;
    private static bool GetBool(JsonElement el, string key, bool def = false)
        => el.TryGetProperty(key, out var p) && p.ValueKind is JsonValueKind.True or JsonValueKind.False ? p.GetBoolean() : def;
    private static int GetInt(JsonElement el, string key, int def = 0)
        => el.TryGetProperty(key, out var p) && p.TryGetInt32(out int v) ? v : def;
    private static long GetLong(JsonElement el, string key, long def = 0L)
        => el.TryGetProperty(key, out var p) && p.TryGetInt64(out long v) ? v : def;
    private static double GetDouble(JsonElement el, string key, double def = 0.0)
        => el.TryGetProperty(key, out var p) && p.TryGetDouble(out double v) ? v : def;
    private static byte[]? TryDecodeB64(string b64, int minLen)
    {
        if (string.IsNullOrWhiteSpace(b64) || b64.Length < minLen) return null;
        try { return Convert.FromBase64String(b64); } catch { return null; }
    }

    public async ValueTask DisposeAsync()
    {
        SendPcDisconnectSync();
        if (_cts is not null) { await _cts.CancelAsync(); _cts.Dispose(); _cts = null; }
        try { _listener?.Stop(); } catch { }
        _listener = null;
        try { _activeClient?.Close(); } catch { }
        _activeClient = null; _writer = null; IsConnected = false;
        _session.Dispose(); _writeLock.Dispose();
        if (_acceptTask is not null) { try { await _acceptTask; } catch { } }
    }

    public void Dispose()
    {
        SendPcDisconnectSync();
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        try { _activeClient?.Close(); } catch { }
        _session.Dispose(); _writeLock.Dispose();
    }
}
