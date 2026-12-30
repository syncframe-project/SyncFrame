using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Events;
using SyncFrame.Core.Logging;
using SyncFrame.Core.Models;
using SyncFrame.Core.Native;

namespace SyncFrame.Core.Scrcpy
{
    public enum WatchdogOutcome
    {
        Running,
        IntentionalStop,
        UserClosed,
        Recovered,
        Failed
    }

    public class ScrcpySessionManager
    {
        private readonly AdbRunner _adb;
        private readonly SessionFsm _fsm;
        private Process _proc;
        private Task<string> _errTask;
        private ScrcpyLaunchPlan _activePlan;
        private int _recoverAttempts;
        private bool _hasWindow;
        private Process _recProc;

        public string LastStderr { get; private set; }
        public int LastExitCode { get; private set; }
        public string ActiveRecordingFile { get; private set; }
        public bool IsRecording { get { return _recProc != null && !_recProc.HasExited; } }

        public IntPtr MainWindowHandle
        {
            get
            {
                if (_proc == null) return IntPtr.Zero;
                try
                {
                    if (_proc.HasExited) return IntPtr.Zero;
                    _proc.Refresh();
                    return _proc.MainWindowHandle;
                }
                catch { return IntPtr.Zero; }
            }
        }

        public int ActiveProcessId { get { try { return (_proc != null && !_proc.HasExited) ? _proc.Id : 0; } catch { return 0; } } }

        public bool IsRunning
        {
            get
            {
                try { return _proc != null && !_proc.HasExited; }
                catch { return false; }
            }
        }

        public ScrcpySessionManager(AdbRunner adb, SessionFsm fsm)
        {
            _adb = adb;
            _fsm = fsm;
            LastStderr = "";
            ActiveRecordingFile = "";
        }

        public ScrcpyLaunchPlan BuildMirrorPlan(string target, AppConfig cfg, DeviceCapabilities dev, ScrcpyCapabilities sc)
        {
            StreamQualityPlan q = EncoderProfiles.Resolve(cfg, dev, sc, "Mirror");
            string title = (dev != null && dev.Detected ? dev.Model : "SyncFrame") + " — Mirror";
            string connFlag = target.Contains(":") ? ("--tcpip=" + target) : ("-s " + target);
            string awake = (sc != null && sc.HasKeepActive) ? "--keep-active" : "--stay-awake";
            string border = cfg.Borderless ? " --window-borderless" : "";
            string scrOff = cfg.ScreenOff ? " --turn-screen-off" : "";
            string audioArg = (cfg.AudioRoute == "Phone") ? " --no-audio" : (cfg.AudioRoute == "Both" ? " --audio-dup" : "");
            bool useSdkKb = (cfg != null && string.Equals(cfg.KeyboardMode, "SDK", StringComparison.OrdinalIgnoreCase));
            string uhid = useSdkKb ? " --keyboard=sdk --prefer-text" : ((dev != null && dev.HasUhid) ? " --keyboard=uhid" : " --keyboard=sdk --prefer-text");
            string gpArg = (cfg != null && cfg.GamingGamepadUhid && sc != null && sc.HasGamepadUhid) ? " --gamepad=uhid" : "";
            string tail = awake + gpArg + scrOff + audioArg + border + " --window-title=\"" + title + "\"";

            return new ScrcpyLaunchPlan
            {
                Mode = "Mirror",
                PrimaryArgs = connFlag + " " + q.PrimaryVideoArgs + " " + tail + uhid,
                FallbackArgs = connFlag + " " + q.SafeH264Args + " " + tail,
                RescueArgs = connFlag + " " + q.Rescue720Args + " --max-size=1280 " + tail,
                HideWindow = false,
                ProbeMs = 420
            };
        }

