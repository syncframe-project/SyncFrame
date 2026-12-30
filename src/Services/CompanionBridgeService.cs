using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Logging;
using Microsoft.Win32;
using SyncFrame.Core.Models;
using SyncFrame.Core.Security;

namespace SyncFrame.Services
{
    public class CompanionAppIconEntry
    {
        public string PackageName { get; set; }
        public string Label { get; set; }
        public byte[] IconPngBytes { get; set; }
    }

    public class CompanionPhoneWidgetInfo
    {
        public string Provider { get; set; }
        public string PackageName { get; set; }
        public string AppName { get; set; }
        public string Label { get; set; }
        public int MinWidthDp { get; set; }
        public int MinHeightDp { get; set; }
        public byte[] PreviewPngBytes { get; set; }
    }

    public class CompanionWidgetFrame
    {
        public int WidgetId { get; set; }
        public string Provider { get; set; }
        public int WidthPx { get; set; }
        public int HeightPx { get; set; }
        public byte[] ImagePngBytes { get; set; }
    }

    public class CompanionMediaState
    {
        public bool Active { get; set; }
        public bool IsPlaying { get; set; }
        public string Title { get; set; }
        public string Artist { get; set; }
        public string PackageName { get; set; }
        public long PositionMs { get; set; }
        public long DurationMs { get; set; }
        public bool CanSeek { get; set; }
        public byte[] ArtBytes { get; set; }
        public bool HasNewArt { get; set; }
    }

    /// <summary>
    /// Phase 5 Final Hardened Android Companion Bridge (`SyncFrame Link` — `com.syncframe.link`).
    /// - Non-blocking AcceptLoop with per-connection sequence IDs (eliminates stale socket flapping!)
    /// - Auto-grants SYSTEM_ALERT_WINDOW (for live AppWidget overlay rendering), BIND_APPWIDGET, & NotificationListener
    /// - Lightweight 5s heartbeat ping/pong & instant DisconnectRequested handling
    /// - Clean Zero-Battery Shutdown via TCP `pc_disconnect` + `BridgeControlReceiver` broadcast + reverse cleanup
    /// </summary>
    public sealed class CompanionBridgeService : IDisposable
    {
        public const int BridgePort = 27189;
        public const int ExpectedCompanionVersionCode = 54;
        public const int UdpMagicPort = 27191;
        public const string CompanionPackage = "com.syncframe.link";
        public const string SharedExtFilesDir = "/sdcard/Android/data/com.syncframe.link/files/shared";
        public const string NotificationListenerComponent = "com.syncframe.link/com.syncframe.link.SyncFrameNotificationListener";

        public static CompanionBridgeService Current { get; private set; }

        private readonly AdbRunner _adb;
        private readonly string _target;
        private readonly string _baseDir;
        private readonly object _writeLock = new object();
        [ThreadStatic] private static JavaScriptSerializer _tlsSerializer;
        private static JavaScriptSerializer GetSerializer()
        {
            if (_tlsSerializer == null) _tlsSerializer = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
            return _tlsSerializer;
        }
        private readonly object _listenLock = new object();

        private TcpListener _listener;
        private Stp2TransferServer _stp2Server;
        private UdpClient _udpMagic;
        private Thread _udpMagicThread;
        private long _lastUdpMagicSeq = 0;
        private TcpClient _client;
        private StreamWriter _writer;
        private Thread _acceptThread;
        private Thread _heartbeatThread;
        private int _connSeq = 0;
        private int _wakeInFlight = 0;

        private volatile bool _running = true;
        private volatile bool _connected = false;
        private volatile bool _installed = false;
        private volatile bool _installedChecked = false;
        private volatile int _installedVersionCode = 0;
        private int _autoUpdateAttempted = 0;
        private volatile bool _userDisconnectedFromPhone = false;
        private readonly SyncFrameSecureChannel _secureChannel = new SyncFrameSecureChannel();
        public bool IsEncryptedChannelActive { get { return _secureChannel.IsEstablished; } }
        public string LocalKeyFingerprint { get { return _secureChannel.LocalFingerprint; } }
        public string PeerKeyFingerprint { get { return _secureChannel.PeerFingerprint; } }
        public string SixDigitSas { get { return _secureChannel.SixDigitSas; } }
        private volatile bool _hasMediaSessionAccess = false;
        private volatile bool _hasOverlayPermission = false;
        private volatile bool _hasWidgetBindPermission = false;
        private volatile bool _hasGalleryPermission = false;
        public bool HasGalleryPermission { get { return _hasGalleryPermission; } }
        private static string _configuredReceiveDir = "";
        private static string _configuredScansDir = "";

        public static void ConfigureReceiveSaveFolder(string customFolder)
        {
            _configuredReceiveDir = (customFolder ?? "").Trim();
        }

        public static void ConfigureReceiveSaveFolders(string customDownloads, string customScans)
        {
            _configuredReceiveDir = (customDownloads ?? "").Trim();
            _configuredScansDir = (customScans ?? "").Trim();
        }

        public static string ResolveReceiveSaveDirectory(bool isDocScan, string fallbackBaseDir = "")
        {
            if (isDocScan)
            {
                if (!string.IsNullOrWhiteSpace(_configuredScansDir))
                {
                    try { if (!Directory.Exists(_configuredScansDir)) Directory.CreateDirectory(_configuredScansDir); return _configuredScansDir; } catch { }
                }
                return UserDataPaths.GetDefaultScansDir();
            }
            if (!string.IsNullOrWhiteSpace(_configuredReceiveDir))
            {
                try { if (!Directory.Exists(_configuredReceiveDir)) Directory.CreateDirectory(_configuredReceiveDir); return _configuredReceiveDir; } catch { }
            }
            return UserDataPaths.GetDefaultDownloadsDir();
        }

