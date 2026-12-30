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

        public static void ParseRgb(string hex, out byte r, out byte g, out byte b)
        {
            r = 0x38; g = 0xBD; b = 0xF8;
            if (string.IsNullOrEmpty(hex)) return;
            string clean = hex.Trim().TrimStart('#');
            if (clean.Length == 8) clean = clean.Substring(2);
            if (clean.Length != 6) return;
            try
            {
                r = Convert.ToByte(clean.Substring(0, 2), 16);
                g = Convert.ToByte(clean.Substring(2, 2), 16);
                b = Convert.ToByte(clean.Substring(4, 2), 16);
            }
            catch { }
        }

        /// <summary>
        /// Clamps saturation and luminance so adaptive album-cover colors ALWAYS stay vibrant
        /// and legible on dark glass UI surfaces (never washed-out white or invisible near-black).
        /// </summary>
        public static string ClampForUiContrast(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return "#FF38BDF8";
            double[] hsl = HexToHsl(hex);
            double h = hsl[0];
            double s = Math.Max(0.42, Math.Min(0.92, hsl[1]));
            double l = Math.Max(0.46, Math.Min(0.72, hsl[2]));
            return HslToHex(h, s, l, "FF");
        }

        /// <summary>
        /// Derives a harmonious secondary chromatic accent (shifted in hue) for dual-tone glass refraction.
        /// </summary>
        public static string ComplementaryHex(string hex, double hueShiftDeg = 42.0)
        {
            double[] hsl = HexToHsl(hex);
            double h = (hsl[0] + hueShiftDeg + 360.0) % 360.0;
            double s = Math.Max(0.45, Math.Min(0.92, hsl[1]));
            double l = Math.Max(0.46, Math.Min(0.70, hsl[2]));
            return HslToHex(h, s, l, "FF");
        }

        /// <summary>
        /// Derives a true Material You / Monet harmonic secondary tone (65-115 deg perceptual separation)
        /// tuned per hue family so dual-tone crystal lighting ALWAYS displays two vivid, distinct colors.
        /// </summary>
        public static string MonetDualSecondaryHex(string primaryHex)
        {
            double[] hsl = HexToHsl(string.IsNullOrEmpty(primaryHex) ? "#FF38BDF8" : primaryHex);
            double h = hsl[0];
            double shift;
            if (h >= 175.0 && h < 245.0) shift = 92.0;        // Cyan / Azure -> Electric Violet-Magenta
            else if (h >= 245.0 && h < 300.0) shift = 76.0;   // Indigo / Violet -> Hot Rose-Magenta
            else if (h >= 300.0 || h < 20.0) shift = -68.0;   // Magenta / Rose / Red -> Deep Royal Violet (or warm coral)
            else if (h >= 20.0 && h < 75.0) shift = -62.0;    // Gold / Amber -> Crimson Rose
            else if (h >= 75.0 && h < 175.0) shift = 96.0;    // Emerald / Lime -> Sapphire Blue
            else shift = 85.0;

            double s = Math.Max(0.72, Math.Min(0.96, hsl[1] + 0.12));
            double l = 0.54;
            return HslToHex(h + shift, s, l, "FF");
        }

        public static string LerpHex(string hexA, string hexB, double t, string alphaHex = "FF")
        {
            double f = Math.Max(0.0, Math.Min(1.0, t));
            byte r1, g1, b1, r2, g2, b2;
            ParseRgb(hexA, out r1, out g1, out b1);
            ParseRgb(hexB, out r2, out g2, out b2);
            int r = Math.Max(0, Math.Min(255, (int)Math.Round(r1 + (r2 - r1) * f)));
            int g = Math.Max(0, Math.Min(255, (int)Math.Round(g1 + (g2 - g1) * f)));
            int b = Math.Max(0, Math.Min(255, (int)Math.Round(b1 + (b2 - b1) * f)));
            return string.Format("#{0}{1:X2}{2:X2}{3:X2}", alphaHex.ToUpperInvariant(), r, g, b);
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
