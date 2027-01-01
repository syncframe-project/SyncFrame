#pragma once
#include <string>

namespace syncframe::transport {

struct SyncConfigData {
    int schemaVersion = 3;
    std::string designMode = "FrostyGlass";
    std::string language = "FA";
    std::string graphicsMode = "Balanced";
    std::string activeWallpaper = "rostam";
    double lightIntensity = 0.95;
    double glassBlurLevel = 0.55;
    double wallpaperDim = 0.0;
    bool lightMotion = true;
    bool floorReflection = true;
    std::string primaryHex = "#F72585";
    std::string secondaryHex = "#7209B7";
    std::string lastDeviceIp;
    int lastDevicePort = 5555;
    bool autoConnectLastDevice = true;
    bool autoInstallCompanion = true;
    bool autoScreenOffOnMirror = true;
    bool autoSyncClipboard = true;
    std::string dexCalendarMode = "Jalali";
    bool preferH265 = true;
    int dexAppDpi = 160;
    bool magicInputEnabled = true;
    double magicSensitivity = 1.0;
    bool magicVolSlides = true;
    bool sensitiveClipboardGuard = true;
    bool otpAutoClear60s = true;
    bool forwardNotifsToWindows = true;
    int widgetRefreshSec = 10;
    bool mediaHotkeysEnabled = true;
    bool onboardingCompleted = false;
};

class ConfigSyncManifest {
public:
    static std::string serializeJson(const SyncConfigData& cfg);
    static SyncConfigData deserializeJson(const std::string& json);
    static bool saveAtomic(const std::string& filePathUtf8, const SyncConfigData& cfg);
    static bool load(const std::string& filePathUtf8, SyncConfigData& outCfg);
};

} // namespace syncframe::transport
