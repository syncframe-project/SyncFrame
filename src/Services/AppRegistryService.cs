using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Models;

namespace SyncFrame.Services
{
    public class PhoneAppEntry
    {
        public string Name { get; set; }
        public string PackageName { get; set; }
        public bool IsSystem { get; set; }
        public bool IsPinned { get; set; }

        public string Initials
        {
            get
            {
                if (string.IsNullOrWhiteSpace(Name)) return "?";
                string t = Name.Trim();
                return t.Length >= 2 ? t.Substring(0, 2).ToUpperInvariant() : t.ToUpperInvariant();
            }
        }
    }

    public class AppRegistryService
    {
        private readonly AdbRunner _adb;
        private List<PhoneAppEntry> _cachedApps;
        private string _cachedTarget = "";

        public AppRegistryService(AdbRunner adb)
        {
            _adb = adb;
        }

        public List<PhoneAppEntry> DiscoverApps(string target, List<string> pinnedPackages, bool forceRefresh = false)
        {
            if (!forceRefresh && _cachedApps != null && _cachedApps.Count > 0 &&
                string.Equals(_cachedTarget, target, StringComparison.OrdinalIgnoreCase))
            {
                ApplyPins(_cachedApps, pinnedPackages);
                return _cachedApps;
            }

            List<PhoneAppEntry> list = new List<PhoneAppEntry>();

            // Primary: `scrcpy --list-apps` resolves real localized labels via Android PackageManager without any APK!
            if (File.Exists(_adb.ScrcpyPath) && !string.IsNullOrWhiteSpace(target))
            {
                try
                {
                    string connFlag = target.Contains(":") ? ("--tcpip=" + target) : ("-s " + target);
                    ProcessStartInfo psi = AdbRunner.NewHiddenPsi(_adb.ScrcpyPath, connFlag + " --list-apps", true, true);
                    using (Process p = Process.Start(psi))
                    {
                        if (p != null)
                        {
                            string o = p.StandardOutput.ReadToEnd();
                            p.WaitForExit(6500);
                            list = ParseScrcpyListApps(o);
                        }
                    }
                }
                catch { }
            }

            // Fallback: `cmd package query-activities --brief` (LAUNCHER apps only)
            if (list.Count == 0 && !string.IsNullOrWhiteSpace(target))
            {
                AdbResult r = _adb.Shell(target, "cmd package query-activities --brief -a android.intent.action.MAIN -c android.intent.category.LAUNCHER 2>/dev/null", 4000);
                list = ParsePackageActivitiesFallback(r.Output);
            }

            ApplyPins(list, pinnedPackages);
            list.Sort(delegate(PhoneAppEntry a, PhoneAppEntry b)
            {
                if (a.IsPinned != b.IsPinned) return a.IsPinned ? -1 : 1;
                if (a.IsSystem != b.IsSystem) return a.IsSystem ? 1 : -1;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });

            _cachedApps = list;
            _cachedTarget = target;
            return list;
        }

        private static void ApplyPins(List<PhoneAppEntry> apps, List<string> pinned)
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (pinned != null)
            {
                for (int i = 0; i < pinned.Count; i++) set.Add(pinned[i]);
            }
            for (int i = 0; i < apps.Count; i++) apps[i].IsPinned = set.Contains(apps[i].PackageName);
        }

        public static List<PhoneAppEntry> ParseScrcpyListApps(string raw)
        {
            List<PhoneAppEntry> list = new List<PhoneAppEntry>();
            if (string.IsNullOrWhiteSpace(raw)) return list;

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // Format: " * Settings                      com.android.settings" or " - Telegram [org.telegram.messenger]"
            Regex rx = new Regex(@"^\s*([*-])\s+(.+?)\s+\[?([A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z0-9_]+)+)\]?\s*$");
            string[] lines = raw.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                Match m = rx.Match(lines[i]);
                if (!m.Success) continue;
                bool isSys = (m.Groups[1].Value == "*");
                string name = m.Groups[2].Value.Trim();
                string pkg = m.Groups[3].Value.Trim();
                if (seen.Add(pkg))
                {
                    list.Add(new PhoneAppEntry { Name = name, PackageName = pkg, IsSystem = isSys });
                }
            }
            return list;
        }

        public static List<PhoneAppEntry> ParsePackageActivitiesFallback(string raw)
        {
            List<PhoneAppEntry> list = new List<PhoneAppEntry>();
            if (string.IsNullOrWhiteSpace(raw)) return list;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Regex rx = new Regex(@"([A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z0-9_]+)+)/");
            foreach (Match m in rx.Matches(raw))
            {
                string pkg = m.Groups[1].Value;
                if (!seen.Add(pkg)) continue;
                int lastDot = pkg.LastIndexOf('.');
                string tail = (lastDot >= 0 && lastDot < pkg.Length - 1) ? pkg.Substring(lastDot + 1) : pkg;
                if (tail.Length > 1) tail = char.ToUpperInvariant(tail[0]) + tail.Substring(1);
                bool isSys = pkg.StartsWith("com.android.", StringComparison.OrdinalIgnoreCase) || pkg.StartsWith("android.", StringComparison.OrdinalIgnoreCase);
                list.Add(new PhoneAppEntry { Name = tail, PackageName = pkg, IsSystem = isSys });
            }
            return list;
        }

        /// <summary>
        /// Launches an installed app directly onto the target Virtual Display ID (works even if launcher taps are blocked).
        /// </summary>
        public bool LaunchAppOnDisplay(string target, string packageName, int displayId)
        {
            if (string.IsNullOrWhiteSpace(target) || string.IsNullOrWhiteSpace(packageName)) return false;
            string safePkg = Regex.Replace(packageName, @"[^A-Za-z0-9_.]", "");
            if (displayId > 0)
            {
                // Resolve main launcher component and launch explicitly on `--display <id>`
                string cmd = "COMP=$(cmd package resolve-activity --brief -c android.intent.category.LAUNCHER " + safePkg + " 2>/dev/null | tail -n 1); " +
                             "if echo \"$COMP\" | grep -q '/'; then am start --display " + displayId + " -n \"$COMP\" 2>&1; " +
                             "else monkey -p " + safePkg + " -c android.intent.category.LAUNCHER 1 2>&1; fi";
                AdbResult r = _adb.Shell(target, cmd, 3000);
                return r.Success;
            }
            AdbResult r0 = _adb.Shell(target, "monkey -p " + safePkg + " -c android.intent.category.LAUNCHER 1 2>/dev/null", 2500);
            return r0.Success;
        }
    }
}
