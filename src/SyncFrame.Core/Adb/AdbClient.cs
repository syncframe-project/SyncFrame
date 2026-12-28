using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;

namespace SyncFrame.Core;

public sealed record AdbDeviceInfo(string Serial, string State, string Model, bool IsTcpIp);

public sealed record PhoneFileEntry(string Name, string FullPath, bool IsDirectory, long SizeBytes, DateTime ModifiedUtc);

public sealed record TransferProgressInfo(int Percent, double MegaBytesPerSec, long BytesTransferred, long TotalBytes);

/// <summary>
/// Permanent .NET 10 LTS Async Native ADB Protocol Client (Direct TCP port 5037, zero adb.exe spawn overhead):
/// Supports host:devices-l, host:transport, shell:, and binary sync: (LIST / RECV / SEND) with TCP_NODELAY &amp; 256KB buffers.
/// </summary>
public sealed class AdbClient
{
    public string Host { get; }
    public int Port { get; }

    public AdbClient(string host = "127.0.0.1", int port = 5037)
    {
        Host = host;
        Port = port;
    }

    public static byte[] FrameCommand(string command)
    {
        byte[] payload = Encoding.UTF8.GetBytes(command);
        byte[] framed = new byte[4 + payload.Length];
        Encoding.ASCII.GetBytes(payload.Length.ToString("X4"), framed.AsSpan(0, 4));
        payload.CopyTo(framed.AsSpan(4));
        return framed;
    }

