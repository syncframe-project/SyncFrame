using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Logging;
using SyncFrame.Core.Models;
using SyncFrame.Core.Native;
using SyncFrame.Core.Security;

namespace SyncFrame.Services
{
    /// <summary>
    /// Low-level fallback Android clipboard shell helper + wire protocol serializer for scrcpy-server control socket.
    /// </summary>
    public class ClipboardSyncService
    {
        private readonly AdbRunner _adb;

        public const byte TYPE_GET_CLIPBOARD = 8;
        public const byte TYPE_SET_CLIPBOARD = 9;
        public const byte DEVICE_MSG_CLIPBOARD = 0;
        public const byte DEVICE_MSG_ACK_CLIPBOARD = 1;
        public const byte DEVICE_MSG_UHID_OUTPUT = 2;

        public ClipboardSyncService(AdbRunner adb)
        {
            _adb = adb;
        }

        /// <summary>
        /// Builds a standard scrcpy v2/v3/v4/v5 TYPE_SET_CLIPBOARD (0x09) packet:
        /// [1B type=9][8B BE sequence][1B paste][4B BE utf8Len][UTF-8 text bytes]
        /// </summary>
        public static byte[] BuildSetClipboardPacket(string text, bool paste, long sequence = 0)
        {
            byte[] utf8 = Encoding.UTF8.GetBytes(text ?? "");
            if (utf8.Length > 262144)
            {
                byte[] trunc = new byte[262144];
                Buffer.BlockCopy(utf8, 0, trunc, 0, trunc.Length);
                utf8 = trunc;
            }
            byte[] pkt = new byte[1 + 8 + 1 + 4 + utf8.Length];
            pkt[0] = TYPE_SET_CLIPBOARD;
            WriteBE64(pkt, 1, sequence);
            pkt[9] = paste ? (byte)1 : (byte)0;
            WriteBE32(pkt, 10, utf8.Length);
            if (utf8.Length > 0) Buffer.BlockCopy(utf8, 0, pkt, 14, utf8.Length);
            return pkt;
        }

        /// <summary>
        /// Builds a standard scrcpy TYPE_GET_CLIPBOARD (0x08) packet: [1B type=8][1B copyKey=0 (NONE)]
        /// </summary>
        public static byte[] BuildGetClipboardPacket()
        {
            return new byte[] { TYPE_GET_CLIPBOARD, 0x00 };
        }

        private static void WriteBE32(byte[] buf, int off, int val)
        {
            buf[off] = (byte)((val >> 24) & 0xFF);
            buf[off + 1] = (byte)((val >> 16) & 0xFF);
            buf[off + 2] = (byte)((val >> 8) & 0xFF);
            buf[off + 3] = (byte)(val & 0xFF);
        }

        private static void WriteBE64(byte[] buf, int off, long val)
        {
            for (int i = 0; i < 8; i++) buf[off + i] = (byte)((val >> ((7 - i) * 8)) & 0xFF);
        }

        public static int ReadBE32(byte[] buf, int off)
        {
            return (buf[off] << 24) | (buf[off + 1] << 16) | (buf[off + 2] << 8) | buf[off + 3];
        }

        public string ReadPhoneClipboard(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return "";
            AdbResult r = _adb.Shell(target, "cmd clipboard get-text 2>/dev/null", 1500);
            if (r.Success && !string.IsNullOrEmpty(r.Output))
            {
                string txt = CleanCmdClipboardOutput(r.Output);
                if (!string.IsNullOrEmpty(txt)) return txt;
            }
            AdbResult d = _adb.Shell(target, "dumpsys clipboard 2>/dev/null | head -n 45", 1800);
            if (d.Success && !string.IsNullOrEmpty(d.Output)) return ParseDumpsysClipboard(d.Output);
            return "";
        }

        public static string CleanCmdClipboardOutput(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.TrimEnd('\r', '\n');
            if (string.IsNullOrWhiteSpace(s)) return "";
            if (s.IndexOf("Unknown command", StringComparison.OrdinalIgnoreCase) >= 0 ||
                s.IndexOf("Can't find service", StringComparison.OrdinalIgnoreCase) >= 0 ||
                s.IndexOf("SecurityException", StringComparison.OrdinalIgnoreCase) >= 0 ||
                s.IndexOf("Usage:", StringComparison.OrdinalIgnoreCase) >= 0 ||
                string.Equals(s.Trim(), "null", StringComparison.OrdinalIgnoreCase))
            {
                return "";
            }
            return s;
        }

