using Avalonia;
using Avalonia.Media;
using SyncFrame.Core;

namespace SyncFrame.Desktop.Theme;

public static class LuminaThemeManager
{
    public static void ApplyLiveResources(string skin, bool localPureBlack, double glassOpacity, string seedHex)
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
        res["LuminaAccentSoft"] = new SolidColorBrush(Color.FromArgb(44, accent.R, accent.G, accent.B));
        res["LuminaOnAccent"] = new SolidColorBrush(onAccent);
        res["LuminaTextPrimary"] = new SolidColorBrush(Color.Parse("#FFF8FAFC"));
        res["LuminaTextMuted"] = new SolidColorBrush(Color.Parse(isMat ? "#FFB6C0D6" : "#FFA7B8D4"));

        if (isMat)
        {
            // Authentic Material 3 Expressive (Opaque Tonal Elevation, 26px Squircle Radius, Zero Glass Glare!)
            Color rootC = localPureBlack ? Color.Parse("#FF000000") : Color.Parse("#FF10131C");
            Color cardC = localPureBlack ? Color.Parse("#FF0B0D13") : Color.Parse("#FF1A1F2E");
            Color hoverC = localPureBlack ? Color.Parse("#FF161A26") : Color.Parse("#FF252B3F");
            Color pillC = localPureBlack ? Color.Parse("#FF131722") : Color.Parse("#FF22283A");
            Color borderC = Color.FromArgb(localPureBlack ? (byte)70 : (byte)42, accent.R, accent.G, accent.B);

            res["LuminaRootBg"] = new SolidColorBrush(rootC);
            res["LuminaCardBg"] = new SolidColorBrush(cardC);
            res["LuminaCardHoverBg"] = new SolidColorBrush(hoverC);
            res["LuminaCardBorder"] = new SolidColorBrush(borderC);
            res["LuminaCardHoverBorder"] = new SolidColorBrush(accent);
            res["LuminaPillBg"] = new SolidColorBrush(pillC);
            res["LuminaPillHoverBg"] = new SolidColorBrush(Color.FromArgb(64, accent.R, accent.G, accent.B));
            res["LuminaCapsuleBg"] = new SolidColorBrush(localPureBlack ? Color.Parse("#F5080A0F") : Color.Parse("#F8171B28"));
            res["LuminaHeroBg"] = new SolidColorBrush(Color.FromArgb(255, (byte)(20 + accent.R / 7), (byte)(24 + accent.G / 7), (byte)(38 + accent.B / 7)));
            res["LuminaCardRadius"] = new CornerRadius(26);
            res["LuminaHeroRadius"] = new CornerRadius(28);
            res["LuminaPillRadius"] = new CornerRadius(18);
            res["LuminaCardBorderThick"] = new Thickness(1.2);
        }
        else
        {
            // Authentic Frosty Liquid Glass (Airy Translucent Crystal + Specular Rim + 18px Radius!)
            double op = Math.Clamp(glassOpacity, 0.15, 1.0);
            byte rootA = localPureBlack ? (byte)242 : (byte)Math.Clamp((int)Math.Round(38 + op * 112), 34, 175);
            byte cardA = localPureBlack ? (byte)24 : (byte)Math.Clamp((int)Math.Round(18 + op * 36), 18, 64);
            byte hoverA = (byte)Math.Min(110, cardA + 26);

            res["LuminaRootBg"] = new SolidColorBrush(localPureBlack ? Color.FromArgb(rootA, 0, 0, 0) : Color.FromArgb(rootA, 7, 11, 20));
            res["LuminaCardBg"] = new SolidColorBrush(Color.FromArgb(cardA, 255, 255, 255));
            res["LuminaCardHoverBg"] = new SolidColorBrush(Color.FromArgb(hoverA, 255, 255, 255));
            res["LuminaCardBorder"] = new SolidColorBrush(Color.FromArgb(localPureBlack ? (byte)78 : (byte)92, 255, 255, 255));
            res["LuminaCardHoverBorder"] = new SolidColorBrush(Color.FromArgb(215, accent.R, accent.G, accent.B));
            res["LuminaPillBg"] = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
            res["LuminaPillHoverBg"] = new SolidColorBrush(Color.FromArgb(56, 255, 255, 255));
            res["LuminaCapsuleBg"] = new SolidColorBrush(localPureBlack ? Color.FromArgb(228, 4, 5, 8) : Color.FromArgb(165, 10, 15, 28));
            res["LuminaHeroBg"] = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(72, accent.R, accent.G, accent.B), 0),
                    new GradientStop(Color.FromArgb(44, accent2.R, accent2.G, accent2.B), 0.55),
                    new GradientStop(Color.FromArgb(32, 255, 255, 255), 1)
                }
            };
            res["LuminaCardRadius"] = new CornerRadius(18);
            res["LuminaHeroRadius"] = new CornerRadius(20);
            res["LuminaPillRadius"] = new CornerRadius(13);
            res["LuminaCardBorderThick"] = new Thickness(1.0);
        }
    }
}