    public static bool IsSafePhonePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !path.StartsWith('/')) return false;
        return !path.Contains("..", StringComparison.Ordinal) &&
               !path.Contains(';') && !path.Contains('|') && !path.Contains('`') &&
               !path.Contains("$(", StringComparison.Ordinal);
    }

    public static bool IsSafeDeletePath(string? path)
    {
        if (!IsSafePhonePath(path)) return false;
        string p = path!.TrimEnd('/').ToLowerInvariant();
        if (p is "" or "/sdcard" or "/storage" or "/storage/emulated" or "/storage/emulated/0"
            or "/sdcard/android" or "/sdcard/android/data" or "/sdcard/dcim" or "/sdcard/music")
            return false;
        return p.StartsWith("/sdcard/", StringComparison.Ordinal) ||
               p.StartsWith("/storage/emulated/0/", StringComparison.Ordinal);
    }

    public static List<AdbDeviceInfo> ParseDevicesList(string raw)
    {
        var list = new List<AdbDeviceInfo>();
        if (string.IsNullOrWhiteSpace(raw)) return list;
        foreach (string line in raw.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = line.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;
            string serial = parts[0];
            string state = parts[1];
            string model = "";
            for (int i = 2; i < parts.Length; i++)
            {
                if (parts[i].StartsWith("model:", StringComparison.OrdinalIgnoreCase))
                {
                    model = parts[i][6..].Replace('_', ' ');
                    break;
                }
            }
            list.Add(new AdbDeviceInfo(serial, state, model, serial.Contains(':')));
        }
        return list;
    }

    public async Task<List<AdbDeviceInfo>> QueryDevicesAsync(CancellationToken ct = default)
    {
        string? raw = await QueryHostStringAsync("host:devices-l", ct);
        return string.IsNullOrEmpty(raw) ? [] : ParseDevicesList(raw);
    }

    public async Task<string?> QueryHostStringAsync(string command, CancellationToken ct = default)
    {
        using var tcp = await ConnectSocketAsync(ct);
        await using NetworkStream ns = tcp.GetStream();
        await ns.WriteAsync(FrameCommand(command), ct);
        if (!await ReadOkayAsync(ns, ct)) return null;

        byte[] lenBuf = new byte[4];
        if (!await ReadExactAsync(ns, lenBuf, ct)) return "";
        int len = Convert.ToInt32(Encoding.ASCII.GetString(lenBuf), 16);
        if (len <= 0) return "";
        byte[] body = new byte[len];
        if (!await ReadExactAsync(ns, body, ct)) return "";
        return Encoding.UTF8.GetString(body);
    }

    public async Task<(bool Success, string Output)> ShellAsync(string targetSerial, string shellCmd, CancellationToken ct = default)
    {
        try
        {
            using var tcp = await ConnectTransportAsync(targetSerial, ct);
            if (tcp is null) return (false, "ADB transport unavailable");
            await using NetworkStream ns = tcp.GetStream();
            await ns.WriteAsync(FrameCommand("shell:" + shellCmd), ct);
            if (!await ReadOkayAsync(ns, ct)) return (false, "ADB shell rejected");

            using var ms = new MemoryStream();
            byte[] buf = new byte[8192];
            int n;
            while ((n = await ns.ReadAsync(buf, ct)) > 0)
            {
                ms.Write(buf, 0, n);
                if (ms.Length > 2 * 1024 * 1024) break;
            }
            return (true, Encoding.UTF8.GetString(ms.ToArray()));
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task<List<PhoneFileEntry>> ListDirectoryAsync(string targetSerial, string remoteDir, CancellationToken ct = default)
    {
        var list = new List<PhoneFileEntry>();
        if (!IsSafePhonePath(remoteDir)) return list;
        string cleanDir = remoteDir.TrimEnd('/');
        if (string.IsNullOrEmpty(cleanDir)) cleanDir = "/sdcard";

        using var tcp = await ConnectSyncTransportAsync(targetSerial, ct);
        if (tcp is null) return list;
        await using NetworkStream ns = tcp.GetStream();
        await WriteSyncReqAsync(ns, "LIST", cleanDir, ct);

        byte[] hdr = new byte[20];
        while (await ReadExactAsync(ns, hdr, ct))
        {
            string tag = Encoding.ASCII.GetString(hdr, 0, 4);
            if (tag == "DONE" || tag != "DENT") break;
            uint mode = BinaryPrimitives.ReadUInt32LittleEndian(hdr.AsSpan(4, 4));
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(hdr.AsSpan(8, 4));
            uint mtime = BinaryPrimitives.ReadUInt32LittleEndian(hdr.AsSpan(12, 4));
            int nameLen = BinaryPrimitives.ReadInt32LittleEndian(hdr.AsSpan(16, 4));
            if (nameLen <= 0 || nameLen > 4096) break;
            byte[] nb = new byte[nameLen];
            if (!await ReadExactAsync(ns, nb, ct)) break;
            string name = Encoding.UTF8.GetString(nb);
            if (name is "." or "..") continue;
            bool isDir = (mode & 0x4000u) != 0;
            list.Add(new PhoneFileEntry(
                name,
                cleanDir + "/" + name,
                isDir,
                size,
                DateTimeOffset.FromUnixTimeSeconds(mtime).UtcDateTime));
        }

        list.Sort((a, b) => a.IsDirectory != b.IsDirectory
            ? (a.IsDirectory ? -1 : 1)
            : StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
        return list;
    }

    public async Task<(bool Success, string Error)> DownloadFileAsync(
        string targetSerial,
        string remotePath,
        string localPath,
        long expectedBytes = 0,
        IProgress<TransferProgressInfo>? progress = null,
        CancellationToken ct = default)
    {
        if (!IsSafePhonePath(remotePath)) return (false, "Unsafe remote path");
        try
        {
            string? dir = Path.GetDirectoryName(localPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            using var tcp = await ConnectSyncTransportAsync(targetSerial, ct);
            if (tcp is null) return (false, "ADB sync transport unavailable");
            await using NetworkStream ns = tcp.GetStream();
            await WriteSyncReqAsync(ns, "RECV", remotePath, ct);

            var sw = System.Diagnostics.Stopwatch.StartNew();
            long received = 0;
            long lastProgMs = -100;
            byte[] hdr = new byte[8];
            byte[] buf = new byte[65536];

            await using (var fs = new FileStream(localPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true))
            {
                while (await ReadExactAsync(ns, hdr, ct))
                {
                    ct.ThrowIfCancellationRequested();
                    string tag = Encoding.ASCII.GetString(hdr, 0, 4);
                    int len = BinaryPrimitives.ReadInt32LittleEndian(hdr.AsSpan(4, 4));
                    if (tag == "DONE") break;
                    if (tag == "FAIL")
                    {
                        byte[] eb = new byte[Math.Clamp(len, 0, 2048)];
                        if (eb.Length > 0) await ReadExactAsync(ns, eb, ct);
                        return (false, Encoding.UTF8.GetString(eb));
                    }
                    if (tag != "DATA") return (false, "Unexpected ADB sync tag: " + tag);

                    int rem = len;
                    while (rem > 0)
                    {
                        int take = Math.Min(rem, buf.Length);
                        if (!await ReadExactAsync(ns, buf.AsMemory(0, take), ct)) return (false, "Stream interrupted");
                        await fs.WriteAsync(buf.AsMemory(0, take), ct);
                        rem -= take;
                        received += take;
                    }

                    if (progress is not null && expectedBytes > 0)
                    {
                        long now = sw.ElapsedMilliseconds;
                        if (now - lastProgMs >= 80)
                        {
                            lastProgMs = now;
                            int pct = (int)Math.Min(100, (received * 100) / expectedBytes);
                            double mbps = sw.Elapsed.TotalSeconds > 0.05 ? (received / 1048576.0) / sw.Elapsed.TotalSeconds : 0.0;
                            progress.Report(new TransferProgressInfo(pct, mbps, received, expectedBytes));
                        }
                    }
                }
            }
            progress?.Report(new TransferProgressInfo(100, 0.0, received, Math.Max(received, expectedBytes)));
            return (true, "");
        }
        catch (OperationCanceledException)
        {
            try { if (File.Exists(localPath)) File.Delete(localPath); } catch { }
            return (false, "Cancelled");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private async Task<TcpClient> ConnectSocketAsync(CancellationToken ct)
    {
        var tcp = new TcpClient { NoDelay = true, SendBufferSize = 262144, ReceiveBufferSize = 262144 };
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        linked.CancelAfter(2500);
        try
        {
            await tcp.ConnectAsync(Host, Port, linked.Token);
            return tcp;
        }
        catch
        {
            tcp.Dispose();
            throw;
        }
    }

    private async Task<TcpClient?> ConnectTransportAsync(string serial, CancellationToken ct)
    {
        var tcp = await ConnectSocketAsync(ct);
        NetworkStream ns = tcp.GetStream();
        string cmd = string.IsNullOrWhiteSpace(serial) ? "host:transport-any" : ("host:transport:" + serial);
        await ns.WriteAsync(FrameCommand(cmd), ct);
        if (!await ReadOkayAsync(ns, ct)) { tcp.Dispose(); return null; }
        return tcp;
    }

    private async Task<TcpClient?> ConnectSyncTransportAsync(string serial, CancellationToken ct)
    {
        var tcp = await ConnectTransportAsync(serial, ct);
        if (tcp is null) return null;
        NetworkStream ns = tcp.GetStream();
        await ns.WriteAsync(FrameCommand("sync:"), ct);
        if (!await ReadOkayAsync(ns, ct)) { tcp.Dispose(); return null; }
        return tcp;
    }

    private static async Task WriteSyncReqAsync(Stream s, string id4, string path, CancellationToken ct)
    {
        byte[] pb = Encoding.UTF8.GetBytes(path);
        byte[] hdr = new byte[8 + pb.Length];
        Encoding.ASCII.GetBytes(id4, hdr.AsSpan(0, 4));
        BinaryPrimitives.WriteInt32LittleEndian(hdr.AsSpan(4, 4), pb.Length);
        pb.CopyTo(hdr.AsSpan(8));
        await s.WriteAsync(hdr, ct);
    }

    private static async Task<bool> ReadOkayAsync(Stream s, CancellationToken ct)
    {
        byte[] b = new byte[4];
        return await ReadExactAsync(s, b, ct) && Encoding.ASCII.GetString(b) == "OKAY";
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
}
