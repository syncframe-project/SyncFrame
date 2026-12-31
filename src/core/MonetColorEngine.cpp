#include "MonetColorEngine.hpp"

#include <algorithm>
#include <array>
#include <cmath>
#include <cstdio>

namespace syncframe::core {

namespace {

int hexNibble(char c) {
    if (c >= '0' && c <= '9') return c - '0';
    if (c >= 'a' && c <= 'f') return 10 + (c - 'a');
    if (c >= 'A' && c <= 'F') return 10 + (c - 'A');
    return -1;
}

double hue2rgb(double p, double q, double t) {
    if (t < 0.0) t += 1.0;
    if (t > 1.0) t -= 1.0;
    if (t < 1.0 / 6.0) return p + (q - p) * 6.0 * t;
    if (t < 0.5) return q;
    if (t < 2.0 / 3.0) return p + (q - p) * (2.0 / 3.0 - t) * 6.0;
    return p;
}

} // namespace

Rgb MonetColorEngine::hexToRgb(const std::string& hex) {
    std::string clean;
    clean.reserve(hex.size());
    for (char ch : hex) {
        if (ch == '#' || ch == ' ' || ch == '\t' || ch == '\r' || ch == '\n') continue;
        clean.push_back(ch);
    }
    if (clean.size() == 8) {
        clean = clean.substr(2); // Strip AA prefix (#AARRGGBB -> RRGGBB)
    }
    if (clean.size() != 6) {
        return Rgb{56, 189, 248};
    }
    auto parseByte = [&](size_t idx) -> uint8_t {
        int hi = hexNibble(clean[idx]);
        int lo = hexNibble(clean[idx + 1]);
        if (hi < 0 || lo < 0) return 0;
        return static_cast<uint8_t>((hi << 4) | lo);
    };
    return Rgb{parseByte(0), parseByte(2), parseByte(4)};
}

std::string MonetColorEngine::rgbToHex(Rgb c, bool includeAlpha, uint8_t alpha) {
    char buf[16];
    if (includeAlpha) {
        std::snprintf(buf, sizeof(buf), "#%02X%02X%02X%02X", alpha, c.r, c.g, c.b);
    } else {
        std::snprintf(buf, sizeof(buf), "#%02X%02X%02X", c.r, c.g, c.b);
    }
    return std::string(buf);
}

Hsl MonetColorEngine::rgbToHsl(Rgb c) {
    double r = c.r / 255.0;
    double g = c.g / 255.0;
    double b = c.b / 255.0;
    double mx = std::max({r, g, b});
    double mn = std::min({r, g, b});
    double h = 0.0, s = 0.0;
    double l = (mx + mn) * 0.5;

    double d = mx - mn;
    if (d > 1e-5) {
        s = (l > 0.5) ? (d / (2.0 - mx - mn)) : (d / (mx + mn));
        if (mx == r)      h = (g - b) / d + (g < b ? 6.0 : 0.0);
        else if (mx == g) h = (b - r) / d + 2.0;
        else              h = (r - g) / d + 4.0;
        h *= 60.0;
    }
    return Hsl{std::fmod(h + 360.0, 360.0), std::clamp(s, 0.0, 1.0), std::clamp(l, 0.0, 1.0)};
}

Rgb MonetColorEngine::hslToRgb(Hsl hsl) {
    double h = std::fmod(std::fmod(hsl.h, 360.0) + 360.0, 360.0);
    double s = std::clamp(hsl.s, 0.0, 1.0);
    double l = std::clamp(hsl.l, 0.0, 1.0);

    double r = l, g = l, b = l;
    if (s > 1e-5) {
        double q = (l < 0.5) ? (l * (1.0 + s)) : (l + s - l * s);
        double p = 2.0 * l - q;
        double hk = h / 360.0;
        r = hue2rgb(p, q, hk + 1.0 / 3.0);
        g = hue2rgb(p, q, hk);
        b = hue2rgb(p, q, hk - 1.0 / 3.0);
    }
    return Rgb{
        static_cast<uint8_t>(std::clamp(static_cast<int>(std::lround(r * 255.0)), 0, 255)),
        static_cast<uint8_t>(std::clamp(static_cast<int>(std::lround(g * 255.0)), 0, 255)),
        static_cast<uint8_t>(std::clamp(static_cast<int>(std::lround(b * 255.0)), 0, 255))
    };
}

double MonetColorEngine::hueDistanceDeg(double h1, double h2) {
    double d = std::fabs(std::fmod(h1 - h2 + 360.0, 360.0));
    return (d > 180.0) ? (360.0 - d) : d;
}

Rgb MonetColorEngine::deriveMonetSecondary(Rgb primary) {
    Hsl hsl = rgbToHsl(primary);
    double h = hsl.h;
    double shift = 85.0;
    if (h >= 175.0 && h < 245.0)      shift = 92.0;  // Cyan / Azure -> Electric Violet-Magenta
    else if (h >= 245.0 && h < 300.0) shift = 76.0;  // Indigo / Violet -> Hot Rose-Magenta
    else if (h >= 300.0 || h < 20.0)  shift = -68.0; // Magenta / Rose / Red -> Deep Royal Violet
    else if (h >= 20.0 && h < 75.0)   shift = -62.0; // Gold / Amber -> Crimson Rose
    else if (h >= 75.0 && h < 175.0)  shift = 96.0;  // Emerald / Lime -> Sapphire Blue

    double s = std::clamp(hsl.s + 0.12, 0.78, 0.98);
    return hslToRgb(Hsl{h + shift, s, 0.52});
}

MonetPalette MonetColorEngine::deriveDualTonePalette(const std::string& rawPrimaryHex,
                                                     const std::string& rawSecondaryHex) {
    Rgb rawP = hexToRgb(rawPrimaryHex.empty() ? "#F72585" : rawPrimaryHex);
    Hsl pHsl = rgbToHsl(rawP);
    pHsl.s = std::clamp(pHsl.s + 0.20, 0.84, 1.0);
    pHsl.l = 0.55;
    Rgb outP = hslToRgb(pHsl);

    Rgb outS{};
    if (!rawSecondaryHex.empty()) {
        Rgb rawS = hexToRgb(rawSecondaryHex);
        Hsl sHsl = rgbToHsl(rawS);
        if (hueDistanceDeg(pHsl.h, sHsl.h) >= 60.0) {
            sHsl.s = std::clamp(sHsl.s + 0.16, 0.82, 1.0);
            sHsl.l = 0.50;
            outS = hslToRgb(sHsl);
        } else {
            outS = deriveMonetSecondary(outP);
        }
    } else {
        outS = deriveMonetSecondary(outP);
    }

    Hsl sFinal = rgbToHsl(outS);
    return MonetPalette{
        outP,
        outS,
        rgbToHex(outP),
        rgbToHex(outS),
        hueDistanceDeg(pHsl.h, sFinal.h)
    };
}

MonetPalette MonetColorEngine::extractFromRgba(const uint8_t* rgba, int width, int height) {
    if (!rgba || width <= 0 || height <= 0) {
        return deriveDualTonePalette("#F72585", "#7209B7");
    }

    std::array<double, 36> binWeight{};
    std::array<double, 36> binHueSum{};
    std::array<double, 36> binSatSum{};
    std::array<double, 36> binLumSum{};

    int stepX = std::max(1, width / 64);
    int stepY = std::max(1, height / 64);

    for (int y = 0; y < height; y += stepY) {
        for (int x = 0; x < width; x += stepX) {
            size_t off = (static_cast<size_t>(y) * static_cast<size_t>(width) + static_cast<size_t>(x)) * 4;
            if (rgba[off + 3] < 64) continue;
            Hsl hsl = rgbToHsl(Rgb{rgba[off], rgba[off + 1], rgba[off + 2]});
            if (hsl.l < 0.13 || hsl.l > 0.87 || hsl.s < 0.20) continue;

            int b = static_cast<int>(hsl.h / 10.0) % 36;
            if (b < 0) b += 36;
            double w = std::pow(hsl.s, 1.35) * (1.0 - std::fabs(hsl.l - 0.50) * 1.15);
            if (w <= 0.01) continue;

            binWeight[b] += w;
            binHueSum[b] += hsl.h * w;
            binSatSum[b] += hsl.s * w;
            binLumSum[b] += hsl.l * w;
        }
    }

    int best1 = -1;
    double w1 = 0.0;
    for (int i = 0; i < 36; ++i) {
        if (binWeight[i] > w1) {
            w1 = binWeight[i];
            best1 = i;
        }
    }
    if (best1 < 0) {
        return deriveDualTonePalette("#38BDF8");
    }

    double hue1 = binHueSum[best1] / w1;
    double sat1 = std::clamp((binSatSum[best1] / w1) + 0.12, 0.78, 0.98);
    double lum1 = std::clamp(binLumSum[best1] / w1, 0.48, 0.64);
    Rgb pRgb = hslToRgb(Hsl{hue1, sat1, lum1});

    int best2 = -1;
    double score2 = 0.0;
    for (int i = 0; i < 36; ++i) {
        if (binWeight[i] < w1 * 0.08) continue;
        double h2 = binHueSum[i] / binWeight[i];
        double dh = hueDistanceDeg(hue1, h2);
        if (dh < 62.0) continue;
        double sc = binWeight[i] * std::min(1.45, dh / 85.0);
        if (sc > score2) {
            score2 = sc;
            best2 = i;
        }
    }

    if (best2 >= 0) {
        double hue2 = binHueSum[best2] / binWeight[best2];
        double sat2 = std::clamp((binSatSum[best2] / binWeight[best2]) + 0.12, 0.78, 0.98);
        double lum2 = std::clamp(binLumSum[best2] / binWeight[best2], 0.46, 0.62);
        Rgb sRgb = hslToRgb(Hsl{hue2, sat2, lum2});
        return deriveDualTonePalette(rgbToHex(pRgb), rgbToHex(sRgb));
    }

    return deriveDualTonePalette(rgbToHex(pRgb));
}

} // namespace syncframe::core