        public ScrcpyLaunchPlan BuildWebcamPlan(string target, AppConfig cfg, DeviceCapabilities dev, string recordFile = "")
        {
            string facing = (cfg != null && cfg.WebcamFacing == "front") ? "front" : "back";
            string size = (cfg != null && !string.IsNullOrEmpty(cfg.WebcamSize)) ? cfg.WebcamSize : "1920x1080";
            int fps = (cfg != null && (cfg.WebcamFps == 24 || cfg.WebcamFps == 30 || cfg.WebcamFps == 60)) ? cfg.WebcamFps : 30;
            string connFlag = target.Contains(":") ? ("--tcpip=" + target) : ("-s " + target);
            string border = (cfg != null && cfg.WebcamBorderless) ? " --window-borderless" : "";
            string sizeArg = string.Equals(size, "Auto", StringComparison.OrdinalIgnoreCase) ? "" : (" --camera-size=" + size);
            string recArg = !string.IsNullOrEmpty(recordFile) ? (" --record=\"" + recordFile + "\"") : "";
            string title = "SyncFrame Camera";

            return new ScrcpyLaunchPlan
            {
                Mode = "Webcam",
                PrimaryArgs = connFlag + " --video-source=camera --camera-facing=" + facing + sizeArg + " --camera-fps=" + fps + " --no-audio" + border + recArg + " --window-title=\"" + title + "\"",
                FallbackArgs = connFlag + " --video-source=camera --camera-facing=" + facing + " --no-audio" + border + recArg + " --window-title=\"" + title + "\"",
                RescueArgs = connFlag + " --video-source=camera --no-audio" + border + recArg + " --window-title=\"" + title + "\"",
                HideWindow = false,
                ProbeMs = 500
            };
        }

        public static void ComputeFittedDesktopBounds(string profile, out int winW, out int winH, out int winX, out int winY)
        {
            int scrW = Win32Native.GetSystemMetrics(0);
            int scrH = Win32Native.GetSystemMetrics(1);
            int waLeft = 0, waTop = 0;
            try
            {
                System.Windows.Rect wa = System.Windows.SystemParameters.WorkArea;
                if (wa.Width >= 800 && wa.Height >= 500)
                {
                    scrW = (int)Math.Round(wa.Width);
                    scrH = (int)Math.Round(wa.Height);
                    waLeft = (int)Math.Round(wa.Left);
                    waTop = (int)Math.Round(wa.Top);
                }
            }
            catch { }
            if (scrW < 800) scrW = 1920;
            if (scrH < 600) scrH = 1080;

            int maxW = Math.Max(640, (int)Math.Floor(scrW * 0.90));
            int maxH = Math.Max(420, (int)Math.Floor((scrH - 54) * 0.92));
            double aspect = 16.0 / 9.0;
            if (!string.IsNullOrEmpty(profile))
            {
                int xi = profile.IndexOf('x');
                int si = profile.IndexOf('/');
                if (xi > 0)
                {
                    int pw, ph;
                    string hStr = si > xi ? profile.Substring(xi + 1, si - xi - 1) : profile.Substring(xi + 1);
                    if (int.TryParse(profile.Substring(0, xi), out pw) && int.TryParse(hStr, out ph) && pw > 300 && ph > 300)
                    {
                        aspect = (double)pw / (double)ph;
                    }
                }
            }

            winW = Math.Min(maxW, (int)Math.Round(maxH * aspect));
            winH = (int)Math.Round(winW / aspect);
            if (winH > maxH) { winH = maxH; winW = (int)Math.Round(winH * aspect); }
            winX = waLeft + Math.Max(16, (scrW - winW) / 2);
            winY = waTop + Math.Max(56, (scrH - winH) / 2 + 18);
        }

