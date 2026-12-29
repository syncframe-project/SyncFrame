using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Events;
using SyncFrame.Core.Logging;
using SyncFrame.Core.Models;
using SyncFrame.Core.Scrcpy;

namespace SyncFrame.Services
{
    public class ChildAppWindowInfo
    {
        public string PackageName { get; set; }
        public string Label { get; set; }
        public ScrcpySessionManager Session { get; set; }
        public DateTime LastActiveUtc { get; set; }

        public ChildAppWindowInfo()
        {
            PackageName = "";
            Label = "";
            LastActiveUtc = DateTime.UtcNow;
        }
    }

    public class RunningTaskInfo
    {
        public int TaskId { get; set; }
        public int DisplayId { get; set; }
        public string PackageName { get; set; }
    }

    public class AppHandoffService
    {
        private readonly AdbRunner _adb;
        private readonly List<ChildAppWindowInfo> _childWindows = new List<ChildAppWindowInfo>();
        private readonly HashSet<string> _sessionLaunchedPackages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly object _childLock = new object();

        public int ChildWindowCount { get { PruneDeadChildren(); return _childWindows.Count; } }

        public AppHandoffService(AdbRunner adb)
        {
            _adb = adb;
        }

        public int DetectVirtualDisplayId(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return -1;
            AdbResult r = _adb.Shell(target, "dumpsys display | grep -iE 'DisplayInfo\\{|DisplayDeviceInfo\\{|mDisplayId=|displayId' | head -n 90", 2500);
            return ParseVirtualDisplayId(r.Output);
        }

        public static int ParseVirtualDisplayId(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return -1;
            Match m1 = Regex.Match(raw, @"DisplayInfo\{""[^""]*(?:SyncFrame|scrcpy)[^""]*"",\s*displayId\s+(\d+)", RegexOptions.IgnoreCase);
            if (m1.Success) return int.Parse(m1.Groups[1].Value);

            Match m2 = Regex.Match(raw, @"displayId[=\s]+(\d+)[^\r\n]*(?:SyncFrame|scrcpy)", RegexOptions.IgnoreCase);
            if (m2.Success) return int.Parse(m2.Groups[1].Value);

            // Fallback: pick highest non-zero displayId in output
            int best = -1;
            foreach (Match m in Regex.Matches(raw, @"(?:displayId|mDisplayId)[=\s]+(\d+)"))
            {
                int id;
                if (int.TryParse(m.Groups[1].Value, out id) && id > 0 && id > best) best = id;
            }
            return best;
        }

        public RunningTaskInfo FindTopTaskOnDisplay(string target, int displayId)
        {
            if (string.IsNullOrWhiteSpace(target) || displayId < 0) return null;
            AdbResult r = _adb.Shell(target, "dumpsys activity activities 2>/dev/null | grep -E 'Display #|Task\\{|topResumedActivity|mResumedActivity' | head -n 120", 2800);
            return ParseTopTaskForDisplay(r.Output, displayId);
        }

        public static RunningTaskInfo ParseTopTaskForDisplay(string raw, int targetDisplayId)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            int curDisplay = -1;
            string[] lines = raw.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string ln = lines[i];
                Match md = Regex.Match(ln, @"Display\s+#(\d+)");
                if (md.Success) { int.TryParse(md.Groups[1].Value, out curDisplay); continue; }
                if (curDisplay != targetDisplayId) continue;