        public static string ParseDumpsysClipboard(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            Match m1 = Regex.Match(raw, @"\{T:([^\r\n\}]+)\}");
            if (m1.Success)
            {
                string v = m1.Groups[1].Value.Trim();
                if (!string.IsNullOrEmpty(v) && !v.Equals("null", StringComparison.OrdinalIgnoreCase)) return v;
            }
            Match m2 = Regex.Match(raw, @"mText=([^\r\n]+)");
            if (m2.Success)
            {
                string v = m2.Groups[1].Value.Trim();
                if (!string.IsNullOrEmpty(v) && !v.Equals("null", StringComparison.OrdinalIgnoreCase)) return v;
            }
            return "";
        }

        public bool WritePhoneClipboard(string target, string text)
        {
            if (string.IsNullOrWhiteSpace(target) || string.IsNullOrEmpty(text)) return false;
            if (text.Length > 32000) text = text.Substring(0, 32000);
            string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
            string cmd = "T=$(printf '%s' '" + b64 + "' | base64 -d 2>/dev/null); cmd clipboard set-text \"$T\" 2>/dev/null || true";
            AdbResult r = _adb.Shell(target, cmd, 2000);
            return r.Success;
        }
    }

    /// <summary>
    /// Zero-APK, Zero-Polling, Zero-Battery Event-Driven Two-Way Clipboard Manager across ALL SyncFrame modes!
    /// - Runs `scrcpy-server` in pure control-only mode (`video=false audio=false control=true clipboard_autosync=true`)
    ///   so Android's native `IClipboard` Binder pushes changes in <10ms with 0% GPU/video/audio battery drain!
    /// - Listens to Windows Clipboard via native Win32 `AddClipboardFormatListener` (`WM_CLIPBOARDUPDATE`) — 0% CPU idle!
    /// </summary>
    public sealed class GlobalClipboardSyncManager : IDisposable
    {
        public static GlobalClipboardSyncManager Current { get; private set; }

        private readonly AdbRunner _adb;
        private readonly AdbFileSyncService _fileSvc;
        private readonly ClipboardSyncService _fallbackSvc;
        private readonly AppConfig _cfg;
        private readonly string _target;
        private readonly string _scrcpyVersion;
        private readonly Dispatcher _dispatcher;

        private readonly object _writeLock = new object();
        private TcpClient _shellTcp;
        private TcpClient _ctrlTcp;
        private NetworkStream _ctrlStream;
        private Thread _bootThread;
        private Thread _readThread;
        private HwndSource _hwndSource;
        private volatile bool _running = true;
        private volatile bool _tunnelConnected = false;
        private long _seqCounter = 1;
        private string _lastSyncedText = "";
        private volatile string _pendingTextToPush = "";
        private string _latestPhoneText = "";
        private DateTime _ignoreWinEventUntil = DateTime.MinValue;
        private static readonly object _histLock = new object();
        private static readonly System.Collections.Generic.List<string> _recentClips = new System.Collections.Generic.List<string>();

        public static System.Collections.Generic.List<string> GetRecentHistory()
        {
            lock (_histLock) { return new System.Collections.Generic.List<string>(_recentClips); }
        }

        public static void RecordClipHistory(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            string clean = text.Trim();
            if (clean.Length > 260) clean = clean.Substring(0, 260);
            lock (_histLock)
            {
                _recentClips.RemoveAll(delegate(string s) { return string.Equals(s, clean, StringComparison.Ordinal); });
                _recentClips.Insert(0, clean);
                while (_recentClips.Count > 5) _recentClips.RemoveAt(_recentClips.Count - 1);
            }
        }

        public bool IsTunnelConnected { get { return _tunnelConnected; } }
        public string LatestPhoneText { get { return _latestPhoneText; } }
        public event Action<string, string> OnClipboardEvent; // (direction: "PhoneToPc"|"PcToPhone", text)

