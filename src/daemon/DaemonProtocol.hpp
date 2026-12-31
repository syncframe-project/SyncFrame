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
    static constexpr const char* kVideoSocket    = "syncframe_video_v2";
    static constexpr const char* kRemoteDexPath  = "/data/local/tmp/syncframe-daemon.jar";
    static constexpr uint32_t kReadOnlyFileMode  = 33060u; // 0100444 required by Android 14-17 ART!

    static std::string buildInjectTextCommand(const std::string& utf8Text);
    static DaemonCaps parseCapsJson(const std::string& json);
    static DaemonTelemetry parseTelemetryJson(const std::string& json);
    static std::string extractWlanIpv4(const std::string& ipAddrOutput);
    static int alignDisplayDimension(int px, bool mediaTekSafe);
};

} // namespace syncframe::daemon
