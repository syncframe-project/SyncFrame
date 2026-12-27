using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Models;

namespace SyncFrame.Core.Device
{
    public class DeviceProfiler
    {
        private readonly AdbRunner _adb;
        private ScrcpyCapabilities _scrcpyCaps;
        private DeviceCapabilities _cachedDevice;

        public DeviceProfiler(AdbRunner adb)
        {
            _adb = adb;
        }

        public ScrcpyCapabilities DetectScrcpyCapabilities(bool force = false)
        {
            if (!force && _scrcpyCaps != null) return _scrcpyCaps;
            ScrcpyCapabilities caps = new ScrcpyCapabilities();
            if (!File.Exists(_adb.ScrcpyPath))
            {
                _scrcpyCaps = caps;
                return caps;
            }
            try
            {
                string verOut = RunScrcpyMeta("--version");
                Match vm = Regex.Match(verOut, @"scrcpy\s+([0-9]+(?:\.[0-9]+)+)");
                if (vm.Success) caps.Version = vm.Groups[1].Value;

                string helpOut = RunScrcpyMeta("--help");
                if (!string.IsNullOrEmpty(helpOut))
                {
                    caps.HasUhid = helpOut.Contains("--keyboard=");
                    caps.HasNewDisplay = helpOut.Contains("--new-display");
                    caps.HasNoWindow = helpOut.Contains("--no-window");
                    caps.HasH265 = helpOut.Contains("h265");
                    caps.HasCameraSource = helpOut.Contains("--video-source");
                    caps.HasVdName = helpOut.Contains("--vd-name");
                    caps.HasNoVdDestroy = helpOut.Contains("--no-vd-destroy-content");
                    caps.HasNoVdSysDec = helpOut.Contains("--no-vd-system-decorations");
                    caps.HasKeepActive = helpOut.Contains("--keep-active");
                    caps.HasFlexDisplay = helpOut.Contains("--flex-display");
                    caps.HasListApps = helpOut.Contains("--list-apps");
                    caps.HasDisplayImePolicy = helpOut.Contains("--display-ime-policy");
                    caps.HasGamepadUhid = helpOut.Contains("--gamepad=");
                    caps.HasMouseUhid = helpOut.Contains("--mouse=");
                    caps.HasVdDesktopMode = helpOut.Contains("--vd-desktop-mode");
                    caps.HasPushTarget = helpOut.Contains("--push-target");
                }
            }
            catch { }
            _scrcpyCaps = caps;
            return caps;
        }

        private string RunScrcpyMeta(string args)
        {
            try
            {
                ProcessStartInfo psi = AdbRunner.NewHiddenPsi(_adb.ScrcpyPath, args, true, true);
                using (Process p = Process.Start(psi))
                {
                    if (p == null) return "";
                    string o = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(2500);
                    return o ?? "";
                }
            }
            catch { return ""; }
        }

        public DeviceCapabilities ProbeDevice(string target, bool force = false)
        {
            if (string.IsNullOrWhiteSpace(target)) return new DeviceCapabilities();
            if (!force && _cachedDevice != null && _cachedDevice.Detected &&
                string.Equals(_cachedDevice.Target, target, StringComparison.OrdinalIgnoreCase))
            {
                return _cachedDevice;
            }

            ScrcpyCapabilities sc = DetectScrcpyCapabilities(false);
            string probeCmd =
                "echo M=$(getprop ro.product.marketname);" +
                "echo D=$(getprop ro.product.model);" +
                "echo B=$(getprop ro.product.brand);" +
                "echo S=$(getprop ro.build.version.sdk);" +
                "echo R=$(getprop ro.build.version.release);" +
                "echo SOC=$(getprop ro.board.platform)/$(getprop ro.hardware)/$(getprop ro.soc.manufacturer);" +
                "echo OS=$(getprop ro.mi.os.version.name 2>/dev/null || getprop ro.miui.ui.version.name 2>/dev/null);" +
                "echo INP=$(getprop persist.security.adbinput 2>/dev/null);" +
                "echo DP=$(cmd display help 2>&1 | grep -c power-off)";

            Stopwatch sw = Stopwatch.StartNew();
            AdbResult r = _adb.Shell(target, probeCmd, 3200);
            sw.Stop();

            DeviceCapabilities caps = ParseProbeOutput(r.Output, target, sc, (int)sw.ElapsedMilliseconds);
            _cachedDevice = caps;
            return caps;
        }

