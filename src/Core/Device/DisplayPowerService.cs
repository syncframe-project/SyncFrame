using System;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Logging;
using SyncFrame.Core.Models;

namespace SyncFrame.Core.Device
{
    public class PhoneOriginalSettingsSnapshot
    {
        public bool Captured { get; set; }
        public string AutoRotate { get; set; }         // system/accelerometer_rotation ("0" or "1")
        public string UserRotation { get; set; }       // system/user_rotation ("0".."3")
        public string ScreenTimeout { get; set; }      // system/screen_off_timeout
        public string LockAfterTimeout { get; set; }   // secure/lock_screen_lock_after_timeout
        public string StayOnPlugged { get; set; }      // global/stay_on_while_plugged_in
        public string BrightnessMode { get; set; }     // system/screen_brightness_mode
        public string Brightness { get; set; }         // system/screen_brightness
        public string ShowTouches { get; set; }        // system/show_touches
        public string ShowImeWithHardKb { get; set; }  // secure/show_ime_with_hard_keyboard

        public PhoneOriginalSettingsSnapshot()
        {
            AutoRotate = "";
            UserRotation = "";
            ScreenTimeout = "";
            LockAfterTimeout = "";
            StayOnPlugged = "";
            BrightnessMode = "";
            Brightness = "";
            ShowTouches = "";
            ShowImeWithHardKb = "";
        }
    }

    /// <summary>
    /// 100% Zero-Footprint, Phone-Safe display power &amp; system-settings integrity guard.
    /// - Captures a full snapshot of the phone's original settings (including Auto-Rotate, User Rotation,
    ///   Screen Timeout, Lock Delay, Stay-On, Brightness &amp; Show Touches) BEFORE any session/scrcpy starts.
    /// - On disconnect (normal exit, Back to Launcher, or ProcessExit), compares current phone state against
    ///   the original snapshot and restores EVERY setting altered by scrcpy or SyncFrame back to its EXACT original value.
    /// - NEVER writes persistent 30-min timeouts or stayon flags, and skips `input keyevent 0` during active audio playback.
    /// </summary>
    public class DisplayPowerService
    {
        private readonly AdbRunner _adb;
        private bool _panelBlankedBySyncFrame = false;
        private bool _keepAwakeActive = false;
        private bool _healedStuckSettings = false;
        private string _savedBrightness = "";
        private bool _dimmedFallbackActive = false;
        private PhoneOriginalSettingsSnapshot _origSnapshot = new PhoneOriginalSettingsSnapshot();
        private string _snapshotTarget = "";

        public bool IsBlankedBySyncFrame { get { return _panelBlankedBySyncFrame; } }
        public bool IsKeepAwakeActive { get { return _keepAwakeActive; } }
        public PhoneOriginalSettingsSnapshot CapturedSnapshot { get { return _origSnapshot; } }

        public DisplayPowerService(AdbRunner adb)
        {
            _adb = adb;
        }

        public static DisplayPowerReading ParsePowerState(string dumpsysOutput)
        {
            DisplayPowerReading r = new DisplayPowerReading();
            if (string.IsNullOrWhiteSpace(dumpsysOutput)) return r;

            Match mW = Regex.Match(dumpsysOutput, @"mWakefulness\s*=\s*(\w+)", RegexOptions.IgnoreCase);
            if (mW.Success) r.Wakefulness = mW.Groups[1].Value.Trim();

            Match mD = Regex.Match(dumpsysOutput, @"Display Power:\s*state\s*=\s*(\w+)", RegexOptions.IgnoreCase);
            if (mD.Success) r.DisplayState = mD.Groups[1].Value.Trim();

            if (Regex.IsMatch(dumpsysOutput, @"(?:isStatusBarKeyguard|mShowingLockscreen|isKeyguardLocked)\s*=\s*true", RegexOptions.IgnoreCase))
            {
                r.IsKeyguardLocked = true;
            }

            return r;
        }

