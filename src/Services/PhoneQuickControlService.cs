using System;
using System.Text.RegularExpressions;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Models;

namespace SyncFrame.Services
{
    public class QuickControlState
    {
        public bool WifiOn { get; set; }
        public bool BluetoothOn { get; set; }
        public bool DndOn { get; set; }
        public int Brightness { get; set; }
        public int VolumeCur { get; set; }
        public int VolumeMax { get; set; }
        public bool IsLocked { get; set; }

        public QuickControlState()
        {
            Brightness = 128;
            VolumeCur = 8;
            VolumeMax = 15;
        }
    }

    public class PhoneQuickControlService
    {
        private readonly AdbRunner _adb;

        public PhoneQuickControlService(AdbRunner adb)
        {
            _adb = adb;
        }

        public QuickControlState ReadState(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return new QuickControlState();
            string cmd =
                "echo W=$(settings get global wifi_on 2>/dev/null);" +
                "echo B=$(settings get global bluetooth_on 2>/dev/null);" +
                "echo BR=$(settings get system screen_brightness 2>/dev/null);" +
                "echo DND=$(settings get global zen_mode 2>/dev/null);" +
                "echo VOL=$(cmd media_session volume --stream 3 --get 2>/dev/null);" +
                "dumpsys window policy 2>/dev/null | grep -m 1 'isKeyguardShowing'";
            AdbResult r = _adb.Shell(target, cmd, 2400);
            return Parse(r.Output);
        }

        public static QuickControlState Parse(string raw)
        {
            QuickControlState st = new QuickControlState();
            if (string.IsNullOrWhiteSpace(raw)) return st;

            Match mw = Regex.Match(raw, @"(?m)^W=([01])");
            if (mw.Success) st.WifiOn = (mw.Groups[1].Value == "1");

            Match mb = Regex.Match(raw, @"(?m)^B=([01])");
            if (mb.Success) st.BluetoothOn = (mb.Groups[1].Value == "1");

            Match mbr = Regex.Match(raw, @"(?m)^BR=(\d+)");
            int br;
            if (mbr.Success && int.TryParse(mbr.Groups[1].Value, out br)) st.Brightness = Math.Max(1, Math.Min(255, br));

            Match mdnd = Regex.Match(raw, @"(?m)^DND=(\d+)");
            int dnd;
            if (mdnd.Success && int.TryParse(mdnd.Groups[1].Value, out dnd)) st.DndOn = (dnd > 0);

            Match mvol = Regex.Match(raw, @"volume is (\d+) in range \[\d+\.\.(\d+)\]");
            int vc, vm;
            if (mvol.Success && int.TryParse(mvol.Groups[1].Value, out vc) && int.TryParse(mvol.Groups[2].Value, out vm))
            {
                st.VolumeCur = vc;
                st.VolumeMax = Math.Max(1, vm);
            }

            st.IsLocked = raw.IndexOf("isKeyguardShowing=true", StringComparison.OrdinalIgnoreCase) >= 0;
            return st;
        }

        public void SetWifi(string target, bool on) { _adb.RunShellAsync(target, "svc wifi " + (on ? "enable" : "disable")); }
        public void SetBluetooth(string target, bool on) { _adb.RunShellAsync(target, "svc bluetooth " + (on ? "enable" : "disable")); }
        public void SetDnd(string target, bool on) { _adb.RunShellAsync(target, "cmd notification set_dnd " + (on ? "priority" : "off")); }
        public void SetBrightness(string target, int val) { _adb.RunShellAsync(target, "settings put system screen_brightness " + Math.Max(1, Math.Min(255, val))); }
        public void SetVolume(string target, int val) { _adb.RunShellAsync(target, "cmd media_session volume --stream 3 --set " + Math.Max(0, val)); }
    }
}