        public static string GetLocalLanIpv4Address()
        {
            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < nics.Length; i++)
                {
                    NetworkInterface ni = nics[i];
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    string desc = (ni.Description + " " + ni.Name).ToLowerInvariant();
                    if (desc.Contains("virtual") || desc.Contains("vmware") || desc.Contains("hyper-v") || desc.Contains("vethernet") || desc.Contains("wsl")) continue;
                    foreach (UnicastIPAddressInformation ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ua.Address))
                        {
                            string ip = ua.Address.ToString();
                            if (!ip.StartsWith("169.254.", StringComparison.Ordinal)) return ip;
                        }
                    }
                }
            }
            catch { }
            return "";
        }

        private static string BuildUniqueFilePath(string dir, string safeName)
        {
            string outPath = Path.Combine(dir, safeName);
            if (!File.Exists(outPath)) return outPath;
            string stem = Path.GetFileNameWithoutExtension(safeName);
            string ext = Path.GetExtension(safeName);
            return Path.Combine(dir, stem + "_" + DateTime.Now.ToString("HHmmss") + ext);
        }
        private volatile string _widgetStatusHint = "";
        private DateTime _lastMediaReceivedUtc = DateTime.MinValue;

        private List<CompanionPhoneWidgetInfo> _availableWidgets = new List<CompanionPhoneWidgetInfo>();
        private CompanionMediaState _lastMediaState;

        public bool IsConnected { get { return _connected; } }
        public bool IsCompanionInstalled { get { return _installed; } }
        public int InstalledVersionCode { get { return _installedVersionCode; } }
        public bool WasDisconnectedByPhone { get { return _userDisconnectedFromPhone; } }
        public bool HasMediaSessionAccess { get { return _hasMediaSessionAccess; } }
        public bool HasOverlayPermission { get { return _hasOverlayPermission; } }
        public bool HasWidgetBindPermission { get { return _hasWidgetBindPermission; } }
        public string WidgetStatusHint { get { return _widgetStatusHint; } }
        public DateTime LastMediaReceivedUtc { get { return _lastMediaReceivedUtc; } }
        private DateTime _lastTelemetryReceivedUtc = DateTime.MinValue;
        public DateTime LastTelemetryReceivedUtc { get { return _lastTelemetryReceivedUtc; } }
        private DateTime _lastNotifsPushUtc = DateTime.MinValue;
        public DateTime LastNotifsPushUtc { get { return _lastNotifsPushUtc; } }
        public CompanionMediaState LastMediaState { get { lock (_writeLock) { return _lastMediaState; } } }
        public List<CompanionPhoneWidgetInfo> AvailablePhoneWidgets
        {
            get { lock (_writeLock) { return new List<CompanionPhoneWidgetInfo>(_availableWidgets); } }
        }

        public event Action<bool> ConnectionChanged;
        public event Action<string> DisconnectRequested;
        public event Action<List<CompanionAppIconEntry>> AppIconsReceived;
        public event Action<List<CompanionPhoneWidgetInfo>> PhoneWidgetsCatalogReceived;
        public event Action<CompanionWidgetFrame> WidgetFrameReceived;
        public event Action<CompanionMediaState> MediaStateReceived;
        public event Action<int, int> PhoneVolumeChanged;
        public event Action<string> WidgetStatusChanged;
        public event Action<string> CompanionAutoUpdated;
        public event Action<string> PhoneClipboardReceived;
        public event Action<BatteryThermalSnapshot> TelemetryReceived;
        public event Action<IncomingCallState> CallStateReceived;
        public event Action<string> MonetAccentReceived;
        public event Action<List<PhoneNotificationItem>> NotificationsPushReceived;
        public event Action<string, string> ShareToPcReceived;
        public event Action<string, string, int, double> Stp2TransferProgress;
        public event Action<Dictionary<string, object>> MagicInputReceived;
        public event Action<Dictionary<string, byte[]>> ThumbnailBatchReceived;
        public event Action<List<PhoneRecentPhotoItem>> RecentPhotosReceived;
        public event Action<Dictionary<string, object>> ConfigSyncReceived;
        public event Action<Dictionary<string, object>, bool> ConfigSyncDetailedReceived;
        public event Action HandshakeCompleted;
        public static event Action<string> LiveConfigApplied;
        public event Action<bool> PrivacyShieldRequested;
        public event Action LockPcRequested;
        public event Action<string> ScrcpyDropDetected;
        private bool _powerHooked = false;

        public CompanionBridgeService(AdbRunner adb, string target, string baseDir, bool setAsCurrent = true)
        {
            _adb = adb;
            _target = target;
            _baseDir = baseDir ?? ".";
            if (setAsCurrent) Current = this;
            try
            {
                if (_adb != null && !string.IsNullOrWhiteSpace(_target))
                {
                    SystemEvents.PowerModeChanged += OnSystemPowerModeChanged;
                    _powerHooked = true;
                }
            }
            catch { }
        }

        private void OnSystemPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (!_running || _userDisconnectedFromPhone || e == null) return;
            if (e.Mode == PowerModes.Resume)
            {
                AppLogger.Info("Companion", "Windows resumed from Sleep -> re-establishing ADB reverse & waking SyncFrame Link");
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        Thread.Sleep(1800);
                        if (!_running || _userDisconnectedFromPhone) return;
                        if (_adb != null && !string.IsNullOrWhiteSpace(_target))
                        {
                            _adb.EnsureConnected(_target, true);
                            StartBridgeAndWakeCompanion();
                        }
                    }
                    catch { }
                });
            }
        }

        public static string BuildReadableInstallError(string rawOutput, bool pushedManual)
        {
            if (pushedManual)
            {
                return "HyperOS/MIUI blocked silent ADB install. SyncFrameLink.apk was copied to your phone's Download folder — tap it once on your phone to finish installing.";
            }
            if (string.IsNullOrWhiteSpace(rawOutput))
            {
                return "ADB install failed — check Developer Options -> 'Install via USB' and USB Debugging.";
            }
            if (IsUserRestrictedInstallError(rawOutput))
            {
                return "Install blocked by phone security (INSTALL_FAILED_USER_RESTRICTED). Enable 'Install via USB' in Developer Options or install Download/SyncFrameLink.apk manually.";
            }
            if (IsSignatureConflictError(rawOutput))
            {
                return "Signature conflict with an older test build (INSTALL_FAILED_UPDATE_INCOMPATIBLE). Uninstall old SyncFrame Link on phone and retry.";
            }
            if (rawOutput.IndexOf("INSUFFICIENT_STORAGE", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Phone storage is full (INSTALL_FAILED_INSUFFICIENT_STORAGE). Free a few MB and retry.";
            }
            return rawOutput.Length > 180 ? rawOutput.Substring(0, 180) + "..." : rawOutput;
        }

        public string FindLocalApkPath()
        {
            string[] cands = new string[]
            {
                Path.Combine(_baseDir, "bin", "SyncFrameLink.apk"),
                Path.Combine(_baseDir, "SyncFrameLink.apk"),
                Path.Combine(Path.GetDirectoryName(_baseDir) ?? ".", "SyncFrameLink.apk")
            };
            for (int i = 0; i < cands.Length; i++)
            {
                if (File.Exists(cands[i])) return cands[i];
            }
            return "";
        }

        public bool CheckCompanionInstalled(bool forceRefresh = false)
        {
            if (_adb == null || string.IsNullOrWhiteSpace(_target)) return false;
            if (_installedChecked && !forceRefresh) return _installed;
            AdbResult r = _adb.Shell(_target, "pm path " + CompanionPackage + " 2>/dev/null", 1800);
            _installed = (r.Success && !string.IsNullOrWhiteSpace(r.Output) && r.Output.Contains("package:"));
            _installedChecked = true;
            return _installed;
        }

        public int ReadInstalledCompanionVersionCode()
        {
            if (_adb == null || string.IsNullOrWhiteSpace(_target)) return 0;
            try
            {
                AdbResult r = _adb.Shell(_target, "dumpsys package " + CompanionPackage + " 2>/dev/null | grep -m 1 'versionCode='", 1800);
                if (r.Success && !string.IsNullOrWhiteSpace(r.Output))
                {
                    System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(r.Output, @"versionCode=(\d+)");
                    int vc;
                    if (m.Success && int.TryParse(m.Groups[1].Value, out vc))
                    {
                        _installedVersionCode = vc;
                        return vc;
                    }
                }
            }
            catch { }
            return _installedVersionCode;
        }

        /// <summary>
        /// Automatically upgrades an older installed SyncFrame Link APK on the phone whenever
        /// a newer `app/bin/SyncFrameLink.apk` is bundled with SyncFrame PC (runs at most once per session).
        /// </summary>
        public static bool IsSignatureConflictError(string combinedOutput)
        {
            if (string.IsNullOrEmpty(combinedOutput)) return false;
            return combinedOutput.IndexOf("UPDATE_INCOMPATIBLE", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   combinedOutput.IndexOf("VERSION_DOWNGRADE", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   combinedOutput.IndexOf("INCONSISTENT_CERTIFICATES", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   combinedOutput.IndexOf("SIGNATURES_NOT_MATCH", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool IsUserRestrictedInstallError(string combinedOutput)
        {
            if (string.IsNullOrEmpty(combinedOutput)) return false;
            return combinedOutput.IndexOf("USER_RESTRICTED", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   combinedOutput.IndexOf("canceled by user", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   combinedOutput.IndexOf("SecurityException", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   combinedOutput.IndexOf("not allowed", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// Universal 4-Stage Companion APK Installer engineered for ALL Android 7..17 ROMs (including Xiaomi HyperOS / POCO X6 Pro):
        /// 1) `adb install -r -g` (45s timeout for Wi-Fi + OEM scanner)
        /// 2) Fallback without `-g` (`adb install -r`) for ROMs that reject runtime auto-grant
        /// 3) Automatic clean uninstall + fresh reinstall on `INSTALL_FAILED_UPDATE_INCOMPATIBLE` (e.g., Debug -> Release upgrade!)
        /// 4) HyperOS / MIUI `INSTALL_FAILED_USER_RESTRICTED` rescue: pushes signed APK directly to `/sdcard/Download/SyncFrameLink.apk`
        ///    so the user can tap it once on the phone without needing a Xiaomi Account / SIM for "Install via USB"!
        /// </summary>
        public bool InstallApkUniversal(string apk, bool allowManualDownloadFallback, out bool pushedForManualInstall, out string detailMsg)
        {
            pushedForManualInstall = false;
            detailMsg = "";
            if (_adb == null || string.IsNullOrWhiteSpace(_target) || string.IsNullOrEmpty(apk) || !File.Exists(apk))
            {
                detailMsg = "SyncFrameLink.apk not found.";
                return false;
            }

            string tArgs = BuildTargetArgs(_target);
            // Stage 1: Standard install with runtime permissions auto-grant (-g)
            AdbResult ir = _adb.RunProcess(tArgs + " install -r -g \"" + apk + "\"", 45000);
            string combined = ((ir.Output ?? "") + " " + (ir.Error ?? "")).Trim();
            if (ir.Success && combined.IndexOf("Failure", StringComparison.OrdinalIgnoreCase) < 0)
            {
                detailMsg = "Success";
                return true;
            }

            // Stage 2: Retry WITHOUT `-g` (HyperOS & some Android 14/15/16 ROMs reject `-g`!)
            if (!IsUserRestrictedInstallError(combined) && !IsSignatureConflictError(combined))
            {
                AdbResult ir2 = _adb.RunProcess(tArgs + " install -r \"" + apk + "\"", 45000);
                string c2 = ((ir2.Output ?? "") + " " + (ir2.Error ?? "")).Trim();
                if (ir2.Success && c2.IndexOf("Failure", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    detailMsg = "Success";
                    return true;
                }
                if (!string.IsNullOrEmpty(c2)) combined = c2;
            }

            // Stage 3: Signature / Version Conflict (e.g., upgrading old Debug APK -> new Release-signed APK)
            // Companion stores zero user data, so clean uninstall + fresh install is 100% safe!
            if (IsSignatureConflictError(combined))
            {
                AppLogger.Info("Companion", "Signature/version mismatch detected -> cleanly uninstalling old SyncFrame Link and reinstalling signed Release APK");
                _adb.RunProcess(tArgs + " uninstall " + CompanionPackage, 15000, false);
                AdbResult ir3 = _adb.RunProcess(tArgs + " install -r \"" + apk + "\"", 45000);
                string c3 = ((ir3.Output ?? "") + " " + (ir3.Error ?? "")).Trim();
                if (ir3.Success && c3.IndexOf("Failure", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    detailMsg = "Success (cleanly replaced previous signature)";
                    return true;
                }
                if (!string.IsNullOrEmpty(c3)) combined = c3;
            }

            // Stage 4: HyperOS / MIUI `INSTALL_FAILED_USER_RESTRICTED` Rescue Fallback!
            if (allowManualDownloadFallback && IsUserRestrictedInstallError(combined))
            {
                try
                {
                    AdbFileSyncService fileSync = new AdbFileSyncService(_adb);
                    string upErr;
                    // Push into app-specific external storage FIRST (100% readable by SyncFrame Link on Android 11..17 Scoped Storage!)
                    string appExtUpdatesDir = "/sdcard/Android/data/" + CompanionPackage + "/files/updates";
                    _adb.Shell(_target, "mkdir -p \"" + appExtUpdatesDir + "\" 2>/dev/null || true", 1500);
                    bool pushedAppDir = fileSync.UploadFile(_target, apk, appExtUpdatesDir, null, null, out upErr);
                    // Also push to /sdcard/Download so the user can manually tap it from File Manager anytime
                    bool pushedDownload = fileSync.UploadFile(_target, apk, "/sdcard/Download", null, null, out upErr);
                    if (pushedAppDir || pushedDownload)
                    {
                        pushedForManualInstall = true;
                        if (pushedDownload)
                            _adb.RunShellAsync(_target, "am broadcast -a android.intent.action.MEDIA_SCANNER_SCAN_FILE -d file:///sdcard/Download/SyncFrameLink.apk 2>/dev/null || true");
                        NotifyPhoneOfStagedUpdate();
                        detailMsg = "Phone security (HyperOS/MIUI 'Install via USB' OFF) blocked silent ADB install. A 1-Tap Update Notification was sent to your phone (and SyncFrameLink.apk was saved to Download) — tap it once to update in-place!";
                        AppLogger.Warn("Companion", "ADB install blocked by OEM security -> staged SyncFrameLink.apk for 1-Tap In-Place Update");
                        return false;
                    }
                }
                catch { }
            }

            detailMsg = string.IsNullOrWhiteSpace(combined) ? "ADB install failed (check Developer Options -> Install via USB)" : combined;
            return false;
        }

        public bool TryAutoUpdateCompanionIfOutdated()
        {
            if (_adb == null || string.IsNullOrWhiteSpace(_target)) return false;
            string apk = FindLocalApkPath();
            if (string.IsNullOrEmpty(apk)) return false;
            int curVc = ReadInstalledCompanionVersionCode();
            if (curVc >= ExpectedCompanionVersionCode) return false;
            if (Interlocked.CompareExchange(ref _autoUpdateAttempted, 1, 0) != 0) return false;

            AppLogger.Info("Companion", "Auto-updating SyncFrame Link APK on phone (versionCode " + curVc + " -> " + ExpectedCompanionVersionCode + ")");
            bool pushedManual;
            string detail;
            if (InstallApkUniversal(apk, true, out pushedManual, out detail))
            {
                _installedVersionCode = ExpectedCompanionVersionCode;
                GrantCompanionPrivilegesSync();
                Action<string> h = CompanionAutoUpdated;
                if (h != null) { try { h("SyncFrame Link auto-updated to v0.2.1"); } catch { } }
                return true;
            }
            if (pushedManual)
            {
                Action<string> h = CompanionAutoUpdated;
                if (h != null) { try { h("Update ready on phone — tap the SyncFrame Link notification to install in-place!"); } catch { } }
            }
            return false;
        }

        public void NotifyPhoneOfStagedUpdate()
        {
            try
            {
                if (IsConnected)
                {
                    SendCommand("prompt_apk_update", new Dictionary<string, object>
                    {
                        { "version", "0.5.1" },
                        { "version_code", ExpectedCompanionVersionCode },
                        { "path", "/sdcard/Download/SyncFrameLink.apk" }
                    });
                }
                if (_adb != null && !string.IsNullOrWhiteSpace(_target))
                {
                    _adb.RunShellAsync(_target,
                        "am broadcast -f 0x00000020 -a com.syncframe.link.ACTION_INSTALL_STAGED_UPDATE --es version 0.5.1 -n " + CompanionPackage + "/.BridgeControlReceiver 2>/dev/null || true");
                }
            }
            catch { }
        }

        public void GrantCompanionPrivilegesSync()
        {
            if (_adb == null || string.IsNullOrWhiteSpace(_target)) return;
            try
            {
                // 1) SYSTEM_ALERT_WINDOW + HyperOS/MIUI Background Popup (10021) -> allows live AppWidgetHost overlay!
                _adb.Shell(_target, "appops set " + CompanionPackage + " SYSTEM_ALERT_WINDOW allow 2>/dev/null; appops set " + CompanionPackage + " 10021 allow 2>/dev/null || true", 1600);
                // 2) BIND_APPWIDGET -> allows binding any installed phone widget without system picker
                _adb.Shell(_target, "appwidget grantbind --package " + CompanionPackage + " --user 0 2>/dev/null; cmd appwidget grant-bind --package " + CompanionPackage + " --user 0 2>/dev/null || true", 1800);
                // 3) NotificationListenerService -> allows MediaSessionManager live SeekBar & YouTube/Deezer cover art
                _adb.Shell(_target, "cmd notification allow_listener " + NotificationListenerComponent + " 2>/dev/null || true", 1500);
            }
            catch { }
        }

        public void GrantCompanionPrivilegesAsync()
        {
            ThreadPool.QueueUserWorkItem(delegate { GrantCompanionPrivilegesSync(); });
        }

        public bool InstallAndStartCompanion(out string statusMsg)
        {
            statusMsg = "";
            string apk = FindLocalApkPath();
            if (string.IsNullOrEmpty(apk))
            {
                statusMsg = "SyncFrameLink.apk not found in app/bin/. Build it via GitHub Actions workflow and drop it into app/bin/.";
                return false;
            }
            bool pushedManual;
            string detail;
            if (!InstallApkUniversal(apk, true, out pushedManual, out detail))
            {
                statusMsg = BuildReadableInstallError(detail, pushedManual);
                return false;
            }
            _installed = true;
            _installedChecked = true;
            _installedVersionCode = ExpectedCompanionVersionCode;
            _userDisconnectedFromPhone = false;
            GrantCompanionPrivilegesSync();
            StartBridgeAndWakeCompanion();
            statusMsg = "SyncFrame Link installed & connecting!";
            return true;
        }

        public void StartBridgeAndWakeCompanion()
        {
            if (!_running || _adb == null || string.IsNullOrWhiteSpace(_target)) return;
            if (Interlocked.CompareExchange(ref _wakeInFlight, 1, 0) != 0) return;

            _userDisconnectedFromPhone = false;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    EnsureServerListening();
                    _adb.RunProcess(BuildTargetArgs(_target) + " reverse tcp:" + BridgePort + " tcp:" + BridgePort, 2500, false);
                    _adb.RunProcess(BuildTargetArgs(_target) + " reverse tcp:27190 tcp:27190", 2000, false);
                    if (CheckCompanionInstalled(true))
                    {
                        TryAutoUpdateCompanionIfOutdated();
                        GrantCompanionPrivilegesSync();
                        // CRITICAL: Always pass explicit ACTION_CONNECT + stopped-package broadcast fallback (wakes fresh installs on HyperOS!)
                        _adb.Shell(_target,
                            "am start-foreground-service -a com.syncframe.link.ACTION_CONNECT -n " + CompanionPackage + "/.SyncFrameLinkService 2>/dev/null || " +
                            "am startservice -a com.syncframe.link.ACTION_CONNECT -n " + CompanionPackage + "/.SyncFrameLinkService 2>/dev/null || " +
                            "am broadcast -f 0x00000020 -a com.syncframe.link.ACTION_CONNECT -n " + CompanionPackage + "/.BridgeControlReceiver 2>/dev/null || true",
                            2400);
                    }
                }
                catch (Exception ex)
                {
                    AppLogger.Warn("Companion", "Bridge start warning: " + ex.Message);
                }
                finally
                {
                    Interlocked.Exchange(ref _wakeInFlight, 0);
                }
            });
        }

        private void EnsureServerListening()
        {
            lock (_listenLock)
            {
                if (_listener != null) return;
                try
                {
                    try
                    {
                        _listener = new TcpListener(IPAddress.Any, BridgePort);
                        try { _listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true); } catch { }
                        _listener.Start();
                    }
                    catch
                    {
                        _listener = new TcpListener(IPAddress.Loopback, BridgePort);
                        try { _listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true); } catch { }
                        _listener.Start();
                    }
                    if (_stp2Server == null)
                    {
                        _stp2Server = new Stp2TransferServer(delegate(bool isScan) { return ResolveReceiveSaveDirectory(isScan, _baseDir); }, Stp2TransferServer.DefaultPort);
                        _stp2Server.FileReceived += delegate(string kind, string savedPath)
                        {
                            AppLogger.Info("STP2", "Delivered file over STP/2 (Port 27190): " + Path.GetFileName(savedPath));
                            if (ShareToPcReceived != null) { try { ShareToPcReceived("stp2_" + kind, savedPath); } catch { } }
                        };
                        _stp2Server.TransferProgress += delegate(string dir, string fname, int pct, double mbps)
                        {
                            Action<string, string, int, double> th = Stp2TransferProgress;
                            if (th != null) { try { th(dir, fname, pct, mbps); } catch { } }
                        };
                        _stp2Server.Start();
                    }
                    StartUdpMagicListener();

                    _acceptThread = new Thread(new ThreadStart(AcceptLoop));
                    _acceptThread.IsBackground = true;
                    _acceptThread.Start();

                    _heartbeatThread = new Thread(new ThreadStart(HeartbeatLoop));
                    _heartbeatThread.IsBackground = true;
                    _heartbeatThread.Start();
                }
                catch (Exception ex)
                {
                    AppLogger.Warn("Companion", "TCP listener error: " + ex.Message);
                }
            }
        }

        private void AcceptLoop()
        {
            while (_running && _listener != null)
            {
                try
                {
                    TcpClient cli = _listener.AcceptTcpClient();
                    cli.NoDelay = true;
                    try { cli.ReceiveBufferSize = 1048576; cli.SendBufferSize = 1048576; } catch { }
                    int seq = Interlocked.Increment(ref _connSeq);
                    ThreadPool.QueueUserWorkItem(delegate { HandleClientWorker(cli, seq); });
                }
                catch
                {
                    if (!_running) break;
                    Thread.Sleep(250);
                }
            }
        }

        private void HeartbeatLoop()
        {
            while (_running)
            {
                Thread.Sleep(5000);
                if (!_running) break;
                if (_connected)
                {
                    try { SendCommand("ping", null); } catch { }
                }
            }
        }

        private void HandleClientWorker(TcpClient cli, int mySeq)
        {
            TcpClient oldCli = null;
            lock (_writeLock)
            {
                // CRITICAL RECONNECT FIX: Reset E2E session keys on every new phone connection
                _secureChannel.RegenerateKeyPair();
                oldCli = _client;
                _client = cli;
                _writer = new StreamWriter(cli.GetStream(), new UTF8Encoding(false)) { AutoFlush = true };
            }
            if (oldCli != null && oldCli != cli)
            {
                try { oldCli.Close(); } catch { }
            }

            _installed = true;
            _installedChecked = true;
            _userDisconnectedFromPhone = false;
            bool wasConnected = _connected;
            _connected = true;
            if (!wasConnected && ConnectionChanged != null)
            {
                try { ConnectionChanged(true); } catch { }
            }
            AppLogger.Info("Companion", "SyncFrame Link Android Companion CONNECTED (port " + BridgePort + ", seq=" + mySeq + ")");

            // Immediately request exact native App Icons, Real Phone Widgets with previews, and live Media Session!
            SendCommand("get_apps_icons", null);
            SendCommand("get_widgets", null);
            SendCommand("get_media", null);

            try
            {
                using (StreamReader sr = new StreamReader(cli.GetStream(), Encoding.UTF8))
                {
                    string line;
                    while (_running && (line = sr.ReadLine()) != null)
                    {
                        if (!string.IsNullOrWhiteSpace(line)) ProcessIncomingJson(line);
                    }
                }
            }
            catch { }
            finally
            {
                bool isStillCurrent = false;
                lock (_writeLock)
                {
                    if (_client == cli && _connSeq == mySeq)
                    {
                        isStillCurrent = true;
                        _client = null;
                        _writer = null;
                        _connected = false;
                        _secureChannel.RegenerateKeyPair();
                    }
                }
                try { cli.Close(); } catch { }
                if (isStillCurrent && ConnectionChanged != null)
                {
                    try { ConnectionChanged(false); } catch { }
                }
            }
        }

        public void RequestWidgetBind(int widgetId, string provider, int widthPx, int heightPx)
        {
            Dictionary<string, object> p = new Dictionary<string, object>();
            p["widget_id"] = widgetId;
            p["provider"] = provider ?? "";
            p["width"] = Math.Max(140, widthPx);
            p["height"] = Math.Max(80, heightPx);
            SendCommand("bind_widget", p);
        }

        public void RequestWidgetRefresh(int widgetId)
        {
            Dictionary<string, object> p = new Dictionary<string, object>();
            p["widget_id"] = widgetId;
            SendCommand("refresh_widget", p);
        }

        public void RequestWidgetUnbind(int widgetId)
        {
            Dictionary<string, object> p = new Dictionary<string, object>();
            p["widget_id"] = widgetId;
            SendCommand("unbind_widget", p);
        }

        public void SendWidgetTap(int widgetId, double xNorm, double yNorm)
        {
            Dictionary<string, object> p = new Dictionary<string, object>();
            p["widget_id"] = widgetId;
            p["x"] = Math.Max(0.0, Math.Min(1.0, xNorm));
            p["y"] = Math.Max(0.0, Math.Min(1.0, yNorm));
            SendCommand("widget_tap", p);
        }

        public bool SeekMedia(long positionMs)
        {
            Dictionary<string, object> p = new Dictionary<string, object>();
            p["pos_ms"] = Math.Max(0L, positionMs);
            return SendCommand("media_seek", p);
        }

        public bool SendDismissNotification(string notificationKey)
        {
            if (string.IsNullOrWhiteSpace(notificationKey)) return false;
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["key"] = notificationKey;
            return SendCommand("dismiss_notification", d);
        }

        public bool SendReplyNotification(string notificationKey, string replyText)
        {
            if (string.IsNullOrWhiteSpace(notificationKey) || string.IsNullOrWhiteSpace(replyText)) return false;
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["key"] = notificationKey;
            d["text"] = replyText;
            return SendCommand("reply_notification", d);
        }

        public bool SendShareFileToApp(string remotePath, string targetPkg = "")
        {
            if (string.IsNullOrWhiteSpace(remotePath)) return false;
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["path"] = remotePath;
            d["target_pkg"] = targetPkg ?? "";
            return SendCommand("share_file_to_app", d);
        }

        public bool DispatchShareFileToApp(string remotePath, string targetPkg = "")
        {
            if (string.IsNullOrWhiteSpace(remotePath) || _adb == null || string.IsNullOrWhiteSpace(_target)) return false;
            try
            {
                string cleanRemote = remotePath.Trim();
                string fileName = Path.GetFileName(cleanRemote);
                if (string.IsNullOrWhiteSpace(fileName)) return false;
                string safeName = fileName.Replace("'", "").Replace("\"", "").Replace(";", "").Replace("|", "");
                if (string.IsNullOrWhiteSpace(safeName)) safeName = "shared_file.bin";

                string stagedPath = SharedExtFilesDir + "/" + safeName;
                if (!cleanRemote.StartsWith(SharedExtFilesDir, StringComparison.OrdinalIgnoreCase))
                {
                    string srcEsc = cleanRemote.Replace("'", "'\\''");
                    string dstEsc = stagedPath.Replace("'", "'\\''");
                    AdbResult cpRes = _adb.Shell(_target, "mkdir -p '" + SharedExtFilesDir + "' && cp -f '" + srcEsc + "' '" + dstEsc + "'", 5000);
                    if (!cpRes.Success)
                    {
                        return SendShareFileToApp(cleanRemote, targetPkg);
                    }
                }

                int targetDisplayId = FindDisplayIdForPackage(targetPkg);
                string dispFlag = (targetDisplayId > 0) ? (" --display " + targetDisplayId) : "";
                string dispExtra = (targetDisplayId > 0) ? (" --ei target_display " + targetDisplayId) : "";
                string pkgArg = string.IsNullOrWhiteSpace(targetPkg) ? "" : (" --es target_pkg '" + targetPkg.Replace("'", "") + "'");
                string amCmd = "am start" + dispFlag + " -n " + CompanionPackage + "/.ShareDispatchActivity --es file_name '" + safeName + "'" + pkgArg + dispExtra + " 2>&1";
                AdbResult ar = _adb.Shell(_target, amCmd, 3500);
                if (ar.Success && (ar.Output == null || ar.Output.IndexOf("Error", StringComparison.OrdinalIgnoreCase) < 0))
                {
                    return true;
                }
                return SendShareFileToApp(stagedPath, targetPkg);
            }
            catch
            {
                return SendShareFileToApp(remotePath, targetPkg);
            }
        }

        public int FindDisplayIdForPackage(string targetPkg)
        {
            if (_adb == null || string.IsNullOrWhiteSpace(_target) || string.IsNullOrWhiteSpace(targetPkg)) return -1;
            try
            {
                AdbResult r = _adb.Shell(_target, "dumpsys activity activities 2>/dev/null | grep -E 'Display #|Task\\{' | head -n 160", 2200);
                if (!r.Success || string.IsNullOrWhiteSpace(r.Output)) return -1;
                return ParseDisplayIdForPackage(r.Output, targetPkg);
            }
            catch { return -1; }
        }

        public static int ParseDisplayIdForPackage(string dumpsysRaw, string targetPkg)
        {
            if (string.IsNullOrWhiteSpace(dumpsysRaw) || string.IsNullOrWhiteSpace(targetPkg)) return -1;
            int curDisp = -1;
            string[] lines = dumpsysRaw.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string ln = lines[i];
                System.Text.RegularExpressions.Match md = System.Text.RegularExpressions.Regex.Match(ln, @"Display\s+#(\d+)");
                if (md.Success) { int.TryParse(md.Groups[1].Value, out curDisp); continue; }
                if (curDisp > 0 && ln.IndexOf(targetPkg, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return curDisp;
                }
            }
            return -1;
        }

        public bool SendPcTelemetry(int ramPct, int batPct, bool onAc, string activeMode, bool privacyShieldOn)
        {
            if (!_connected) return false;
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["ram_pct"] = Math.Max(0, Math.Min(100, ramPct));
            d["bat_pct"] = batPct;
            d["on_ac"] = onAc;
            d["mode"] = activeMode ?? "DeX";
            d["privacy"] = privacyShieldOn;
            return SendCommand("pc_telemetry", d);
        }

        public bool SendPrivacyShieldState(bool active)
        {
            if (!_connected) return false;
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["active"] = active;
            return SendCommand("privacy_shield_state", d);
        }

        public bool SendStartDocScan()
        {
            if (!_connected) return false;
            return SendCommand("start_doc_scan", null);
        }

        public bool RequestThumbnailsBatch(List<string> remotePaths)
        {
            if (!_connected || remotePaths == null || remotePaths.Count == 0) return false;
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["paths"] = remotePaths.ToArray();
            return SendCommand("get_thumbs_batch", d);
        }

        public bool RequestRecentPhotos(int maxCount = 24)
        {
            if (!_connected) return false;
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["max"] = Math.Max(6, Math.Min(48, maxCount));
            return SendCommand("get_recent_photos", d);
        }

        public static void RaiseLiveConfigApplied(string source = "Phone")
        {
            Action<string> h = LiveConfigApplied;
            if (h != null) { try { h(source); } catch { } }
        }

        public bool SendConfigPatch(string key, object value)
        {
            if (!_connected || string.IsNullOrWhiteSpace(key)) return false;
            Dictionary<string, object> rec = new Dictionary<string, object>();
            rec["v"] = value;
            rec["ts"] = ConfigSyncManifest.CurrentUtcMillis();
            Dictionary<string, object> entries = new Dictionary<string, object>();
            entries[key] = rec;
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["immediate"] = true;
            d["entries"] = entries;
            return SendCommand("config_patch", d);
        }

        public bool SendConfigPatchAll(AppConfig cfg)
        {
            if (!_connected || cfg == null) return false;
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["immediate"] = true;
            d["entries"] = ConfigSyncManifest.BuildSyncPayload(cfg);
            return SendCommand("config_patch", d);
        }

        public bool SendConfigSyncHello(AppConfig cfg)
        {
            if (!_connected || cfg == null) return false;
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["entries"] = ConfigSyncManifest.BuildSyncPayload(cfg);
            return SendCommand("config_sync_hello", d);
        }

        public bool SendFindMyPhone(bool start = true)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["active"] = start;
            return SendCommand("find_my_phone", d);
        }

        public bool SendCallAction(string action, string routeMode = "Phone")
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["action"] = action ?? "answer";
            d["route"] = CallRoutingService.NormalizeMode(routeMode);
            return SendCommand("call_control", d);
        }

        public bool SendMediaControl(string action)
        {
            Dictionary<string, object> p = new Dictionary<string, object>();
            p["action"] = action ?? "play_pause";
            return SendCommand("media_control", p);
        }

        public bool SetPhoneVolume(int level)
        {
            Dictionary<string, object> p = new Dictionary<string, object>();
            p["level"] = Math.Max(0, level);
            return SendCommand("set_volume", p);
        }

        public void RequestRefreshWidgetsCatalog()
        {
            SendCommand("get_widgets", null);
        }

        public bool SendCommand(string type, Dictionary<string, object> extra)
        {
            if (!_connected) return false;
            try
            {
                Dictionary<string, object> msg = new Dictionary<string, object>();
                msg["type"] = type;
                if (extra != null)
                {
                    foreach (KeyValuePair<string, object> kv in extra) msg[kv.Key] = kv.Value;
                }
                JavaScriptSerializer ser = GetSerializer();
                string json = ser.Serialize(msg);
                // CRITICAL ORDERING FIX: Encrypt INSIDE _writeLock so monotonic sequence numbers
                // are strictly written in FIFO wire order (zero false replay drops under concurrency!)
                lock (_writeLock)
                {
                    if (_writer == null) return false;
                    string wireLine = json;
                    if (_secureChannel.IsEstablished && type != "sec_handshake" && type != "ping" && type != "pong")
                    {
                        Dictionary<string, object> env = new Dictionary<string, object>();
                        env["type"] = "enc_frame";
                        env["data"] = _secureChannel.EncryptFrame(json);
                        wireLine = ser.Serialize(env);
                    }
                    _writer.WriteLine(wireLine);
                    return true;
                }
            }
            catch { }
            return false;
        }

        public void ProcessIncomingJson(string jsonLine)
        {
            try
            {
                JavaScriptSerializer ser = GetSerializer();
                Dictionary<string, object> obj = ser.DeserializeObject(jsonLine) as Dictionary<string, object>;
                if (obj == null || !obj.ContainsKey("type")) return;
                string type = Convert.ToString(obj["type"]);

                if (type == "pong") return;
                if (type == "enc_frame")
                {
                    string encData = obj.ContainsKey("data") ? Convert.ToString(obj["data"]) : "";
                    string innerJson;
                    if (_secureChannel.TryDecryptFrame(encData, out innerJson) && !string.IsNullOrEmpty(innerJson))
                    {
                        ProcessIncomingJson(innerJson);
                    }
                    return;
                }
                if (type == "pc_list_dir")
                {
                    string reqPath = obj.ContainsKey("path") ? (Convert.ToString(obj["path"]) ?? "").Trim() : "";
                    ThreadPool.QueueUserWorkItem(delegate { HandlePcListDirectoryRequest(reqPath); });
                    return;
                }
                if (type == "lock_pc")
                {
                    AppLogger.Info("Security", "Remote Lock PC requested from Android Companion");
                    SyncFrame.Core.Native.Win32Native.LockWindowsPc();
                    if (LockPcRequested != null) { try { LockPcRequested(); } catch { } }
                    return;
                }
                if (type == "privacy_shield")
                {
                    bool on = obj.ContainsKey("active") && Convert.ToBoolean(obj["active"]);
                    if (PrivacyShieldRequested != null) { try { PrivacyShieldRequested(on); } catch { } }
                    return;
                }
                if (type == "scrcpy_drop_file")
                {
                    string fName = obj.ContainsKey("name") ? (Convert.ToString(obj["name"]) ?? "") : "";
                    if (!string.IsNullOrWhiteSpace(fName) && ScrcpyDropDetected != null)
                    {
                        try { ScrcpyDropDetected(fName); } catch { }
                    }
                    return;
                }
                if (type == "magic_input")
                {
                    Action<Dictionary<string, object>> mh = MagicInputReceived;
                    if (mh != null) { try { mh(obj); } catch { } }
                    return;
                }
                if (type == "thumbs_batch")
                {
                    Dictionary<string, object> map = obj.ContainsKey("items") ? (obj["items"] as Dictionary<string, object>) : null;
                    if (map != null && map.Count > 0)
                    {
                        Dictionary<string, byte[]> decoded = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
                        foreach (KeyValuePair<string, object> kv in map)
                        {
                            string b64 = Convert.ToString(kv.Value) ?? "";
                            if (b64.Length < 48) continue;
                            try
                            {
                                byte[] raw = Convert.FromBase64String(b64);
                                if (raw.Length >= 48)
                                {
                                    ThumbnailCacheService.StoreThumbnailBytes(kv.Key, raw);
                                    decoded[kv.Key] = raw;
                                }
                            }
                            catch { }
                        }
                        if (decoded.Count > 0 && ThumbnailBatchReceived != null)
                        {
                            try { ThumbnailBatchReceived(decoded); } catch { }
                        }
                    }
                    return;
                }
                if (type == "recent_photos")
                {
                    object[] arr = obj.ContainsKey("items") ? (obj["items"] as object[]) : null;
                    if (arr != null)
                    {
                        List<PhoneRecentPhotoItem> list = new List<PhoneRecentPhotoItem>();
                        for (int i = 0; i < arr.Length && list.Count < 36; i++)
                        {
                            Dictionary<string, object> it = arr[i] as Dictionary<string, object>;
                            if (it == null) continue;
                            string pth = it.ContainsKey("path") ? (Convert.ToString(it["path"]) ?? "") : "";
                            string nm = it.ContainsKey("name") ? (Convert.ToString(it["name"]) ?? "") : "";
                            long sz = 0;
                            if (it.ContainsKey("size")) { try { sz = Convert.ToInt64(it["size"]); } catch { } }
                            string b64 = it.ContainsKey("thumb") ? (Convert.ToString(it["thumb"]) ?? "") : "";
                            byte[] tb = null;
                            if (b64.Length >= 48)
                            {
                                try
                                {
                                    tb = Convert.FromBase64String(b64);
                                    if (!string.IsNullOrEmpty(pth)) ThumbnailCacheService.StoreThumbnailBytes(pth, tb);
                                }
                                catch { }
                            }
                            if (!string.IsNullOrEmpty(pth))
                            {
                                list.Add(new PhoneRecentPhotoItem { Path = pth, Name = string.IsNullOrEmpty(nm) ? Path.GetFileName(pth) : nm, SizeBytes = sz, ThumbBytes = tb });
                            }
                        }
                        if (RecentPhotosReceived != null) { try { RecentPhotosReceived(list); } catch { } }
                    }
                    return;
                }
                if (type == "config_sync_hello" || type == "config_patch")
                {
                    Dictionary<string, object> entries = obj.ContainsKey("entries") ? (obj["entries"] as Dictionary<string, object>) : null;
                    bool isImmediate = (type == "config_patch") || (obj.ContainsKey("immediate") && Convert.ToBoolean(obj["immediate"]));
                    if (entries != null)
                    {
                        if (ConfigSyncDetailedReceived != null) { try { ConfigSyncDetailedReceived(entries, isImmediate); } catch { } }
                        else if (ConfigSyncReceived != null) { try { ConfigSyncReceived(entries); } catch { } }
                    }
                    return;
                }
                if (type == "phone_clipboard")
                {
                    string ctxt = obj.ContainsKey("text") ? Convert.ToString(obj["text"]) : "";
                    string sensReason;
                    if (!string.IsNullOrEmpty(ctxt) && !SensitiveClipboardGuard.IsSensitiveText(ctxt, out sensReason))
                    {
                        GlobalClipboardSyncManager.RecordClipHistory(ctxt);
                        Action<string> ch = PhoneClipboardReceived;
                        if (ch != null) { try { ch(ctxt); } catch { } }
                        try
                        {
                            System.Windows.Application app = System.Windows.Application.Current;
                            if (app != null && app.Dispatcher != null && !app.Dispatcher.HasShutdownStarted)
                            {
                                app.Dispatcher.BeginInvoke(new Action(delegate { try { System.Windows.Clipboard.SetText(ctxt); } catch { } }));
                            }
                        }
                        catch { }
                    }
                    return;
                }

                if (type == "hello")
                {
                    if (obj.ContainsKey("version_code"))
                    {
                        try { _installedVersionCode = Convert.ToInt32(obj["version_code"]); } catch { }
                        if (_installedVersionCode > 0 && _installedVersionCode < ExpectedCompanionVersionCode && !string.IsNullOrEmpty(FindLocalApkPath()))
                        {
                            ThreadPool.QueueUserWorkItem(delegate
                            {
                                if (TryAutoUpdateCompanionIfOutdated()) StartBridgeAndWakeCompanion();
                            });
                        }
                    }
                    if (obj.ContainsKey("media_perm")) _hasMediaSessionAccess = Convert.ToBoolean(obj["media_perm"]);
                    if (obj.ContainsKey("overlay_perm")) _hasOverlayPermission = Convert.ToBoolean(obj["overlay_perm"]);
                    if (obj.ContainsKey("widget_perm")) _hasWidgetBindPermission = Convert.ToBoolean(obj["widget_perm"]);
                    if (obj.ContainsKey("gallery_perm")) _hasGalleryPermission = Convert.ToBoolean(obj["gallery_perm"]);
                    if (obj.ContainsKey("ecdh_pub"))
                    {
                        string peerPub = Convert.ToString(obj["ecdh_pub"]) ?? "";
                        if (!string.IsNullOrWhiteSpace(peerPub))
                        {
                            Dictionary<string, object> hs = new Dictionary<string, object>();
                            hs["proto_ver"] = 1;
                            hs["ecdh_pub"] = _secureChannel.LocalPublicKeyBase64;
                            string lanIp = GetLocalLanIpv4Address();
                            if (!string.IsNullOrEmpty(lanIp)) hs["pc_lan_ip"] = lanIp;
                            hs["udp_magic_port"] = UdpMagicPort;
                            SendCommand("sec_handshake", hs);
                            if (_secureChannel.EstablishWithPeerPublicKeyBase64(peerPub))
                            {
                                AppLogger.Info("Security", "Companion Bridge E2E Encrypted Channel ACTIVE (ECDH-P256/AES-256-HMAC, SAS=" + _secureChannel.SixDigitSas + ", peer=" + _secureChannel.PeerFingerprint + ")");
                                if (HandshakeCompleted != null) { try { HandshakeCompleted(); } catch { } }
                            }
                        }
                    }
                    if (!_hasOverlayPermission)
                    {
                        _widgetStatusHint = "Enable 'Display Over Other Apps' in SyncFrame Link on phone for live phone widgets.";
                        if (WidgetStatusChanged != null) { try { WidgetStatusChanged(_widgetStatusHint); } catch { } }
                    }
                    else
                    {
                        _widgetStatusHint = "";
                    }
                }
                else if (type == "telemetry_push")
                {
                    _lastTelemetryReceivedUtc = DateTime.UtcNow;
                    BatteryThermalSnapshot snap = new BatteryThermalSnapshot
                    {
                        BatteryLevel = obj.ContainsKey("level") ? Convert.ToInt32(obj["level"]) : 0,
                        TemperatureC = obj.ContainsKey("temp_c") ? Convert.ToDouble(obj["temp_c"]) : 0.0,
                        VoltageMv = obj.ContainsKey("voltage_mv") ? Convert.ToInt32(obj["voltage_mv"]) : 0,
                        ChargeSource = obj.ContainsKey("source") ? Convert.ToString(obj["source"]) : "Battery",
                        IsCharging = obj.ContainsKey("charging") && Convert.ToBoolean(obj["charging"])
                    };
                    if (TelemetryReceived != null) { try { TelemetryReceived(snap); } catch { } }
                }
                else if (type == "notifications_push")
                {
                    _lastNotifsPushUtc = DateTime.UtcNow;
                    List<PhoneNotificationItem> parsed = new List<PhoneNotificationItem>();
                    object[] arr = obj.ContainsKey("items") ? (obj["items"] as object[]) : null;
                    if (arr != null)
                    {
                        for (int i = 0; i < arr.Length && parsed.Count < 24; i++)
                        {
                            Dictionary<string, object> it = arr[i] as Dictionary<string, object>;
                            if (it == null) continue;
                            string pkg = it.ContainsKey("pkg") ? (Convert.ToString(it["pkg"]) ?? "") : "";
                            string app = it.ContainsKey("app") ? (Convert.ToString(it["app"]) ?? pkg) : pkg;
                            string title = it.ContainsKey("title") ? (Convert.ToString(it["title"]) ?? "") : "";
                            string text = it.ContainsKey("text") ? (Convert.ToString(it["text"]) ?? "") : "";
                            string key = it.ContainsKey("key") ? (Convert.ToString(it["key"]) ?? "") : "";
                            bool canReply = it.ContainsKey("can_reply") && Convert.ToBoolean(it["can_reply"]);
                            bool isLive = it.ContainsKey("is_live") && Convert.ToBoolean(it["is_live"]);
                            int prog = it.ContainsKey("prog") ? Convert.ToInt32(it["prog"]) : 0;
                            int pmax = it.ContainsKey("max") ? Convert.ToInt32(it["max"]) : 0;
                            if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(text)) continue;
                            if (NotificationService.IsIgnoredSelfPackage(pkg, title)) continue;
                            string otp = OtpDetector.FindOtp(title, text);
                            parsed.Add(new PhoneNotificationItem
                            {
                                PackageName = pkg,
                                AppName = app,
                                Title = title,
                                Text = text,
                                OtpCode = otp ?? "",
                                Signature = pkg + "|" + title + "|" + text,
                                NotificationKey = key,
                                CanReply = canReply,
                                IsLiveActivity = isLive,
                                ProgressCurrent = prog,
                                ProgressMax = pmax
                            });
                        }
                    }
                    if (NotificationsPushReceived != null) { try { NotificationsPushReceived(parsed); } catch { } }
                }
                else if (type == "share_to_pc")
                {
                    string kind = obj.ContainsKey("kind") ? (Convert.ToString(obj["kind"]) ?? "text") : "text";
                    if (kind == "url" || kind == "text")
                    {
                        string payload = obj.ContainsKey("text") ? (Convert.ToString(obj["text"]) ?? "") : "";
                        if (!string.IsNullOrWhiteSpace(payload))
                        {
                            SuperHubService.AddTextOrLink(payload, "Phone");
                            if (kind == "url" && (payload.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || payload.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                            {
                                try { Process.Start(new ProcessStartInfo(payload) { UseShellExecute = true }); } catch { }
                            }
                            if (ShareToPcReceived != null) { try { ShareToPcReceived(kind, payload); } catch { } }
                        }
                    }
                    else if (kind == "file")
                    {
                        string fname = obj.ContainsKey("name") ? (Convert.ToString(obj["name"]) ?? "shared_file.bin") : "shared_file.bin";
                        string b64 = obj.ContainsKey("data") ? (Convert.ToString(obj["data"]) ?? "") : "";
                        if (!string.IsNullOrWhiteSpace(b64))
                        {
                            try
                            {
                                byte[] bytes = Convert.FromBase64String(b64);
                                string safeName = Path.GetFileName(fname);
                                if (string.IsNullOrWhiteSpace(safeName)) safeName = "SyncFrame_Share.bin";
                                bool isDocScan = safeName.StartsWith("SyncFrame_Scan_", StringComparison.OrdinalIgnoreCase);
                                string saveDir = ResolveReceiveSaveDirectory(isDocScan, _baseDir);
                                string outPath = BuildUniqueFilePath(saveDir, safeName);
                                File.WriteAllBytes(outPath, bytes);
                                SuperHubService.AddFile(outPath, "Phone");
                                if (ShareToPcReceived != null) { try { ShareToPcReceived("file", outPath); } catch { } }
                            }
                            catch { }
                        }
                    }
                    else if (kind == "file_pull")
                    {
                        string fname = obj.ContainsKey("name") ? (Convert.ToString(obj["name"]) ?? "shared_file.bin") : "shared_file.bin";
                        string remotePath = obj.ContainsKey("remote_path") ? (Convert.ToString(obj["remote_path"]) ?? "") : "";
                        long expBytes = 0;
                        if (obj.ContainsKey("size")) { try { expBytes = Convert.ToInt64(obj["size"]); } catch { } }
                        if (!string.IsNullOrWhiteSpace(remotePath) && _adb != null && !string.IsNullOrWhiteSpace(_target))
                        {
                            ThreadPool.QueueUserWorkItem(delegate
                            {
                                try
                                {
                                    string safeName = Path.GetFileName(fname);
                                    if (string.IsNullOrWhiteSpace(safeName)) safeName = "SyncFrame_Share.bin";
                                    bool isDocScan = safeName.StartsWith("SyncFrame_Scan_", StringComparison.OrdinalIgnoreCase);
                                    string saveDir = ResolveReceiveSaveDirectory(isDocScan, _baseDir);
                                    string outPath = BuildUniqueFilePath(saveDir, safeName);
                                    AdbFileSyncService pullSvc = new AdbFileSyncService(_adb);
                                    string dlErr;
                                    if (pullSvc.DownloadFile(_target, remotePath, outPath, expBytes, null, null, out dlErr) && File.Exists(outPath))
                                    {
                                        // Clean temporary outbox file on phone once safely downloaded to PC!
                                        string esc = remotePath.Replace("'", "'\''");
                                        _adb.RunShellAsync(_target, "rm -f '" + esc + "' 2>/dev/null || true");
                                        SuperHubService.AddFile(outPath, "Phone");
                                        if (ShareToPcReceived != null) { try { ShareToPcReceived("file", outPath); } catch { } }
                                    }
                                }
                                catch { }
                            });
                        }
                    }
                }
                else if (type == "monet_palette")
                {
                    string hex = obj.ContainsKey("primary_hex") ? (Convert.ToString(obj["primary_hex"]) ?? "") : "";
                    if (!string.IsNullOrWhiteSpace(hex) && MonetAccentReceived != null)
                    {
                        try { MonetAccentReceived(hex); } catch { }
                    }
                }
                else if (type == "call_state")
                {
                    IncomingCallState cs = new IncomingCallState
                    {
                        State = obj.ContainsKey("state") ? (Convert.ToString(obj["state"]) ?? "IDLE") : "IDLE",
                        CallerName = obj.ContainsKey("caller") ? (Convert.ToString(obj["caller"]) ?? "") : "",
                        PhoneNumber = obj.ContainsKey("number") ? (Convert.ToString(obj["number"]) ?? "") : "",
                        BluetoothHfpActive = obj.ContainsKey("bt_hfp") && Convert.ToBoolean(obj["bt_hfp"])
                    };
                    if (CallStateReceived != null) { try { CallStateReceived(cs); } catch { } }
                }
                else if (type == "phone_volume_changed")
                {
                    int cur = obj.ContainsKey("level") ? Convert.ToInt32(obj["level"]) : 0;
                    int max = obj.ContainsKey("max") ? Convert.ToInt32(obj["max"]) : 15;
                    if (max > 0 && PhoneVolumeChanged != null) { try { PhoneVolumeChanged(cur, max); } catch { } }
                }
                else if (type == "widget_status")
                {
                    _widgetStatusHint = obj.ContainsKey("message") ? Convert.ToString(obj["message"]) : "";
                    if (WidgetStatusChanged != null) { try { WidgetStatusChanged(_widgetStatusHint); } catch { } }
                }
                else if (type == "client_disconnect")
                {
                    _userDisconnectedFromPhone = true;
                    string reason = obj.ContainsKey("reason") ? Convert.ToString(obj["reason"]) : "User disconnected on phone";
                    AppLogger.Info("Companion", "Safe disconnect requested by phone: " + reason);
                    if (DisconnectRequested != null) { try { DisconnectRequested(reason); } catch { } }
                }
                else if (type == "widget_bind_denied")
                {
                    int wid = obj.ContainsKey("widget_id") ? Convert.ToInt32(obj["widget_id"]) : 0;
                    string prov = obj.ContainsKey("provider") ? Convert.ToString(obj["provider"]) : "";
                    int w = obj.ContainsKey("width") ? Convert.ToInt32(obj["width"]) : 280;
                    int h = obj.ContainsKey("height") ? Convert.ToInt32(obj["height"]) : 160;
                    _hasWidgetBindPermission = false;
                    _widgetStatusHint = "Grant 'Desktop Phone Widgets' & 'Display Over Other Apps' inside SyncFrame Link on your phone.";
                    if (WidgetStatusChanged != null) { try { WidgetStatusChanged(_widgetStatusHint); } catch { } }
                    if (_adb != null && !string.IsNullOrWhiteSpace(_target) && wid > 0 && !string.IsNullOrEmpty(prov))
                    {
                        ThreadPool.QueueUserWorkItem(delegate
                        {
                            try
                            {
                                GrantCompanionPrivilegesSync();
                                Thread.Sleep(350);
                                RequestWidgetBind(wid, prov, w, h);
                            }
                            catch { }
                        });
                    }
                }
                else if (type == "apps_icons")
                {
                    object[] arr = obj.ContainsKey("apps") ? (obj["apps"] as object[]) : null;
                    if (arr == null) return;
                    List<CompanionAppIconEntry> list = new List<CompanionAppIconEntry>();
                    for (int i = 0; i < arr.Length; i++)
                    {
                        Dictionary<string, object> item = arr[i] as Dictionary<string, object>;
                        if (item == null) continue;
                        string pkg = item.ContainsKey("pkg") ? Convert.ToString(item["pkg"]) : "";
                        string lbl = item.ContainsKey("label") ? Convert.ToString(item["label"]) : pkg;
                        string b64 = item.ContainsKey("icon") ? Convert.ToString(item["icon"]) : "";
                        if (string.IsNullOrEmpty(pkg) || string.IsNullOrEmpty(b64)) continue;
                        try
                        {
                            byte[] png = Convert.FromBase64String(b64);
                            if (png.Length > 64) list.Add(new CompanionAppIconEntry { PackageName = pkg, Label = lbl, IconPngBytes = png });
                        }
                        catch { }
                    }
                    if (list.Count > 0 && AppIconsReceived != null) AppIconsReceived(list);
                }
                else if (type == "widgets_list")
                {
                    object[] arr = obj.ContainsKey("widgets") ? (obj["widgets"] as object[]) : null;
                    if (arr == null) return;
                    List<CompanionPhoneWidgetInfo> list = new List<CompanionPhoneWidgetInfo>();
                    for (int i = 0; i < arr.Length; i++)
                    {
                        Dictionary<string, object> item = arr[i] as Dictionary<string, object>;
                        if (item == null) continue;
                        CompanionPhoneWidgetInfo w = new CompanionPhoneWidgetInfo
                        {
                            Provider = item.ContainsKey("provider") ? Convert.ToString(item["provider"]) : "",
                            PackageName = item.ContainsKey("pkg") ? Convert.ToString(item["pkg"]) : "",
                            AppName = item.ContainsKey("app") ? Convert.ToString(item["app"]) : "",
                            Label = item.ContainsKey("label") ? Convert.ToString(item["label"]) : "Widget",
                            MinWidthDp = item.ContainsKey("minW") ? Convert.ToInt32(item["minW"]) : 220,
                            MinHeightDp = item.ContainsKey("minH") ? Convert.ToInt32(item["minH"]) : 120
                        };
                        string pb64 = item.ContainsKey("preview") ? Convert.ToString(item["preview"]) : "";
                        if (!string.IsNullOrEmpty(pb64)) { try { w.PreviewPngBytes = Convert.FromBase64String(pb64); } catch { } }
                        if (!string.IsNullOrEmpty(w.Provider)) list.Add(w);
                    }
                    bool append = obj.ContainsKey("append") && Convert.ToBoolean(obj["append"]);
                    List<CompanionPhoneWidgetInfo> snap;
                    lock (_writeLock)
                    {
                        if (!append) _availableWidgets.Clear();
                        for (int k = 0; k < list.Count; k++)
                        {
                            string provKey = list[k].Provider;
                            _availableWidgets.RemoveAll(delegate(CompanionPhoneWidgetInfo x) { return string.Equals(x.Provider, provKey, StringComparison.OrdinalIgnoreCase); });
                            _availableWidgets.Add(list[k]);
                        }
                        snap = new List<CompanionPhoneWidgetInfo>(_availableWidgets);
                    }
                    if (PhoneWidgetsCatalogReceived != null) PhoneWidgetsCatalogReceived(snap);
                }
                else if (type == "widget_frame")
                {
                    string b64 = obj.ContainsKey("png") ? Convert.ToString(obj["png"]) : "";
                    if (string.IsNullOrEmpty(b64)) return;
                    CompanionWidgetFrame f = new CompanionWidgetFrame
                    {
                        WidgetId = obj.ContainsKey("widget_id") ? Convert.ToInt32(obj["widget_id"]) : 0,
                        Provider = obj.ContainsKey("provider") ? Convert.ToString(obj["provider"]) : "",
                        WidthPx = obj.ContainsKey("width") ? Convert.ToInt32(obj["width"]) : 280,
                        HeightPx = obj.ContainsKey("height") ? Convert.ToInt32(obj["height"]) : 160,
                        ImagePngBytes = Convert.FromBase64String(b64)
                    };
                    if (WidgetFrameReceived != null) WidgetFrameReceived(f);
                }
                else if (type == "media_state")
                {
                    CompanionMediaState ms = new CompanionMediaState
                    {
                        Active = obj.ContainsKey("active") && Convert.ToBoolean(obj["active"]),
                        IsPlaying = obj.ContainsKey("playing") && Convert.ToBoolean(obj["playing"]),
                        Title = obj.ContainsKey("title") ? Convert.ToString(obj["title"]) : "",
                        Artist = obj.ContainsKey("artist") ? Convert.ToString(obj["artist"]) : "",
                        PackageName = obj.ContainsKey("pkg") ? Convert.ToString(obj["pkg"]) : "",
                        PositionMs = obj.ContainsKey("pos_ms") ? Convert.ToInt64(obj["pos_ms"]) : 0L,
                        DurationMs = obj.ContainsKey("dur_ms") ? Convert.ToInt64(obj["dur_ms"]) : 0L,
                        CanSeek = !obj.ContainsKey("can_seek") || Convert.ToBoolean(obj["can_seek"])
                    };
                    string artB64 = obj.ContainsKey("art") ? Convert.ToString(obj["art"]) : "";
                    if (!string.IsNullOrEmpty(artB64))
                    {
                        try
                        {
                            byte[] raw = Convert.FromBase64String(artB64);
                            if (raw.Length > 128) { ms.ArtBytes = raw; ms.HasNewArt = true; }
                        }
                        catch { }
                    }
                    _hasMediaSessionAccess = true;
                    _lastMediaReceivedUtc = DateTime.UtcNow;
                    lock (_writeLock)
                    {
                        // Preserve already-received album cover bytes across progress ticks for the same track (0ms instant Audio Studio cover!)
                        if ((ms.ArtBytes == null || ms.ArtBytes.Length <= 128) &&
                            _lastMediaState != null &&
                            _lastMediaState.ArtBytes != null && _lastMediaState.ArtBytes.Length > 128 &&
                            string.Equals(_lastMediaState.Title, ms.Title, StringComparison.OrdinalIgnoreCase))
                        {
                            ms.ArtBytes = _lastMediaState.ArtBytes;
                        }
                        _lastMediaState = ms;
                    }
                    if (MediaStateReceived != null) MediaStateReceived(ms);
                }
            }
            catch { }
        }

        private void StartUdpMagicListener()
        {
            if (_udpMagic != null) return;
            try
            {
                _udpMagic = new UdpClient(UdpMagicPort);
                _udpMagic.Client.ReceiveBufferSize = 262144;
                _udpMagicThread = new Thread(UdpMagicLoop) { IsBackground = true, Name = "SyncFrame-UDP-Magic" };
                _udpMagicThread.Start();
                AppLogger.Info("MagicUDP", "Low-latency UDP Magic Mouse listener active on port " + UdpMagicPort);
            }
            catch { _udpMagic = null; }
        }

        private void UdpMagicLoop()
        {
            IPEndPoint anyEp = new IPEndPoint(IPAddress.Any, 0);
            while (_running && _udpMagic != null)
            {
                try
                {
                    byte[] data = _udpMagic.Receive(ref anyEp);
                    if (data == null || data.Length < 4) continue;
                    string json = Encoding.UTF8.GetString(data);
                    JavaScriptSerializer ser = GetSerializer();
                    Dictionary<string, object> obj = ser.DeserializeObject(json) as Dictionary<string, object>;
                    if (obj == null) continue;
                    if (obj.ContainsKey("seq"))
                    {
                        long seq = Convert.ToInt64(obj["seq"]);
                        if (seq <= _lastUdpMagicSeq && (_lastUdpMagicSeq - seq) < 5000) continue;
                        _lastUdpMagicSeq = seq;
                    }
                    Action<Dictionary<string, object>> mh = MagicInputReceived;
                    if (mh != null) { try { mh(obj); } catch { } }
                }
                catch
                {
                    if (!_running) break;
                    Thread.Sleep(50);
                }
            }
        }

        public void PushDexWallpaperToPhone(string wallpaperKeyOrPath)
        {
            if (!_connected || string.IsNullOrWhiteSpace(wallpaperKeyOrPath)) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string wp = wallpaperKeyOrPath.Trim();
                    Dictionary<string, object> payload = new Dictionary<string, object>();
                    if (File.Exists(wp))
                    {
                        byte[] jpgBytes = CompressCustomWallpaperJpeg(wp, 900);
                        if (jpgBytes == null || jpgBytes.Length < 64) return;
                        payload["mode"] = "custom";
                        payload["key"] = Path.GetFileName(wp);
                        payload["img"] = Convert.ToBase64String(jpgBytes);
                    }
                    else
                    {
                        payload["mode"] = "preset";
                        payload["key"] = wp;
                    }
                    SendCommand("dex_wallpaper_sync", payload);
                }
                catch (Exception ex) { AppLogger.Warn("WallpaperSync", ex.Message); }
            });
        }

        private static byte[] CompressCustomWallpaperJpeg(string path, int maxDim)
        {
            try
            {
                using (System.Drawing.Image src = System.Drawing.Image.FromFile(path))
                {
                    int w = src.Width;
                    int h = src.Height;
                    double scale = Math.Min(1.0, (double)maxDim / Math.Max(1, Math.Max(w, h)));
                    int nw = Math.Max(120, (int)Math.Round(w * scale));
                    int nh = Math.Max(120, (int)Math.Round(h * scale));
                    using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(nw, nh))
                    {
                        using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bmp))
                        {
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            g.DrawImage(src, 0, 0, nw, nh);
                        }
                        using (MemoryStream ms = new MemoryStream())
                        {
                            System.Drawing.Imaging.ImageCodecInfo jpgCodec = null;
                            foreach (System.Drawing.Imaging.ImageCodecInfo ci in System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders())
                            {
                                if (ci.FormatID == System.Drawing.Imaging.ImageFormat.Jpeg.Guid) { jpgCodec = ci; break; }
                            }
                            if (jpgCodec != null)
                            {
                                using (System.Drawing.Imaging.EncoderParameters ep = new System.Drawing.Imaging.EncoderParameters(1))
                                {
                                    ep.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 82L);
                                    bmp.Save(ms, jpgCodec, ep);
                                }
                            }
                            else bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Jpeg);
                            return ms.ToArray();
                        }
                    }
                }
            }
            catch { return null; }
        }

        private void HandlePcListDirectoryRequest(string reqPath)
        {
            try
            {
                List<Dictionary<string, object>> items = new List<Dictionary<string, object>>();
                string resolvedPath = reqPath ?? "";
                string parentPath = "";

                if (string.IsNullOrWhiteSpace(resolvedPath))
                {
                    string[,] quick = new string[,]
                    {
                        { "Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) },
                        { "Downloads", SyncFrame.Core.Native.Win32Native.GetDownloadsPath() },
                        { "SyncFrameData", UserDataPaths.GetActiveDataRoot() }
                    };
                    for (int i = 0; i < 3; i++)
                    {
                        if (!string.IsNullOrWhiteSpace(quick[i, 1]) && Directory.Exists(quick[i, 1]))
                            items.Add(new Dictionary<string, object> { { "name", quick[i, 0] }, { "path", quick[i, 1] }, { "is_dir", true }, { "size", 0L } });
                    }
                    foreach (DriveInfo di in DriveInfo.GetDrives())
                    {
                        if (!di.IsReady) continue;
                        string lbl = string.IsNullOrWhiteSpace(di.VolumeLabel) ? di.Name : (di.Name + " (" + di.VolumeLabel + ")");
                        items.Add(new Dictionary<string, object> { { "name", lbl }, { "path", di.RootDirectory.FullName }, { "is_dir", true }, { "size", di.AvailableFreeSpace } });
                    }
                }
                else if (Directory.Exists(resolvedPath))
                {
                    DirectoryInfo cur = new DirectoryInfo(resolvedPath);
                    parentPath = (cur.Parent != null) ? cur.Parent.FullName : "";
                    DirectoryInfo[] dirs = new DirectoryInfo[0];
                    FileInfo[] files = new FileInfo[0];
                    try { dirs = cur.GetDirectories(); } catch { }
                    try { files = cur.GetFiles(); } catch { }
                    Array.Sort(dirs, delegate(DirectoryInfo a, DirectoryInfo b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
                    Array.Sort(files, delegate(FileInfo a, FileInfo b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });

                    int count = 0;
                    for (int i = 0; i < dirs.Length && count < 180; i++)
                    {
                        if ((dirs[i].Attributes & FileAttributes.Hidden) != 0 || (dirs[i].Attributes & FileAttributes.System) != 0) continue;
                        items.Add(new Dictionary<string, object> { { "name", dirs[i].Name }, { "path", dirs[i].FullName }, { "is_dir", true }, { "size", 0L } });
                        count++;
                    }
                    for (int i = 0; i < files.Length && count < 260; i++)
                    {
                        if ((files[i].Attributes & FileAttributes.Hidden) != 0 || (files[i].Attributes & FileAttributes.System) != 0) continue;
                        items.Add(new Dictionary<string, object> { { "name", files[i].Name }, { "path", files[i].FullName }, { "is_dir", false }, { "size", files[i].Length } });
                        count++;
                    }
                }

                Dictionary<string, object> resp = new Dictionary<string, object>();
                resp["path"] = resolvedPath;
                resp["parent"] = parentPath;
                resp["items"] = items;
                SendCommand("pc_dir_list", resp);
            }
            catch (Exception ex) { AppLogger.Warn("PcExplorer", ex.Message); }
        }

        private static string BuildTargetArgs(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return "";
            return "-s " + target;
        }

        /// <summary>
        /// Cleanly signals the Android companion via TCP + BroadcastReceiver + ADB reverse removal
        /// so the phone foreground service stops immediately (0% battery when PC disconnects!).
        /// </summary>
        public void NotifyPcDisconnectingAndStopPhoneService()
        {
            try
            {
                if (_connected)
                {
                    SendCommand("pc_disconnect", null);
                    Thread.Sleep(110);
                }
            }
            catch { }
            try
            {
                if (_adb != null && !string.IsNullOrWhiteSpace(_target))
                {
                    if (_installed)
                    {
                        _adb.Shell(_target, "am broadcast -a com.syncframe.link.ACTION_PC_STOP -n " + CompanionPackage + "/.BridgeControlReceiver 2>/dev/null; am stopservice -n " + CompanionPackage + "/.SyncFrameLinkService 2>/dev/null || true", 1500);
                    }
                    _adb.RunProcess(BuildTargetArgs(_target) + " reverse --remove tcp:" + BridgePort, 1500, false);
                    _adb.RunProcess(BuildTargetArgs(_target) + " reverse --remove tcp:27190", 1200, false);
                }
            }
            catch { }
        }

        public void Dispose()
        {
            if (_powerHooked)
            {
                _powerHooked = false;
                try { SystemEvents.PowerModeChanged -= OnSystemPowerModeChanged; } catch { }
            }
            NotifyPcDisconnectingAndStopPhoneService();
            _running = false;
            _connected = false;
            if (Current == this) Current = null;
            lock (_writeLock)
            {
                if (_client != null) { try { _client.Close(); } catch { } _client = null; }
                _writer = null;
                try { _secureChannel.Dispose(); } catch { }
            }
            lock (_listenLock)
            {
                if (_listener != null) { try { _listener.Stop(); } catch { } _listener = null; }
                if (_stp2Server != null) { try { _stp2Server.Dispose(); } catch { } _stp2Server = null; }
                if (_udpMagic != null) { try { _udpMagic.Close(); } catch { } _udpMagic = null; }
            }
        }
    }
}