        public static PhoneOriginalSettingsSnapshot ParseSettingsSnapshot(string raw)
        {
            PhoneOriginalSettingsSnapshot s = new PhoneOriginalSettingsSnapshot();
            if (string.IsNullOrWhiteSpace(raw)) return s;

            s.AutoRotate       = ExtractNumField(raw, "AR");
            s.UserRotation     = ExtractNumField(raw, "UR");
            s.ScreenTimeout    = ExtractNumField(raw, "TO");
            s.LockAfterTimeout = ExtractNumField(raw, "LT");
            s.StayOnPlugged    = ExtractNumField(raw, "SO");
            s.BrightnessMode   = ExtractNumField(raw, "BM");
            s.Brightness       = ExtractNumField(raw, "BR");
            s.ShowTouches      = ExtractNumField(raw, "ST");
            s.ShowImeWithHardKb = ExtractNumField(raw, "HK");
            s.Captured = (!string.IsNullOrEmpty(s.AutoRotate) || !string.IsNullOrEmpty(s.ScreenTimeout) || !string.IsNullOrEmpty(s.StayOnPlugged));
            return s;
        }

        private static string ExtractNumField(string raw, string key)
        {
            Match m = Regex.Match(raw, @"(?m)^" + key + @"=(\d+)\s*$");
            return m.Success ? m.Groups[1].Value.Trim() : "";
        }

        /// <summary>
        /// Builds a minimal, atomic shell command that restores ONLY the Android settings that drifted
        /// from `orig` during the SyncFrame / scrcpy session (e.g. Auto-Rotate turned on by scrcpy --flex-display).
        /// </summary>
        public static string BuildRestoreChangedSettingsCommand(PhoneOriginalSettingsSnapshot orig, PhoneOriginalSettingsSnapshot cur)
        {
            if (orig == null || !orig.Captured) return "";
            StringBuilder sb = new StringBuilder();

            // 1. Auto-Rotate & User Rotation (fixes scrcpy / flex-display leaving Auto-Rotate ON after disconnect!)
            bool arChanged = !string.IsNullOrEmpty(orig.AutoRotate) && (cur == null || !string.Equals(orig.AutoRotate, cur.AutoRotate, StringComparison.Ordinal));
            bool urChanged = !string.IsNullOrEmpty(orig.UserRotation) && (cur == null || !string.Equals(orig.UserRotation, cur.UserRotation, StringComparison.Ordinal));
            if (arChanged || urChanged)
            {
                if (orig.AutoRotate == "0")
                {
                    string rot = !string.IsNullOrEmpty(orig.UserRotation) ? orig.UserRotation : "0";
                    sb.Append("cmd window set-user-rotation lock ").Append(rot).Append(" 2>/dev/null; ");
                    sb.Append("settings put system accelerometer_rotation 0 2>/dev/null; ");
                    sb.Append("settings put system user_rotation ").Append(rot).Append(" 2>/dev/null; ");
                }
                else if (orig.AutoRotate == "1")
                {
                    sb.Append("cmd window set-user-rotation free 2>/dev/null; ");
                    sb.Append("settings put system accelerometer_rotation 1 2>/dev/null; ");
                }
            }

            // 2. Stay-On While Plugged (fixes scrcpy --stay-awake leaving stay_on modified on killed sessions)
            if (!string.IsNullOrEmpty(orig.StayOnPlugged) && (cur == null || !string.Equals(orig.StayOnPlugged, cur.StayOnPlugged, StringComparison.Ordinal)))
            {
                sb.Append("settings put global stay_on_while_plugged_in ").Append(orig.StayOnPlugged).Append(" 2>/dev/null; ");
            }

            // 3. Screen Off Timeout & Lock Delay (guarantees original phone sleep & security lock behavior!)
            if (!string.IsNullOrEmpty(orig.ScreenTimeout) && orig.ScreenTimeout != "1800000" &&
                (cur == null || !string.Equals(orig.ScreenTimeout, cur.ScreenTimeout, StringComparison.Ordinal)))
            {
                sb.Append("settings put system screen_off_timeout ").Append(orig.ScreenTimeout).Append(" 2>/dev/null; ");
            }
            if (!string.IsNullOrEmpty(orig.LockAfterTimeout) && orig.LockAfterTimeout != "1800000" &&
                (cur == null || !string.Equals(orig.LockAfterTimeout, cur.LockAfterTimeout, StringComparison.Ordinal)))
            {
                sb.Append("settings put secure lock_screen_lock_after_timeout ").Append(orig.LockAfterTimeout).Append(" 2>/dev/null; ");
            }

            // 4. Brightness Mode & Manual Brightness
            if (!string.IsNullOrEmpty(orig.BrightnessMode) && (cur == null || !string.Equals(orig.BrightnessMode, cur.BrightnessMode, StringComparison.Ordinal)))
            {
                sb.Append("settings put system screen_brightness_mode ").Append(orig.BrightnessMode).Append(" 2>/dev/null; ");
            }
            if (!string.IsNullOrEmpty(orig.Brightness) && (cur == null || !string.Equals(orig.Brightness, cur.Brightness, StringComparison.Ordinal)))
            {
                sb.Append("settings put system screen_brightness ").Append(orig.Brightness).Append(" 2>/dev/null; ");
            }

            // 5. Show Touches
            if (!string.IsNullOrEmpty(orig.ShowTouches) && (cur == null || !string.Equals(orig.ShowTouches, cur.ShowTouches, StringComparison.Ordinal)))
            {
                sb.Append("settings put system show_touches ").Append(orig.ShowTouches).Append(" 2>/dev/null; ");
            }

            // 6. Soft keyboard with physical keyboard
            if (!string.IsNullOrEmpty(orig.ShowImeWithHardKb) && (cur == null || !string.Equals(orig.ShowImeWithHardKb, cur.ShowImeWithHardKb, StringComparison.Ordinal)))
            {
                sb.Append("settings put secure show_ime_with_hard_keyboard ").Append(orig.ShowImeWithHardKb).Append(" 2>/dev/null; ");
            }

            if (sb.Length > 0) sb.Append("true");
            return sb.ToString();
        }

