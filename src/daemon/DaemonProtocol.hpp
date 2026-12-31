#pragma once

#include <cstdint>
#include <string>

namespace syncframe::daemon {

struct DaemonCaps {
    bool ok = false;
    std::string version;
    int uid = 0;
    int sdk = 0;
    std::string model;
    bool hasHevc = false;
    bool hasAv1 = false;
    bool isMediaTek = false;
    std::string encoderName;
    bool panelOff = false;
};

struct DaemonTelemetry {
    bool ok = false;
    bool panelOff = false;
    std::string displaySummary;
    int batteryPercent = -1;
    double temperatureC = 0.0;
};

class DaemonProtocol {
public:
    static constexpr const char* kAbstractSocket = "syncframe_daemon_v2";
    static constexpr const char* kRemoteDexPath  = "/data/local/tmp/syncframe-daemon.dex";

    // Formats safe INJECT_TEXT command preserving Persian Unicode (گ، پ، ژ، چ، نیم‌فاصله U+200C)
    static std::string buildInjectTextCommand(const std::string& utf8Text);

    // Parses JSON response from daemon HELLO / CAPS
    static DaemonCaps parseCapsJson(const std::string& json);

    // Parses JSON response from daemon TELEMETRY
    static DaemonTelemetry parseTelemetryJson(const std::string& json);

    // Extracts clean IPv4 address from `ip -f inet addr show wlan0` output
    static std::string extractWlanIpv4(const std::string& ipAddrOutput);

    // Aligns virtual display dimensions cleanly (16px for MediaTek, 8px otherwise)
    static int alignDisplayDimension(int px, bool mediaTekSafe);
};

} // namespace syncframe::daemon
