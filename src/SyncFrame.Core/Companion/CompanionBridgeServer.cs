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
            if (wasCurrent) ConnectionChanged?.Invoke(false);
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
                string encData = root.TryGetProperty("data", out var dEl) ? (dEl.GetString() ?? "") : "";
                if (_session.TryDecryptGcmFrame(encData, out string inner, "ctrl") && !string.IsNullOrWhiteSpace(inner))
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
                        string devId = root.TryGetProperty("device_id", out var idEl) ? (idEl.GetString() ?? "phone") : "phone";
                        string devName = root.TryGetProperty("model", out var mEl) ? (mEl.GetString() ?? "Android") : "Android";
                        if (!TrustStore.HasConflictingKey(devId, _session.PeerFingerprint))
                            TrustStore.PinPeer(devId, devName, _session.LocalFingerprint, _session.PeerFingerprint);
                        SessionKeyEstablished?.Invoke(_session.ExportSessionKeyCopy());
                    }
                }
            }
            else if (type == "lock_pc") { LockPcRequested?.Invoke(); return; }
            else if (type == "privacy_shield")
            {
                bool active = root.TryGetProperty("active", out var aEl) && aEl.GetBoolean();
                PrivacyShieldRequested?.Invoke(active);
                await SendJsonLineAsync(JsonSerializer.Serialize(new { type = "privacy_shield_state", active }), "privacy_shield_state", ct);
                return;
            }
            else if (type == "magic_input")
            {
                var pkt = new MagicInputPacket(
                    Kind: root.TryGetProperty("kind", out var kEl) ? (kEl.GetString() ?? "") : "",
                    Dx: root.TryGetProperty("dx", out var dxEl) ? dxEl.GetDouble() : 0.0,
                    Dy: root.TryGetProperty("dy", out var dyEl) ? dyEl.GetDouble() : 0.0,
                    NormX: root.TryGetProperty("nx", out var nxEl) ? nxEl.GetDouble() : 0.5,
                    NormY: root.TryGetProperty("ny", out var nyEl) ? nyEl.GetDouble() : 0.5,
                    Qx: root.TryGetProperty("qx", out var qxEl) ? qxEl.GetDouble() : 0.0,
                    Qy: root.TryGetProperty("qy", out var qyEl) ? qyEl.GetDouble() : 0.0,
                    Qz: root.TryGetProperty("qz", out var qzEl) ? qzEl.GetDouble() : 0.0,
                    Qw: root.TryGetProperty("qw", out var qwEl) ? qwEl.GetDouble() : 1.0,
                    TimestampMs: root.TryGetProperty("ts", out var tsEl) && tsEl.TryGetInt64(out long tsv) ? tsv : 0L,
                    Button: root.TryGetProperty("button", out var bEl) ? (bEl.GetString() ?? "left") : "left",
                    Action: root.TryGetProperty("action", out var actEl) ? (actEl.GetString() ?? "click") : "click",
                    ScrollX: root.TryGetProperty("dx_scroll", out var sxEl) ? sxEl.GetInt32() : 0,
                    ScrollY: root.TryGetProperty("dy_scroll", out var syEl) ? syEl.GetInt32() : 0,
                    Text: root.TryGetProperty("text", out var txEl) ? (txEl.GetString() ?? "") : "",
                    Active: root.TryGetProperty("active", out var onEl) && onEl.GetBoolean());
                MagicInputReceived?.Invoke(pkt);
                return;
            }

            RawMessageReceived?.Invoke(line);
        }
        catch { }
    }

    public async ValueTask DisposeAsync()
    {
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
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        try { _activeClient?.Close(); } catch { }
        _session.Dispose(); _writeLock.Dispose();
    }
}