        public ScrcpyLaunchPlan BuildDesktopPlan(string target, AppConfig cfg, DeviceCapabilities dev, ScrcpyCapabilities sc, bool forceEcoThermal = false)
        {
            AppConfig effCfg = cfg;
            if (forceEcoThermal && cfg != null)
            {
                effCfg = new AppConfig { Quality = "Low", UseH265 = false, MtkAutoFix = cfg.MtkAutoFix, Borderless = cfg.Borderless, DeskProfile = cfg.DeskProfile };
            }
            StreamQualityPlan q = EncoderProfiles.Resolve(effCfg, dev, sc, "Desktop");
            string profile = (cfg != null && !string.IsNullOrEmpty(cfg.DeskProfile)) ? cfg.DeskProfile : "1920x1080/160";
            string connFlag = target.Contains(":") ? ("--tcpip=" + target) : ("-s " + target);
            string title = (dev != null && dev.Detected ? dev.Model : "SyncFrame") + " — DeX 2.0";
            string awake = (sc != null && sc.HasKeepActive) ? "--keep-active" : "--stay-awake";
            string vdName = (sc != null && sc.HasVdName) ? " --vd-name=SyncFrame" : "";
            string vdDesktop = (cfg != null && cfg.DeskVdDesktopMode && sc != null && sc.HasVdDesktopMode) ? " --vd-desktop-mode" : "";
            string keepApps = (cfg != null && cfg.DeskKeepApps && sc != null && sc.HasNoVdDestroy) ? " --no-vd-destroy-content" : "";
            string isolateVd = (cfg != null && cfg.DeskIsolatedVd && sc != null && sc.HasNoVdSysDec) ? " --no-vd-system-decorations" : "";
            string imeLocal = (sc != null && sc.HasDisplayImePolicy) ? " --display-ime-policy=local" : "";
            string flexArg = (cfg != null && cfg.DeskFlexDisplay && sc != null && sc.HasFlexDisplay) ? " --flex-display" : "";
            string border = (cfg != null && cfg.Borderless) ? " --window-borderless" : "";
            bool useSdkKb = (cfg != null && string.Equals(cfg.KeyboardMode, "SDK", StringComparison.OrdinalIgnoreCase));
            string uhid = useSdkKb ? " --keyboard=sdk --prefer-text" : ((dev != null && dev.HasUhid) ? " --keyboard=uhid" : " --keyboard=sdk --prefer-text");
            string gpArg = (cfg != null && cfg.GamingGamepadUhid && sc != null && sc.HasGamepadUhid) ? " --gamepad=uhid" : "";

            int wbW, wbH, wbX, wbY;
            ComputeFittedDesktopBounds(profile, out wbW, out wbH, out wbX, out wbY);
            // scrcpy 5.2 forbids --window-width/--window-height when --flex-display is enabled!
            string boundsArg = string.IsNullOrEmpty(flexArg)
                ? string.Format(" --window-width={0} --window-height={1} --window-x={2} --window-y={3}", wbW, wbH, wbX, wbY)
                : string.Format(" --window-x={0} --window-y={1}", wbX, wbY);

            int physW = Win32Native.GetSystemMetrics(0);
            string maxSizeArg = (profile.StartsWith("2560x") && physW >= 1280 && physW < 2560) ? (" --max-size=" + physW) : "";
            string audioArg = (cfg != null && cfg.AudioRoute == "Phone") ? " --no-audio" : ((cfg != null && cfg.AudioRoute == "Both") ? " --audio-dup" : "");
            string tail = awake + gpArg + audioArg + maxSizeArg + boundsArg + border + " --window-title=\"" + title + "\"";

            return new ScrcpyLaunchPlan
            {
                Mode = "Desktop",
                PrimaryArgs = connFlag + " --new-display=" + profile + vdName + vdDesktop + flexArg + keepApps + isolateVd + imeLocal + " " + q.PrimaryVideoArgs + " " + tail + uhid,
                FallbackArgs = connFlag + " --new-display=" + profile + isolateVd + " " + q.SafeH264Args + " " + tail + uhid,
                RescueArgs = connFlag + " --new-display=1280x720/160" + isolateVd + " " + q.Rescue720Args + " " + tail + uhid,
                HideWindow = false,
                ProbeMs = 520
            };
        }