        public GlobalClipboardSyncManager(AdbRunner adb, AppConfig cfg, string target, string scrcpyVersion, Dispatcher dispatcher)
        {
            _adb = adb;
            _fileSvc = new AdbFileSyncService(adb);
            _fallbackSvc = new ClipboardSyncService(adb);
            _cfg = cfg;
            _target = target;
            _scrcpyVersion = string.IsNullOrWhiteSpace(scrcpyVersion) ? "3.1" : scrcpyVersion.Trim();
            _dispatcher = dispatcher;
            Current = this;

            // 1. Register native Win32 WM_CLIPBOARDUPDATE listener on UI thread (0% polling!)
            if (_dispatcher != null && !_dispatcher.HasShutdownStarted)
            {
                _dispatcher.BeginInvoke(new Action(InitWin32ClipboardListener));
            }

            // 2. Start headless control-only scrcpy-server clipboard tunnel in background
            _bootThread = new Thread(new ThreadStart(StartTunnelLoop));
            _bootThread.IsBackground = true;
            _bootThread.Start();
        }

        private void InitWin32ClipboardListener()
        {
            if (!_running) return;
            try
            {
                try
                {
                    if (Clipboard.ContainsText()) _lastSyncedText = Clipboard.GetText() ?? "";
                }
                catch { }

                HwndSourceParameters p = new HwndSourceParameters("SyncFrameClipListener");
                p.Width = 0;
                p.Height = 0;
                p.ParentWindow = new IntPtr(-3); // HWND_MESSAGE (invisible message-only window)
                _hwndSource = new HwndSource(p);
                _hwndSource.AddHook(WndProc);
                Win32Native.AddClipboardFormatListener(_hwndSource.Handle);
            }
            catch { }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Win32Native.WM_CLIPBOARDUPDATE && _running && _cfg != null && _cfg.AutoClipSync)
            {
                if (DateTime.UtcNow < _ignoreWinEventUntil) return IntPtr.Zero;
                try
                {
                    if (_cfg.SensitiveClipboardFilter && SensitiveClipboardGuard.IsWindowsClipboardMarkedPrivate())
                    {
                        AppLogger.Info("Clipboard", "Blocked syncing private/password-manager Windows clipboard entry");
                        return IntPtr.Zero;
                    }
                    if (!Clipboard.ContainsText()) return IntPtr.Zero;
                    string txt = Clipboard.GetText();
                    if (string.IsNullOrEmpty(txt) || string.Equals(txt, _lastSyncedText, StringComparison.Ordinal)) return IntPtr.Zero;
                    if (_cfg.SensitiveClipboardFilter)
                    {
                        string blockReason;
                        if (SensitiveClipboardGuard.IsSensitiveText(txt, out blockReason))
                        {
                            AppLogger.Info("Clipboard", "Filtered sensitive PC clipboard locally (" + blockReason + ")");
                            return IntPtr.Zero;
                        }
                    }
                    _lastSyncedText = txt;
                    string payload = txt;
                    ThreadPool.QueueUserWorkItem(delegate { PushTextToPhone(payload); });
                }
                catch { }
            }
            return IntPtr.Zero;
        }

