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
        private readonly object _labelLock = new object();
        private readonly Dictionary<string, string> _companionLabels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, string> KnownAppNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "com.maxmpz.audioplayer", "Poweramp" },
            { "com.aimp.player", "AIMP" },
            { "in.krosbits.musicolet", "Musicolet" },
            { "com.piyush.music", "Oto Music" },
            { "com.facebook.katana", "Facebook" },
            { "com.facebook.lite", "Facebook Lite" },
            { "com.facebook.orca", "Messenger" },
            { "org.telegram.messenger", "Telegram" },
            { "org.telegram.messenger.web", "Telegram" },
            { "org.thunderdog.challegram", "Telegram X" },
            { "com.whatsapp", "WhatsApp" },
            { "com.whatsapp.w4b", "WhatsApp Business" },
            { "com.instagram.android", "Instagram" },
            { "com.google.android.youtube", "YouTube" },
            { "com.google.android.apps.youtube.music", "YouTube Music" },
            { "com.spotify.music", "Spotify" },
            { "deezer.android.app", "Deezer" },
            { "com.soundcloud.android", "SoundCloud" },
            { "com.deepseek.chat", "DeepSeek" },
            { "com.anthropic.claude", "Claude" },
            { "com.openai.chatgpt", "ChatGPT" },
            { "com.google.android.apps.bard", "Gemini" },
            { "ai.perplexity.app.android", "Perplexity" },
            { "com.zhiliaoapp.musically", "TikTok" },
            { "com.twitter.android", "X" },
            { "com.discord", "Discord" },
            { "com.android.chrome", "Chrome" },
            { "org.mozilla.firefox", "Firefox" },
            { "com.brave.browser", "Brave" },
            { "com.google.android.gm", "Gmail" },
            { "com.google.android.apps.maps", "Google Maps" },
            { "com.google.android.apps.photos", "Google Photos" },
            { "com.google.android.apps.messaging", "Messages" },
            { "com.google.android.dialer", "Phone" },
            { "com.google.android.contacts", "Contacts" },
            { "com.google.android.calendar", "Calendar" },
            { "com.google.android.deskclock", "Clock" },
            { "com.google.android.calculator", "Calculator" },
            { "com.android.settings", "Settings" },
            { "com.android.vending", "Play Store" },
            { "com.miui.gallery", "Gallery" },
            { "com.miui.calculator", "Calculator" },
            { "com.miui.notes", "Notes" },
            { "com.mi.android.globalFileexplorer", "File Manager" },
            { "com.syncframe.link", "SyncFrame Link" }
        };

        private static readonly Regex RxScrcpyAppLine = new Regex(@"^\s*([*-])\s+(.+?)\s+\[?([A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z0-9_]+)+)\]?\s*$", RegexOptions.Compiled);
        private static readonly Regex RxActivityPkg = new Regex(@"([A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z0-9_]+)+)/", RegexOptions.Compiled);
        private static readonly HashSet<string> GenericTailWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "android", "app", "client", "mobile", "pro", "free", "lite", "global", "main", "release", "beta", "safe", "player", "audioplayer", "chat", "messenger", "browser"
        };

        public AppRegistryService(AdbRunner adb)
        {
            _adb = adb;
        }

        public static string FormatFriendlyPackageName(string pkg)
        {
            if (string.IsNullOrWhiteSpace(pkg)) return "App";
            string clean = pkg.Trim();
            string known;
            if (KnownAppNames.TryGetValue(clean, out known)) return known;

            string[] parts = clean.Split(new char[] { '.' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return clean;

            string pick = parts[parts.Length - 1];
            if (parts.Length >= 3 && GenericTailWords.Contains(pick))
            {
                string prev = parts[parts.Length - 2];
                if (!string.Equals(prev, "android", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(prev, "google", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(prev, "apps", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(prev, "com", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(prev, "org", StringComparison.OrdinalIgnoreCase))
                {
                    pick = prev;
                }
            }
            pick = pick.Replace('_', ' ').Replace('-', ' ').Trim();
            if (pick.Length > 1) pick = char.ToUpperInvariant(pick[0]) + pick.Substring(1);
            return string.IsNullOrEmpty(pick) ? clean : pick;
        }

        public bool MergeCompanionLabels(List<CompanionAppIconEntry> entries)
        {
            if (entries == null || entries.Count == 0) return false;
            bool changed = false;
            lock (_labelLock)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    CompanionAppIconEntry e = entries[i];
                    if (e == null || string.IsNullOrWhiteSpace(e.PackageName) || string.IsNullOrWhiteSpace(e.Label)) continue;
                    string lbl = e.Label.Trim();
                    if (string.Equals(lbl, e.PackageName, StringComparison.OrdinalIgnoreCase)) continue;
                    string prev;
                    if (!_companionLabels.TryGetValue(e.PackageName, out prev) || !string.Equals(prev, lbl, StringComparison.Ordinal))
                    {
                        _companionLabels[e.PackageName] = lbl;
                        changed = true;
                    }
                }
            }
            if (changed && _cachedApps != null)
            {
                ApplyCompanionLabels(_cachedApps);
                SortApps(_cachedApps);
            }
            return changed;
        }

        public string ResolveBestLabel(string packageName, string fallbackName = "")
        {
            if (string.IsNullOrWhiteSpace(packageName)) return fallbackName ?? "";
            lock (_labelLock)
            {
                string real;
                if (_companionLabels.TryGetValue(packageName, out real) && !string.IsNullOrWhiteSpace(real))
                    return real;
            }
            string known;
            if (KnownAppNames.TryGetValue(packageName, out known)) return known;
            if (!string.IsNullOrWhiteSpace(fallbackName) && !string.Equals(fallbackName, packageName, StringComparison.OrdinalIgnoreCase))
                return fallbackName;
            return FormatFriendlyPackageName(packageName);
        }

        private void ApplyCompanionLabels(List<PhoneAppEntry> list)
        {
            if (list == null) return;
            lock (_labelLock)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    string real;
                    if (_companionLabels.TryGetValue(list[i].PackageName, out real) && !string.IsNullOrWhiteSpace(real))
                    {
                        list[i].Name = real;
                    }
                    else
                    {
                        string known;
                        if (KnownAppNames.TryGetValue(list[i].PackageName, out known) &&
                            (string.IsNullOrWhiteSpace(list[i].Name) || GenericTailWords.Contains(list[i].Name)))
                        {
                            list[i].Name = known;
                        }
                    }
                }
            }
        }

        private static void SortApps(List<PhoneAppEntry> list)
        {
            list.Sort(delegate(PhoneAppEntry a, PhoneAppEntry b)
            {
                if (a.IsPinned != b.IsPinned) return a.IsPinned ? -1 : 1;
                if (a.IsSystem != b.IsSystem) return a.IsSystem ? 1 : -1;
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
        }

        public List<PhoneAppEntry> DiscoverApps(string target, List<string> pinnedPackages, bool forceRefresh = false)
        {
            if (!forceRefresh && _cachedApps != null && _cachedApps.Count > 0 &&
                string.Equals(_cachedTarget, target, StringComparison.OrdinalIgnoreCase))
            {
                ApplyCompanionLabels(_cachedApps);
                ApplyPins(_cachedApps, pinnedPackages);
                return _cachedApps;
            }

            List<PhoneAppEntry> list = new List<PhoneAppEntry>();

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
                            System.Text.StringBuilder errSb = new System.Text.StringBuilder();
                            p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
                            {
                                if (e.Data != null) errSb.AppendLine(e.Data);
                            };
                            p.BeginErrorReadLine();
                            string o = p.StandardOutput.ReadToEnd();
                            p.WaitForExit(6500);
                            list = ParseScrcpyListApps(o + "\n" + errSb.ToString());
                        }
                    }
                }
                catch { }
            }

            if (list.Count == 0 && !string.IsNullOrWhiteSpace(target))
            {
                AdbResult r = _adb.Shell(target, "cmd package query-activities --brief -a android.intent.action.MAIN -c android.intent.category.LAUNCHER 2>/dev/null", 4000);
                list = ParsePackageActivitiesFallback(r.Output);
            }

            lock (_labelLock)
            {
                if (_companionLabels.Count > 0)
                {
                    HashSet<string> existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < list.Count; i++) existing.Add(list[i].PackageName);
                    foreach (KeyValuePair<string, string> kv in _companionLabels)
                    {
                        if (existing.Add(kv.Key))
                        {
                            bool isSys = kv.Key.StartsWith("com.android.", StringComparison.OrdinalIgnoreCase) || kv.Key.StartsWith("android.", StringComparison.OrdinalIgnoreCase);
                            list.Add(new PhoneAppEntry { PackageName = kv.Key, Name = kv.Value, IsSystem = isSys });
                        }
                    }
                }
            }

            ApplyCompanionLabels(list);
            ApplyPins(list, pinnedPackages);
            SortApps(list);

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
            string[] lines = raw.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                Match m = RxScrcpyAppLine.Match(lines[i]);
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
            foreach (Match m in RxActivityPkg.Matches(raw))
            {
                string pkg = m.Groups[1].Value;
                if (!seen.Add(pkg)) continue;
                string friendly = FormatFriendlyPackageName(pkg);
                bool isSys = pkg.StartsWith("com.android.", StringComparison.OrdinalIgnoreCase) || pkg.StartsWith("android.", StringComparison.OrdinalIgnoreCase);
                list.Add(new PhoneAppEntry { Name = friendly, PackageName = pkg, IsSystem = isSys });
            }
            return list;
        }

        public bool LaunchAppOnDisplay(string target, string packageName, int displayId)
        {
            if (string.IsNullOrWhiteSpace(target) || string.IsNullOrWhiteSpace(packageName)) return false;
            string safePkg = Regex.Replace(packageName, @"[^A-Za-z0-9_.]", "");
            if (displayId > 0)
            {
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