                Match mt = Regex.Match(ln, @"Task\{[^\s]+\s+#(\d+)\s+type=standard\s+A=\d+:([A-Za-z0-9_.]+)");
                if (!mt.Success) mt = Regex.Match(ln, @"Task\{[^\s]+\s+#(\d+)[^}]*\b([A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z0-9_]+)+)\b");
                if (mt.Success)
                {
                    string pkg = mt.Groups[2].Value;
                    if (pkg.Contains("launcher") || pkg.Contains("systemui")) continue;
                    int tid;
                    if (int.TryParse(mt.Groups[1].Value, out tid) && tid > 0)
                    {
                        return new RunningTaskInfo { TaskId = tid, DisplayId = targetDisplayId, PackageName = pkg };
                    }
                }
            }
            return null;
        }


        public List<RunningTaskInfo> ListRecentTasks(string target, int vdId)
        {
            if (string.IsNullOrWhiteSpace(target)) return new List<RunningTaskInfo>();
            AdbResult r = _adb.Shell(target, "dumpsys activity activities 2>/dev/null | grep -E 'Display #|Task\\{' | head -n 160", 2600);
            return ParseAllTasks(r.Output, vdId);
        }

        public static List<RunningTaskInfo> ParseAllTasks(string raw, int preferredVdId)
        {
            List<RunningTaskInfo> list = new List<RunningTaskInfo>();
            if (string.IsNullOrWhiteSpace(raw)) return list;
            HashSet<string> seenPkg = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int curDisplay = 0;
            string[] lines = raw.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string ln = lines[i];
                Match md = Regex.Match(ln, @"Display\s+#(\d+)");
                if (md.Success) { int.TryParse(md.Groups[1].Value, out curDisplay); continue; }

                Match mt = Regex.Match(ln, @"Task\{[^\s]+\s+#(\d+)\s+type=standard\s+A=\d+:([A-Za-z0-9_.]+)");
                if (!mt.Success) mt = Regex.Match(ln, @"Task\{[^\s]+\s+#(\d+)[^}]*\b([A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z0-9_]+)+)\b");
                if (!mt.Success) continue;

                string pkg = mt.Groups[2].Value;
                if (pkg.Contains("launcher") || pkg.Contains("systemui") || pkg.Contains("inputmethod") || pkg == "android") continue;
                int tid;
                if (!int.TryParse(mt.Groups[1].Value, out tid) || tid <= 0) continue;
                if (!seenPkg.Add(pkg)) continue;

                list.Add(new RunningTaskInfo { TaskId = tid, DisplayId = curDisplay, PackageName = pkg });
            }
            list.Sort(delegate(RunningTaskInfo a, RunningTaskInfo b)
            {
                bool aDex = (preferredVdId > 0 && a.DisplayId == preferredVdId);
                bool bDex = (preferredVdId > 0 && b.DisplayId == preferredVdId);
                if (aDex != bDex) return aDex ? -1 : 1;
                return b.TaskId.CompareTo(a.TaskId);
            });
            return list;
        }

        public bool ForceStopApp(string target, string packageName)
        {
            if (string.IsNullOrWhiteSpace(target) || string.IsNullOrWhiteSpace(packageName)) return false;
            string safe = Regex.Replace(packageName, @"[^A-Za-z0-9_.]", "");
            return _adb.Shell(target, "am force-stop " + safe, 2200).Success;
        }

        public bool MoveTaskToDisplay(string target, int taskId, int destinationDisplayId)
        {
            if (string.IsNullOrWhiteSpace(target) || taskId <= 0 || destinationDisplayId < 0) return false;
            AdbResult r = _adb.Shell(target, "am display move-stack " + taskId + " " + destinationDisplayId + " 2>&1", 2500);
            bool ok = r.Success && r.Output.IndexOf("Exception", StringComparison.OrdinalIgnoreCase) < 0;
            AppLogger.Info("AppHandoff", "MoveTask #" + taskId + " -> Display " + destinationDisplayId + " | OK=" + ok);
            return ok;
        }

        public bool SpawnIndependentAppWindow(string target, string pkg, string label, AppConfig cfg, DeviceCapabilities dev, ScrcpyCapabilities scCaps, string forceWindowMode = null, string icoPath = null, string accentHex = null)
        {
            PruneDeadChildren();
            if (!string.IsNullOrWhiteSpace(pkg) && FocusAppWindow(pkg))
            {
                return true; // Already open -> bring straight to foreground!
            }
            lock (_childLock)
            {
                if (_childWindows.Count >= 6) return false; // Safe encoder limit
            }

            SessionFsm childFsm = new SessionFsm(null);
            ScrcpySessionManager childSc = new ScrcpySessionManager(_adb, childFsm);
            ScrcpyLaunchPlan plan = childSc.BuildAppWindowPlan(target, pkg, label, cfg, dev, scCaps, forceWindowMode);
            if (childSc.Launch(plan, true))
            {
                lock (_childLock)
                {
                    if (!string.IsNullOrWhiteSpace(pkg)) _sessionLaunchedPackages.Add(pkg.Trim());
                    _childWindows.Add(new ChildAppWindowInfo
                    {
                        PackageName = pkg ?? "",
                        Label = string.IsNullOrWhiteSpace(label) ? (pkg ?? "App") : label.Trim(),
                        Session = childSc,
                        LastActiveUtc = DateTime.UtcNow
                    });
                }
                // Stamp SyncFrame.ico & Lumina Dark Titlebar/Accent Border onto the scrcpy SDL window!
                SyncFrame.Core.Native.Win32Native.ApplyWindowIconAndChromeAsync(
                    delegate { return childSc.MainWindowHandle; },
                    delegate { return childSc.IsRunning; },
                    icoPath,
                    accentHex);

                // Bug #4 Fix: Gentle 2px resize nudge once SDL window appears so Android --flex-display
                // forces a fresh onConfigurationChanged relayout (eliminates stale fullscreen giant scaling!)
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        IntPtr hwnd = IntPtr.Zero;
                        for (int attempt = 0; attempt < 25 && childSc.IsRunning; attempt++)
                        {
                            hwnd = childSc.MainWindowHandle;
                            if (hwnd != IntPtr.Zero) break;
                            Thread.Sleep(100);
                        }
                        if (hwnd == IntPtr.Zero || !childSc.IsRunning) return;
                        Thread.Sleep(420);
                        SyncFrame.Core.Native.Win32Native.RECT rc;
                        if (SyncFrame.Core.Native.Win32Native.GetWindowRect(hwnd, out rc))
                        {
                            int w = rc.Right - rc.Left;
                            int h = rc.Bottom - rc.Top;
                            if (w >= 200 && h >= 200)
                            {
                                SyncFrame.Core.Native.Win32Native.MoveWindow(hwnd, rc.Left, rc.Top, w + 2, h, true);
                                Thread.Sleep(90);
                                if (childSc.IsRunning)
                                    SyncFrame.Core.Native.Win32Native.MoveWindow(hwnd, rc.Left, rc.Top, w, h, true);
                            }
                        }
                    }
                    catch { }
                });
                return true;
            }
            return false;
        }

        public List<ChildAppWindowInfo> GetOpenAppWindows()
        {
            PruneDeadChildren();
            lock (_childLock)
            {
                List<ChildAppWindowInfo> copy = new List<ChildAppWindowInfo>(_childWindows);
                copy.Sort(delegate(ChildAppWindowInfo a, ChildAppWindowInfo b) { return b.LastActiveUtc.CompareTo(a.LastActiveUtc); });
                return copy;
            }
        }

        public bool SnapAppWindow(string packageName, string side, double dockReserveTop = 10.0, double dockReserveBottom = 74.0)
        {
            if (string.IsNullOrWhiteSpace(packageName)) return false;
            ScrcpySessionManager sm = null;
            lock (_childLock)
            {
                for (int i = 0; i < _childWindows.Count; i++)
                {
                    if (string.Equals(_childWindows[i].PackageName, packageName, StringComparison.OrdinalIgnoreCase))
                    {
                        sm = _childWindows[i].Session;
                        _childWindows[i].LastActiveUtc = DateTime.UtcNow;
                        break;
                    }
                }
            }
            if (sm == null || !sm.IsRunning) return false;
            try
            {
                IntPtr h = sm.MainWindowHandle;
                if (h == IntPtr.Zero) return false;
                if (SyncFrame.Core.Native.Win32Native.IsIconic(h))
                    SyncFrame.Core.Native.Win32Native.ShowWindow(h, SyncFrame.Core.Native.Win32Native.SW_RESTORE);

                int scrW = SyncFrame.Core.Native.Win32Native.GetSystemMetrics(0);
                int scrH = SyncFrame.Core.Native.Win32Native.GetSystemMetrics(1);
                if (scrW < 800) scrW = 1920;
                if (scrH < 600) scrH = 1080;

                int top = Math.Max(8, (int)Math.Round(dockReserveTop));
                int availH = Math.Max(420, scrH - top - Math.Max(16, (int)Math.Round(dockReserveBottom)));
                int gap = 12;
                int halfW = (scrW - (gap * 3)) / 2;

                string s = (side ?? "Center").Trim().ToLowerInvariant();
                int x, y = top, w, hPx = availH;
                if (s == "left") { x = gap; w = halfW; }
                else if (s == "right") { x = (gap * 2) + halfW; w = halfW; }
                else if (s == "maximize" || s == "full") { x = gap; w = scrW - (gap * 2); }
                else { w = (int)(scrW * 0.68); hPx = (int)(availH * 0.88); x = (scrW - w) / 2; y = top + (availH - hPx) / 2; }

                SyncFrame.Core.Native.Win32Native.MoveWindow(h, x, y, w, hPx, true);
                SyncFrame.Core.Native.Win32Native.SetForegroundWindow(h);
                return true;
            }
            catch { return false; }
        }

        public bool FocusAppWindow(string packageName)
        {
            if (string.IsNullOrWhiteSpace(packageName)) return false;
            ChildAppWindowInfo hit = null;
            lock (_childLock)
            {
                for (int i = 0; i < _childWindows.Count; i++)
                {
                    if (string.Equals(_childWindows[i].PackageName, packageName, StringComparison.OrdinalIgnoreCase) &&
                        _childWindows[i].Session != null && _childWindows[i].Session.IsRunning)
                    {
                        hit = _childWindows[i];
                        hit.LastActiveUtc = DateTime.UtcNow;
                        break;
                    }
                }
            }
            if (hit == null) return false;
            try
            {
                IntPtr h = hit.Session.MainWindowHandle;
                if (h != IntPtr.Zero)
                {
                    if (SyncFrame.Core.Native.Win32Native.IsIconic(h))
                        SyncFrame.Core.Native.Win32Native.ShowWindow(h, SyncFrame.Core.Native.Win32Native.SW_RESTORE);
                    SyncFrame.Core.Native.Win32Native.SetForegroundWindow(h);
                }
            }
            catch { }
            return true;
        }

        public bool CloseAppWindow(string packageName)
        {
            if (string.IsNullOrWhiteSpace(packageName)) return false;
            ChildAppWindowInfo hit = null;
            lock (_childLock)
            {
                for (int i = _childWindows.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(_childWindows[i].PackageName, packageName, StringComparison.OrdinalIgnoreCase))
                    {
                        hit = _childWindows[i];
                        _childWindows.RemoveAt(i);
                        break;
                    }
                }
            }
            if (hit == null) return false;
            try { if (hit.Session != null) hit.Session.Stop(true); } catch { }
            return true;
        }

        public void SyncForegroundActiveApp()
        {
            try
            {
                IntPtr fg = SyncFrame.Core.Native.Win32Native.GetForegroundWindow();
                if (fg == IntPtr.Zero) return;
                lock (_childLock)
                {
                    for (int i = 0; i < _childWindows.Count; i++)
                    {
                        ChildAppWindowInfo c = _childWindows[i];
                        if (c.Session != null && c.Session.IsRunning && c.Session.MainWindowHandle == fg)
                        {
                            c.LastActiveUtc = DateTime.UtcNow;
                            break;
                        }
                    }
                }
            }
            catch { }
        }

        public void PruneDeadChildren()
        {
            lock (_childLock)
            {
                for (int i = _childWindows.Count - 1; i >= 0; i--)
                {
                    if (_childWindows[i].Session == null || !_childWindows[i].Session.IsRunning)
                    {
                        try { if (_childWindows[i].Session != null) _childWindows[i].Session.Stop(true); } catch { }
                        _childWindows.RemoveAt(i);
                    }
                }
            }
        }

        public void UpdateAllChildWindowBorders(string accentHex)
        {
            if (string.IsNullOrEmpty(accentHex)) return;
            List<ScrcpySessionManager> snap = new List<ScrcpySessionManager>();
            lock (_childLock)
            {
                for (int i = 0; i < _childWindows.Count; i++)
                {
                    if (_childWindows[i].Session != null && _childWindows[i].Session.IsRunning)
                        snap.Add(_childWindows[i].Session);
                }
            }
            for (int i = 0; i < snap.Count; i++)
            {
                try
                {
                    IntPtr h = snap[i].MainWindowHandle;
                    if (h != IntPtr.Zero) SyncFrame.Core.Native.Win32Native.ApplyLuminaWindowChrome(h, accentHex);
                }
                catch { }
            }
        }

        public List<string> GetSessionLaunchedPackages()
        {
            lock (_childLock)
            {
                return new List<string>(_sessionLaunchedPackages);
            }
        }

        public static string BuildRecentsCleanupShellCommand(IEnumerable<string> packages)
        {
            if (packages == null) return "";
            List<string> safePkgs = new List<string>();
            HashSet<string> dedup = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in packages)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string safe = Regex.Replace(raw.Trim(), @"[^A-Za-z0-9_.]", "");
                if (safe.Length < 3) continue;
                if (string.Equals(safe, CompanionBridgeService.CompanionPackage, StringComparison.OrdinalIgnoreCase)) continue;
                if (safe == "android" || safe.IndexOf("systemui", StringComparison.OrdinalIgnoreCase) >= 0 || safe.IndexOf("launcher", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (dedup.Add(safe)) safePkgs.Add(safe);
            }
            if (safePkgs.Count == 0) return "";

            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < safePkgs.Count; i++)
            {
                string p = safePkgs[i];
                sb.Append("for tid in $(dumpsys activity recents 2>/dev/null | grep -E 'Recent #[0-9]+:.*");
                sb.Append(p);
                sb.Append(@"' | sed -n 's/.*#\([0-9][0-9]*\)[^0-9]*type=.*/\1/p' | head -n 6); do am stack remove $tid 2>/dev/null; cmd activity remove-task $tid 2>/dev/null; done; ");
                sb.Append("am force-stop ");
                sb.Append(p);
                sb.Append(" 2>/dev/null; ");
            }
            sb.Append("true");
            return sb.ToString();
        }

        public int CleanupSessionAppsFromRecents(string target)
        {
            List<string> snap;
            lock (_childLock)
            {
                snap = new List<string>(_sessionLaunchedPackages);
                _sessionLaunchedPackages.Clear();
            }
            if (snap.Count == 0 || _adb == null || string.IsNullOrWhiteSpace(target)) return 0;

            string cmd = BuildRecentsCleanupShellCommand(snap);
            if (string.IsNullOrEmpty(cmd)) return 0;
            try
            {
                _adb.Shell(target, cmd, 3500);
                AppLogger.Info("AppHandoff", "Cleaned " + snap.Count + " DeX session app(s) from phone Recents on disconnect");
                return snap.Count;
            }
            catch
            {
                return 0;
            }
        }

        public void CloseAllChildWindows()
        {
            lock (_childLock)
            {
                for (int i = 0; i < _childWindows.Count; i++)
                {
                    try { if (_childWindows[i].Session != null) _childWindows[i].Session.Stop(true); } catch { }
                }
                _childWindows.Clear();
            }
        }
    }
}
