using System;
using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Media;
using SyncFrame.Core.Models;
using SyncFrame.Core.Native;

namespace SyncFrame.UI.Theme
{
    public class ThemeTokens
    {
        public bool IsGlass { get; private set; }
        public double CardRadius { get; private set; }
        public double ButtonRadius { get; private set; }
        public double IconStroke { get; private set; }
        public string IconFillHex { get; private set; }
        public string WinBg { get; private set; }
        public string WinBg2 { get; private set; }
        public string WinBorder { get; private set; }
        public string WinBorder2 { get; private set; }
        public string SurfaceLow { get; private set; }
        public string SurfaceCont { get; private set; }
        public string SurfaceHigh { get; private set; }
        public string SurfaceElevated { get; private set; }
        public string SurfaceOverlay { get; private set; }
        public string GlassCapsuleBg { get; private set; }
        public string GlassSheetBg { get; private set; }
        public string GlassWidgetBg { get; private set; }
        public string GlassWindowBg { get; private set; }
        public string GlassWindowBg2 { get; private set; }
        public string LuminaRim { get; private set; }
        public string Primary { get; private set; }
        public string PrimaryBeam { get; private set; }
        public string SecondaryAccent { get; private set; }
        public string OnPrimary { get; private set; }
        public string PrimaryCont { get; private set; }
        public string OnPrimaryCont { get; private set; }
        public string SecondaryCont { get; private set; }
        public string OnSecondaryCont { get; private set; }
        public string OnSurface { get; private set; }
        public string OnSurfaceVar { get; private set; }
        public string ErrCont { get; private set; }
        public string OnErrCont { get; private set; }
        public string OkGreen { get; private set; }
        public string WarnAmber { get; private set; }

