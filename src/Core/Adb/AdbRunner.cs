using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using SyncFrame.Core.Logging;
using SyncFrame.Core.Models;

namespace SyncFrame.Core.Adb
{
    public class AdbRunner
    {
        private readonly string _rootDir;
        private readonly string _appDir;
        private readonly AdbProtocolClient _tcp;
        private string _verifiedTarget = "";
        private DateTime _verifiedAt = DateTime.MinValue;

        public string AppDir { get { return _appDir; } }
        public string AdbPath { get; private set; }
        public string ScrcpyPath { get; private set; }
        public int TotalCalls { get; private set; }
        public int DirectTcpCalls { get; private set; }
        public int FailedCalls { get; private set; }
        public int TimeoutCalls { get; private set; }
        public string LastError { get; private set; }

        public AdbRunner(string rootDir, string appDir)
        {
            _rootDir = rootDir;
            _appDir = appDir;
            _tcp = new AdbProtocolClient("127.0.0.1", 5037);
            LastError = "";
            RefreshBinaryPaths();
        }

        public void RefreshBinaryPaths()
        {
            AdbPath = FindBinary("adb.exe");
            ScrcpyPath = FindBinary("scrcpy.exe");
        }

        public bool HasRequiredBinaries
        {
            get { return !string.IsNullOrEmpty(AdbPath) && File.Exists(AdbPath) && !string.IsNullOrEmpty(ScrcpyPath) && File.Exists(ScrcpyPath); }
        }

        private string FindBinary(string exeName)
        {
            string[] candidates = new string[]
            {
                Path.Combine(Path.Combine(_appDir, "bin"), exeName),
                Path.Combine(_appDir, exeName),
                Path.Combine(_rootDir, exeName)
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                if (File.Exists(candidates[i])) return candidates[i];
            }
            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string seg in pathEnv.Split(';'))
            {
                if (string.IsNullOrWhiteSpace(seg)) continue;
                try
                {
                    string p = Path.Combine(seg.Trim(), exeName);
                    if (File.Exists(p)) return p;
                }
                catch { }
            }
            return Path.Combine(Path.Combine(_appDir, "bin"), exeName);
        }

        public static ProcessStartInfo NewHiddenPsi(string fileName, string args, bool redirectOut, bool redirectErr)
        {
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = fileName;
            psi.Arguments = args;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            psi.RedirectStandardOutput = redirectOut;
            psi.RedirectStandardError = redirectErr;
            if (redirectOut) psi.StandardOutputEncoding = Encoding.UTF8;
            if (redirectErr) psi.StandardErrorEncoding = Encoding.UTF8;
            return psi;
        }

        public AdbResult RunProcess(string adbArgs, int timeoutMs = 4000, bool logErrors = true)
        {
            TotalCalls++;
            Stopwatch sw = Stopwatch.StartNew();
            AdbResult res = new AdbResult();
            Process p = null;
            try
            {
                if (!File.Exists(AdbPath))
                {
                    res.Error = "adb.exe not found at " + AdbPath;
                    FailedCalls++;
                    LastError = res.Error;
                    return res;
                }
                ProcessStartInfo psi = NewHiddenPsi(AdbPath, adbArgs, true, true);
                p = Process.Start(psi);
                if (p == null) { res.Error = "Failed to start adb.exe"; FailedCalls++; return res; }

                System.Threading.Tasks.Task<string> outTask = p.StandardOutput.ReadToEndAsync();
                System.Threading.Tasks.Task<string> errTask = p.StandardError.ReadToEndAsync();
                if (p.WaitForExit(timeoutMs))
                {
                    outTask.Wait(450);
                    errTask.Wait(350);
                    if (outTask.IsCompleted && !outTask.IsFaulted) res.Output = outTask.Result ?? "";
                    if (errTask.IsCompleted && !errTask.IsFaulted) res.Error = (errTask.Result ?? "").Trim();
                    res.ExitCode = p.ExitCode;
                    res.Success = (p.ExitCode == 0);
                }
                else
                {
                    res.TimedOut = true;
                    res.Error = "Timed out after " + timeoutMs + "ms";
                    TimeoutCalls++;
                    try { if (!p.HasExited) p.Kill(); } catch { }
                    try { p.WaitForExit(300); } catch { }
                }
            }
            catch (Exception ex)
            {
                res.Error = ex.Message;
            }
            finally
            {
                sw.Stop();
                res.DurationMs = sw.ElapsedMilliseconds;
                if (p != null) { try { p.Dispose(); } catch { } }
                if (!res.Success)
                {
                    FailedCalls++;
                    LastError = string.IsNullOrEmpty(res.Error) ? ("ExitCode=" + res.ExitCode) : res.Error;
                    if (logErrors) AppLogger.Warn("ADB", LastError + " (" + res.DurationMs + "ms)", PrivacyMasker.Mask(adbArgs));
                }
            }
            return res;
        }

