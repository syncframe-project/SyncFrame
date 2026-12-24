using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Logging;
using SyncFrame.Core.Models;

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
        public const string CompanionPackage = "com.syncframe.link";
        public const string NotificationListenerComponent = "com.syncframe.link/com.syncframe.link.SyncFrameNotificationListener";

        public static CompanionBridgeService Current { get; private set; }

        private readonly AdbRunner _adb;
        private readonly string _target;
        private readonly string _baseDir;
        private readonly object _writeLock = new object();
        private readonly object _listenLock = new object();

        private TcpListener _listener;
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
        private volatile bool _userDisconnectedFromPhone = false;
        private volatile bool _hasMediaSessionAccess = false;
        private volatile bool _hasOverlayPermission = false;
        private volatile bool _hasWidgetBindPermission = false;
        private volatile string _widgetStatusHint = "";
        private DateTime _lastMediaReceivedUtc = DateTime.MinValue;

        private List<CompanionPhoneWidgetInfo> _availableWidgets = new List<CompanionPhoneWidgetInfo>();
        private CompanionMediaState _lastMediaState;

        public bool IsConnected { get { return _connected; } }
        public bool IsCompanionInstalled { get { return _installed; } }
        public bool WasDisconnectedByPhone { get { return _userDisconnectedFromPhone; } }
        public bool HasMediaSessionAccess { get { return _hasMediaSessionAccess; } }
        public bool HasOverlayPermission { get { return _hasOverlayPermission; } }
        public bool HasWidgetBindPermission { get { return _hasWidgetBindPermission; } }
        public string WidgetStatusHint { get { return _widgetStatusHint; } }
        public DateTime LastMediaReceivedUtc { get { return _lastMediaReceivedUtc; } }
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

        public CompanionBridgeService(AdbRunner adb, string target, string baseDir, bool setAsCurrent = true)
        {
            _adb = adb;
            _target = target;
            _baseDir = baseDir ?? ".";
            if (setAsCurrent) Current = this;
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
            AdbResult ir = _adb.RunProcess(BuildTargetArgs(_target) + " install -r -g \"" + apk + "\"", 25000);
            if (!ir.Success)
            {
                statusMsg = "APK install failed: " + ir.Output;
                return false;
            }
            _installed = true;
            _installedChecked = true;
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
                    if (CheckCompanionInstalled(true))
                    {
                        GrantCompanionPrivilegesSync();
                        // CRITICAL: Always pass explicit ACTION_CONNECT so phone clears any prior user-disconnect flag!
                        _adb.Shell(_target,
                            "am start-foreground-service -a com.syncframe.link.ACTION_CONNECT -n " + CompanionPackage + "/.SyncFrameLinkService 2>/dev/null || " +
                            "am startservice -a com.syncframe.link.ACTION_CONNECT -n " + CompanionPackage + "/.SyncFrameLinkService 2>/dev/null || true",
                            2200);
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
                    _listener = new TcpListener(IPAddress.Loopback, BridgePort);
                    try { _listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true); } catch { }
                    _listener.Start();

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
                JavaScriptSerializer ser = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
                string json = ser.Serialize(msg);
                lock (_writeLock)
                {
                    if (_writer != null) { _writer.WriteLine(json); return true; }
                }
            }
            catch { }
            return false;
        }

        public void ProcessIncomingJson(string jsonLine)
        {
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
                Dictionary<string, object> obj = ser.DeserializeObject(jsonLine) as Dictionary<string, object>;
                if (obj == null || !obj.ContainsKey("type")) return;
                string type = Convert.ToString(obj["type"]);

                if (type == "pong") return;

                if (type == "hello")
                {
                    if (obj.ContainsKey("media_perm")) _hasMediaSessionAccess = Convert.ToBoolean(obj["media_perm"]);
                    if (obj.ContainsKey("overlay_perm")) _hasOverlayPermission = Convert.ToBoolean(obj["overlay_perm"]);
                    if (obj.ContainsKey("widget_perm")) _hasWidgetBindPermission = Convert.ToBoolean(obj["widget_perm"]);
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
                    lock (_writeLock) { _lastMediaState = ms; }
                    if (MediaStateReceived != null) MediaStateReceived(ms);
                }
            }
            catch { }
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
                }
            }
            catch { }
        }

        public void Dispose()
        {
            NotifyPcDisconnectingAndStopPhoneService();
            _running = false;
            _connected = false;
            if (Current == this) Current = null;
            lock (_writeLock)
            {
                if (_client != null) { try { _client.Close(); } catch { } _client = null; }
                _writer = null;
            }
            lock (_listenLock)
            {
                if (_listener != null) { try { _listener.Stop(); } catch { } _listener = null; }
            }
        }
    }
}