        public ScrcpyLaunchPlan BuildAppWindowPlan(string target, string packageName, string appLabel, AppConfig cfg, DeviceCapabilities dev, ScrcpyCapabilities sc, string forceWindowMode = null)
        {
            StreamQualityPlan q = EncoderProfiles.Resolve(cfg, dev, sc, "Desktop");
            string connFlag = target.Contains(":") ? ("--tcpip=" + target) : ("-s " + target);
            string awake = (sc != null && sc.HasKeepActive) ? "--keep-active" : "--stay-awake";
            string safeLabel = string.IsNullOrEmpty(appLabel) ? packageName : appLabel.Replace("\"", "");
            // FIX (#1): Pass BOTH --no-vd-system-decorations (hides Android bottom taskbar bar completely!)
            // AND --display-ime-policy=local (attaches keyboard/IME focus directly to this virtual display so typing works in every app!)
            string isolateApp = ((sc != null && sc.HasNoVdSysDec) ? " --no-vd-system-decorations" : "") +
                                ((sc != null && sc.HasDisplayImePolicy) ? " --display-ime-policy=local" : "");
            bool useSdkKb = (cfg != null && string.Equals(cfg.KeyboardMode, "SDK", StringComparison.OrdinalIgnoreCase));
            string uhid = useSdkKb ? " --keyboard=sdk --prefer-text" : ((dev != null && dev.HasUhid) ? " --keyboard=uhid" : " --keyboard=sdk --prefer-text");
            // True responsive dynamic reflow (`--flex-display` + `--start-app=+pkg`):
            // Resizes Android virtual display 1:1 to exact Windows client pixels on drag or maximize (ZERO gray bars, 1:1 sharp fonts!)
            bool useFlex = (cfg == null || cfg.DeskFlexDisplay) && (sc != null && sc.HasFlexDisplay);

            string winMode = !string.IsNullOrEmpty(forceWindowMode) ? forceWindowMode : (cfg != null ? cfg.ResolveAppWindowMode(packageName) : "Desktop");
            bool isPortrait = string.Equals(winMode, "Portrait", StringComparison.OrdinalIgnoreCase);

            int monW = Win32Native.GetSystemMetrics(0);
            int monH = Win32Native.GetSystemMetrics(1);
            if (monW < 1280 || monH < 720) { monW = 1920; monH = 1080; }

            int dispW, dispH, winW, winH, dpi;
            if (isPortrait)
            {
                dispW = 544;
                dispH = Math.Min(960, Math.Max(800, (int)(monH * 0.86)));
                dispH = (dispH / 8) * 8;
                winW = dispW;
                winH = dispH;
                dpi = 240;
            }
            else
            {
                dpi = (cfg != null && cfg.DexAppDpi >= 100 && cfg.DexAppDpi <= 280) ? cfg.DexAppDpi : 160;
                winW = (Math.Max(1024, Math.Min(1360, (int)Math.Round(monW * 0.68))) / 8) * 8;
                winH = (Math.Max(600, Math.Min(820, (int)Math.Round(monH * 0.72))) / 8) * 8;
                dispW = useFlex ? winW : ((Math.Min(1920, Math.Max(1280, monW)) / 8) * 8);
                dispH = useFlex ? winH : ((Math.Min(1080, Math.Max(720, monH)) / 8) * 8);
            }

            string dispPrimary = useFlex
                ? ("--new-display=" + dispW + "x" + dispH + "/" + dpi + " --flex-display")
                : ("--new-display=" + dispW + "x" + dispH + "/" + dpi);
            // CRITICAL: scrcpy 5.2 rejects --window-width/--window-height when --flex-display is active!
            string winSizeArg = useFlex ? "" : (" --window-width=" + winW + " --window-height=" + winH);

            // CRITICAL: Child Multi-App windows MUST pass --no-audio because the main DeX workspace runs ONE dedicated audio bridge!
            string gpArg = (cfg != null && cfg.GamingGamepadUhid && sc != null && sc.HasGamepadUhid) ? " --gamepad=uhid" : "";
            string pushArg = (sc != null && sc.HasPushTarget) ? " --push-target=/sdcard/Android/data/com.syncframe.link/files/shared/" : "";
            string tail = awake + uhid + gpArg + pushArg + " --no-audio" + winSizeArg + " --window-title=\"" + safeLabel + " (SyncFrame)\"";

            return new ScrcpyLaunchPlan
            {
                Mode = "AppWindow",
                PrimaryArgs = connFlag + " " + dispPrimary + isolateApp + " --start-app=+" + packageName + " " + q.PrimaryVideoArgs + " " + tail,
                FallbackArgs = connFlag + " " + dispPrimary + isolateApp + " --start-app=+" + packageName + " " + q.SafeH264Args + " " + tail,
                RescueArgs = connFlag + " --new-display=" + (isPortrait ? "544x904/240" : ("1280x720/" + dpi)) + isolateApp + " --start-app=+" + packageName + " " + q.Rescue720Args + " " + awake + uhid + " --no-audio --window-title=\"" + safeLabel + " (SyncFrame)\"",
                HideWindow = false,
                ProbeMs = 650
            };
        }

