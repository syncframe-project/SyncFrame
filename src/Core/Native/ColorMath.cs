using System;
using Microsoft.Win32;

namespace SyncFrame.Core.Native
{
    public static class ColorMath
    {
        public static double[] HexToHsl(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return new double[] { 255.0, 0.5, 0.5 };
            string clean = hex.Trim().TrimStart('#');
            if (clean.Length == 8) clean = clean.Substring(2);
            if (clean.Length != 6) return new double[] { 255.0, 0.5, 0.5 };

            double r = Convert.ToInt32(clean.Substring(0, 2), 16) / 255.0;
            double g = Convert.ToInt32(clean.Substring(2, 2), 16) / 255.0;
            double b = Convert.ToInt32(clean.Substring(4, 2), 16) / 255.0;

            double max = Math.Max(r, Math.Max(g, b));
            double min = Math.Min(r, Math.Min(g, b));
            double h = 0.0;
            double s = 0.0;
            double l = (max + min) / 2.0;

            if (Math.Abs(max - min) > 0.00001)
            {
                double d = max - min;
                s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);
                if (max == r) h = (g - b) / d + (g < b ? 6.0 : 0.0);
                else if (max == g) h = (b - r) / d + 2.0;
                else h = (r - g) / d + 4.0;
                h *= 60.0;
            }
            return new double[] { h, s, l };
        }

        private static double HueToRgb(double p, double q, double t)
        {
            if (t < 0.0) t += 1.0;
            if (t > 1.0) t -= 1.0;
            if (t < 1.0 / 6.0) return p + (q - p) * 6.0 * t;
            if (t < 0.5) return q;
            if (t < 2.0 / 3.0) return p + (q - p) * (2.0 / 3.0 - t) * 6.0;
            return p;
        }

        public static string HslToHex(double h, double s, double l, string alphaHex = "FF")
        {
            h = ((h % 360.0) + 360.0) % 360.0;
            s = Math.Max(0.0, Math.Min(1.0, s));
            l = Math.Max(0.0, Math.Min(1.0, l));

            double r, g, b;
            if (s <= 0.00001)
            {
                r = g = b = l;
            }
            else
            {
                double q = l < 0.5 ? l * (1.0 + s) : l + s - l * s;
                double p = 2.0 * l - q;
                double hk = h / 360.0;
                r = HueToRgb(p, q, hk + 1.0 / 3.0);
                g = HueToRgb(p, q, hk);
                b = HueToRgb(p, q, hk - 1.0 / 3.0);
            }
            int ri = Math.Max(0, Math.Min(255, (int)Math.Round(r * 255.0)));
            int gi = Math.Max(0, Math.Min(255, (int)Math.Round(g * 255.0)));
            int bi = Math.Max(0, Math.Min(255, (int)Math.Round(b * 255.0)));
            return string.Format("#{0}{1:X2}{2:X2}{3:X2}", alphaHex, ri, gi, bi);
        }

        public static string SetAlpha(string hex, string alphaHex)
        {
            if (string.IsNullOrEmpty(hex)) return "#" + alphaHex + "6750A4";
            string clean = hex.Trim().TrimStart('#');
            if (clean.Length == 8) clean = clean.Substring(2);
            if (clean.Length != 6) clean = "6750A4";
            return "#" + alphaHex.ToUpperInvariant() + clean.ToUpperInvariant();
        }

        public static string GetWindowsAccentHex()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("AccentColor");
                        if (val != null)
                        {
                            uint abgr = unchecked((uint)Convert.ToInt32(val));
                            byte r = (byte)(abgr & 0xFF);
                            byte g = (byte)((abgr >> 8) & 0xFF);
                            byte b = (byte)((abgr >> 16) & 0xFF);
                            return string.Format("#{0:X2}{1:X2}{2:X2}", r, g, b);
                        }
                    }
                }
            }
            catch { }
            return null;
        }
    }
}
