using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace SyncFrame.Core;

public sealed record AdbCommandResult(bool Success, int ExitCode, string Output, string Error);

public sealed record CompanionWakeReport(
    bool TunnelsReady,
    bool CompanionInstalled,
    int InstalledVersionCode,
    bool ApkAutoUpdated,
    bool PushedForManualInstall,
    string StatusMessage);

/// <summary>
/// Production .NET 10 ADB Connection &amp; Companion Lifecycle Orchestrator:
/// - Automatically starts `adb.exe start-server` so Direct TCP port 5037 is ALWAYS reachable on first launch.
/// - Connects USB serials AND Wi-Fi IP[:port] (auto-appends :5555, auto-recovers stale offline Wi-Fi entries).
/// - Supports Android 11-17 Wireless Debugging `adb pair` and 1-Click USB -> Wi-Fi `adb tcpip 5555`.
/// - Establishes `adb reverse tcp:27189` (Control Plane) &amp; `tcp:27190` (STP/2 Binary Data Plane).
/// - Auto-updates `SyncFrameLink.apk` on the phone (4-stage HyperOS-safe installer) and wakes `SyncFrameLinkService`!
/// </summary>
public sealed class AdbProcessManager
{
    public const int ExpectedCompanionVersionCode = 42;
    public const string CompanionPackage = "com.syncframe.link";
    public const string NotificationListenerComponent = "com.syncframe.link/com.syncframe.link.SyncFrameNotificationListener";

    private readonly string _appRoot;
    private readonly AdbClient _tcpClient;

    public string AppDir { get; }
    public string BinDir { get; }
    public string AdbExePath { get; private set; } = "";
    public string ScrcpyExePath { get; private set; } = "";
    public bool HasRequiredBinaries => File.Exists(AdbExePath) && File.Exists(ScrcpyExePath);

    public AdbProcessManager(AdbClient tcpClient, string? startDir = null)
    {
        _tcpClient = tcpClient;
        _appRoot = ResolveAppRoot(startDir ?? AppContext.BaseDirectory);
        AppDir = Path.Combine(_appRoot, "app");
        BinDir = Path.Combine(AppDir, "bin");
        RefreshBinaryPaths();
    }

    public static string ResolveAppRoot(string startDir)
    {
        string cur = Path.GetFullPath(startDir);
        for (int i = 0; i < 6; i++)
        {
            if (Directory.Exists(Path.Combine(cur, "app")) || File.Exists(Path.Combine(cur, "SyncFrame.sln")))
                return cur;
            string? p = Path.GetDirectoryName(cur);
            if (string.IsNullOrEmpty(p) || p == cur) break;
            cur = p;
        }
        return Path.GetFullPath(startDir);
    }

    public void RefreshBinaryPaths()
    {
        AdbExePath = FindBinary("adb.exe");
        ScrcpyExePath = FindBinary("scrcpy.exe");
    }

    public string? FindLocalCompanionApkPath()
    {
        string[] candidates =
        [
            Path.Combine(BinDir, "SyncFrameLink.apk"),
            Path.Combine(AppDir, "SyncFrameLink.apk"),
            Path.Combine(_appRoot, "SyncFrameLink.apk"),
            Path.Combine(_appRoot, "dist", "SyncFrameLink.apk"),
        ];
        return candidates.FirstOrDefault(File.Exists);
    }

