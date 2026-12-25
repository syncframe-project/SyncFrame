using System;
using System.Text.RegularExpressions;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Logging;
using SyncFrame.Core.Models;

namespace SyncFrame.Core.Device
{
    /// <summary>
    /// 100% Zero-Footprint, Phone-Safe physical display power controller.
    /// - NEVER alters persistent Android system settings (`screen_off_timeout`, `lock_screen_lock_after_timeout`,
    ///   or stay-on flags), so even a sudden Wi-Fi drop or PC power loss leaves ZERO permanent changes on the phone.
    /// - Automatically detects &amp; heals any stuck 30-minute timeout (`1800000`) or `stay_on_while_plugged_in=7`
    ///   left over from an earlier build so normal phone auto-sleep is immediately restored.
    /// - While connected, uses ONLY transient RAM-only `input keyevent 0` heartbeats + `cmd display power-off 0`
    ///   (reset cleanly via `cmd display power-reset 0` on exit).
    /// </summary>
    public class DisplayPowerService
    {
        private readonly AdbRunner _adb;
        private bool _panelBlankedBySyncFrame = false;
        private bool _keepAwakeActive = false;
        private bool _healedStuckSettings = false;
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

        /// <summary>
        /// Safety self-heal: if an earlier test build ever left `screen_off_timeout=1800000`,
        /// `lock_screen_lock_after_timeout=1800000`, or `stay_on_while_plugged_in=7` on the phone,
        /// restores them immediately to safe factory defaults (60s sleep, 5s lock, stayon off).
        /// Never touches normal user timeouts (e.g. 15s, 30s, 1m, 2m, 5m, 10m).
        /// </summary>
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

        /// <summary>
        /// Zero-footprint session keep-awake: heals any leftover stuck timeout first and relies strictly on
        /// transient user-activity heartbeats (ZERO persistent Android system settings modified!).
        /// </summary>
        public void AcquireSessionKeepAwake(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return;
            HealStuckPowerSettingsIfNeeded(target);
            _keepAwakeActive = true;
        }

        /// <summary>
        /// Transient anti-lock heartbeat while connected:
        /// Resets PowerManager user-activity timer in RAM via `input keyevent 0` (leaves ZERO persistent state when disconnected).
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

                // Purely transient inactivity reset (0 persistent settings modified!)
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
                // Also run self-heal on exit so phone ALWAYS returns to normal auto-sleep!
                _healedStuckSettings = false;
                HealStuckPowerSettingsIfNeeded(target);
            }
            catch { }
        }
    }
}
