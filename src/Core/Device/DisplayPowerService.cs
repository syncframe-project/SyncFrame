using System;
using System.Text.RegularExpressions;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Logging;
using SyncFrame.Core.Models;

namespace SyncFrame.Core.Device
{
    /// <summary>
    /// Idempotent physical display power &amp; anti-lock keep-awake controller (USB + Wi-Fi Battery).
    /// - Extends both `screen_off_timeout` and `lock_screen_lock_after_timeout` during active sessions and restores originals on exit.
    /// - Uses `cmd display power-off 0` (NEVER KEYCODE_SLEEP 223) so OLED stays dark while Wi-Fi, Audio &amp; Virtual Displays stay 100% awake.
    /// - Sends zero-side-effect userActivity keep-alive heartbeats &amp; verifies wakefulness before launching apps so Android NEVER locks to a gray screen.
    /// </summary>
    public class DisplayPowerService
    {
        private readonly AdbRunner _adb;
        private bool _panelBlankedBySyncFrame = false;
        private bool _keepAwakeActive = false;
        private string _savedScreenTimeout = "";
        private string _savedLockAfterTimeout = "";
        private string _savedStayOn = "";
        private string _savedBrightness = "";
        private bool _dimmedFallbackActive = false;

        public bool IsBlankedBySyncFrame { get { return _panelBlankedBySyncFrame; } }
        public bool IsKeepAwakeActive { get { return _keepAwakeActive; } }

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

            return r;
        }

        public DisplayPowerReading ReadCurrentState(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return new DisplayPowerReading();
            AdbResult r = _adb.Shell(target, "dumpsys power | grep -E 'mWakefulness=|Display Power:' | head -n 4", 2000);
            return ParsePowerState(r.Output);
        }

        public void AcquireSessionKeepAwake(string target)
        {
            if (_keepAwakeActive || string.IsNullOrWhiteSpace(target)) return;
            try
            {
                AdbResult rTo = _adb.Shell(target, "settings get system screen_off_timeout 2>/dev/null", 1500);
                string curTo = (rTo.Output ?? "").Trim();
                int parsedTo;
                if (int.TryParse(curTo, out parsedTo) && parsedTo >= 5000 && parsedTo < 1800000)
                    _savedScreenTimeout = curTo;

                AdbResult rLt = _adb.Shell(target, "settings get secure lock_screen_lock_after_timeout 2>/dev/null", 1500);
                string curLt = (rLt.Output ?? "").Trim();
                int parsedLt;
                if (int.TryParse(curLt, out parsedLt) && parsedLt >= 0 && parsedLt < 1800000)
                    _savedLockAfterTimeout = curLt;

                AdbResult rSo = _adb.Shell(target, "settings get global stay_on_while_plugged_in 2>/dev/null", 1500);
                string curSo = (rSo.Output ?? "").Trim();
                int parsedSo;
                if (int.TryParse(curSo, out parsedSo) && parsedSo >= 0 && parsedSo <= 7)
                    _savedStayOn = curSo;

                _adb.Shell(target,
                    "svc power stayon true 2>/dev/null; " +
                    "settings put system screen_off_timeout 1800000 2>/dev/null; " +
                    "settings put secure lock_screen_lock_after_timeout 1800000 2>/dev/null; " +
                    "dumpsys deviceidle whitelist +com.syncframe.link 2>/dev/null; true",
                    2400);
                _keepAwakeActive = true;
                AppLogger.Info("DisplayPower", "Session Keep-Awake guard active (timeout=" + (_savedScreenTimeout == "" ? "default" : _savedScreenTimeout) + "ms, lockAfter=" + (_savedLockAfterTimeout == "" ? "default" : _savedLockAfterTimeout) + "ms)");
            }
            catch { }
        }

        /// <summary>
        /// Periodic anti-lock heartbeat for Wi-Fi battery sessions:
        /// - Resets PowerManager user-activity timer via zero-side-effect `input keyevent 0` (KEYCODE_UNKNOWN)
        ///   so the device never enters Doze/Lock after 30s on battery!
        /// - If the device ever drifted to Dozing/Asleep, wakes it immediately and re-blanks Display #0 if Screen Off is enabled.
        /// </summary>
        public void PulseKeepAwakeAndEnforceBlank(string target, DeviceCapabilities caps, bool wantScreenOff)
        {
            if (string.IsNullOrWhiteSpace(target)) return;
            try
            {
                DisplayPowerReading cur = ReadCurrentState(target);
                bool asleep = (cur.IsAwake.HasValue && !cur.IsAwake.Value);
                if (asleep)
                {
                    _adb.Shell(target, "input keyevent 224 2>/dev/null; wm dismiss-keyguard 2>/dev/null; true", 1800);
                    if (wantScreenOff && caps != null && caps.HasDisplayPowerCmd)
                    {
                        _adb.Shell(target, "cmd display power-off 0 2>/dev/null || true", 1500);
                    }
                    return;
                }

                // Reset Android's inactivity/lock timer without typing or waking a powered-off display!
                _adb.Shell(target, "input keyevent 0 2>/dev/null || true", 1200);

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

        /// <summary>
        /// Guarantees Android is awake &amp; unlocked right before launching a new DeX AppWindow so it never shows a gray Keyguard screen.
        /// </summary>
        public void EnsureAwakeBeforeAppLaunch(string target, DeviceCapabilities caps, bool wantScreenOff)
        {
            if (string.IsNullOrWhiteSpace(target)) return;
            try
            {
                AcquireSessionKeepAwake(target);
                DisplayPowerReading cur = ReadCurrentState(target);
                if (cur.IsAwake.HasValue && !cur.IsAwake.Value)
                {
                    _adb.Shell(target, "input keyevent 224 2>/dev/null; wm dismiss-keyguard 2>/dev/null; true", 1800);
                    if (wantScreenOff && caps != null && caps.HasDisplayPowerCmd)
                    {
                        _adb.Shell(target, "cmd display power-off 0 2>/dev/null || true", 1500);
                    }
                }
                else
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
                    AdbResult r = _adb.Shell(target, "cmd display power-off 0 2>&1", 2000);
                    if (r.Success && r.Output.IndexOf("Exception", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        _panelBlankedBySyncFrame = true;
                        AppLogger.Info("DisplayPower", "Main panel powered off via cmd display power-off 0 (device stays awake)");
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

        public void RestoreSilentlyOnExit(string target, DeviceCapabilities caps)
        {
            if (string.IsNullOrWhiteSpace(target)) return;
            try
            {
                if (_keepAwakeActive)
                {
                    string restoreCmd = "";
                    if (!string.IsNullOrEmpty(_savedScreenTimeout))
                        restoreCmd += "settings put system screen_off_timeout " + _savedScreenTimeout + " 2>/dev/null; ";
                    if (!string.IsNullOrEmpty(_savedLockAfterTimeout))
                        restoreCmd += "settings put secure lock_screen_lock_after_timeout " + _savedLockAfterTimeout + " 2>/dev/null; ";
                    if (!string.IsNullOrEmpty(_savedStayOn))
                        restoreCmd += "settings put global stay_on_while_plugged_in " + _savedStayOn + " 2>/dev/null; ";
                    else
                        restoreCmd += "svc power stayon false 2>/dev/null; ";
                    _adb.Shell(target, restoreCmd + "true", 2000);
                    _keepAwakeActive = false;
                }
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
            }
            catch { }
        }
    }
}