        public void ScheduleOtpAutoClearIfNeeded(string syncedText)
        {
            if (_cfg == null || _cfg.OtpAutoClearSec <= 0 || string.IsNullOrWhiteSpace(syncedText)) return;
            string otp = OtpDetector.FindOtp("", syncedText);
            if (string.IsNullOrEmpty(otp)) return;
            int waitMs = Math.Max(10, Math.Min(300, _cfg.OtpAutoClearSec)) * 1000;
            string expectedClip = syncedText;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    Thread.Sleep(waitMs);
                    if (!_running || _dispatcher == null || _dispatcher.HasShutdownStarted) return;
                    _dispatcher.BeginInvoke(new Action(delegate
                    {
                        try
                        {
                            if (Clipboard.ContainsText() && string.Equals(Clipboard.GetText(), expectedClip, StringComparison.Ordinal))
                            {
                                _ignoreWinEventUntil = DateTime.UtcNow.AddMilliseconds(900);
                                Clipboard.Clear();
                                AppLogger.Info("Security", "Auto-cleared OTP code from Windows clipboard after " + (_cfg != null ? _cfg.OtpAutoClearSec : 60) + "s");
                            }
                        }
                        catch { }
                    }));
                }
                catch { }
            });
        }

        public bool PushTextToPhone(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            _lastSyncedText = text;
            bool ok = false;
            if (_tunnelConnected && _ctrlStream != null)
            {
                try
                {
                    long seq = Interlocked.Increment(ref _seqCounter);
                    byte[] pkt = ClipboardSyncService.BuildSetClipboardPacket(text, false, seq);
                    lock (_writeLock)
                    {
                        if (_ctrlStream != null)
                        {
                            _ctrlStream.Write(pkt, 0, pkt.Length);
                            _ctrlStream.Flush();
                            ok = true;
                        }
                    }
                }
                catch { _tunnelConnected = false; }
            }
            if (!ok)
            {
                // Queue for instant flush the moment scrcpy-server control tunnel connects (works even with screen OFF!)
                _pendingTextToPush = text;
                _fallbackSvc.WritePhoneClipboard(_target, text);
            }
            // Mirror to Companion as secondary channel (never mark `ok = true` from this alone because Android 10+ restricts background ClipboardManager when screen is off!)
            try
            {
                CompanionBridgeService bridge = CompanionBridgeService.Current;
                if (bridge != null && bridge.IsConnected)
                {
                    Dictionary<string, object> cp = new Dictionary<string, object>();
                    cp["text"] = text;
                    bridge.SendCommand("pc_clipboard", cp);
                }
            }
            catch { }
            if (ok)
            {
                RecordClipHistory(text);
                ScheduleOtpAutoClearIfNeeded(text);
                if (OnClipboardEvent != null) { try { OnClipboardEvent("PcToPhone", text); } catch { } }
            }
            return ok;
        }

        public string PullTextFromPhone(int waitMs = 900)
        {
            if (_tunnelConnected && _ctrlStream != null)
            {
                string before = _latestPhoneText;
                try
                {
                    byte[] pkt = ClipboardSyncService.BuildGetClipboardPacket();
                    lock (_writeLock)
                    {
                        if (_ctrlStream != null)
                        {
                            _ctrlStream.Write(pkt, 0, pkt.Length);
                            _ctrlStream.Flush();
                        }
                    }
                    int waited = 0;
                    while (waited < waitMs && _running)
                    {
                        Thread.Sleep(50);
                        waited += 50;
                        if (!string.IsNullOrEmpty(_latestPhoneText) && _latestPhoneText != before) return _latestPhoneText;
                    }
                    if (!string.IsNullOrEmpty(_latestPhoneText)) return _latestPhoneText;
                }
                catch { }
            }
            string fb = _fallbackSvc.ReadPhoneClipboard(_target);
            if (!string.IsNullOrEmpty(fb)) _latestPhoneText = fb;
            return fb;
        }

        private string FindScrcpyServerJar()
        {
            if (_adb == null || string.IsNullOrEmpty(_adb.ScrcpyPath)) return "";
            string dir = Path.GetDirectoryName(_adb.ScrcpyPath);
            if (string.IsNullOrEmpty(dir)) return "";
            string c1 = Path.Combine(dir, "scrcpy-server");
            if (File.Exists(c1)) return c1;
            string c2 = Path.Combine(dir, "scrcpy-server.jar");
            if (File.Exists(c2)) return c2;
            return "";
        }

        private static bool ReadExact(Stream s, byte[] buf, int count)
        {
            int off = 0;
            while (off < count)
            {
                int n = s.Read(buf, off, count - off);
                if (n <= 0) return false;
                off += n;
            }
            return true;
        }

        private static bool ReadOkay(Stream s)
        {
            byte[] b = new byte[4];
            return ReadExact(s, b, 4) && Encoding.ASCII.GetString(b) == "OKAY";
        }

        private TcpClient OpenAdbChannel(string serviceCmd, int timeoutMs)
        {
            TcpClient tcp = new TcpClient();
            IAsyncResult ar = tcp.BeginConnect("127.0.0.1", 5037, null, null);
            if (!ar.AsyncWaitHandle.WaitOne(1200, false)) { try { tcp.Close(); } catch { } return null; }
            tcp.EndConnect(ar);
            tcp.NoDelay = true;
            tcp.SendTimeout = timeoutMs;
            tcp.ReceiveTimeout = timeoutMs;
            NetworkStream ns = tcp.GetStream();

            string tr = string.IsNullOrEmpty(_target) ? "host:transport-any" : ("host:transport:" + _target);
            byte[] tReq = AdbProtocolClient.FrameCommand(tr);
            ns.Write(tReq, 0, tReq.Length);
            if (!ReadOkay(ns)) { tcp.Close(); return null; }

            byte[] sReq = AdbProtocolClient.FrameCommand(serviceCmd);
            ns.Write(sReq, 0, sReq.Length);
            if (!ReadOkay(ns)) { tcp.Close(); return null; }
            return tcp;
        }

        private void StartTunnelLoop()
        {
            string serverJar = FindScrcpyServerJar();
            if (string.IsNullOrEmpty(serverJar) || string.IsNullOrWhiteSpace(_target)) return;

            // Try clean meta-free launch first, then standard meta-included fallback
            if (!TryLaunchClipboardTunnel(serverJar, true) && _running)
            {
                TryLaunchClipboardTunnel(serverJar, false);
            }
        }

        private bool TryLaunchClipboardTunnel(string localServerJar, bool omitDeviceMeta)
        {
            if (!_running) return false;
            CloseSockets();
            try
            {
                string remoteJar = "/data/local/tmp/sf_clip_srv.jar";
                string err;
                if (!_fileSvc.UploadFile(_target, localServerJar, "/data/local/tmp", null, null, out err)) return false;
                // Rename to unique filename so we never collide with scrcpy.exe's /data/local/tmp/scrcpy-server.jar!
                string uploadedName = "/data/local/tmp/" + Path.GetFileName(localServerJar);
                if (!string.Equals(uploadedName, remoteJar, StringComparison.Ordinal))
                {
                    _adb.Shell(_target, "mv -f '" + uploadedName + "' '" + remoteJar + "' 2>/dev/null || cp -f '" + uploadedName + "' '" + remoteJar + "'", 2000);
                }

                int scidNum = new Random().Next(0x10000000, 0x7FFFFFFE);
                string scidHex = scidNum.ToString("x8");
                string metaFlag = omitDeviceMeta ? " send_device_meta=false" : " send_device_meta=true";
                string launchCmd =
                    "CLASSPATH=" + remoteJar + " app_process / com.genymobile.scrcpy.Server " + _scrcpyVersion +
                    " scid=" + scidHex + " log_level=error tunnel_forward=true video=false audio=false control=true cleanup=true clipboard_autosync=true send_dummy_byte=true" + metaFlag;

                _shellTcp = OpenAdbChannel("shell:" + launchCmd, 30000);
                if (_shellTcp == null) return false;

                // Connect Direct ADB TCP straight to localabstract:scrcpy_<scid> (no adb forward needed!)
                string sockName = "localabstract:scrcpy_" + scidHex;
                TcpClient ctrl = null;
                for (int attempt = 0; attempt < 28 && _running; attempt++)
                {
                    Thread.Sleep(95);
                    ctrl = OpenAdbChannel(sockName, 0); // Infinite read timeout (pure event-driven blocking!)
                    if (ctrl != null) break;
                }
                if (ctrl == null || !_running) { CloseSockets(); return false; }

                NetworkStream ns = ctrl.GetStream();
                // Read 1 dummy liveness byte (+ 64 device name bytes if send_device_meta=true)
                byte[] dummy = new byte[1];
                if (!ReadExact(ns, dummy, 1)) { try { ctrl.Close(); } catch { } CloseSockets(); return false; }
                if (!omitDeviceMeta)
                {
                    byte[] meta64 = new byte[64];
                    if (!ReadExact(ns, meta64, 64)) { try { ctrl.Close(); } catch { } CloseSockets(); return false; }
                }

                _ctrlTcp = ctrl;
                _ctrlStream = ns;
                _tunnelConnected = true;
                AppLogger.Info("Clipboard", "Zero-Battery Instant Clipboard Tunnel ACTIVE (scrcpy-server control-only, scid=" + scidHex + ")");

                _readThread = new Thread(new ThreadStart(ReaderLoop));
                _readThread.IsBackground = true;
                _readThread.Start();

                // Flush any PC clipboard copied before/during DeX startup (works even when phone screen is off!)
                string queued = _pendingTextToPush;
                _pendingTextToPush = "";
                if (!string.IsNullOrEmpty(queued))
                {
                    PushTextToPhone(queued);
                }
                else if (_cfg != null && _cfg.AutoClipSync && _dispatcher != null && !_dispatcher.HasShutdownStarted)
                {
                    _dispatcher.BeginInvoke(new Action(delegate
                    {
                        try
                        {
                            if (!_running || !Clipboard.ContainsText()) return;
                            if (_cfg.SensitiveClipboardFilter && SensitiveClipboardGuard.IsWindowsClipboardMarkedPrivate()) return;
                            string curWin = Clipboard.GetText();
                            string blk;
                            if (!string.IsNullOrEmpty(curWin) && (!_cfg.SensitiveClipboardFilter || !SensitiveClipboardGuard.IsSensitiveText(curWin, out blk)))
                                ThreadPool.QueueUserWorkItem(delegate { PushTextToPhone(curWin); });
                        }
                        catch { }
                    }));
                }

                // Request initial phone clipboard immediately so Sync Mode has it ready!
                try
                {
                    byte[] getPkt = ClipboardSyncService.BuildGetClipboardPacket();
                    lock (_writeLock) { _ctrlStream.Write(getPkt, 0, getPkt.Length); _ctrlStream.Flush(); }
                }
                catch { }
                return true;
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Clipboard", "Tunnel init retry: " + ex.Message);
                CloseSockets();
                return false;
            }
        }

        private void ReaderLoop()
        {
            byte[] one = new byte[1];
            byte[] len4 = new byte[4];
            byte[] skip8 = new byte[8];
            try
            {
                while (_running && _ctrlStream != null)
                {
                    if (!ReadExact(_ctrlStream, one, 1)) break;
                    byte msgType = one[0];
                    if (msgType == ClipboardSyncService.DEVICE_MSG_CLIPBOARD)
                    {
                        if (!ReadExact(_ctrlStream, len4, 4)) break;
                        int len = ClipboardSyncService.ReadBE32(len4, 0);
                        if (len < 0 || len > 2 * 1024 * 1024) break;
                        if (len == 0) continue;
                        byte[] payload = new byte[len];
                        if (!ReadExact(_ctrlStream, payload, len)) break;
                        string text = Encoding.UTF8.GetString(payload);
                        if (string.IsNullOrEmpty(text)) continue;

                        _latestPhoneText = text;
                        if (_cfg != null && _cfg.AutoClipSync && !string.Equals(text, _lastSyncedText, StringComparison.Ordinal))
                        {
                            _lastSyncedText = text;
                            string capText = text;
                            if (_dispatcher != null && !_dispatcher.HasShutdownStarted)
                            {
                                _dispatcher.BeginInvoke(new Action(delegate
                                {
                                    if (!_running) return;
                                    try
                                    {
                                        _ignoreWinEventUntil = DateTime.UtcNow.AddMilliseconds(450);
                                        Clipboard.SetText(capText);
                                        RecordClipHistory(capText);
                                        if (OnClipboardEvent != null) OnClipboardEvent("PhoneToPc", capText);
                                    }
                                    catch { }
                                }));
                            }
                        }
                    }
                    else if (msgType == ClipboardSyncService.DEVICE_MSG_ACK_CLIPBOARD)
                    {
                        if (!ReadExact(_ctrlStream, skip8, 8)) break;
                    }
                    else if (msgType == ClipboardSyncService.DEVICE_MSG_UHID_OUTPUT)
                    {
                        if (!ReadExact(_ctrlStream, len4, 4)) break;
                        int sz = (len4[2] << 8) | len4[3];
                        if (sz > 0 && sz < 65536)
                        {
                            byte[] skip = new byte[sz];
                            if (!ReadExact(_ctrlStream, skip, sz)) break;
                        }
                    }
                }
            }
            catch { }
            finally { _tunnelConnected = false; }
        }

        private void CloseSockets()
        {
            _tunnelConnected = false;
            lock (_writeLock)
            {
                if (_ctrlStream != null) { try { _ctrlStream.Close(); } catch { } _ctrlStream = null; }
                if (_ctrlTcp != null) { try { _ctrlTcp.Close(); } catch { } _ctrlTcp = null; }
            }
            if (_shellTcp != null) { try { _shellTcp.Close(); } catch { } _shellTcp = null; }
        }

        public void Dispose()
        {
            _running = false;
            if (Current == this) Current = null;
            CloseSockets();
            if (_hwndSource != null && _dispatcher != null && !_dispatcher.HasShutdownStarted)
            {
                HwndSource hs = _hwndSource;
                _hwndSource = null;
                try
                {
                    _dispatcher.BeginInvoke(new Action(delegate
                    {
                        try { Win32Native.RemoveClipboardFormatListener(hs.Handle); } catch { }
                        try { hs.Dispose(); } catch { }
                    }));
                }
                catch { }
            }
        }
    }
}
