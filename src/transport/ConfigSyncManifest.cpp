#include "ConfigSyncManifest.hpp"
#include <algorithm>
#include <cstdlib>
#include <filesystem>
#include <fstream>
#include <sstream>

namespace syncframe::transport {
namespace {

std::filesystem::path pathFromUtf8(const std::string& utf8) {
    std::u8string u8(reinterpret_cast<const char8_t*>(utf8.data()), utf8.size());
    return std::filesystem::path(u8);
}

std::string esc(const std::string& s) {
    std::string o;
    o.reserve(s.size() + 4);
    for (char c : s) {
        if (c == '"' || c == '\\') { o.push_back('\\'); o.push_back(c); }
        else if (c == '\n') o += "\\n";
        else o.push_back(c);
    }
    return o;
}

std::string gStr(const std::string& j, const std::string& k, const std::string& d) {
    size_t p = j.find("\"" + k + "\"");
    if (p == std::string::npos) return d;
    p = j.find(':', p);
    if (p == std::string::npos) return d;
    size_t q1 = j.find('"', p + 1);
    if (q1 == std::string::npos) return d;
    size_t q2 = j.find('"', q1 + 1);
    if (q2 == std::string::npos) return d;
    return j.substr(q1 + 1, q2 - q1 - 1);
}

double gNum(const std::string& j, const std::string& k, double d) {
    size_t p = j.find("\"" + k + "\"");
    if (p == std::string::npos) return d;
    p = j.find(':', p);
    if (p == std::string::npos) return d;
    ++p;
    while (p < j.size() && (j[p] == ' ' || j[p] == '\t')) ++p;
    char* e = nullptr;
    double v = std::strtod(j.c_str() + p, &e);
    return (e == j.c_str() + p) ? d : v;
}

bool gBool(const std::string& j, const std::string& k, bool d) {
    size_t p = j.find("\"" + k + "\"");
    if (p == std::string::npos) return d;
    p = j.find(':', p);
    if (p == std::string::npos) return d;
    ++p;
    while (p < j.size() && (j[p] == ' ' || j[p] == '\t')) ++p;
    if (j.compare(p, 4, "true") == 0) return true;
    if (j.compare(p, 5, "false") == 0) return false;
    return d;
}

} // namespace

std::string ConfigSyncManifest::serializeJson(const SyncConfigData& c) {
    std::ostringstream oss;
    oss << "{\n"
        << "  \"schemaVersion\": " << c.schemaVersion << ",\n"
        << "  \"designMode\": \"" << esc(c.designMode) << "\",\n"
        << "  \"language\": \"" << esc(c.language) << "\",\n"
        << "  \"graphicsMode\": \"" << esc(c.graphicsMode) << "\",\n"
        << "  \"activeWallpaper\": \"" << esc(c.activeWallpaper) << "\",\n"
        << "  \"lightIntensity\": " << c.lightIntensity << ",\n"
        << "  \"glassBlurLevel\": " << c.glassBlurLevel << ",\n"
        << "  \"wallpaperDim\": " << c.wallpaperDim << ",\n"
        << "  \"lightMotion\": " << (c.lightMotion ? "true" : "false") << ",\n"
        << "  \"floorReflection\": " << (c.floorReflection ? "true" : "false") << ",\n"
        << "  \"primaryHex\": \"" << esc(c.primaryHex) << "\",\n"
        << "  \"secondaryHex\": \"" << esc(c.secondaryHex) << "\",\n"
        << "  \"lastDeviceIp\": \"" << esc(c.lastDeviceIp) << "\",\n"
        << "  \"lastDevicePort\": " << c.lastDevicePort << ",\n"
        << "  \"autoConnectLastDevice\": " << (c.autoConnectLastDevice ? "true" : "false") << ",\n"
        << "  \"autoInstallCompanion\": " << (c.autoInstallCompanion ? "true" : "false") << ",\n"
        << "  \"autoScreenOffOnMirror\": " << (c.autoScreenOffOnMirror ? "true" : "false") << ",\n"
        << "  \"autoSyncClipboard\": " << (c.autoSyncClipboard ? "true" : "false") << ",\n"
        << "  \"dexCalendarMode\": \"" << esc(c.dexCalendarMode) << "\",\n"
        << "  \"preferH265\": " << (c.preferH265 ? "true" : "false") << ",\n"
        << "  \"dexAppDpi\": " << c.dexAppDpi << ",\n"
        << "  \"magicInputEnabled\": " << (c.magicInputEnabled ? "true" : "false") << ",\n"
        << "  \"magicSensitivity\": " << c.magicSensitivity << ",\n"
        << "  \"magicVolSlides\": " << (c.magicVolSlides ? "true" : "false") << ",\n"
        << "  \"sensitiveClipboardGuard\": " << (c.sensitiveClipboardGuard ? "true" : "false") << ",\n"
        << "  \"otpAutoClear60s\": " << (c.otpAutoClear60s ? "true" : "false") << ",\n"
        << "  \"forwardNotifsToWindows\": " << (c.forwardNotifsToWindows ? "true" : "false") << ",\n"
        << "  \"widgetRefreshSec\": " << c.widgetRefreshSec << ",\n"
        << "  \"mediaHotkeysEnabled\": " << (c.mediaHotkeysEnabled ? "true" : "false") << ",\n"
        << "  \"onboardingCompleted\": " << (c.onboardingCompleted ? "true" : "false") << "\n"
        << "}\n";
    return oss.str();
}

SyncConfigData ConfigSyncManifest::deserializeJson(const std::string& j) {
    SyncConfigData c;
    c.schemaVersion = static_cast<int>(gNum(j, "schemaVersion", 3));
    c.designMode = gStr(j, "designMode", "FrostyGlass");
    c.language = gStr(j, "language", "FA");
    c.graphicsMode = gStr(j, "graphicsMode", "Balanced");
    c.activeWallpaper = gStr(j, "activeWallpaper", "rostam");
    c.lightIntensity = std::clamp(gNum(j, "lightIntensity", 0.95), 0.0, 1.5);
    c.glassBlurLevel = std::clamp(gNum(j, "glassBlurLevel", 0.55), 0.0, 1.0);
    c.wallpaperDim = std::clamp(gNum(j, "wallpaperDim", 0.0), 0.0, 0.65);
    c.lightMotion = gBool(j, "lightMotion", true);
    c.floorReflection = gBool(j, "floorReflection", true);
    c.primaryHex = gStr(j, "primaryHex", "#F72585");
    c.secondaryHex = gStr(j, "secondaryHex", "#7209B7");
    c.lastDeviceIp = gStr(j, "lastDeviceIp", "");
    c.lastDevicePort = static_cast<int>(gNum(j, "lastDevicePort", 5555));
    c.autoConnectLastDevice = gBool(j, "autoConnectLastDevice", true);
    c.autoInstallCompanion = gBool(j, "autoInstallCompanion", true);
    c.autoScreenOffOnMirror = gBool(j, "autoScreenOffOnMirror", true);
    c.autoSyncClipboard = gBool(j, "autoSyncClipboard", true);
    c.dexCalendarMode = gStr(j, "dexCalendarMode", "Jalali");
    c.preferH265 = gBool(j, "preferH265", true);
    c.dexAppDpi = static_cast<int>(gNum(j, "dexAppDpi", 160.0));
    c.magicInputEnabled = gBool(j, "magicInputEnabled", true);
    c.magicSensitivity = gNum(j, "magicSensitivity", 1.0);
    c.magicVolSlides = gBool(j, "magicVolSlides", true);
    c.sensitiveClipboardGuard = gBool(j, "sensitiveClipboardGuard", true);
    c.otpAutoClear60s = gBool(j, "otpAutoClear60s", true);
    c.forwardNotifsToWindows = gBool(j, "forwardNotifsToWindows", true);
    c.widgetRefreshSec = static_cast<int>(gNum(j, "widgetRefreshSec", 10.0));
    c.mediaHotkeysEnabled = gBool(j, "mediaHotkeysEnabled", true);
    c.onboardingCompleted = gBool(j, "onboardingCompleted", false);
    return c;
}

bool ConfigSyncManifest::saveAtomic(const std::string& filePathUtf8, const SyncConfigData& cfg) {
    try {
        std::filesystem::path p = pathFromUtf8(filePathUtf8);
        if (p.has_parent_path()) {
            std::error_code mkEc;
            std::filesystem::create_directories(p.parent_path(), mkEc);
        }
        std::filesystem::path tmp = p;
        tmp += ".tmp";
        {
            std::ofstream o(tmp, std::ios::binary | std::ios::trunc);
            if (!o.is_open()) return false;
            std::string j = serializeJson(cfg);
            o.write(j.data(), static_cast<std::streamsize>(j.size()));
            o.flush();
            if (!o.good()) return false;
        }
        std::error_code ec;
        std::filesystem::rename(tmp, p, ec);
        if (ec) {
            std::error_code rmEc;
            std::filesystem::remove(p, rmEc);
            ec.clear();
            std::filesystem::rename(tmp, p, ec);
        }
        return !ec;
    } catch (...) {
        return false;
    }
}

bool ConfigSyncManifest::load(const std::string& filePathUtf8, SyncConfigData& out) {
    try {
        std::filesystem::path p = pathFromUtf8(filePathUtf8);
        std::ifstream i(p, std::ios::binary);
        if (!i.is_open()) return false;
        std::ostringstream s;
        s << i.rdbuf();
        std::string txt = s.str();
        if (txt.empty()) return false;
        out = deserializeJson(txt);
        return true;
    } catch (...) {
        return false;
    }
}

} // namespace syncframe::transport
