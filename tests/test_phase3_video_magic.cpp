#include "../src/video/VideoStreamFraming.hpp"
#include "../src/input/MagicHomographySolver.hpp"

#include <cmath>
#include <iostream>
#include <string>

using namespace syncframe::video;
using namespace syncframe::input;

static int gPass = 0, gFail = 0;
static void check(bool cond, const std::string& label) {
    if (cond) { ++gPass; std::cout << "  [PASS] " << label << "\n"; }
    else      { ++gFail; std::cerr << "  [FAIL] " << label << "\n"; }
}

int main() {
    std::cout << "=== SyncFrame 2.0 Phase 3 Video Framing & Magic Input Unit Tests (C++20) ===\n";

    // 1. SFV2 video framing + chunked reassembly + garbage resync
    {
        VideoAccessUnit u1{123456ULL, 1080, 2400, {0x00, 0x00, 0x00, 0x01, 0x67, 0x42, 0x00, 0x2A}};
        VideoAccessUnit u2{140122ULL, 1080, 2400, {0x00, 0x00, 0x00, 0x01, 0x65, 0x88, 0x84}};
        auto b1 = VideoStreamFraming::encodeUnit(u1);
        auto b2 = VideoStreamFraming::encodeUnit(u2);

        VideoStreamAssembler asmbl;
        uint8_t noise[4] = {0xAA, 0xBB, 0xCC, 0xDD};
        asmbl.feed(noise, 4);
        asmbl.feed(b1.data(), 12);
        VideoAccessUnit out;
        check(!asmbl.popUnit(out), "SFV2 waits for incomplete NALU packet");

        asmbl.feed(b1.data() + 12, b1.size() - 12);
        asmbl.feed(b2.data(), b2.size());

        bool ok1 = asmbl.popUnit(out);
        check(ok1 && out.ptsUs == 123456ULL && out.width == 1080 && out.height == 2400 && out.nalBytes == u1.nalBytes,
              "SFV2 resyncs past noise & decodes SPS/PPS NALU 1");
        bool ok2 = asmbl.popUnit(out);
        check(ok2 && out.ptsUs == 140122ULL && out.nalBytes == u2.nalBytes,
              "SFV2 decodes back-to-back IDR frame NALU 2");
    }

    // 2. TouchMapper portrait pillarbox & rotated landscape coordinate mapping
    {
        // Portrait 1080x2400 inside 1200x800 viewport -> scale = 800/2400 = 1/3 -> renW = 360, offX = 420
        auto outside = TouchMapper::mapViewportToNormalized(100, 400, 1200, 800, 1080, 2400, 0);
        check(!outside.inside, "TouchMapper rejects clicks outside black pillarbox margins");

        auto center = TouchMapper::mapViewportToNormalized(600, 400, 1200, 800, 1080, 2400, 0);
        check(center.inside && std::fabs(center.normX - 0.5) < 1e-4 && std::fabs(center.normY - 0.5) < 1e-4,
              "TouchMapper maps viewport center to exact (0.5, 0.5)");

        auto topLeft = TouchMapper::mapViewportToNormalized(420, 0, 1200, 800, 1080, 2400, 0);
        check(topLeft.inside && std::fabs(topLeft.normX) < 1e-4 && std::fabs(topLeft.normY) < 1e-4,
              "TouchMapper maps portrait top-left to (0.0, 0.0)");

        auto rot90 = TouchMapper::mapViewportToNormalized(200, 100, 1000, 500, 500, 1000, 1);
        check(rot90.inside && rot90.normX >= 0.0 && rot90.normX <= 1.0 && rot90.normY >= 0.0 && rot90.normY <= 1.0,
              "TouchMapper handles 90-degree rotated landscape cleanly");
    }

    // 3. MagicHomographySolver 4-point perspective calibration & degenerate check
    {
        MagicHomographySolver solver;
        std::array<Point2D, 4> src = {{{0.0, 0.0}, {1.0, 0.0}, {1.0, 1.0}, {0.0, 1.0}}};
        std::array<Point2D, 4> dst = {{{100.0, 50.0}, {1820.0, 80.0}, {1900.0, 1020.0}, {60.0, 1050.0}}};
        bool ok = solver.calibrate(src, dst);
        check(ok, "MagicHomographySolver calibrates 4-point perspective quad");

        double maxErr = 0.0;
        for (int i = 0; i < 4; ++i) {
            auto pr = solver.project(src[i]);
            maxErr = std::max(maxErr, std::hypot(pr.x - dst[i].x, pr.y - dst[i].y));
        }
        check(maxErr < 1e-4, "Projected corners match calibration targets within < 1e-4 px");

        auto mid = solver.project({0.5, 0.5});
        check(mid.x > 850.0 && mid.x < 1050.0 && mid.y > 480.0 && mid.y < 600.0,
              "Midpoint perspective projection falls smoothly inside monitor center");

        // Degenerate collinear quad must be rejected cleanly
        std::array<Point2D, 4> colinear = {{{0,0}, {1,1}, {2,2}, {3,3}}};
        check(!solver.calibrate(colinear, dst), "Rejects degenerate collinear calibration quad");
    }

    std::cout << "=== Phase 3 Tests: " << gPass << " passed, " << gFail << " failed ===\n";
    return (gFail == 0) ? 0 : 1;
}