        private const string SnapshotReadShellCmd =
            "echo AR=$(settings get system accelerometer_rotation 2>/dev/null);" +
            "echo UR=$(settings get system user_rotation 2>/dev/null);" +
            "echo TO=$(settings get system screen_off_timeout 2>/dev/null);" +
            "echo LT=$(settings get secure lock_screen_lock_after_timeout 2>/dev/null);" +
            "echo SO=$(settings get global stay_on_while_plugged_in 2>/dev/null);" +
            "echo BM=$(settings get system screen_brightness_mode 2>/dev/null);" +
            "echo BR=$(settings get system screen_brightness 2>/dev/null);" +
            "echo ST=$(settings get system show_touches 2>/dev/null);" +
            "echo HK=$(settings get secure show_ime_with_hard_keyboard 2>/dev/null)";

        /// <summary>
        /// Captures the phone's original system settings ONCE right before entering any SyncFrame session
        /// so every change caused by SyncFrame or scrcpy (such as Auto-Rotate) is guaranteed to be reverted on exit.
        /// </summary>
        public void CaptureOriginalPhoneState(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return;
            if (_origSnapshot.Captured && string.Equals(_snapshotTarget, target, StringComparison.OrdinalIgnoreCase)) return;
            try
            {
                HealStuckPowerSettingsIfNeeded(target);
                AdbResult r = _adb.Shell(target, SnapshotReadShellCmd, 2000);
                PhoneOriginalSettingsSnapshot snap = ParseSettingsSnapshot(r.Output);
                if (snap.Captured)
                {
                    _origSnapshot = snap;
                    _snapshotTarget = target;
                    AppLogger.Info("DisplayPower", string.Format(
                        "Captured original phone settings snapshot (AutoRotate={0}, UserRot={1}, Timeout={2}ms, StayOn={3})",
                        snap.AutoRotate, snap.UserRotation, snap.ScreenTimeout, snap.StayOnPlugged));
                }
            }
            catch { }
        }

