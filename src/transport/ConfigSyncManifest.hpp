#pragma once
#include <string>
namespace syncframe::transport {
struct SyncConfigData {
    int schemaVersion = 2;
    std::string designMode = "LiquidGlass";
    std::string language = "FA";
    std::string graphicsMode = "High";
    std::string activeWallpaper = "rostam";
    double lightIntensity = 0.95;
    double glassBlurLevel = 0.72;
    double wallpaperDim = 0.0;
    bool lightMotion = true;
    bool floorReflection = true;
    std::string lastDeviceIp;
    int lastDevicePort = 5555;
};
class ConfigSyncManifest {
public:
    static std::string serializeJson(const SyncConfigData& cfg);
    static SyncConfigData deserializeJson(const std::string& json);
    static bool saveAtomic(const std::string& filePath, const SyncConfigData& cfg);
    static bool load(const std::string& filePath, SyncConfigData& outCfg);
};
} // namespace syncframe::transport
