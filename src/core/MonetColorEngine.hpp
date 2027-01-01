#pragma once

#include <cstdint>
#include <string>

namespace syncframe::core {

struct Rgb {
    uint8_t r = 56;
    uint8_t g = 189;
    uint8_t b = 248;
};

struct Hsl {
    double h = 198.0; // [0, 360)
    double s = 0.93;  // [0, 1]
    double l = 0.60;  // [0, 1]
};

struct MonetPalette {
    Rgb primary;
    Rgb secondary;
    std::string primaryHex;
    std::string secondaryHex;
    double hueSeparationDeg = 90.0;
};

class MonetColorEngine {
public:
    static Rgb hexToRgb(const std::string& hex);
    static std::string rgbToHex(Rgb c, bool includeAlpha = false, uint8_t alpha = 255);
    static Hsl rgbToHsl(Rgb c);
    static Rgb hslToRgb(Hsl hsl);

    // Perceptually balanced shortest angular hue distance in [0, 180]
    static double hueDistanceDeg(double h1, double h2);

    // Material You / Monet harmonic secondary tone (62-96 deg separation per hue family)
    static Rgb deriveMonetSecondary(Rgb primary);

    // Guarantees high-vibrancy dual-tone palette with >= 60 deg hue contrast
    static MonetPalette deriveDualTonePalette(const std::string& rawPrimaryHex,
                                              const std::string& rawSecondaryHex = "");

    // 36-bin (10-deg) Monet chromatic population quantizer over RGBA8888 pixels
    static MonetPalette extractFromRgba(const uint8_t* rgba, int width, int height);
};

} // namespace syncframe::core
