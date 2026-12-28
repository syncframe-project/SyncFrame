using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SyncFrame.Core;

public sealed record TransferReceipt(
    string TransferId,
    string FileName,
    string SavedPath,
    long TotalBytes,
    string Sha256Hex,
    bool WasResumed,
    long ResumedFromOffset);

public sealed record StpResumeMetadata(string TransferId, string FileName, long TotalBytes, long BytesWritten, string ExpectedSha256);

/// <summary>
/// SyncFrame Transfer Protocol v2 (STP/2 — Dedicated Binary Data Plane, Port 27190):
/// - Completely isolated from Control Plane (27189) so multi-GB transfers NEVER stutter Magic Mouse or Audio!
/// - 512KB binary chunks with optional hardware AES-256-GCM chunk encryption.
/// - Writes into `.sfpart` + `.sfmeta` and supports **True Byte-Range Resume** across Wi-Fi drops.
/// - Verifies full-file **SHA-256** integrity before atomically promoting `.sfpart` to the final destination!
/// </summary>
public sealed class ChunkedTransferEngine : IAsyncDisposable, IDisposable
{
    public const int DefaultDataPort = 27190;
    public const int DefaultChunkSize = 512 * 1024;
    private static readonly byte[] MagicHeader = "STP2"u8.ToArray();

    private readonly int _port;
    private readonly string _receiveDir;
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _acceptTask;
    private byte[]? _gcmKey;

    public int ListeningPort { get; private set; }
    public event Action<TransferProgressInfo>? ProgressChanged;
    public event Action<TransferReceipt>? FileReceived;

    public ChunkedTransferEngine(string receiveDir, int port = DefaultDataPort, byte[]? gcmKey32 = null)
    {
        _receiveDir = string.IsNullOrWhiteSpace(receiveDir)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
            : receiveDir;
        _port = port;
        _gcmKey = gcmKey32 is { Length: 32 } ? (byte[])gcmKey32.Clone() : null;
    }

    public void UpdateSessionKey(byte[]? gcmKey32)
    {
        if (_gcmKey is not null) CryptographicOperations.ZeroMemory(_gcmKey);
        _gcmKey = gcmKey32 is { Length: 32 } ? (byte[])gcmKey32.Clone() : null;
    }

