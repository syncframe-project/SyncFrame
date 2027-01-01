#include "../src/core/MonetColorEngine.hpp"
#include "../src/core/SfwallLoader.hpp"

#include <cassert>
#include <cmath>
#include <filesystem>
#include <iostream>
#include <string>
#include <vector>

using namespace syncframe::core;

static int gPass = 0;
static int gFail = 0;

static void check(bool cond, const std::string& label) {
    if (cond) {
        ++gPass;
        std::cout << "  [PASS] " << label << "\n";
    } else {
        ++gFail;
        std::cerr << "  [FAIL] " << label << "\n";
    }
}

int main(int argc, char** argv) {
    std::string wpDir = (argc > 1) ? argv[1] : "assets/wallpapers";
    std::cout << "=== SyncFrame 2.0 Phase 0 Core Unit Tests (C++20) ===\n";

    // 1. Monet Color Engine tests
    {
        auto p1 = MonetColorEngine::deriveDualTonePalette("#38BDF8");
        check(p1.hueSeparationDeg >= 60.0, "Monet Cyan derives >= 60 deg distinct secondary (" + p1.primaryHex + " / " + p1.secondaryHex + ")");

        auto p2 = MonetColorEngine::deriveDualTonePalette("#F72585");
        check(p2.hueSeparationDeg >= 60.0, "Monet Magenta derives >= 60 deg distinct secondary (" + p2.primaryHex + " / " + p2.secondaryHex + ")");

        auto p3 = MonetColorEngine::deriveDualTonePalette("#F59E0B");
        check(p3.hueSeparationDeg >= 60.0, "Monet Amber derives >= 60 deg distinct secondary (" + p3.primaryHex + " / " + p3.secondaryHex + ")");

        // Synthetic 2-tone cover (Magenta left + Cyan right)
        std::vector<uint8_t> cover(64 * 64 * 4, 255);
        for (int y = 0; y < 64; ++y) {
            for (int x = 0; x < 64; ++x) {
                size_t o = (static_cast<size_t>(y) * 64 + x) * 4;
                if (x < 40) { cover[o] = 245; cover[o+1] = 35; cover[o+2] = 135; }
                else        { cover[o] = 25;  cover[o+1] = 210; cover[o+2] = 245; }
            }
        }
        auto q = MonetColorEngine::extractFromRgba(cover.data(), 64, 64);
        check(q.hueSeparationDeg >= 60.0, "36-bin Monet quantizer preserves two distinct cover hues (" + q.primaryHex + " + " + q.secondaryHex + ")");
    }

    // 2. Real 4K .sfwall v2 package loading & RFC1951 Inflate verification
    const std::vector<std::pair<std::string, bool>> packs = {
        {"dex_wp_rostam.sfwall", false},
        {"dex_wp_rose.sfwall",   true},
        {"dex_wp_owl.sfwall",    false},
        {"dex_wp_logo.sfwall",   true},
    };
    for (const auto& [fn, expectSmooth] : packs) {
        std::string fullPath = (std::filesystem::path(wpDir) / fn).string();
        SfwallPackage pkg;
        std::string err;
        bool ok = SfwallLoader::loadFromFile(fullPath, pkg, err);
        check(ok, "Load & inflate " + fn + (ok ? "" : (" -> " + err)));
        if (ok) {
            bool validJpg = pkg.albedoBytes.size() > 50000 && pkg.albedoBytes[0] == 0xFF && pkg.albedoBytes[1] == 0xD8;
            bool validNorm = pkg.normalBytes.size() > 10000 && pkg.normalBytes[0] == 0x89 && pkg.normalBytes[1] == 'P';
            bool validMask = pkg.maskBytes.size() > 10000 && pkg.maskBytes[0] == 0x89 && pkg.maskBytes[1] == 'P';
            check(validJpg && validNorm && validMask, "Magic headers verified (JPEG albedo + PNG normal/mask) for " + fn);
            check(pkg.manifest.width == 3840 && pkg.manifest.height == 2160 && pkg.manifest.isSmoothGlass == expectSmooth,
                  "Manifest 4K & materialProfile (" + pkg.manifest.materialProfile + ", contactY=" + std::to_string(pkg.manifest.contactY) + ") for " + fn);
        }
    }

    // 3. Auto-normal map generation on synthetic dark crystal image
    {
        const int W = 128, H = 72;
        std::vector<uint8_t> img(W * H * 4, 0);
        for (int y = 0; y < H; ++y) {
            for (int x = 0; x < W; ++x) {
                size_t o = (static_cast<size_t>(y) * W + x) * 4;
                img[o + 3] = 255;
                int dx = x - W / 2, dy = y - H / 2;
                if (dx * dx + dy * dy < 18 * 18) {
                    uint8_t v = static_cast<uint8_t>(220 - (dx * dx + dy * dy) / 2);
                    img[o] = v; img[o + 1] = v; img[o + 2] = v;
                }
            }
        }
        AutoCrystalMaps maps;
        bool ok = SfwallLoader::generateAutoMapsFromRgba(img.data(), W, H, maps);
        check(ok && maps.normalRgba.size() == W * H * 4 && maps.maskRgba.size() == W * H * 4,
              "Auto-Normal & Optical Mask generator succeeds on custom dark crystal RGBA");
    }

    std::cout << "=== Result: " << gPass << " passed, " << gFail << " failed ===\n";
    return (gFail == 0) ? 0 : 1;
}
