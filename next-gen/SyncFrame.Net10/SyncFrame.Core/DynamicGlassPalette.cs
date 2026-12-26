using System.Globalization;

namespace SyncFrame.Core;

/// <summary>
/// Dynamic Tinted Obsidian Glass Engine (.NET 10 / C# 14):
/// Computes harmonious translucent glass surfaces from any album cover or theme Hue so
/// ZERO panels ever remain stuck on hardcoded dark navy.
/// </summary>
public sealed record DynamicGlassPalette(
    string SeedHex,
    string PrimaryHex,
    string SecondaryHex,
    string OnPrimaryHex,
    string CapsuleBgHex,
    string SheetBgHex,
    string WidgetBgHex,
    string BorderRimHex)
{
    public static DynamicGlassPalette FromSeedHex(string seedHex)
    {
        var (h, s, _) = HexToHsl(string.IsNullOrWhiteSpace(seedHex) ? "#38BDF8" : seedHex);
        var sat = Math.Clamp(s, 0.45, 0.92);
        var glassSat = Math.Min(0.32, sat * 0.42);

        return new DynamicGlassPalette(
            SeedHex: seedHex,
            PrimaryHex: HslToHex(h, Math.Min(0.98, sat + 0.16), 0.77, 0xFF),
            SecondaryHex: HslToHex((h + 42.0) % 360.0, Math.Min(0.95, sat + 0.10), 0.74, 0xFF),
            OnPrimaryHex: "#FF050812",
            CapsuleBgHex: HslToHex(h, glassSat, 0.08, 0xC6),
            SheetBgHex: HslToHex(h, glassSat, 0.07, 0xE2),
            WidgetBgHex: HslToHex(h, glassSat * 0.90, 0.08, 0x9E),
            BorderRimHex: HslToHex(h, Math.Min(0.85, sat), 0.72, 0x78));
    }

    public static (double H, double S, double L) HexToHsl(string hex)
    {
        var clean = hex.Trim().TrimStart('#');
        if (clean.Length == 8) clean = clean[2..];
        if (clean.Length != 6 ||
            !byte.TryParse(clean[0..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rb) ||
            !byte.TryParse(clean[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var gb) ||
            !byte.TryParse(clean[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var bb))
        {
            return (200.0, 0.85, 0.60);
        }

        double r = rb / 255.0, g = gb / 255.0, b = bb / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double l = (max + min) * 0.5;
        double d = max - min;
        if (d < 1e-6) return (0.0, 0.0, l);

        double s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);
        double h = max == r
            ? ((g - b) / d + (g < b ? 6.0 : 0.0))
            : max == g
                ? ((b - r) / d + 2.0)
                : ((r - g) / d + 4.0);
        return (h * 60.0, s, l);
    }

    public static string HslToHex(double h, double s, double l, byte alpha)
    {
        h = ((h % 360.0) + 360.0) % 360.0;
        s = Math.Clamp(s, 0.0, 1.0);
        l = Math.Clamp(l, 0.0, 1.0);

        double c = (1.0 - Math.Abs(2.0 * l - 1.0)) * s;
        double x = c * (1.0 - Math.Abs((h / 60.0) % 2.0 - 1.0));
        double m = l - c * 0.5;

        (double r1, double g1, double b1) = h switch
        {
            < 60.0 => (c, x, 0.0),
            < 120.0 => (x, c, 0.0),
            < 180.0 => (0.0, c, x),
            < 240.0 => (0.0, x, c),
            < 300.0 => (x, 0.0, c),
            _ => (c, 0.0, x)
        };

        byte r = (byte)Math.Clamp((int)Math.Round((r1 + m) * 255.0), 0, 255);
        byte g = (byte)Math.Clamp((int)Math.Round((g1 + m) * 255.0), 0, 255);
        byte b = (byte)Math.Clamp((int)Math.Round((b1 + m) * 255.0), 0, 255);
        return $"#{alpha:X2}{r:X2}{g:X2}{b:X2}";
    }
}