        public static DeviceCapabilities ParseProbeOutput(string raw, string target, ScrcpyCapabilities sc, int rttMs)
        {
            if (sc == null) sc = new ScrcpyCapabilities();
            DeviceCapabilities caps = new DeviceCapabilities();
            caps.Target = target ?? "";
            caps.ProbeRttMs = rttMs;
            if (string.IsNullOrWhiteSpace(raw)) return caps;

            string mkt = MatchLine(raw, "M");
            string mod = MatchLine(raw, "D");
            string brand = MatchLine(raw, "B");
            string sdkStr = MatchLine(raw, "S");
            string rel = MatchLine(raw, "R");
            string socRaw = MatchLine(raw, "SOC");
            string osTag = MatchLine(raw, "OS");
            string inp = MatchLine(raw, "INP");
            string dpStr = MatchLine(raw, "DP");

            int sdk = 0;
            int.TryParse(sdkStr, out sdk);
            int dp = 0;
            int.TryParse(dpStr, out dp);

            string cleanSoc = socRaw.Trim('/');
            bool isMtk = Regex.IsMatch(cleanSoc, @"(?i)\b(mt6\d+|mt8\d+|mediatek|dimensity)\b");
            bool isHyper = !string.IsNullOrWhiteSpace(osTag);
            bool adbInputOk = isHyper ? (inp == "1") : true;

            caps.Detected = (sdk > 0 || !string.IsNullOrWhiteSpace(mod));
            caps.Model = !string.IsNullOrWhiteSpace(mkt) ? mkt : (!string.IsNullOrWhiteSpace(mod) ? mod : "Android Device");
            caps.Brand = brand;
            caps.AndroidVer = rel;
            caps.Sdk = sdk;
            caps.Chipset = cleanSoc;
            caps.IsMediaTek = isMtk;
            caps.IsHyperOS = isHyper;
            caps.HyperOsVer = osTag;
            caps.AdbInputOk = adbInputOk;
            caps.HasDisplayPowerCmd = (dp > 0 || sdk >= 35);
            caps.HasAudioForward = (sdk == 0 || sdk >= 30);
            caps.HasNewDisplay = (sc.HasNewDisplay && (sdk == 0 || sdk >= 29));
            caps.HasCameraSource = (sc.HasCameraSource && (sdk == 0 || sdk >= 31));
            caps.HasUhid = (sc.HasUhid && (sdk == 0 || sdk >= 28) && adbInputOk);
            return caps;
        }

        private static string MatchLine(string raw, string key)
        {
            Match m = Regex.Match(raw, @"(?m)^" + key + @"=(.*)$");
            return m.Success ? m.Groups[1].Value.Trim() : "";
        }

        public string GetPhoneMonetAccentHex(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return null;
            AdbResult r = _adb.Shell(target, "settings get secure theme_customization_overlay_packages", 2500);
            if (!r.Success || string.IsNullOrWhiteSpace(r.Output)) return null;
            Match m1 = Regex.Match(r.Output, @"""android\.theme\.customization\.system_palette""\s*:\s*""#?([0-9A-Fa-f]{6})""");
            if (m1.Success) return "#" + m1.Groups[1].Value.ToUpperInvariant();
            Match m2 = Regex.Match(r.Output, @"""android\.theme\.customization\.accent_color""\s*:\s*""#?([0-9A-Fa-f]{6})""");
            if (m2.Success) return "#" + m2.Groups[1].Value.ToUpperInvariant();
            return null;
        }
    }
}
