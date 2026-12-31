#pragma once
#include <string>
#include <unordered_map>
namespace syncframe::transport {
struct DeviceProfile {
    std::string manufacturer, model, androidVersion, socHardware, abi, quirkNote;
    int sdkInt = 0;
    bool isMediaTek=false, isXiaomi=false, isSamsung=false, supportsFlexDisplay=false, requiresConservativeEncoder=false;
};
class DeviceProfiler {
public:
    static std::unordered_map<std::string, std::string> parseGetPropOutput(const std::string& rawOutput);
    static DeviceProfile profileFromGetProp(const std::string& rawOutput);
};
} // namespace syncframe::transport
