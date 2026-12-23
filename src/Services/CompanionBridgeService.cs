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

    /// <summary>
    /// Phase 4 Optional Android Companion Bridge (`SyncFrame Link` — `com.syncframe.link`).
    /// Runs a lightweight local TCP JSON-lines server on 127.0.0.1:27189 tunneled via `adb reverse`.
    /// Delivers:
    /// 1) 100% Exact native Android PackageManager app icons (adaptive/vector/mipmap -> 96x96 PNG)
    /// 2) Real Android Phone Widgets (`AppWidgetHost` live PNG snapshots + touch-coordinate forwarding)
    /// 3) Zero forced install — strictly opt-in if user places/installs `SyncFrameLink.apk`!
    /// </summary>
    public sealed class CompanionBridgeService : IDisposable
    {
        public const int BridgePort = 27189;
        public const string CompanionPackage = "com.syncframe.link";

        private readonly AdbRunner _adb;
        private readonly string _target;
        private readonly string _baseDir;
        private readonly object _writeLock = new object();

        private TcpListener _listener;
        private TcpClient _client;
        private StreamWriter _writer;
        private Thread _acceptThread;
        private volatile bool _running = true;
        private volatile bool _connected = false;
        private volatile bool _installed = false;

        private List<CompanionPhoneWidgetInfo> _availableWidgets = new List<CompanionPhoneWidgetInfo>();

        public bool IsConnected { get { return _connected; } }
        public bool IsCompanionInstalled { get { return _installed; } }
        public List<CompanionPhoneWidgetInfo> AvailablePhoneWidgets
        {
            get { lock (_writeLock) { return new List<CompanionPhoneWidgetInfo>(_availableWidgets); } }
        }

        public event Action<bool> ConnectionChanged;
        public event Action<List<CompanionAppIconEntry>> AppIconsReceived;
        public event Action<List<CompanionPhoneWidgetInfo>> PhoneWidgetsCatalogReceived;
        public event Action<CompanionWidgetFrame> WidgetFrameReceived;

        public CompanionBridgeService(AdbRunner adb, string target, string baseDir)
        {
            _adb = adb;
            _target = target;
            _baseDir = baseDir ?? ".";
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

        public bool CheckCompanionInstalled()
        {
            if (_adb == null || string.IsNullOrWhiteSpace(_target)) return false;
            AdbResult r = _adb.Shell(_target, "pm path " + CompanionPackage + " 2>/dev/null", 1800);
            _installed = (r.Success && !string.IsNullOrWhiteSpace(r.Output) && r.Output.Contains("package:"));
            return _installed;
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
            // Grant AppWidget host bind permission automatically via ADB shell!
            _adb.Shell(_target, "appwidget grantbind --package " + CompanionPackage + " --user 0 2>/dev/null || true", 2000);
            StartBridgeAndWakeCompanion();
            statusMsg = "SyncFrame Link installed & connecting!";
            return true;
        }

        public void StartBridgeAndWakeCompanion()
        {
            if (!_running || _adb == null || string.IsNullOrWhiteSpace(_target)) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    EnsureServerListening();
                    _adb.RunProcess(BuildTargetArgs(_target) + " reverse tcp:" + BridgePort + " tcp:" + BridgePort, 2500, false);
                    if (CheckCompanionInstalled())
                    {
                        _adb.Shell(_target, "appwidget grantbind --package " + CompanionPackage + " --user 0 2>/dev/null || true", 1500);
                        _adb.Shell(_target, "am start-foreground-service -n " + CompanionPackage + "/.SyncFrameLinkService 2>/dev/null || am startservice -n " + CompanionPackage + "/.SyncFrameLinkService 2>/dev/null || true", 2000);
                    }
                }
                catch (Exception ex)
                {
                    AppLogger.Warn("Companion", "Bridge start warning: " + ex.Message);
                }
            });
        }

        private void EnsureServerListening()
        {
            if (_listener != null) return;
            try
            {
                _listener = new TcpListener(IPAddress.Loopback, BridgePort);
                _listener.Start();
                _acceptThread = new Thread(new ThreadStart(AcceptLoop));
                _acceptThread.IsBackground = true;
                _acceptThread.Start();
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Companion", "TCP listener error: " + ex.Message);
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
                    HandleClient(cli);
                }
                catch { if (!_running) break; Thread.Sleep(300); }
            }
        }

        private void HandleClient(TcpClient cli)
        {
            lock (_writeLock)
            {
                if (_client != null) { try { _client.Close(); } catch { } }
                _client = cli;
                _writer = new StreamWriter(cli.GetStream(), new UTF8Encoding(false)) { AutoFlush = true };
            }
            _connected = true;
            if (ConnectionChanged != null) { try { ConnectionChanged(true); } catch { } }
            AppLogger.Info("Companion", "SyncFrame Link Android Companion CONNECTED (port " + BridgePort + ")");

            // Immediately request exact native App Icons & Real Phone Widgets catalog!
            SendCommand("get_apps_icons", null);
            SendCommand("get_widgets", null);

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
                _connected = false;
                lock (_writeLock)
                {
                    _writer = null;
                    if (_client == cli) _client = null;
                }
                try { cli.Close(); } catch { }
                if (ConnectionChanged != null) { try { ConnectionChanged(false); } catch { } }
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

                if (type == "apps_icons")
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
                            Label = item.ContainsKey("label") ? Convert.ToString(item["label"]) : "Widget",
                            MinWidthDp = item.ContainsKey("minW") ? Convert.ToInt32(item["minW"]) : 220,
                            MinHeightDp = item.ContainsKey("minH") ? Convert.ToInt32(item["minH"]) : 120
                        };
                        string pb64 = item.ContainsKey("preview") ? Convert.ToString(item["preview"]) : "";
                        if (!string.IsNullOrEmpty(pb64)) { try { w.PreviewPngBytes = Convert.FromBase64String(pb64); } catch { } }
                        if (!string.IsNullOrEmpty(w.Provider)) list.Add(w);
                    }
                    lock (_writeLock) { _availableWidgets = list; }
                    if (PhoneWidgetsCatalogReceived != null) PhoneWidgetsCatalogReceived(list);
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
            }
            catch { }
        }

        private static string BuildTargetArgs(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return "";
            return "-s " + target;
        }

        public void Dispose()
        {
            _running = false;
            _connected = false;
            lock (_writeLock)
            {
                if (_client != null) { try { _client.Close(); } catch { } _client = null; }
                _writer = null;
            }
            if (_listener != null) { try { _listener.Stop(); } catch { } _listener = null; }
        }
    }
}