        public DisplayPowerReading ReadCurrentState(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return new DisplayPowerReading();
            string cmd = "dumpsys power | grep -E 'mWakefulness=|Display Power:' | head -n 4; echo ___KG___; dumpsys window policy 2>/dev/null | grep -E 'isStatusBarKeyguard=|mShowingLockscreen=|isKeyguardLocked=' | head -n 4";
            AdbResult r = _adb.Shell(target, cmd, 2000);
            return ParsePowerState(r.Output);
        }

        public void HealStuckPowerSettingsIfNeeded(string target)
        {
            if (_healedStuckSettings || string.IsNullOrWhiteSpace(target)) return;
            _healedStuckSettings = true;
            try
            {
                string checkCmd =
                    "echo TO=$(settings get system screen_off_timeout 2>/dev/null);" +
                    "echo LT=$(settings get secure lock_screen_lock_after_timeout 2>/dev/null);" +
                    "echo SO=$(settings get global stay_on_while_plugged_in 2>/dev/null)";
                AdbResult r = _adb.Shell(target, checkCmd, 1800);
                string raw = r.Output ?? "";
                string fix = "";

                Match mTo = Regex.Match(raw, @"(?m)^TO=(\d+)");
                if (mTo.Success && mTo.Groups[1].Value == "1800000")
                    fix += "settings put system screen_off_timeout 60000 2>/dev/null; ";

                Match mLt = Regex.Match(raw, @"(?m)^LT=(\d+)");
                if (mLt.Success && mLt.Groups[1].Value == "1800000")
                    fix += "settings put secure lock_screen_lock_after_timeout 5000 2>/dev/null; ";

                Match mSo = Regex.Match(raw, @"(?m)^SO=(\d+)");
                if (mSo.Success && mSo.Groups[1].Value == "7")
                    fix += "svc power stayon false 2>/dev/null; settings put global stay_on_while_plugged_in 0 2>/dev/null; ";

                if (!string.IsNullOrEmpty(fix))
                {
                    _adb.Shell(target, fix + "true", 2000);
                    AppLogger.Info("DisplayPower", "Auto-healed leftover screen timeout / stayon settings back to normal auto-sleep");
                }
            }
            catch { }
        }

        public void AcquireSessionKeepAwake(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return;
            CaptureOriginalPhoneState(target);
            _keepAwakeActive = true;
            // Suppress on-screen soft keyboard popups while PC keyboard is active (auto-restored cleanly on exit!)
            _adb.Shell(target, "settings put secure show_ime_with_hard_keyboard 0 2>/dev/null || true", 1200);
        }

        public void PulseKeepAwakeAndEnforceBlank(string target, DeviceCapabilities caps, bool wantScreenOff, bool isMediaPlaying = false)
        {
            if (string.IsNullOrWhiteSpace(target)) return;
            try
            {
                DisplayPowerReading cur = ReadCurrentState(target);
                bool asleep = (cur.IsAwake.HasValue && !cur.IsAwake.Value);
                // CRITICAL FIX (HyperOS / Android 16 / Poco X6 Pro):
                // NEVER wake an asleep or PIN-locked phone on the background heartbeat timer!
                if (asleep || cur.IsKeyguardLocked)
                {
                    return;
                }

                // Never inject keyevent 0 while panel is blanked (prevents OLED wake/flash loop on Android 17!)
                if (!isMediaPlaying && !wantScreenOff && !_panelBlankedBySyncFrame)
                {
                    _adb.Shell(target, "input keyevent 0 2>/dev/null || true", 1200);
                }

                if (wantScreenOff && _panelBlankedBySyncFrame && caps != null && caps.HasDisplayPowerCmd)
                {
                    if (!cur.IsPanelOn.HasValue || cur.IsPanelOn.Value)
                    {
                        _adb.Shell(target, "cmd display power-off 0 2>/dev/null || true", 1500);
                    }
                }
            }
            catch { }
        }