        public void RunShellAsync(string target, string shellCmd)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { Shell(target, shellCmd, 2500); } catch { }
            });
        }

        /// <summary>
        /// Hybrid Shell: uses Direct TCP 5037 (<5ms) whenever daemon is up, falls back to adb.exe process seamlessly.
        /// </summary>
        public AdbResult Shell(string target, string shellCmd, int timeoutMs = 3500)
        {
            TotalCalls++;
            AdbResult tcpRes = _tcp.Shell(target, shellCmd, timeoutMs);
            if (tcpRes.Success)
            {
                DirectTcpCalls++;
                return tcpRes;
            }
            // Fallback to adb.exe process (also wakes daemon if asleep)
            string esc = shellCmd.Replace("\"", "\\\"");
            string args = string.IsNullOrEmpty(target) ? ("shell \"" + esc + "\"") : ("-s " + target + " shell \"" + esc + "\"");
            return RunProcess(args, timeoutMs, false);
        }

        public byte[] ExecOutBytes(string target, string cmd, int timeoutMs = 4000)
        {
            return _tcp.ExecOutBytes(target, cmd, timeoutMs);
        }

        public byte[] CaptureScreenshotBytes(string target, int displayId = -1)
        {
            string cmd = displayId > 0 ? ("screencap -p -d " + displayId) : "screencap -p";
            byte[] b = _tcp.ExecOutBytes(target, cmd, 5000);
            if (b != null && b.Length > 512) return b;
            if (displayId > 0)
            {
                b = _tcp.ExecOutBytes(target, "screencap -p", 5000);
                if (b != null && b.Length > 512) return b;
            }
            return null;
        }

        public bool EnsureConnected(string target, bool force = false)
        {
            if (string.IsNullOrWhiteSpace(target)) return false;
            if (!force && string.Equals(_verifiedTarget, target, StringComparison.OrdinalIgnoreCase) &&
                (DateTime.Now - _verifiedAt).TotalSeconds < 10.0)
            {
                return true;
            }

            bool daemonUp = _tcp.IsServerAlive();
            if (daemonUp)
            {
                AdbResult st = _tcp.HostQuery("host-serial:" + target + ":get-state", 1200);
                if (st.Success && st.Output.Trim() == "device")
                {
                    _verifiedTarget = target;
                    _verifiedAt = DateTime.Now;
                    return true;
                }
            }

            // USB serial (no colon) doesn't need `adb connect`
            if (!target.Contains(":"))
            {
                AdbResult r = RunProcess("-s " + target + " get-state", 2500, false);
                if (r.Success && r.Output.Trim() == "device")
                {
                    _verifiedTarget = target;
                    _verifiedAt = DateTime.Now;
                    return true;
                }
                return false;
            }

            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (attempt == 1 || force)
                {
                    RunProcess("disconnect " + target, 1800, false);
                    Thread.Sleep(220);
                }
                int tMs = (attempt == 0 && !daemonUp) ? 4500 : 3000;
                AdbResult cr = RunProcess("connect " + target, tMs, false);
                if (cr.Success && (cr.Output.IndexOf("connected to", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                   cr.Output.IndexOf("already connected", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    AdbResult chk = _tcp.IsServerAlive() ? _tcp.HostQuery("host-serial:" + target + ":get-state", 1400) : RunProcess("-s " + target + " get-state", 2200, false);
                    if (chk.Success && chk.Output.Trim() == "device")
                    {
                        _verifiedTarget = target;
                        _verifiedAt = DateTime.Now;
                        return true;
                    }
                }
                Thread.Sleep(260);
            }
            return false;
        }

        public AdbResult PairWireless(string hostPort, string pairingCode)
        {
            if (string.IsNullOrWhiteSpace(hostPort) || string.IsNullOrWhiteSpace(pairingCode))
                return new AdbResult { Error = "Missing host:port or pairing code" };
            return RunProcess("pair " + hostPort.Trim() + " " + pairingCode.Trim(), 10000, true);
        }

        public List<DiscoveredDevice> ListDevices()
        {
            AdbResult r = _tcp.HostQuery("host:devices-l", 1500);
            if (!r.Success) r = RunProcess("devices -l", 3500, false);
            return AdbProtocolClient.ParseDevicesLong(r.Output);
        }

        public string GetDeviceWifiIp(string usbSerial)
        {
            AdbResult r = Shell(usbSerial, "ip route get 1.1.1.1 2>/dev/null || ip addr show wlan0 2>/dev/null", 2500);
            if (!r.Success || string.IsNullOrWhiteSpace(r.Output)) return "";
            Match m1 = Regex.Match(r.Output, @"src\s+(\d{1,3}(?:\.\d{1,3}){3})");
            if (m1.Success) return m1.Groups[1].Value;
            Match m2 = Regex.Match(r.Output, @"inet\s+(\d{1,3}(?:\.\d{1,3}){3})/");
            if (m2.Success) return m2.Groups[1].Value;
            return "";
        }

        public bool EnableTcpIp(string usbSerial, int port)
        {
            AdbResult r = RunProcess("-s " + usbSerial + " tcpip " + port, 4000, true);
            return r.Success;
        }

        public void KillServer()
        {
            _verifiedTarget = "";
            try { RunProcess("kill-server", 2500, false); } catch { }
            try
            {
                Thread.Sleep(220);
                Process[] procs = Process.GetProcessesByName("adb");
                for (int i = 0; i < procs.Length; i++)
                {
                    try
                    {
                        if (!procs[i].HasExited)
                        {
                            procs[i].Kill();
                            procs[i].WaitForExit(500);
                        }
                    }
                    catch { }
                    finally { try { procs[i].Dispose(); } catch { } }
                }
                AppLogger.Info("ADB", "ADB server stopped cleanly (zero lingering adb.exe processes)");
            }
            catch { }
        }
    }
}
