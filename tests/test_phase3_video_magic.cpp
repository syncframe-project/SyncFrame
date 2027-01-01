#include "../src/video/VideoStreamFraming.hpp"
#include "../src/input/MagicHomographySolver.hpp"
#include <cmath>
#include <iostream>
#include <string>

using namespace syncframe::video;
using namespace syncframe::input;
static int gPass = 0, gFail = 0;
static void check(bool c, const std::string& l) { if (c) { ++gPass; std::cout << "  [PASS] " << l << "\n"; } else { ++gFail; std::cerr << "  [FAIL] " << l << "\n"; } }

int main() {
    std::cout << "=== SyncFrame 2.0 Phase 3 SFV3 (HEVC/AV1) & Magic Input Tests (C++20) ===\n";
    {
        VideoAccessUnit u1{VideoCodecId::Hevc, 1, 0, 123456ULL, 1080, 2400, {0x00, 0x00, 0x00, 0x01, 0x40, 0x01}};
        VideoAccessUnit u2{VideoCodecId::Av1,  2, 1, 140122ULL, 1440, 3200, {0x12, 0x00, 0x0A, 0x0B}};
        auto b1 = VideoStreamFraming::encodeUnit(u1), b2 = VideoStreamFraming::encodeUnit(u2);
        VideoStreamAssembler asmbl;
        uint8_t noise[4] = {0xAA, 0xBB, 0xCC, 0xDD};
        asmbl.feed(noise, 4); asmbl.feed(b1.data(), 14);
        VideoAccessUnit out;
        check(!asmbl.popUnit(out), "SFV3 waits for incomplete HEVC packet");
        asmbl.feed(b1.data() + 14, b1.size() - 14); asmbl.feed(b2.data(), b2.size());
        check(asmbl.popUnit(out) && out.codec == VideoCodecId::Hevc && out.flags == 1 && out.ptsUs == 123456ULL && out.nalBytes == u1.nalBytes,
              "SFV3 resyncs past noise & decodes H.265/HEVC config NALU");
        check(asmbl.popUnit(out) && out.codec == VideoCodecId::Av1 && out.flags == 2 && out.width == 1440 && out.nalBytes == u2.nalBytes,
              "SFV3 decodes AV1 keyframe OBU packet");
    }
    {
        auto outSide = TouchMapper::mapViewportToNormalized(100, 400, 1200, 800, 1080, 2400, 0);
        check(!outSide.inside, "TouchMapper rejects pillarbox margins");
        auto ctr = TouchMapper::mapViewportToNormalized(600, 400, 1200, 800, 1080, 2400, 0);
        check(ctr.inside && std::fabs(ctr.normX - 0.5) < 1e-4 && std::fabs(ctr.normY - 0.5) < 1e-4, "TouchMapper maps center");
        auto r90 = TouchMapper::mapViewportToNormalized(200, 100, 1000, 500, 500, 1000, 1);
        check(r90.inside && r90.normX >= 0.0 && r90.normX <= 1.0, "TouchMapper handles 90-deg rotation");
    }
    {
        MagicHomographySolver solver;
        std::array<Point2D, 4> src = {{{0,0}, {1,0}, {1,1}, {0,1}}};
        std::array<Point2D, 4> dst = {{{100,50}, {1820,80}, {1900,1020}, {60,1050}}};
        check(solver.calibrate(src, dst), "MagicHomographySolver calibrates perspective quad");
        double maxErr = 0.0;
        for (int i = 0; i < 4; ++i) { auto pr = solver.project(src[i]); maxErr = std::max(maxErr, std::hypot(pr.x - dst[i].x, pr.y - dst[i].y)); }
        check(maxErr < 1e-4, "Homography corner precision < 1e-4 px");
        std::array<Point2D, 4> bad = {{{0,0}, {1,1}, {2,2}, {3,3}}};
        check(!solver.calibrate(bad, dst), "Rejects degenerate collinear quad");
    }
    std::cout << "=== Phase 3 SFV3 Tests: " << gPass << " passed, " << gFail << " failed ===\n";
    return gFail == 0 ? 0 : 1;
}