        /// <summary>
        /// Resilient 3-tier audio-only scrcpy streaming plan for DeX Workspace & Pro Audio Studio.
        /// Uses native default audio pipeline first (no brittle flags), escalates to playback+dup, then raw PCM,
        /// with an 1800ms Wi-Fi handshake probe so failures are caught immediately instead of dying silently!
        /// </summary>
        public ScrcpyLaunchPlan BuildAudioStreamPlan(string target, AppConfig cfg, string modeName = "Audio")
        {
            string connFlag = target.Contains(":") ? ("--tcpip=" + target) : ("-s " + target);
            bool dup = (cfg != null && cfg.AudioRoute == "Both");
            // CRITICAL:
            // - ALWAYS pass --no-window so scrcpy NEVER spawns an empty Android-icon SDL window!
            // - AudioRoute == "PC" MUST use --audio-source=output so Android mutes the phone speaker (zero dual-speaker leak!).
            // - AudioRoute == "Both" uses --audio-source=playback --audio-dup so both PC & phone play together.
            bool isWifi = target.Contains(":");
            string bufPrimary = isWifi ? "--audio-buffer=200 --audio-output-buffer=30" : "--audio-buffer=100 --audio-output-buffer=15";
            string bufFallback = isWifi ? "--audio-buffer=240 --audio-output-buffer=35" : "--audio-buffer=120 --audio-output-buffer=20";
            if (dup)
            {
                return new ScrcpyLaunchPlan
                {
                    Mode = modeName,
                    PrimaryArgs = connFlag + " --no-video --no-window --no-control --audio-source=playback --audio-dup " + bufPrimary,
                    FallbackArgs = connFlag + " --no-video --no-window --no-control --audio-source=playback --audio-dup --audio-codec=raw " + bufFallback,
                    RescueArgs = connFlag + " --no-video --no-window --no-control --audio-dup " + bufFallback,
                    HideWindow = true,
                    ProbeMs = 1800
                };
            }
            return new ScrcpyLaunchPlan
            {
                Mode = modeName,
                PrimaryArgs = connFlag + " --no-video --no-window --no-control --audio-source=output " + bufPrimary,
                FallbackArgs = connFlag + " --no-video --no-window --no-control --audio-source=output --audio-codec=raw " + bufFallback,
                RescueArgs = connFlag + " --no-video --no-window --no-control --audio-source=playback " + bufPrimary,
                HideWindow = true,
                ProbeMs = 1800
            };
        }

