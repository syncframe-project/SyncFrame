#include "DaemonProtocol.hpp"

#include <algorithm>
#include <cstdlib>
#include <regex>

namespace syncframe::daemon {

namespace {

std::string getStr(const std::string& j, const std::string& k, const std::string& def = "") {
    size_t p = j.find("\"" + k + "\"");
    if (p == std::string::npos) return def;
    p = j.find(':', p);
    if (p == std::string::npos) return def;
    size_t q1 = j.find('"', p + 1);
    if (q1 == std::string::npos) return def;
    size_t q2 = j.find('"', q1 + 1);
    if (q2 == std::string::npos) return def;
    return j.substr(q1 + 1, q2 - q1 - 1);
}

double getNum(const std::string& j, const std::string& k, double def = 0.0) {
    size_t p = j.find("\"" + k + "\"");
    if (p == std::string::npos) return def;
    p = j.find(':', p);
    if (p == std::string::npos) return def;
    ++p;
    while (p < j.size() && (j[p] == ' ' || j[p] == '\t')) ++p;
    char* e = nullptr;
    double v = std::strtod(j.c_str() + p, &e);
    return (e == j.c_str() + p) ? def : v;
}

bool getBool(const std::string& j, const std::string& k, bool def = false) {
    size_t p = j.find("\"" + k + "\"");
    if (p == std::string::npos) return def;
    p = j.find(':', p);
    if (p == std::string::npos) return def;
    ++p;
    while (p < j.size() && (j[p] == ' ' || j[p] == '\t')) ++p;
    if (j.compare(p, 4, "true") == 0) return true;
    if (j.compare(p, 5, "false") == 0) return false;
    return def;
}

} // namespace

std::string DaemonProtocol::buildInjectTextCommand(const std::string& utf8Text) {
    std::string clean;
    clean.reserve(utf8Text.size());
    for (char c : utf8Text) {
        if (c == '\r' || c == '\n') clean.push_back(' ');
        else clean.push_back(c);
    }
    return "INJECT_TEXT " + clean;
}

DaemonCaps DaemonProtocol::parseCapsJson(const std::string& json) {
    DaemonCaps c;
    c.ok = getBool(json, "ok", false);
    c.version = getStr(json, "version");
    c.uid = static_cast<int>(getNum(json, "uid", 0));
    c.sdk = static_cast<int>(getNum(json, "sdk", 0));
    c.model = getStr(json, "model");
    c.hasHevc = getBool(json, "hevc", false);
    c.hasAv1 = getBool(json, "av1", false);
    c.isMediaTek = getBool(json, "mtk", false);
    c.encoderName = getStr(json, "encoder");
    c.panelOff = getBool(json, "panelOff", false);
    return c;
}

DaemonTelemetry DaemonProtocol::parseTelemetryJson(const std::string& json) {
    DaemonTelemetry t;
    t.ok = getBool(json, "ok", false);
    t.panelOff = getBool(json, "panelOff", false);
    t.displaySummary = getStr(json, "display");
    t.batteryPercent = static_cast<int>(getNum(json, "battery", -1));
    t.temperatureC = getNum(json, "tempC", 0.0);
    return t;
}

std::string DaemonProtocol::extractWlanIpv4(const std::string& ipAddrOutput) {
    static const std::regex kInetRe(R"(inet\s+(\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3}))");
    std::smatch m;
    if (std::regex_search(ipAddrOutput, m, kInetRe) && m.size() >= 2) {
        std::string ip = m[1].str();
        if (ip.rfind("127.", 0) != 0) return ip;
    }
    return "";
}

int DaemonProtocol::alignDisplayDimension(int px, bool mediaTekSafe) {
    int align = mediaTekSafe ? 16 : 8;
    int clamped = std::clamp(px, 320, 3840);
    return (clamped / align) * align;
}

} // namespace syncframe::daemon