        public static ThemeTokens FromConfig(AppConfig cfg, string overrideSeedHex = null)
        {
            string seed = !string.IsNullOrEmpty(overrideSeedHex) ? overrideSeedHex : GlobalChromaticSyncService.EffectiveSeedHex(cfg);
            bool isGlass = (cfg == null || cfg.Theme != "Material");
            double[] hsl = ColorMath.HexToHsl(seed);
            double h = hsl[0];
            double s = Math.Max(0.45, Math.Min(0.92, hsl[1]));

            ThemeTokens t = new ThemeTokens();
            t.IsGlass = isGlass;

            if (isGlass)
            {
                // CRYSTAL LUMINOUS FROSTY GLASS: ultra-transparent acrylic backdrop + bright luminous light-beam accents + guaranteed text legibility!
                t.CardRadius = 22.0;
                t.ButtonRadius = 11.0;
                t.IconStroke = 1.50;
                t.IconFillHex = "Transparent";
                // Dynamic Tinted Obsidian Glass: derives EVERY panel/capsule/widget surface from live cover/theme Hue `h`
                // (ZERO hardcoded dark navy — warm covers yield warm smoked glass, emerald yields deep jade glass, etc.!)
                double gs = Math.Min(0.32, s * 0.42);
                double gsHigh = Math.Min(0.38, s * 0.48);
                double frost = (cfg != null && cfg.DexGlassOpacity >= 0.15 && cfg.DexGlassOpacity <= 1.0) ? cfg.DexGlassOpacity : 0.50;
                double delta = (frost - 0.50) * 2.0;
                Func<int, string> scaleAlpha = delegate(int baseVal)
                {
                    int v = (delta >= 0.0)
                        ? (int)Math.Round(baseVal + (235 - baseVal) * (delta * 0.72))
                        : (int)Math.Round(baseVal * (1.0 + delta * 0.65));
                    v = Math.Max(8, Math.Min(245, v));
                    return v.ToString("X2");
                };
                string winA1 = Math.Abs(frost - 0.50) < 0.01 ? "18" : scaleAlpha(0x18);
                string winA2 = Math.Abs(frost - 0.50) < 0.01 ? "24" : scaleAlpha(0x24);
                t.WinBg = ColorMath.HslToHex(h, gs, 0.09, winA1);
                t.WinBg2 = ColorMath.HslToHex(h, gs, 0.10, winA2);
                t.WinBorder = "#7CFFFFFF";
                t.WinBorder2 = "#38FFFFFF";
                t.SurfaceLow = ColorMath.HslToHex(h, gs * 0.85, 0.06, Math.Abs(frost - 0.50) < 0.01 ? "36" : scaleAlpha(0x36));
                t.SurfaceCont = ColorMath.HslToHex(h, gs, 0.11, Math.Abs(frost - 0.50) < 0.01 ? "42" : scaleAlpha(0x42));
                t.SurfaceHigh = ColorMath.HslToHex(h, gsHigh, 0.16, Math.Abs(frost - 0.50) < 0.01 ? "54" : scaleAlpha(0x54));
                t.SurfaceElevated = ColorMath.HslToHex(h, gs, 0.09, Math.Abs(frost - 0.50) < 0.01 ? "A4" : scaleAlpha(0xA4));
                t.SurfaceOverlay = ColorMath.HslToHex(h, gs, 0.08, Math.Abs(frost - 0.50) < 0.01 ? "DC" : scaleAlpha(0xDC));
                t.GlassCapsuleBg = ColorMath.HslToHex(h, gs, 0.08, Math.Abs(frost - 0.50) < 0.01 ? "C6" : scaleAlpha(0xC6));
                t.GlassSheetBg = ColorMath.HslToHex(h, gs, 0.07, Math.Abs(frost - 0.50) < 0.01 ? "E2" : scaleAlpha(0xE2));
                t.GlassWidgetBg = ColorMath.HslToHex(h, gs * 0.90, 0.08, Math.Abs(frost - 0.50) < 0.01 ? "9E" : scaleAlpha(0x9E));
                // Genuine Translucent Frosted Glass top-level window surface (low alpha so real DWM Acrylic/Blur shines through!)
                t.GlassWindowBg = ColorMath.HslToHex(h, gs * 0.70, 0.07, Math.Abs(frost - 0.50) < 0.01 ? "4C" : scaleAlpha(0x4C));
                t.GlassWindowBg2 = ColorMath.HslToHex(h, gs * 0.75, 0.08, Math.Abs(frost - 0.50) < 0.01 ? "64" : scaleAlpha(0x64));
                t.LuminaRim = "#52FFFFFF";
                t.Primary = ColorMath.HslToHex(h, Math.Min(0.98, s + 0.16), 0.77, "FF");
                t.PrimaryBeam = ColorMath.HslToHex(h, Math.Min(1.0, s + 0.18), 0.82, "48");
                t.SecondaryAccent = ColorMath.HslToHex((h + 42.0) % 360.0, Math.Min(0.95, s + 0.10), 0.74, "FF");
                t.OnPrimary = "#FF050812";
                t.PrimaryCont = ColorMath.HslToHex(h, Math.Min(0.92, s + 0.08), 0.36, "B4");
                t.OnPrimaryCont = "#FFFFFFFF";
                t.SecondaryCont = ColorMath.HslToHex((h + 38.0) % 360.0, 0.72, 0.40, "66");
                t.OnSecondaryCont = "#FFEAF4FF";
                t.OnSurface = "#FFF8FAFF";
                t.OnSurfaceVar = "#FFD2DCEF";
                t.ErrCont = "#88B91C1C";
                t.OnErrCont = "#FFFFE4E6";
                t.OkGreen = "#FF4ADE80";
                t.WarnAmber = "#FFFCD34D";
            }
            else
            {
                // MATERIAL 3 EXPRESSIVE: 100% solid tactile tonal obsidian surfaces, full-pill shapes, bold filled-accent icons, high contrast
                t.CardRadius = 28.0;
                t.ButtonRadius = 18.0;
                t.IconStroke = 2.25;
                t.IconFillHex = ColorMath.HslToHex(h, Math.Min(0.85, s), 0.62, "36");
                t.WinBg = ColorMath.HslToHex(h, 0.26, 0.10, "FF");
                t.WinBg2 = ColorMath.HslToHex(h, 0.24, 0.08, "FF");
                t.WinBorder = ColorMath.HslToHex(h, 0.38, 0.34, "FF");
                t.WinBorder2 = ColorMath.HslToHex(h, 0.28, 0.22, "FF");
                t.SurfaceLow = ColorMath.HslToHex(h, 0.22, 0.06, "FF");
                t.SurfaceCont = ColorMath.HslToHex(h, 0.24, 0.15, "FF");
                t.SurfaceHigh = ColorMath.HslToHex(h, 0.26, 0.22, "FF");
                t.SurfaceElevated = ColorMath.HslToHex(h, 0.26, 0.14, "FA");
                t.SurfaceOverlay = ColorMath.HslToHex(h, 0.24, 0.11, "FF");
                t.GlassCapsuleBg = t.WinBg;
                t.GlassSheetBg = t.SurfaceOverlay;
                t.GlassWidgetBg = t.SurfaceElevated;
                t.GlassWindowBg = t.WinBg;
                t.GlassWindowBg2 = t.WinBg2;
                t.LuminaRim = ColorMath.HslToHex(h, 0.36, 0.36, "FF");
                t.Primary = ColorMath.HslToHex(h, Math.Min(0.96, s + 0.16), 0.78, "FF");
                t.PrimaryBeam = ColorMath.HslToHex(h, Math.Min(0.95, s + 0.12), 0.72, "2A");
                t.SecondaryAccent = ColorMath.HslToHex((h + 48.0) % 360.0, Math.Min(0.90, s + 0.08), 0.72, "FF");
                t.OnPrimary = ColorMath.HslToHex(h, 0.70, 0.10, "FF");
                t.PrimaryCont = ColorMath.HslToHex(h, Math.Min(0.75, s), 0.30, "FF");
                t.OnPrimaryCont = ColorMath.HslToHex(h, 0.90, 0.92, "FF");
                t.SecondaryCont = ColorMath.HslToHex((h + 52.0) % 360.0, 0.55, 0.26, "FF");
                t.OnSecondaryCont = ColorMath.HslToHex((h + 52.0) % 360.0, 0.85, 0.90, "FF");
                t.OnSurface = "#FFF2EDF7";
                t.OnSurfaceVar = "#FFC7C0D4";
                t.ErrCont = "#FF8C1D18";
                t.OnErrCont = "#FFFFDAD6";
                t.OkGreen = "#FF34D399";
                t.WarnAmber = "#FFF59E0B";
            }
            return t;
        }