        public bool Launch(ScrcpyLaunchPlan plan, bool resetAttempts = true)
        {
            Stop(true);
            _activePlan = plan;
            LastStderr = "";
            LastExitCode = 0;
            if (resetAttempts) _recoverAttempts = 0;

            if (_fsm.State != SessionState.Recovering)
            {
                _fsm.Transition(SessionState.Starting, "Launching scrcpy (" + plan.Mode + ")", plan.Mode, DisconnectReason.None);
            }

            string usedArgs = plan.PrimaryArgs;
            if (!TrySpawn(plan.PrimaryArgs, plan.ProbeMs) && !string.IsNullOrEmpty(plan.FallbackArgs) && plan.FallbackArgs != plan.PrimaryArgs)
            {
                AppLogger.Warn("Scrcpy", plan.Mode + " primary failed (code=" + LastExitCode + ") -> escalating to Safe H.264", LastStderr);
                usedArgs = plan.FallbackArgs;
                if (!TrySpawn(plan.FallbackArgs, plan.ProbeMs) && !string.IsNullOrEmpty(plan.RescueArgs))
                {
                    AppLogger.Warn("Scrcpy", plan.Mode + " fallback failed -> escalating to Rescue 720p", LastStderr);
                    usedArgs = plan.RescueArgs;
                    TrySpawn(plan.RescueArgs, plan.ProbeMs);
                }
            }

            if (IsRunning)
            {
                _hasWindow = usedArgs.IndexOf("--no-window", StringComparison.OrdinalIgnoreCase) < 0;
                _fsm.Transition(SessionState.Active, "scrcpy running (" + plan.Mode + ")", plan.Mode, DisconnectReason.None);
                if (_hasWindow && !plan.HideWindow && plan.Mode != "AppWindow")
                {
                    string ico = System.IO.Path.Combine(_adb.AppDir ?? ".", "assets", "SyncFrame.ico");
                    Win32Native.ApplyWindowIconAndChromeAsync(
                        delegate { return MainWindowHandle; },
                        delegate { return IsRunning; },
                        ico,
                        "#FF38BDF8");
                }
                return true;
            }

            _fsm.LastError = "scrcpy failed (" + plan.Mode + ", code=" + LastExitCode + "): " + LastStderr;
            AppLogger.Error("Scrcpy", _fsm.LastError);
            return false;
        }

        private bool TrySpawn(string args, int probeMs)
        {
            CleanupProcOnly();
            try
            {
                ProcessStartInfo psi = AdbRunner.NewHiddenPsi(_adb.ScrcpyPath, args, false, true);
                _proc = Process.Start(psi);
                if (_proc != null && _activePlan != null && (_activePlan.Mode == "DesktopAudio" || _activePlan.Mode == "Audio")) { try { _proc.PriorityClass = ProcessPriorityClass.AboveNormal; } catch { } }
                if (_proc == null) return false;
                Win32Native.AssignProcessToAppJob(_proc);
                _errTask = _proc.StandardError.ReadToEndAsync();
                if (probeMs > 0) Thread.Sleep(probeMs);
                if (!_proc.HasExited) return true;

                LastExitCode = _proc.ExitCode;
                LastStderr = CollectStderr();
                return false;
            }
            catch (Exception ex)
            {
                LastStderr = ex.Message;
                LastExitCode = -1;
                return false;
            }
        }

        public WatchdogOutcome PollWatchdog(string target)
        {
            if (_fsm.IsIntentionalShutdown) return WatchdogOutcome.IntentionalStop;
            if (IsRunning) return WatchdogOutcome.Running;

            LastExitCode = _proc != null ? SafeExitCode(_proc) : -1;
            LastStderr = CollectStderr();

            if (LastExitCode == 0)
            {
                _fsm.MarkUserIntentionalDisconnect("User closed scrcpy window");
                return WatchdogOutcome.UserClosed;
            }

            AppLogger.Warn("Watchdog", "Unexpected exit in " + _fsm.Mode + " (code=" + LastExitCode + ")", LastStderr);

            if (_recoverAttempts < 2 && _activePlan != null)
            {
                _recoverAttempts++;
                _fsm.Transition(SessionState.Recovering, "scrcpy crashed (code=" + LastExitCode + ")", _fsm.Mode, DisconnectReason.TransportError);
                _adb.EnsureConnected(target, true);

                ScrcpyLaunchPlan retryPlan = new ScrcpyLaunchPlan
                {
                    Mode = _activePlan.Mode,
                    PrimaryArgs = (_recoverAttempts == 1 && !string.IsNullOrEmpty(_activePlan.FallbackArgs)) ? _activePlan.FallbackArgs : _activePlan.RescueArgs,
                    FallbackArgs = _activePlan.RescueArgs,
                    RescueArgs = "",
                    ProbeMs = 450
                };
                if (!string.IsNullOrEmpty(retryPlan.PrimaryArgs) && Launch(retryPlan, false))
                {
                    return WatchdogOutcome.Recovered;
                }
            }

            _fsm.Transition(SessionState.Disconnecting, "Unrecoverable scrcpy failure (code=" + LastExitCode + ")", _fsm.Mode, DisconnectReason.ProcessCrash);
            return WatchdogOutcome.Failed;
        }

