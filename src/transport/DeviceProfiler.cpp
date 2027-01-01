#include "DeviceProfiler.hpp"
#include <algorithm>
#include <cctype>
#include <sstream>
namespace syncframe::transport {
namespace {
std::string toLow(std::string s) { std::transform(s.begin(), s.end(), s.begin(), [](unsigned char c){ return static_cast<char>(std::tolower(c)); }); return s; }
}
std::unordered_map<std::string, std::string> DeviceProfiler::parseGetPropOutput(const std::string& raw) {
    std::unordered_map<std::string, std::string> props;
    std::istringstream iss(raw); std::string line;
    while (std::getline(iss, line)) {
        if (!line.empty() && line.back() == '\r') line.pop_back();
        size_t k1=line.find('['), k2=line.find(']', k1==std::string::npos?0:k1+1);
        size_t v1=line.find('[', k2==std::string::npos?0:k2+1), v2=line.find(']', v1==std::string::npos?0:v1+1);
        if (k1!=std::string::npos && k2!=std::string::npos && v1!=std::string::npos && v2!=std::string::npos)
            props[line.substr(k1+1, k2-k1-1)] = line.substr(v1+1, v2-v1-1);
    }
    return props;
}
DeviceProfile DeviceProfiler::profileFromGetProp(const std::string& raw) {
    auto m = parseGetPropOutput(raw);
    auto g = [&](const std::string& k){ auto it=m.find(k); return it!=m.end()?it->second:""; };
    DeviceProfile p;
    p.manufacturer = g("ro.product.manufacturer"); p.model = g("ro.product.model");
    p.androidVersion = g("ro.build.version.release");
    try { std::string s = g("ro.build.version.sdk"); if (!s.empty()) p.sdkInt = std::stoi(s); } catch (...) {}
    p.socHardware = g("ro.soc.model"); if (p.socHardware.empty()) p.socHardware = g("ro.hardware");
    p.abi = g("ro.product.cpu.abi");
    std::string ls = toLow(p.socHardware + " " + g("ro.board.platform"));
    std::string lm = toLow(p.manufacturer + " " + g("ro.product.brand"));
    p.isMediaTek = ls.find("mt")!=std::string::npos || ls.find("mediatek")!=std::string::npos || ls.find("dimensity")!=std::string::npos;
    p.isXiaomi   = lm.find("xiaomi")!=std::string::npos || lm.find("poco")!=std::string::npos || lm.find("redmi")!=std::string::npos;
    p.isSamsung  = lm.find("samsung")!=std::string::npos;
    p.supportsFlexDisplay = (p.sdkInt >= 31);
    p.requiresConservativeEncoder = p.isMediaTek;
    p.quirkNote = p.isMediaTek ? "MediaTek SoC: align display to 16px."
                 : p.isXiaomi ? "Xiaomi/POCO: high-bitrate H.265/AV1 ready."
                 : "Standard Android profile ready.";
    return p;
}
} // namespace syncframe::transport