    public void Start()
    {
        if (_listener is not null) return;
        Directory.CreateDirectory(_receiveDir);
        _cts = new CancellationTokenSource();
        try
        {
            _listener = new TcpListener(IPAddress.Any, _port);
            _listener.Start();
        }
        catch
        {
            _listener = new TcpListener(IPAddress.Loopback, _port);
            _listener.Start();
        }
        ListeningPort = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _acceptTask = AcceptLoopAsync(_cts.Token);
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener is not null)
        {
            try
            {
                TcpClient cli = await _listener.AcceptTcpClientAsync(ct);
                cli.NoDelay = true;
                cli.ReceiveBufferSize = 512 * 1024;
                _ = HandleIncomingTransferAsync(cli, ct);
            }
            catch (OperationCanceledException) { break; }
            catch { await Task.Delay(100, ct); }
        }
    }

    private async Task HandleIncomingTransferAsync(TcpClient cli, CancellationToken ct)
    {
        using (cli)
        await using (NetworkStream ns = cli.GetStream())
        {
            try
            {
                // 1. Read STP2 magic (4B) + JSON header length (4B BE) + JSON header
                byte[] pre = new byte[8];
                if (!await ReadExactAsync(ns, pre, ct)) return;
                if (!pre.AsSpan(0, 4).SequenceEqual(MagicHeader)) return;
                int hdrLen = BinaryPrimitives.ReadInt32BigEndian(pre.AsSpan(4, 4));
                if (hdrLen is <= 2 or > 16384) return;

                byte[] hdrBytes = new byte[hdrLen];
                if (!await ReadExactAsync(ns, hdrBytes, ct)) return;

                using var doc = JsonDocument.Parse(hdrBytes);
                var root = doc.RootElement;
                string transferId = SanitizeToken(root.GetProperty("id").GetString() ?? Guid.NewGuid().ToString("N")[..12]);
                string safeName = Path.GetFileName(root.GetProperty("name").GetString() ?? "shared.bin");
                long totalBytes = root.GetProperty("size").GetInt64();
                string expectedSha = (root.GetProperty("sha256").GetString() ?? "").ToLowerInvariant();
                bool encrypted = root.TryGetProperty("enc", out var eEl) && eEl.GetBoolean();

                // 2. Check existing `.sfpart` for True Byte-Range Resume!
                Directory.CreateDirectory(_receiveDir);
                string partPath = Path.Combine(_receiveDir, $".{transferId}_{safeName}.sfpart");
                string metaPath = partPath + ".sfmeta";
                long resumeOffset = 0;
                if (File.Exists(partPath))
                {
                    long existingLen = new FileInfo(partPath).Length;
                    if (existingLen > 0 && existingLen <= totalBytes)
                        resumeOffset = existingLen;
                }

                // Reply with 8-byte BE resume offset!
                byte[] ack = new byte[8];
                BinaryPrimitives.WriteInt64BigEndian(ack, resumeOffset);
                await ns.WriteAsync(ack, ct);
                await ns.FlushAsync(ct);

                bool wasResumed = resumeOffset > 0;
                long written = resumeOffset;
                var sw = System.Diagnostics.Stopwatch.StartNew();

                await using (var fs = new FileStream(partPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None, 262144, useAsync: true))
                {
                    fs.Seek(resumeOffset, SeekOrigin.Begin);
                    byte[] chunkHdr = new byte[12]; // [8B chunkSeq][4B payloadLen]
                    while (written < totalBytes)
                    {
                        if (!await ReadExactAsync(ns, chunkHdr, ct))
                        {
                            // Connection dropped mid-file -> persist .sfmeta so next reconnect resumes cleanly!
                            await File.WriteAllTextAsync(metaPath, JsonSerializer.Serialize(new StpResumeMetadata(transferId, safeName, totalBytes, written, expectedSha)), ct);
                            return;
                        }
                        long seq = BinaryPrimitives.ReadInt64BigEndian(chunkHdr.AsSpan(0, 8));
                        int payLen = BinaryPrimitives.ReadInt32BigEndian(chunkHdr.AsSpan(8, 4));
                        if (payLen <= 0 || payLen > 4 * 1024 * 1024) return;

                        byte[] payload = new byte[payLen];
                        if (!await ReadExactAsync(ns, payload, ct))
                        {
                            await File.WriteAllTextAsync(metaPath, JsonSerializer.Serialize(new StpResumeMetadata(transferId, safeName, totalBytes, written, expectedSha)), ct);
                            return;
                        }

                        byte[] plainChunk = payload;
                        if (encrypted && _gcmKey is not null)
                        {
                            if (payload.Length < 28) return;
                            byte[] dec = new byte[payload.Length - 28];
                            using var aes = new AesGcm(_gcmKey, 16);
                            aes.Decrypt(payload.AsSpan(0, 12), payload.AsSpan(28), payload.AsSpan(12, 16), dec, Encoding.UTF8.GetBytes($"stp2|{transferId}|{seq}"));
                            plainChunk = dec;
                        }

                        await fs.WriteAsync(plainChunk, ct);
                        written += plainChunk.Length;

                        int pct = totalBytes > 0 ? (int)Math.Min(100, (written * 100) / totalBytes) : 100;
                        double mbps = sw.Elapsed.TotalSeconds > 0.02 ? ((written - resumeOffset) / 1048576.0) / sw.Elapsed.TotalSeconds : 0.0;
                        ProgressChanged?.Invoke(new TransferProgressInfo(pct, mbps, written, totalBytes));
                    }
                    await fs.FlushAsync(ct);
                }

                // 3. Full-File SHA-256 Integrity Verification before atomic promotion!
                string actualSha = await ComputeFileSha256Async(partPath, ct);
                bool shaOk = string.IsNullOrEmpty(expectedSha) || string.Equals(actualSha, expectedSha, StringComparison.OrdinalIgnoreCase);

                byte[] finalAck = Encoding.ASCII.GetBytes(shaOk ? "OKAY" : "HASH");
                await ns.WriteAsync(finalAck, ct);
                await ns.FlushAsync(ct);

                if (!shaOk)
                {
                    try { File.Delete(partPath); File.Delete(metaPath); } catch { }
                    return;
                }

                string finalPath = BuildUniqueFinalPath(_receiveDir, safeName);
                File.Move(partPath, finalPath, overwrite: true);
                try { if (File.Exists(metaPath)) File.Delete(metaPath); } catch { }

                FileReceived?.Invoke(new TransferReceipt(transferId, safeName, finalPath, totalBytes, actualSha, wasResumed, resumeOffset));
            }
            catch { }
        }
    }

    /// <summary>
    /// Client-side STP/2 sender with automatic Byte-Range Resume negotiation &amp; optional AES-256-GCM encryption.
    /// Supports `abortAfterBytes` for deterministic mid-transfer disconnect unit testing!
    /// </summary>
    public static async Task<(bool Success, long ResumedOffset, string Error)> SendFileAsync(
        string host,
        int port,
        string localFilePath,
        string transferId,
        byte[]? gcmKey32 = null,
        long abortAfterBytes = -1,
        CancellationToken ct = default)
    {
        if (!File.Exists(localFilePath)) return (false, 0, "File not found");
        string sha = await ComputeFileSha256Async(localFilePath, ct);
        long totalBytes = new FileInfo(localFilePath).Length;
        bool useEnc = gcmKey32 is { Length: 32 };

        using var tcp = new TcpClient { NoDelay = true, SendBufferSize = 512 * 1024 };
        await tcp.ConnectAsync(host, port, ct);
        await using NetworkStream ns = tcp.GetStream();

        byte[] hdrJson = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            id = transferId,
            name = Path.GetFileName(localFilePath),
            size = totalBytes,
            sha256 = sha,
            enc = useEnc
        }));
        byte[] pre = new byte[8];
        MagicHeader.CopyTo(pre, 0);
        BinaryPrimitives.WriteInt32BigEndian(pre.AsSpan(4, 4), hdrJson.Length);
        await ns.WriteAsync(pre, ct);
        await ns.WriteAsync(hdrJson, ct);
        await ns.FlushAsync(ct);

        byte[] ack = new byte[8];
        if (!await ReadExactAsync(ns, ack, ct)) return (false, 0, "No resume offset ack");
        long offset = BinaryPrimitives.ReadInt64BigEndian(ack);

        await using var fs = new FileStream(localFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 262144, useAsync: true);
        fs.Seek(offset, SeekOrigin.Begin);

        byte[] rawBuf = new byte[DefaultChunkSize];
        byte[] chunkHdr = new byte[12];
        long seq = offset / DefaultChunkSize;
        long sentThisCall = 0;

        while (fs.Position < totalBytes)
        {
            int toRead = rawBuf.Length;
            if (abortAfterBytes > 0)
            {
                long rem = abortAfterBytes - sentThisCall;
                if (rem <= 0) return (false, offset, "SimulatedDisconnect");
                toRead = (int)Math.Min(toRead, rem);
            }
            int n = await fs.ReadAsync(rawBuf.AsMemory(0, toRead), ct);
            if (n <= 0) break;

            seq++;
            byte[] wirePayload;
            if (useEnc)
            {
                byte[] nonce = RandomNumberGenerator.GetBytes(12);
                byte[] cipher = new byte[n];
                byte[] tag = new byte[16];
                using var aes = new AesGcm(gcmKey32!, 16);
                aes.Encrypt(nonce, rawBuf.AsSpan(0, n), cipher, tag, Encoding.UTF8.GetBytes($"stp2|{transferId}|{seq}"));
                wirePayload = new byte[28 + n];
                nonce.CopyTo(wirePayload, 0);
                tag.CopyTo(wirePayload, 12);
                cipher.CopyTo(wirePayload, 28);
            }
            else
            {
                wirePayload = rawBuf[..n];
            }

            BinaryPrimitives.WriteInt64BigEndian(chunkHdr.AsSpan(0, 8), seq);
            BinaryPrimitives.WriteInt32BigEndian(chunkHdr.AsSpan(8, 4), wirePayload.Length);
            await ns.WriteAsync(chunkHdr, ct);
            await ns.WriteAsync(wirePayload, ct);
            sentThisCall += n;
        }
        await ns.FlushAsync(ct);

        byte[] fin = new byte[4];
        if (!await ReadExactAsync(ns, fin, ct)) return (false, offset, "Missing final hash ACK");
        string code = Encoding.ASCII.GetString(fin);
        return code == "OKAY" ? (true, offset, "") : (false, offset, "Hash mismatch: " + code);
    }

    public static async Task<string> ComputeFileSha256Async(string filePath, CancellationToken ct = default)
    {
        await using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 262144, useAsync: true);
        byte[] hash = await SHA256.HashDataAsync(fs, ct);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string SanitizeToken(string s)
        => new(s.Where(c => char.IsAsciiLetterOrDigit(c) || c == '_' || c == '-').Take(24).ToArray());

    private static string BuildUniqueFinalPath(string dir, string safeName)
    {
        string p = Path.Combine(dir, safeName);
        if (!File.Exists(p)) return p;
        return Path.Combine(dir, $"{Path.GetFileNameWithoutExtension(safeName)}_{DateTime.Now:HHmmss}{Path.GetExtension(safeName)}");
    }

    private static async Task<bool> ReadExactAsync(Stream s, Memory<byte> dest, CancellationToken ct)
    {
        int off = 0;
        while (off < dest.Length)
        {
            int n = await s.ReadAsync(dest[off..], ct);
            if (n <= 0) return false;
            off += n;
        }
        return true;
    }

    public async ValueTask DisposeAsync()
    {
        if (_cts is not null) { await _cts.CancelAsync(); _cts.Dispose(); _cts = null; }
        try { _listener?.Stop(); } catch { }
        _listener = null;
        if (_gcmKey is not null) { CryptographicOperations.ZeroMemory(_gcmKey); _gcmKey = null; }
        if (_acceptTask is not null) { try { await _acceptTask; } catch { } }
    }

    public void Dispose()
    {
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        if (_gcmKey is not null) { CryptographicOperations.ZeroMemory(_gcmKey); _gcmKey = null; }
    }
}