        public void TeardownVirtualDisplay(string target)
        {
            Stop(true);
            if (!string.IsNullOrWhiteSpace(target))
            {
                try { _adb.Shell(target, "pkill -INT -f com.genymobile.scrcpy.Server 2>/dev/null || true", 1200); } catch { }
                Thread.Sleep(550);
            }
        }

        public void Stop(bool markIntentional)
        {
            if (markIntentional && _fsm.State == SessionState.Active)
            {
                _fsm.MarkUserIntentionalDisconnect("Session stopped by SyncFrame");
            }
            StopRecording();
            CleanupProcOnly();
        }

        private void CleanupProcOnly()
        {
            Process p = _proc;
            _proc = null;
            bool hadWin = _hasWindow;
            _hasWindow = false;
            if (p == null) { _errTask = null; return; }
            try
            {
                if (!p.HasExited)
                {
                    bool closed = false;
                    if (hadWin)
                    {
                        try
                        {
                            p.Refresh();
                            if (p.MainWindowHandle != IntPtr.Zero && p.CloseMainWindow())
                            {
                                closed = p.WaitForExit(1400);
                            }
                        }
                        catch { }
                    }
                    if (!closed && !p.HasExited)
                    {
                        try { p.Kill(); } catch { }
                        try { p.WaitForExit(600); } catch { }
                    }
                }
            }
            catch { }
            finally
            {
                try { p.Dispose(); } catch { }
                _errTask = null;
            }
        }

        public bool StartRecording(string target, out string outFile)
        {
            outFile = "";
            if (IsRecording) return false;
            try
            {
                string recDir = Path.Combine(Win32Native.GetVideosPath(), "SyncFrameRecordings");
                if (!Directory.Exists(recDir)) Directory.CreateDirectory(recDir);
                outFile = Path.Combine(recDir, "SyncFrame_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".mkv");
                string connFlag = target.Contains(":") ? ("--tcpip=" + target) : ("-s " + target);
                string args = connFlag + " --no-playback --no-window --record=\"" + outFile + "\"";
                ProcessStartInfo psi = AdbRunner.NewHiddenPsi(_adb.ScrcpyPath, args, false, true);
                _recProc = Process.Start(psi);
                ActiveRecordingFile = outFile;
                AppLogger.Info("Recorder", "Started MKV recording: " + Path.GetFileName(outFile));
                return _recProc != null;
            }
            catch (Exception ex)
            {
                AppLogger.Exception("Recorder", ex);
                return false;
            }
        }

        public string StopRecording()
        {
            string saved = ActiveRecordingFile;
            if (_recProc == null) return "";
            try
            {
                if (!_recProc.HasExited)
                {
                    try { _recProc.CloseMainWindow(); } catch { }
                    if (!_recProc.WaitForExit(1500))
                    {
                        try { _recProc.Kill(); } catch { }
                        try { _recProc.WaitForExit(500); } catch { }
                    }
                }
                _recProc.Dispose();
            }
            catch { }
            _recProc = null;
            ActiveRecordingFile = "";
            return saved;
        }

        private string CollectStderr()
        {
            try
            {
                if (_errTask != null && _errTask.Wait(250) && !_errTask.IsFaulted)
                {
                    string s = (_errTask.Result ?? "").Trim();
                    return s.Length > 260 ? s.Substring(0, 260) + "..." : s;
                }
            }
            catch { }
            return "";
        }

        private static int SafeExitCode(Process p)
        {
            try { return p.HasExited ? p.ExitCode : 0; }
            catch { return -1; }
        }
    }
}
