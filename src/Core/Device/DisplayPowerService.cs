using System;
using System.Text.RegularExpressions;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Logging;
using SyncFrame.Core.Models;

namespace SyncFrame.Core.Device
{
    /// <summary>
    /// Idempotent physical display power controller.
    /// Reads real wakefulness & Display Power state first, NEVER sends blind toggle KEYCODE_POWER (26).
    /// </summary>
    public class DisplayPowerService
    {
        private readonly AdbRunner _adb;
        private bool _panelBlankedBySyncFrame = false;

        public bool IsBlankedBySyncFrame { get { return _panelBlankedBySyncFrame; } }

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

        public bool SetPanelPower(string target, bool turnOn, DeviceCapabilities caps)
        {
            if (string.IsNullOrWhiteSpace(target)) return false;

            DisplayPowerReading cur = ReadCurrentState(target);
            if (!turnOn && cur.IsPanelOn.HasValue && !cur.IsPanelOn.Value && _panelBlankedBySyncFrame)
            {
                return true; // Idempotent: already off
            }
            if (turnOn && cur.IsPanelOn.HasValue && cur.IsPanelOn.Value && !_panelBlankedBySyncFrame)
            {
                return true; // Idempotent: already on
            }

            bool hasDisplayCmd = caps != null && caps.HasDisplayPowerCmd;
            if (!turnOn)
            {
                if (hasDisplayCmd)
                {
                    AdbResult r = _adb.Shell(target, "cmd display power-off 0 2>&1", 2000);
                    if (r.Success && r.Output.IndexOf("Exception", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        _panelBlankedBySyncFrame = true;
                        AppLogger.Info("DisplayPower", "Main panel powered off via cmd display power-off 0");
                        return true;
                    }
                }
                // Explicit SET-sleep (KEYCODE_SLEEP=223), never blind toggle 26
                _adb.Shell(target, "input keyevent 223", 1800);
                _panelBlankedBySyncFrame = true;
                AppLogger.Info("DisplayPower", "Main panel put to sleep via KEYCODE_SLEEP (223)");
                return true;
            }
            else
            {
                if (hasDisplayCmd)
                {
                    _adb.Shell(target, "cmd display power-reset 0 2>/dev/null; cmd display power-on 0 2>/dev/null || true", 2000);
                }
                // Explicit SET-wakeup (KEYCODE_WAKEUP=224) only if user explicitly asked to turn screen on
                _adb.Shell(target, "input keyevent 224", 1800);
                _panelBlankedBySyncFrame = false;
                AppLogger.Info("DisplayPower", "Main panel restored/woken");
                return true;
            }
        }

        /// <summary>
        /// Restores physical phone Display #0 size/density to factory defaults without touching user settings.
        /// Prevents Android 15/16/17 Virtual Display sessions from leaving home screen widgets scaled/distorted.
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

        /// Zero-footprint restore on exit without causing unwanted wake flash if screen was merely power-off'd.
        /// </summary>
        public void RestoreSilentlyOnExit(string target, DeviceCapabilities caps)
        {
            if (!_panelBlankedBySyncFrame || string.IsNullOrWhiteSpace(target)) return;
            try
            {
                if (caps != null && caps.HasDisplayPowerCmd)
                {
                    _adb.Shell(target, "cmd display power-reset 0 2>/dev/null || true", 1800);
                }
                _panelBlankedBySyncFrame = false;
            }
            catch { }
        }
    }
}
