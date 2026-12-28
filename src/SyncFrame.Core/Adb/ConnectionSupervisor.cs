using System.Net;
using System.Net.Sockets;
using System.Text;

namespace SyncFrame.Core;

public sealed record HealthDoctorDiagnosis(
    bool ReadyForDeX,
    string DeviceModel,
    int AndroidSdk,
    bool IsHyperOs,
    bool NeedsLocalNetworkPermission,
    bool NeedsHyperOsInputPermission,
    bool IsKeyguardLocked,
    IReadOnlyList<string> ActionHints);

/// <summary>
/// Zero-Friction mDNS Discovery (`_syncframe._tcp` + `_adb-tls-connect._tcp`) + Live Health Doctor:
/// Automatically diagnoses HyperOS USB Debugging (Security Settings), Android 17 `ACCESS_LOCAL_NETWORK`,
/// and locked screens, while prioritizing USB serial over Wi-Fi IP with exponential backoff!
/// </summary>
public static class MdnsDiscovery
{
    public const string SyncFrameServiceType = "_syncframe._tcp.local";
    public const string AdbTlsConnectService = "_adb-tls-connect._tcp.local";
    public const string AdbTlsPairingService = "_adb-tls-pairing._tcp.local";

    public static byte[] BuildDnsPtrQueryPacket(string serviceName)
    {
        using var ms = new MemoryStream();
        // DNS Header: ID=0, Flags=0, QDCOUNT=1, AN=0, NS=0, AR=0
        ms.Write([0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0]);
        foreach (string label in (serviceName ?? SyncFrameServiceType).Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            byte[] lb = Encoding.ASCII.GetBytes(label);
            ms.WriteByte((byte)lb.Length);
            ms.Write(lb);
        }
        ms.WriteByte(0);
        // QTYPE = PTR (12), QCLASS = IN (1)
        ms.Write([0, 12, 0, 1]);
        return ms.ToArray();
    }

    public static async Task<List<string>> ProbeLocalServicesAsync(string serviceName = SyncFrameServiceType, int timeoutMs = 600, CancellationToken ct = default)
    {
        var found = new List<string>();
        try
        {
            using var udp = new UdpClient();
            udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            byte[] query = BuildDnsPtrQueryPacket(serviceName);
            await udp.SendAsync(query, new IPEndPoint(IPAddress.Parse("224.0.0.251"), 5353), ct);

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(Math.Clamp(timeoutMs, 150, 3000));
            while (!cts.IsCancellationRequested)
            {
                try
                {
                    var res = await udp.ReceiveAsync(cts.Token);
                    string ip = res.RemoteEndPoint.Address.ToString();
                    if (!found.Contains(ip)) found.Add(ip);
                }
                catch { break; }
            }
        }
        catch { }
        return found;
    }
}

public static class ConnectionSupervisor
{
    public static TimeSpan ComputeBackoffDelay(int attempt)
    {
        int clamped = Math.Clamp(attempt, 0, 6);
        int ms = Math.Min(15000, 600 * (1 << clamped));
        return TimeSpan.FromMilliseconds(ms);
    }

    public static AdbDeviceInfo? SelectBestDevice(IReadOnlyList<AdbDeviceInfo> devices, string? preferredSerial = null)
    {
        var online = devices.Where(d => string.Equals(d.State, "device", StringComparison.OrdinalIgnoreCase)).ToList();
        if (online.Count == 0) return null;

        if (!string.IsNullOrWhiteSpace(preferredSerial))
        {
            var match = online.FirstOrDefault(d => string.Equals(d.Serial, preferredSerial, StringComparison.OrdinalIgnoreCase));
            if (match is not null) return match;
        }
        // Always prefer low-latency USB over Wi-Fi when both are connected!
        return online.FirstOrDefault(d => !d.IsTcpIp) ?? online[0];
    }

    public static HealthDoctorDiagnosis DiagnoseConnection(
        string deviceModel,
        int androidSdk,
        bool isHyperOs,
        bool adbInputOk,
        bool localNetworkGranted,
        bool isKeyguardLocked)
    {
        var hints = new List<string>();
        bool needsLocalNet = androidSdk >= 37 && !localNetworkGranted;
        bool needsHyperInput = isHyperOs && !adbInputOk;

        if (needsLocalNet)
            hints.Add("Android 17 requires 'Local Network Access' (ACCESS_LOCAL_NETWORK) in SyncFrame Link permissions.");
        if (needsHyperInput)
            hints.Add("HyperOS detected: enable 'USB Debugging (Security Settings)' in Developer Options for keyboard/mouse injection.");
        if (isKeyguardLocked)
            hints.Add("Phone is PIN-locked: SyncFrame keeps the lockscreen untouched (zero flash); unlock once to start DeX.");

        bool ready = !needsLocalNet && !isKeyguardLocked;
        return new HealthDoctorDiagnosis(ready, deviceModel, androidSdk, isHyperOs, needsLocalNet, needsHyperInput, isKeyguardLocked, hints);
    }
}
