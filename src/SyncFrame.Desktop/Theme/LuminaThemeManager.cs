using Avalonia;
using Avalonia.Media;
using SyncFrame.Core;

namespace SyncFrame.Desktop.Theme;

public static class LuminaThemeManager
{
    public static void ApplyLiveResources(string skin, double glassOpacity, string seedHex)
    {
        var app = Application.Current;
        if (app is null) return;

        bool isMat = string.Equals(skin, "Material", StringComparison.OrdinalIgnoreCase);
        var pal = DynamicGlassPalette.FromSeedHex(string.IsNullOrWhiteSpace(seedHex) ? "#38BDF8" : seedHex);
        Color accent = Color.Parse(pal.PrimaryHex);
        Color accent2 = Color.Parse(pal.SecondaryHex);
        Color onAccent = Color.Parse("#FF040710");

        var res = app.Resources;
        res["LuminaAccent"] = new SolidColorBrush(accent);
        res["LuminaAccentSoft"] = new SolidColorBrush(Color.FromArgb(46, accent.R, accent.G, accent.B));
        res["LuminaOnAccent"] = new SolidColorBrush(onAccent);
        res["LuminaTextPrimary"] = new SolidColorBrush(Color.Parse("#FFF8FAFC"));
        res["LuminaTextMuted"] = new SolidColorBrush(Color.Parse(isMat ? "#FFB6C0D8" : "#FFAEC0DC"));

        if (isMat)
        {
            res["LuminaRootBg"] = new SolidColorBrush(Color.Parse("#FF0F121A"));
            res["LuminaCardBg"] = new SolidColorBrush(Color.Parse("#FF191E2C"));
            res["LuminaCardHoverBg"] = new SolidColorBrush(Color.Parse("#FF232A3E"));
            res["LuminaCardBorder"] = new SolidColorBrush(Color.FromArgb(44, accent.R, accent.G, accent.B));
            res["LuminaCardHoverBorder"] = new SolidColorBrush(accent);
            res["LuminaPillBg"] = new SolidColorBrush(Color.Parse("#FF22283A"));
            res["LuminaPillHoverBg"] = new SolidColorBrush(Color.FromArgb(72, accent.R, accent.G, accent.B));
            res["LuminaCapsuleBg"] = new SolidColorBrush(Color.Parse("#FA161B28"));
            res["LuminaHeroBg"] = new SolidColorBrush(Color.FromArgb(255, (byte)(22 + accent.R / 7), (byte)(26 + accent.G / 7), (byte)(40 + accent.B / 7)));
            res["LuminaCardRadius"] = new CornerRadius(26);
            res["LuminaHeroRadius"] = new CornerRadius(28);
            res["LuminaPillRadius"] = new CornerRadius(18);
            res["LuminaCardBorderThick"] = new Thickness(1.2);
        }
        else
        {
            double op = Math.Clamp(glassOpacity, 0.15, 1.0);
            byte rootA = (byte)Math.Clamp((int)Math.Round(74 + op * 118), 68, 206);
            byte cardTopA = (byte)Math.Clamp((int)Math.Round(30 + op * 36), 28, 72);
            byte cardBotA = (byte)Math.Clamp((int)Math.Round(90 + op * 70), 82, 172);
            byte hoverA = (byte)Math.Min(120, cardTopA + 30);

            res["LuminaRootBg"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(rootA, (byte)(8 + accent.R / 18), (byte)(12 + accent.G / 18), (byte)(24 + accent.B / 16)), 0),
                    new GradientStop(Color.FromArgb((byte)Math.Min(230, rootA + 22), 6, 9, 18), 1)
                }
            };
            res["LuminaCardBg"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(cardTopA, 255, 255, 255), 0),
                    new GradientStop(Color.FromArgb(cardBotA, 11, 16, 29), 1)
                }
            };
            res["LuminaCardHoverBg"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(hoverA, 255, 255, 255), 0),
                    new GradientStop(Color.FromArgb(cardBotA, (byte)(14 + accent.R / 14), (byte)(20 + accent.G / 14), (byte)(36 + accent.B / 14)), 1)
                }
            };
            res["LuminaCardBorder"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(132, 255, 255, 255), 0),
                    new GradientStop(Color.FromArgb(56, 255, 255, 255), 0.5),
                    new GradientStop(Color.FromArgb(30, 255, 255, 255), 1)
                }
            };
            res["LuminaCardHoverBorder"] = new SolidColorBrush(Color.FromArgb(228, accent.R, accent.G, accent.B));
            res["LuminaPillBg"] = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255));
            res["LuminaPillHoverBg"] = new SolidColorBrush(Color.FromArgb(62, 255, 255, 255));
            res["LuminaCapsuleBg"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(182, 18, 24, 42), 0),
                    new GradientStop(Color.FromArgb(218, 8, 12, 22), 1)
                }
            };
            res["LuminaHeroBg"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(88, accent.R, accent.G, accent.B), 0),
                    new GradientStop(Color.FromArgb(52, accent2.R, accent2.G, accent2.B), 0.55),
                    new GradientStop(Color.FromArgb(148, 10, 15, 28), 1)
                }
            };
            res["LuminaCardRadius"] = new CornerRadius(18);
            res["LuminaHeroRadius"] = new CornerRadius(22);
            res["LuminaPillRadius"] = new CornerRadius(13);
            res["LuminaCardBorderThick"] = new Thickness(1.0);
        }
    }
}
