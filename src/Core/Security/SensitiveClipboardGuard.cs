using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using SyncFrame.Core.Native;

namespace SyncFrame.Core.Security
{
    public static class SensitiveClipboardGuard
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint RegisterClipboardFormat(string lpszFormat);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsClipboardFormatAvailable(uint format);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        private static readonly uint CF_EXCLUDE_MONITOR = RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
        private static readonly uint CF_CAN_INCLUDE_HISTORY = RegisterClipboardFormat("CanIncludeInClipboardHistory");

        private static readonly HashSet<string> SensitiveProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "keepass", "keepassxc", "bitwarden", "1password", "dashlane",
            "enpass", "roboform", "lastpass", "protonpass", "nordpass", "passbolt"
        };

        private static readonly Regex RxPrivateKey = new Regex(@"-----BEGIN\s+[A-Z0-9\s]*PRIVATE KEY-----", RegexOptions.Compiled);
        private static readonly Regex RxApiToken = new Regex(@"\b(?:sk-[A-Za-z0-9_\-]{20,}|ghp_[A-Za-z0-9]{30,}|gho_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{30,}|AIza[0-9A-Za-z_\-]{30,}|AKIA[0-9A-Z]{16}|xox[baprs]-[0-9A-Za-z\-]{18,}|eyJ[A-Za-z0-9_\-]{15,}\.eyJ[A-Za-z0-9_\-]{15,}\.[A-Za-z0-9_\-]{15,})\b", RegexOptions.Compiled);
        private static readonly Regex RxCardCandidate = new Regex(@"(?<!\d)(?:\d[ -]?){13,19}(?!\d)", RegexOptions.Compiled);

        public static bool IsSensitiveProcessName(string procName)
        {
            if (string.IsNullOrWhiteSpace(procName)) return false;
            string clean = procName.Trim();
            if (clean.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                clean = clean.Substring(0, clean.Length - 4);
            return SensitiveProcesses.Contains(clean);
        }

        public static bool IsWindowsClipboardMarkedPrivate()
        {
            try
            {
                if (CF_EXCLUDE_MONITOR != 0 && IsClipboardFormatAvailable(CF_EXCLUDE_MONITOR))
                    return true;

                IntPtr fg = Win32Native.GetForegroundWindow();
                if (fg != IntPtr.Zero)
                {
                    uint pid;
                    GetWindowThreadProcessId(fg, out pid);
                    if (pid > 0)
                    {
                        using (Process p = Process.GetProcessById((int)pid))
                        {
                            if (p != null && IsSensitiveProcessName(p.ProcessName))
                                return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        public static bool PassesLuhn(string digits)
        {
            if (string.IsNullOrEmpty(digits) || digits.Length < 13 || digits.Length > 19) return false;
            int sum = 0;
            bool dbl = false;
            for (int i = digits.Length - 1; i >= 0; i--)
            {
                char ch = digits[i];
                if (ch < '0' || ch > '9') return false;
                int d = ch - '0';
                if (dbl)
                {
                    d *= 2;
                    if (d > 9) d -= 9;
                }
                sum += d;
                dbl = !dbl;
            }
            return (sum % 10) == 0;
        }

        public static double ComputeShannonEntropy(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0.0;
            Dictionary<char, int> freq = new Dictionary<char, int>();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                int cnt;
                freq[c] = freq.TryGetValue(c, out cnt) ? (cnt + 1) : 1;
            }
            double ent = 0.0;
            double len = s.Length;
            foreach (KeyValuePair<char, int> kv in freq)
            {
                double p = kv.Value / len;
                ent -= p * (Math.Log(p) / Math.Log(2.0));
            }
            return ent;
        }

        public static bool IsSensitiveText(string text, out string reason)
        {
            reason = "";
            if (string.IsNullOrWhiteSpace(text)) return false;
            string t = text.Trim();

            if (RxPrivateKey.IsMatch(t)) { reason = "PrivateKey"; return true; }
            if (RxApiToken.IsMatch(t)) { reason = "ApiToken"; return true; }

            foreach (Match m in RxCardCandidate.Matches(t))
            {
                string digits = Regex.Replace(m.Value, @"[^\d]", "");
                if (digits.Length >= 13 && digits.Length <= 19 && PassesLuhn(digits))
                {
                    reason = "PaymentCard";
                    return true;
                }
            }

            if (t.Length >= 12 && t.Length <= 64 && t.IndexOf(' ') < 0 && t.IndexOf('\n') < 0 && t.IndexOf('\r') < 0 &&
                !t.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !t.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
                t.IndexOf(":\\") < 0 && !t.StartsWith("/sdcard", StringComparison.OrdinalIgnoreCase))
            {
                bool hasLower = false, hasUpper = false, hasDigit = false, hasSym = false;
                for (int i = 0; i < t.Length; i++)
                {
                    char c = t[i];
                    if (c >= 'a' && c <= 'z') hasLower = true;
                    else if (c >= 'A' && c <= 'Z') hasUpper = true;
                    else if (c >= '0' && c <= '9') hasDigit = true;
                    else hasSym = true;
                }
                int classes = (hasLower ? 1 : 0) + (hasUpper ? 1 : 0) + (hasDigit ? 1 : 0) + (hasSym ? 1 : 0);
                if (classes >= 3 && hasSym && ComputeShannonEntropy(t) >= 3.75)
                {
                    reason = "HighEntropySecret";
                    return true;
                }
            }
            return false;
        }
    }
}
