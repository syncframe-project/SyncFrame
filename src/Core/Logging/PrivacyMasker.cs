using System;
using System.Text.RegularExpressions;

namespace SyncFrame.Core.Logging
{
    public static class PrivacyMasker
    {
        private static readonly Regex RxIpv4 = new Regex(@"\b(?:\d{1,3}\.){3}\d{1,3}\b", RegexOptions.Compiled);
        private static readonly Regex RxMac = new Regex(@"\b(?:[0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}\b", RegexOptions.Compiled);
        private static readonly Regex RxAdbSerial = new Regex(@"(?m)^([A-Za-z0-9]{6,24})(\s+(?:device|offline|unauthorized))", RegexOptions.Compiled);

        public static string Mask(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            string s = input;
            s = RxIpv4.Replace(s, "x.x.x.x");
            s = RxMac.Replace(s, "xx:xx:xx:xx:xx:xx");
            s = RxAdbSerial.Replace(s, "<SERIAL>$2");

            string user = Environment.UserName;
            if (!string.IsNullOrEmpty(user) && user.Length >= 2)
            {
                s = Regex.Replace(s, @"(?i)\\Users\\" + Regex.Escape(user), @"\Users\<USER>");
            }
            string pc = Environment.MachineName;
            if (!string.IsNullOrEmpty(pc) && pc.Length >= 3)
            {
                s = Regex.Replace(s, Regex.Escape(pc), "<PC>", RegexOptions.IgnoreCase);
            }
            return s;
        }
    }
}