    public static string NormalizeWifiTarget(string rawInput)
    {
        string s = (rawInput ?? "").Trim();
        if (string.IsNullOrEmpty(s)) return "";
        // If bare IPv4 without port, append default :5555
        if (IPAddress.TryParse(s, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork)
            return $"{s}:5555";
        return s;
    }

    public static string GetLocalLanIpv4Address()
    {
        try
        {
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                string desc = (ni.Description + " " + ni.Name).ToLowerInvariant();
                if (desc.Contains("virtual") || desc.Contains("vmware") || desc.Contains("hyper-v") || desc.Contains("vethernet") || desc.Contains("wsl"))
                    continue;
                foreach (UnicastIPAddressInformation ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ua.Address))
                    {
                        string ip = ua.Address.ToString();
                        if (!ip.StartsWith("169.254.", StringComparison.Ordinal)) return ip;
                    }
                }
            }
            // Fallback UDP route probe
            using var sock = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            sock.Connect("8.8.8.8", 53);
            if (sock.LocalEndPoint is IPEndPoint ep) return ep.Address.ToString();
        }
        catch { }
        return "127.0.0.1";
    }

    public async Task<bool> EnsureAdbServerRunningAsync(CancellationToken ct = default)
    {
        // Fast check: try direct TCP 5037 first
        try
        {
            string? ver = await _tcpClient.QueryHostStringAsync("host:version", ct);
            if (!string.IsNullOrEmpty(ver)) return true;
        }
        catch { }

        RefreshBinaryPaths();
        if (!File.Exists(AdbExePath)) return false;

        var res = await RunAdbAsync("start-server", 8000, ct);
        return res.Success;
    }

    /// <summary>
    /// Probes local LAN via mDNS (`_adb-tls-connect._tcp.local`) &amp; ADB daemon to discover Android 11-17 Wireless Debugging endpoints automatically!
    /// </summary>
    public async Task<List<string>> DiscoverWirelessEndpointsAsync(CancellationToken ct = default)
    {
        var discovered = new List<string>();
        try
        {
            var res = await RunAdbAsync("mdns services", 3000, ct);
            if (res.Success && !string.IsNullOrWhiteSpace(res.Output))
            {
                foreach (string line in res.Output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
                {
                    if (!line.Contains("_adb-tls-connect", StringComparison.OrdinalIgnoreCase)) continue;
                    var m = Regex.Match(line, @"(\d{1,3}(?:\.\d{1,3}){3}:\d{2,5})");
                    if (m.Success && !discovered.Contains(m.Groups[1].Value))
                        discovered.Add(m.Groups[1].Value);
                }
            }
        }
        catch { }

        // Also probe raw UDP multicast for SyncFrame companions
        var lanPeers = await MdnsDiscovery.ProbeLocalServicesAsync(MdnsDiscovery.SyncFrameServiceType, 450, ct);
        foreach (string ip in lanPeers)
        {
            string ep = $"{ip}:5555";
            if (!discovered.Any(x => x.StartsWith(ip + ":", StringComparison.Ordinal)))
                discovered.Add(ep);
        }
        return discovered;
    }

    public async Task<List<AndroidAppEntry>> ListInstalledPhoneAppsAsync(string target, CancellationToken ct = default)
    {
        var list = new List<AndroidAppEntry>();
        if (string.IsNullOrWhiteSpace(target)) return list;
        var (ok, raw) = await _tcpClient.ShellAsync(target, "pm list packages -3 2>/dev/null | head -n 120", ct);
        if (!ok || string.IsNullOrWhiteSpace(raw)) return list;
        foreach (string line in raw.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string pkg = line.Trim().Replace("package:", "");
            if (string.IsNullOrWhiteSpace(pkg) || !pkg.Contains('.')) continue;
            string shortName = pkg.Split('.').LastOrDefault() ?? pkg;
            string label = char.ToUpperInvariant(shortName[0]) + shortName[1..];
            if (pkg.Contains("telegram", StringComparison.OrdinalIgnoreCase)) label = "Telegram";
            else if (pkg.Contains("exteragram", StringComparison.OrdinalIgnoreCase)) label = "exteraGram";
            else if (pkg.Contains("whatsapp", StringComparison.OrdinalIgnoreCase)) label = "WhatsApp";
            else if (pkg.Contains("maxmpz", StringComparison.OrdinalIgnoreCase)) label = "Poweramp";
            else if (pkg.Contains("youtube", StringComparison.OrdinalIgnoreCase)) label = "YouTube";
            list.Add(new AndroidAppEntry(pkg, label, false));
        }
        return list.OrderBy(a => a.Label, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task<(bool Success, string Message)> PushFileToPhoneAsync(string target, string localPath, string remoteDir = "/sdcard/Download", CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(target) || !File.Exists(localPath)) return (false, "Invalid target or file.");
        string remoteDest = $"{remoteDir.TrimEnd('/')}/{Path.GetFileName(localPath)}";
        var r = await RunAdbAsync($"-s {target} push \"{localPath}\" \"{remoteDest}\"", 60000, ct);
        return (r.Success, r.Success ? $"Uploaded to {remoteDest}" : r.Error);
    }

    public async Task<List<AdbDeviceInfo>> ScanOnlineDevicesAsync(CancellationToken ct = default)
    {
        if (!await EnsureAdbServerRunningAsync(ct)) return [];
        try
        {
            var devs = await _tcpClient.QueryDevicesAsync(ct);
            if (devs.Count > 0) return devs;
        }
        catch { }

        var proc = await RunAdbAsync("devices -l", 4000, ct);
        return proc.Success ? AdbClient.ParseDevicesList(proc.Output) : [];
    }

    public async Task<(bool Success, string ResolvedTarget, string Message)> ConnectTargetAsync(string rawTargetOrEmpty, CancellationToken ct = default)
    {
        if (!await EnsureAdbServerRunningAsync(ct))
            return (false, "", "adb.exe not found in app\\bin\\. Click 'Download scrcpy + adb' first.");

        string norm = NormalizeWifiTarget(rawTargetOrEmpty);
        if (!string.IsNullOrEmpty(norm) && norm.Contains(':'))
        {
            var c1 = await RunAdbAsync($"connect {norm}", 6000, ct);
            string combined = $"{c1.Output} {c1.Error}".Trim();
            if (combined.Contains("offline", StringComparison.OrdinalIgnoreCase) || !combined.Contains("connected", StringComparison.OrdinalIgnoreCase))
            {
                await RunAdbAsync($"disconnect {norm}", 2000, ct);
                c1 = await RunAdbAsync($"connect {norm}", 6000, ct);
                combined = $"{c1.Output} {c1.Error}".Trim();
            }
            if (combined.Contains("connected to", StringComparison.OrdinalIgnoreCase) || combined.Contains("already connected", StringComparison.OrdinalIgnoreCase))
                return (true, norm, $"Connected via Wi-Fi ({norm})");
            return (false, norm, string.IsNullOrWhiteSpace(combined) ? "Wi-Fi ADB connection failed." : combined);
        }

        var devs = await ScanOnlineDevicesAsync(ct);
        var best = ConnectionSupervisor.SelectBestDevice(devs, norm);
        if (best is not null)
            return (true, best.Serial, $"Connected to {(string.IsNullOrWhiteSpace(best.Model) ? best.Serial : best.Model)} ({best.Serial})");

        return (false, "", "No online ADB device detected. Connect USB or pair via Wireless Debugging.");
    }

    public async Task<(bool Success, string Message)> PairWirelessAsync(string pairAddrPort, string sixDigitCode, CancellationToken ct = default)
    {
        if (!await EnsureAdbServerRunningAsync(ct))
            return (false, "adb.exe not found in app\\bin\\.");
        string addr = (pairAddrPort ?? "").Trim();
        string code = (sixDigitCode ?? "").Trim();
        if (string.IsNullOrEmpty(addr) || string.IsNullOrEmpty(code))
            return (false, "Enter both IP:Port and 6-digit Pairing Code.");

        var r = await RunAdbAsync($"pair {addr} {code}", 12000, ct);
        string msg = $"{r.Output} {r.Error}".Trim();
        bool ok = r.Success && msg.Contains("Successfully paired", StringComparison.OrdinalIgnoreCase);
        return (ok, string.IsNullOrEmpty(msg) ? (ok ? "Paired!" : "Pairing failed.") : msg);
    }

    public async Task<(bool Success, string WifiEndpoint, string Message)> EnableUsbToWifiAsync(string usbSerial, int port = 5555, CancellationToken ct = default)
    {
        if (!await EnsureAdbServerRunningAsync(ct)) return (false, "", "adb.exe not found.");
        string targetArg = string.IsNullOrWhiteSpace(usbSerial) ? "" : $"-s {usbSerial} ";

        var (okIp, routeOut) = await _tcpClient.ShellAsync(usbSerial, "ip route 2>/dev/null || ifconfig wlan0 2>/dev/null", ct);
        string? phoneIp = ExtractPhoneWifiIpv4(routeOut);

        var tcpRes = await RunAdbAsync($"{targetArg}tcpip {port}", 6000, ct);
        if (!tcpRes.Success)
            return (false, "", $"Failed to enable TCP/IP mode: {tcpRes.Error}");

        await Task.Delay(1200, ct);
        if (!string.IsNullOrEmpty(phoneIp))
        {
            string ep = $"{phoneIp}:{port}";
            var conn = await ConnectTargetAsync(ep, ct);
            return (conn.Success, ep, conn.Success ? $"Wi-Fi ADB active at {ep}! You may unplug USB." : $"TCP/IP enabled on {ep}, connect result: {conn.Message}");
        }
        return (true, "", $"TCP/IP {port} enabled. Enter your phone's Wi-Fi IP to connect.");
    }

    public async Task<CompanionWakeReport> SetupReverseTunnelsAndWakeCompanionAsync(string target, bool allowAutoUpdateApk = true, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(target) || !await EnsureAdbServerRunningAsync(ct))
            return new CompanionWakeReport(false, false, 0, false, false, "ADB not connected");

        string tArg = $"-s {target} ";
        // 1. Reverse BOTH Control Plane (27189) AND STP/2 Data Plane (27190)!
        var rCtrl = await RunAdbAsync($"{tArg}reverse tcp:27189 tcp:27189", 3500, ct);
        await RunAdbAsync($"{tArg}reverse tcp:27190 tcp:27190", 3500, ct);

        // 2. Check installed SyncFrame Link versionCode on phone
        int installedVc = await ReadInstalledCompanionVersionCodeAsync(target, ct);
        bool installed = installedVc > 0;
        bool autoUpdated = false;
        bool pushedManual = false;
        string status = installed ? $"SyncFrame Link vCode={installedVc} ready" : "SyncFrame Link not installed on phone";

        // 3. Auto-Install / Auto-Update local SyncFrameLink.apk if outdated!
        if (allowAutoUpdateApk && installedVc < ExpectedCompanionVersionCode)
        {
            string? localApk = FindLocalCompanionApkPath();
            if (!string.IsNullOrEmpty(localApk))
            {
                var (instOk, pushed, msg) = await InstallApkUniversalAsync(target, localApk, ct);
                if (instOk)
                {
                    installed = true;
                    autoUpdated = true;
                    installedVc = ExpectedCompanionVersionCode;
                    status = $"SyncFrame Link auto-updated (vCode {ExpectedCompanionVersionCode})";
                }
                else if (pushed)
                {
                    pushedManual = true;
                    status = msg;
                }
            }
        }

        // 4. Grant safe Companion permissions & wake SyncFrameLinkService!
        if (installed)
        {
            await _tcpClient.ShellAsync(target,
                $"cmd notification allow_listener {NotificationListenerComponent} 2>/dev/null || true; " +
                $"appops set {CompanionPackage} SYSTEM_ALERT_WINDOW allow 2>/dev/null || true; " +
                $"dumpsys deviceidle whitelist +{CompanionPackage} 2>/dev/null || true", ct);

            await _tcpClient.ShellAsync(target,
                $"am start-foreground-service -a com.syncframe.link.ACTION_CONNECT -n {CompanionPackage}/.SyncFrameLinkService 2>/dev/null || " +
                $"am startservice -a com.syncframe.link.ACTION_CONNECT -n {CompanionPackage}/.SyncFrameLinkService 2>/dev/null || " +
                $"am broadcast -f 0x00000020 -a com.syncframe.link.ACTION_CONNECT -n {CompanionPackage}/.BridgeControlReceiver 2>/dev/null || true", ct);
        }

        return new CompanionWakeReport(rCtrl.Success, installed, installedVc, autoUpdated, pushedManual, status);
    }

    public async Task<int> ReadInstalledCompanionVersionCodeAsync(string target, CancellationToken ct = default)
    {
        var (ok, outTxt) = await _tcpClient.ShellAsync(target, $"dumpsys package {CompanionPackage} 2>/dev/null | grep -m 1 versionCode", ct);
        return ok ? ParsePackageVersionCode(outTxt) : 0;
    }

    public static int ParsePackageVersionCode(string? dumpsysLine)
    {
        if (string.IsNullOrWhiteSpace(dumpsysLine)) return 0;
        var m = Regex.Match(dumpsysLine, @"versionCode=(\d+)");
        return m.Success && int.TryParse(m.Groups[1].Value, out int vc) ? vc : 0;
    }

    public static string? ExtractPhoneWifiIpv4(string? ipRouteOutput)
    {
        if (string.IsNullOrWhiteSpace(ipRouteOutput)) return null;
        var m1 = Regex.Match(ipRouteOutput, @"src\s+(\d{1,3}(?:\.\d{1,3}){3})");
        if (m1.Success) return m1.Groups[1].Value;
        var m2 = Regex.Match(ipRouteOutput, @"inet\s+addr:(\d{1,3}(?:\.\d{1,3}){3})");
        if (m2.Success) return m2.Groups[1].Value;
        return null;
    }

    public async Task<(bool Success, bool PushedManual, string Message)> InstallApkUniversalAsync(string target, string apkPath, CancellationToken ct = default)
    {
        if (!File.Exists(apkPath)) return (false, false, "SyncFrameLink.apk not found.");
        string tArg = $"-s {target} ";

        // Stage 1: Standard install with auto-grant (-r -g)
        var s1 = await RunAdbAsync($"{tArg}install -r -g \"{apkPath}\"", 45000, ct);
        string out1 = $"{s1.Output} {s1.Error}".Trim();
        if (s1.Success && !out1.Contains("Failure", StringComparison.OrdinalIgnoreCase))
            return (true, false, "Installed cleanly");

        // Stage 2: Retry without -g (HyperOS / MIUI often rejects -g)
        if (!out1.Contains("USER_RESTRICTED", StringComparison.OrdinalIgnoreCase))
        {
            var s2 = await RunAdbAsync($"{tArg}install -r \"{apkPath}\"", 45000, ct);
            string out2 = $"{s2.Output} {s2.Error}".Trim();
            if (s2.Success && !out2.Contains("Failure", StringComparison.OrdinalIgnoreCase))
                return (true, false, "Installed cleanly");
            out1 = out2;
        }

        // Stage 3: HyperOS fallback -> push APK to Download/SyncFrameLink.apk for 1-tap phone install!
        var push = await RunAdbAsync($"{tArg}push \"{apkPath}\" \"/sdcard/Download/SyncFrameLink.apk\"", 30000, ct);
        if (push.Success)
        {
            return (false, true, "HyperOS blocked silent install — copied SyncFrameLink.apk to phone Downloads for 1-tap install.");
        }
        return (false, false, out1);
    }

    public async Task<AdbCommandResult> RunAdbAsync(string arguments, int timeoutMs = 6000, CancellationToken ct = default)
    {
        if (!File.Exists(AdbExePath)) return new AdbCommandResult(false, -1, "", "adb.exe not found");
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = AdbExePath,
                Arguments = arguments,
                WorkingDirectory = Path.GetDirectoryName(AdbExePath) ?? "",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            using var proc = Process.Start(psi);
            if (proc is null) return new AdbCommandResult(false, -1, "", "Failed to launch adb.exe");

            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
            linked.CancelAfter(timeoutMs);

            var outTask = proc.StandardOutput.ReadToEndAsync(linked.Token);
            var errTask = proc.StandardError.ReadToEndAsync(linked.Token);
            await proc.WaitForExitAsync(linked.Token);
            string o = await outTask;
            string e = await errTask;
            return new AdbCommandResult(proc.ExitCode == 0, proc.ExitCode, o, e);
        }
        catch (OperationCanceledException)
        {
            return new AdbCommandResult(false, -2, "", $"ADB timed out after {timeoutMs}ms");
        }
        catch (Exception ex)
        {
            return new AdbCommandResult(false, -1, "", ex.Message);
        }
    }

    private string FindBinary(string exeName)
    {
        string[] candidates =
        [
            Path.Combine(BinDir, exeName),
            Path.Combine(AppDir, exeName),
            Path.Combine(_appRoot, exeName)
        ];
        foreach (string c in candidates)
            if (File.Exists(c)) return c;

        string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (string seg in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                string p = Path.Combine(seg.Trim(), exeName);
                if (File.Exists(p)) return p;
            }
            catch { }
        }
        return Path.Combine(BinDir, exeName);
    }
}
