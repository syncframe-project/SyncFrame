#include "../src/audio/ProgressiveAudioBuffer.hpp"
#include "../src/transport/ConfigSyncManifest.hpp"
#include <iostream>
#include <string>
#include <thread>
#include <vector>

using namespace syncframe::audio;
using namespace syncframe::transport;

static int gPass = 0, gFail = 0;
static void check(bool c, const std::string& l) {
    if (c) { ++gPass; std::cout << "  [PASS] " << l << "\n"; }
    else   { ++gFail; std::cerr << "  [FAIL] " << l << "\n"; }
}

int main() {
    std::cout << "=== SyncFrame v1.0.0 Phase 8 Progressive Audio, Config & Plugin Tests ===\n";

    ProgressiveAudioBuffer pbuf;
    pbuf.setExpectedTotalSize(1024);
    std::thread producer([&]() {
        for (int blk = 0; blk < 4; ++blk) {
            std::vector<uint8_t> chunk(256, static_cast<uint8_t>(blk + 1));
            pbuf.append(chunk.data(), chunk.size());
        }
        pbuf.markFinished(false);
    });
    uint8_t out[1024]{};
    int64_t pos = 0;
    while (pos < 1024) {
        int r = pbuf.readAt(pos, out + pos, 128);
        if (r <= 0) break;
        pos += r;
    }
    producer.join();
    check(pos == 1024, "ProgressiveAudioBuffer streamed all 1024 bytes concurrently");
    check(out[0] == 1 && out[256] == 2 && out[512] == 3 && out[768] == 4, "ProgressiveAudioBuffer byte order preserved");
    check(pbuf.knownSize() == 1024, "ProgressiveAudioBuffer reports exact knownSize");

    uint8_t seekBuf[16]{};
    int sr = pbuf.readAt(250, seekBuf, 16);
    check(sr == 16 && seekBuf[0] == 1 && seekBuf[6] == 2, "ProgressiveAudioBuffer supports random-access seeking across chunks");

    ProgressiveAudioBuffer abuf;
    std::thread aborter([&]() { std::this_thread::sleep_for(std::chrono::milliseconds(15)); abuf.abort(); });
    int ar = abuf.readAt(0, seekBuf, 8);
    aborter.join();
    check(ar == -1, "ProgressiveAudioBuffer::abort unblocks reader cleanly");

    SyncConfigData cfg;
    cfg.preferH265 = false; cfg.dexAppDpi = 210; cfg.magicInputEnabled = true; cfg.magicSensitivity = 1.75;
    cfg.forwardNotifsToWindows = true; cfg.sensitiveClipboardGuard = true; cfg.otpAutoClear60s = true;
    cfg.widgetRefreshSec = 15; cfg.mediaHotkeysEnabled = true; cfg.onboardingCompleted = true;
    std::string json = ConfigSyncManifest::serializeJson(cfg);
    SyncConfigData back = ConfigSyncManifest::deserializeJson(json);
    check(back.preferH265 == false && back.dexAppDpi == 210, "ConfigSyncManifest persists preferH265 & dexAppDpi");
    check(back.magicSensitivity > 1.7 && back.magicSensitivity < 1.8, "ConfigSyncManifest persists magicSensitivity");
    check(back.forwardNotifsToWindows && back.otpAutoClear60s && back.mediaHotkeysEnabled, "ConfigSyncManifest persists WinNotifs, OTP60s & MediaHotkeys");
    check(back.widgetRefreshSec == 15 && back.onboardingCompleted == true, "ConfigSyncManifest persists widgetRefreshSec & onboardingCompleted");
    check(json.find("onboardingCompleted") != std::string::npos, "Serialized JSON contains onboardingCompleted");

    std::cout << "=== Phase 8 v1.0.0 Tests: " << gPass << " passed, " << gFail << " failed ===\n";
    return gFail == 0 ? 0 : 1;
}