        /// <summary>
        /// Lumina Frame Concentric Geometry Law: R_inner = max(6, R_outer - padding).
        /// Keeps nested cards, icon squircles and pills optically concentric!
        /// </summary>
        public static double ConcentricRadius(double outerRadius, double padding)
        {
            return Math.Max(6.0, outerRadius - Math.Max(0.0, padding));
        }

        private static readonly ConcurrentDictionary<string, SolidColorBrush> _brushCache = new ConcurrentDictionary<string, SolidColorBrush>(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<string, LinearGradientBrush> _gradCache = new ConcurrentDictionary<string, LinearGradientBrush>(StringComparer.OrdinalIgnoreCase);

        public static SolidColorBrush BrushOf(string hex)
        {
            if (string.IsNullOrEmpty(hex) || hex == "Transparent") return Brushes.Transparent;
            SolidColorBrush cached;
            if (_brushCache.TryGetValue(hex, out cached)) return cached;
            try
            {
                Color c = (Color)ColorConverter.ConvertFromString(hex);
                SolidColorBrush b = new SolidColorBrush(c);
                b.Freeze();
                if (_brushCache.Count > 512) _brushCache.Clear();
                _brushCache[hex] = b;
                return b;
            }
            catch
            {
                return Brushes.White;
            }
        }

        public static LinearGradientBrush GradientOf(string hex1, string hex2)
        {
            string k = (hex1 ?? "") + "|" + (hex2 ?? "");
            LinearGradientBrush cached;
            if (_gradCache.TryGetValue(k, out cached)) return cached;
            try
            {
                Color c1 = (Color)ColorConverter.ConvertFromString(hex1);
                Color c2 = (Color)ColorConverter.ConvertFromString(hex2);
                LinearGradientBrush g = new LinearGradientBrush(c1, c2, new Point(0, 0), new Point(1, 1));
                g.Freeze();
                if (_gradCache.Count > 256) _gradCache.Clear();
                _gradCache[k] = g;
                return g;
            }
            catch
            {
                LinearGradientBrush fb = new LinearGradientBrush(Colors.DimGray, Colors.Black, new Point(0, 0), new Point(1, 1));
                fb.Freeze();
                return fb;
            }
        }
    }
}