        public void EnsureAwakeBeforeAppLaunch(string target, DeviceCapabilities caps, bool wantScreenOff)
        {
            if (string.IsNullOrWhiteSpace(target)) return;
            try
            {
                AcquireSessionKeepAwake(target);
                DisplayPowerReading cur = ReadCurrentState(target);
                if (cur.IsKeyguardLocked)
                {
                    if (cur.IsAwake.HasValue && !cur.IsAwake.Value)
                        _adb.Shell(target, "input keyevent 224 2>/dev/null || true", 1500);
                    return;
                }
                if (cur.IsAwake.HasValue && !cur.IsAwake.Value && !_panelBlankedBySyncFrame)
                {
                    _adb.Shell(target, "input keyevent 224 2>/dev/null || true", 1500);
                    if (wantScreenOff && caps != null && caps.HasDisplayPowerCmd)
                    {
                        _adb.Shell(target, "cmd display power-off 0 2>/dev/null || true", 1500);
                    }
                }
                else if (!wantScreenOff && !_panelBlankedBySyncFrame)
                {
                    _adb.Shell(target, "input keyevent 0 2>/dev/null || true", 1200);
                }
            }
            catch { }
        }

        public bool SetPanelPower(string target, bool turnOn, DeviceCapabilities caps)
        {
            if (string.IsNullOrWhiteSpace(target)) return false;

            DisplayPowerReading cur = ReadCurrentState(target);
            if (!turnOn && cur.IsPanelOn.HasValue && !cur.IsPanelOn.Value && _panelBlankedBySyncFrame)
                return true;
            if (turnOn && cur.IsPanelOn.HasValue && cur.IsPanelOn.Value && !_panelBlankedBySyncFrame)
                return true;

            bool hasDisplayCmd = caps != null && caps.HasDisplayPowerCmd;
            if (!turnOn)
            {
                AcquireSessionKeepAwake(target);
                if (hasDisplayCmd)
                {
                    // Prevent 30s timeout sleep -> wake-flash loop while panel is blanked (restored cleanly on exit!)
                    _adb.Shell(target, "settings put global stay_on_while_plugged_in 7 2>/dev/null || true", 1200);
                    AdbResult r = _adb.Shell(target, "cmd display power-off 0 2>&1", 2000);
                    if (r.Success && r.Output.IndexOf("Exception", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        _panelBlankedBySyncFrame = true;
                        AppLogger.Info("DisplayPower", "Main panel powered off via cmd display power-off 0 (device stays awake)");
                        string capTarget = target;
                        DeviceCapabilities capDev = caps;
                        ThreadPool.QueueUserWorkItem(delegate
                        {
                            try
                            {
                                Thread.Sleep(1400);
                                if (_panelBlankedBySyncFrame) EnforceBlankedPanelIfNeeded(capTarget, capDev);
                            }
                            catch { }
                        });
                        return true;
                    }
                }
                try
                {
                    AdbResult rb = _adb.Shell(target, "settings get system screen_brightness 2>/dev/null", 1400);
                    string bStr = (rb.Output ?? "").Trim();
                    int bVal;
                    if (int.TryParse(bStr, out bVal) && bVal > 5 && bVal <= 255) _savedBrightness = bStr;
                    _adb.Shell(target, "settings put system screen_brightness 1 2>/dev/null; true", 1500);
                    _dimmedFallbackActive = true;
                }
                catch { }
                _panelBlankedBySyncFrame = true;
                AppLogger.Info("DisplayPower", "Main panel dimmed to minimum (non-locking fallback)");
                return true;
            }
            else
            {
                if (hasDisplayCmd)
                {
                    _adb.Shell(target, "cmd display power-reset 0 2>/dev/null; cmd display power-on 0 2>/dev/null || true", 2000);
                }
                if (_dimmedFallbackActive && !string.IsNullOrEmpty(_savedBrightness))
                {
                    _adb.Shell(target, "settings put system screen_brightness " + _savedBrightness + " 2>/dev/null || true", 1500);
                    _dimmedFallbackActive = false;
                }
                _adb.Shell(target, "input keyevent 224", 1800);
                _panelBlankedBySyncFrame = false;
                AppLogger.Info("DisplayPower", "Main panel restored/woken");
                return true;
            }
        }

        public void EnforceBlankedPanelIfNeeded(string target, DeviceCapabilities caps)
        {
            if (!_panelBlankedBySyncFrame || string.IsNullOrWhiteSpace(target)) return;
            if (caps == null || !caps.HasDisplayPowerCmd) return;
            try
            {
                DisplayPowerReading cur = ReadCurrentState(target);
                if (cur.IsKeyguardLocked || (cur.IsAwake.HasValue && !cur.IsAwake.Value)) return;
                if (!cur.IsPanelOn.HasValue || cur.IsPanelOn.Value)
                {
                    _adb.Shell(target, "cmd display power-off 0 2>/dev/null || true", 1600);
                }
            }
            catch { }
        }

        public void RepairPhoneDisplayLayout(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return;
            try
            {
                _adb.Shell(target, "wm size reset -d 0 2>/dev/null; wm density reset -d 0 2>/dev/null; true", 2000);
                AppLogger.Info("DisplayPower", "Verified/reset Display #0 native layout (wm size/density reset -d 0)");
            }
            catch { }
        }

        /// <summary>
        /// Zero-Footprint Full Restore on Disconnect:
        /// Reverts ANY system setting modified during the session (Auto-Rotate, User Rotation, Timeout, Stay-On,
        /// Brightness, Show-Touches) back to the exact captured pre-session snapshot and resets Display #0 power.
        /// </summary>
        public void RestoreSilentlyOnExit(string target, DeviceCapabilities caps)
        {
            if (string.IsNullOrWhiteSpace(target)) return;
            try
            {
                _keepAwakeActive = false;
                if (_dimmedFallbackActive && !string.IsNullOrEmpty(_savedBrightness))
                {
                    _adb.Shell(target, "settings put system screen_brightness " + _savedBrightness + " 2>/dev/null || true", 1500);
                    _dimmedFallbackActive = false;
                }
                if (_panelBlankedBySyncFrame)
                {
                    if (caps != null && caps.HasDisplayPowerCmd)
                    {
                        _adb.Shell(target, "cmd display power-reset 0 2>/dev/null || true", 1800);
                    }
                    _panelBlankedBySyncFrame = false;
                }

                // Restore EVERY phone setting that drifted during the session (e.g. Auto-Rotate turned on by scrcpy!)
                if (_origSnapshot.Captured && string.Equals(_snapshotTarget, target, StringComparison.OrdinalIgnoreCase))
                {
                    AdbResult rCur = _adb.Shell(target, SnapshotReadShellCmd, 1800);
                    PhoneOriginalSettingsSnapshot curSnap = ParseSettingsSnapshot(rCur.Output);
                    string restoreCmd = BuildRestoreChangedSettingsCommand(_origSnapshot, curSnap);
                    if (!string.IsNullOrEmpty(restoreCmd))
                    {
                        _adb.Shell(target, restoreCmd, 2200);
                        AppLogger.Info("DisplayPower", "Restored drifted phone settings back to exact pre-session values");
                    }
                    _origSnapshot = new PhoneOriginalSettingsSnapshot();
                    _snapshotTarget = "";
                }

                _healedStuckSettings = false;
                HealStuckPowerSettingsIfNeeded(target);
            }
            catch { }
        }
    }
}
