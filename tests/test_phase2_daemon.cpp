#include "../src/daemon/DaemonProtocol.hpp"
#include <iostream>
#include <string>

using namespace syncframe::daemon;
static int gPass = 0, gFail = 0;

static void check(bool cond, const std::string& label) {
    if (cond) { ++gPass; std::cout << "  [PASS] " << label << "\n"; }
    else      { ++gFail; std::cerr << "  [FAIL] " << label << "\n"; }
}

int main() {
    std::cout << "=== SyncFrame 2.0 Phase 2 Daemon Protocol Unit Tests (C++20) ===\n";

    // 1. Persian Unicode injection framing (گ پ ژ چ + نیم‌فاصله U+200C + newline sanitize)
    {
        std::string persian = "سلام SyncFrame\nگ پ ژ چ می‌خواهم";
        std::string cmd = DaemonProtocol::buildInjectTextCommand(persian);
        check(cmd.rfind("INJECT_TEXT ", 0) == 0, "INJECT_TEXT command prefix");
        check(cmd.find('\n') == std::string::npos, "Newlines stripped cleanly");
        check(cmd.find("گ") != std::string::npos && cmd.find("پ") != std::string::npos &&
              cmd.find("ژ") != std::string::npos && cmd.find("چ") != std::string::npos &&
              cmd.find("\xE2\x80\x8C") != std::string::npos,
              "Persian UTF-8 (گ پ ژ چ + ZWNJ U+200C) preserved intact");
    }

    // 2. Daemon HELLO / CAPS JSON parsing
    {
        std::string j = R"({"ok":true,"version":"2.0.0-phase2","uid":2000,"sdk":37,"model":"23049PCD8G","hevc":true,"av1":false,"mtk":false,"encoder":"c2.qti.hevc.encoder","panelOff":false})";
        auto c = DaemonProtocol::parseCapsJson(j);
        check(c.ok && c.version == "2.0.0-phase2" && c.uid == 2000 && c.sdk == 37, "Daemon CAPS UID 2000 & SDK 37 parsed");
        check(c.hasHevc && !c.hasAv1 && !c.isMediaTek && c.encoderName == "c2.qti.hevc.encoder", "Hardware H.265 encoder parsed");
    }

    // 3. Daemon TELEMETRY JSON parsing
    {
        std::string j = R"({"ok":true,"panelOff":true,"display":"1920x1080@320dpi","power":{"battery":84,"tempC":33.5}})";
        auto t = DaemonProtocol::parseTelemetryJson(j);
        check(t.ok && t.panelOff && t.displaySummary == "1920x1080@320dpi", "Daemon TELEMETRY display & panelOff parsed");
        check(t.batteryPercent == 84 && t.temperatureC > 33.4 && t.temperatureC < 33.6, "Battery 84% & 33.5C parsed");
    }

    // 4. Wi-Fi wlan0 IPv4 extraction from Android `ip -f inet addr show wlan0`
    {
        std::string raw = "22: wlan0: <BROADCAST,MULTICAST,UP,LOWER_UP> mtu 1500\n    inet 192.168.1.99/24 brd 192.168.1.255 scope global wlan0\n";
        check(DaemonProtocol::extractWlanIpv4(raw) == "192.168.1.99", "Extracts phone wlan0 IPv4 (192.168.1.99)");
        check(DaemonProtocol::extractWlanIpv4("inet 127.0.0.1/8 scope host lo").empty(), "Ignores loopback 127.0.0.1");
    }

    // 5. MediaTek 16px vs Standard 8px VirtualDisplay alignment
    {
        check(DaemonProtocol::alignDisplayDimension(1366, true) == 1360, "MediaTek 16px alignment (1366 -> 1360)");
        check(DaemonProtocol::alignDisplayDimension(1366, false) == 1360, "Standard 8px alignment (1366 -> 1360)");
        check(DaemonProtocol::alignDisplayDimension(1080, true) == 1072, "MediaTek 16px alignment (1080 -> 1072)");
    }

    std::cout << "=== Phase 2 Tests: " << gPass << " passed, " << gFail << " failed ===\n";
    return (gFail == 0) ? 0 : 1;
}
