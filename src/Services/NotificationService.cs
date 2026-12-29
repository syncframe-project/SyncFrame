using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using SyncFrame.Core.Adb;
using SyncFrame.Core.Models;

namespace SyncFrame.Services
{
    public class PhoneNotificationItem
    {
        public string PackageName { get; set; }
        public string AppName { get; set; }
        public string Title { get; set; }
        public string Text { get; set; }
        public string OtpCode { get; set; }
        public string Signature { get; set; }
        public string NotificationKey { get; set; }
        public bool CanReply { get; set; }
        public bool IsLiveActivity { get; set; }
        public int ProgressCurrent { get; set; }
        public int ProgressMax { get; set; }
    }

    public class NotificationService
    {
        private readonly AdbRunner _adb;

        public NotificationService(AdbRunner adb)
        {
            _adb = adb;
        }

        public List<PhoneNotificationItem> PollActive(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return new List<PhoneNotificationItem>();
            string cmd = "dumpsys notification --noredact 2>/dev/null | grep -E 'NotificationRecord\\(|android\\.title=|android\\.text=|tickerText=' | head -n 160";
            AdbResult r = _adb.Shell(target, cmd, 2600);
            return ParseDumpsys(r.Output);
        }

        public static bool IsIgnoredSelfPackage(string pkg, string title = "")
        {
            string p = (pkg ?? "").Trim();
            if (string.Equals(p, "android", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p, "com.android.systemui", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p, "com.android.shell", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p, "com.syncframe.link", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p, "com.genymobile.scrcpy", StringComparison.OrdinalIgnoreCase) ||
                p.StartsWith("com.syncframe.", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            string t = (title ?? "").Trim();
            if (t.StartsWith("SyncFrame Connected", StringComparison.OrdinalIgnoreCase) ||
                t.StartsWith("SyncFrame Link", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return false;
        }

        public static List<PhoneNotificationItem> ParseDumpsys(string raw)
        {
            List<PhoneNotificationItem> items = new List<PhoneNotificationItem>();
            if (string.IsNullOrWhiteSpace(raw)) return items;

            string[] blocks = raw.Split(new string[] { "NotificationRecord(" }, StringSplitOptions.RemoveEmptyEntries);
            HashSet<string> seen = new HashSet<string>();

            for (int i = 0; i < blocks.Length; i++)
            {
                string blk = blocks[i];
                if (blk.IndexOf("syncframe_status", StringComparison.OrdinalIgnoreCase) >= 0 || blk.IndexOf("syncframe_link", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                Match mp = Regex.Match(blk, @"pkg=([A-Za-z0-9_.]+)");
                if (!mp.Success) continue;
                string pkg = mp.Groups[1].Value;
                if (IsIgnoredSelfPackage(pkg)) continue;

                string title = ExtractField(blk, @"android\.title=(?:String|SpannableString)\s*\(([^\r\n]+)\)");
                string text = ExtractField(blk, @"android\.text=(?:String|SpannableString)\s*\(([^\r\n]+)\)");
                if (string.IsNullOrWhiteSpace(title))
                {
                    title = ExtractField(blk, @"tickerText=([^\r\n]+)");
                    if (string.Equals(title, "null", StringComparison.OrdinalIgnoreCase)) title = "";
                }
                if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(text)) continue;
                if (IsIgnoredSelfPackage(pkg, title)) continue;

                int lastDot = pkg.LastIndexOf('.');
                string app = (lastDot >= 0 && lastDot < pkg.Length - 1) ? pkg.Substring(lastDot + 1) : pkg;
                if (app.Length > 1) app = char.ToUpperInvariant(app[0]) + app.Substring(1);

                string sig = pkg + "|" + title + "|" + text;
                if (!seen.Add(sig)) continue;

                string otp = OtpDetector.FindOtp(title, text);
                items.Add(new PhoneNotificationItem
                {
                    PackageName = pkg,
                    AppName = app,
                    Title = title,
                    Text = text,
                    OtpCode = otp ?? "",
                    Signature = sig
                });
                if (items.Count >= 20) break;
            }
            return items;
        }

        private static string ExtractField(string blk, string pattern)
        {
            Match m = Regex.Match(blk, pattern);
            if (!m.Success) return "";
            string s = m.Groups[1].Value.Trim();
            while (s.EndsWith(")") && CountChar(s, ')') > CountChar(s, '(')) s = s.Substring(0, s.Length - 1).TrimEnd();
            return s;
        }

        private static int CountChar(string s, char ch)
        {
            int c = 0;
            for (int i = 0; i < s.Length; i++) if (s[i] == ch) c++;
            return c;
        }
    }
}
