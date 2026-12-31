#include "MdnsPacket.hpp"
#include <cstddef>
#include <cstdio>
#include <unordered_map>

namespace syncframe::transport {
namespace {
uint16_t readBe16(const uint8_t* p) { return (static_cast<uint16_t>(p[0]) << 8) | p[1]; }
void pushBe16(std::vector<uint8_t>& o, uint16_t v) { o.push_back(static_cast<uint8_t>((v>>8)&0xFF)); o.push_back(static_cast<uint8_t>(v&0xFF)); }
void encodeDnsName(std::vector<uint8_t>& o, const std::string& name) {
    size_t s = 0;
    while (s < name.size()) {
        size_t d = name.find('.', s); if (d == std::string::npos) d = name.size();
        size_t n = d - s;
        if (n > 0 && n <= 63) { o.push_back(static_cast<uint8_t>(n)); o.insert(o.end(), name.begin()+static_cast<ptrdiff_t>(s), name.begin()+static_cast<ptrdiff_t>(d)); }
        s = d + 1;
    }
    o.push_back(0);
}
bool decodeDnsName(const uint8_t* d, size_t len, size_t& ioOff, std::string& out) {
    out.clear(); size_t pos = ioOff; bool jumped = false; int hops = 0;
    while (pos < len) {
        uint8_t b = d[pos];
        if (b == 0) { if (!jumped) ioOff = pos + 1; return true; }
        if ((b & 0xC0u) == 0xC0u) {
            if (pos + 1 >= len) return false;
            uint16_t ptr = ((b & 0x3Fu) << 8) | d[pos + 1];
            if (ptr >= len || ++hops > 16) return false;
            if (!jumped) ioOff = pos + 2;
            pos = ptr; jumped = true;
        } else {
            ++pos; if (pos + b > len) return false;
            if (!out.empty()) out.push_back('.');
            out.append(reinterpret_cast<const char*>(d + pos), b); pos += b;
        }
    }
    return false;
}
}
std::vector<uint8_t> MdnsPacket::buildPtrQuery(const std::vector<std::string>& svcs) {
    std::vector<uint8_t> o; o.reserve(64);
    pushBe16(o, 0); pushBe16(o, 0); pushBe16(o, static_cast<uint16_t>(svcs.size())); pushBe16(o, 0); pushBe16(o, 0); pushBe16(o, 0);
    for (const auto& s : svcs) { encodeDnsName(o, s); pushBe16(o, 12); pushBe16(o, 1); }
    return o;
}
std::vector<DiscoveredService> MdnsPacket::parseResponse(const uint8_t* d, size_t len, const std::string& senderIp) {
    std::vector<DiscoveredService> res; if (!d || len < 12) return res;
    uint16_t qd=readBe16(d+4), an=readBe16(d+6), ns=readBe16(d+8), ar=readBe16(d+10);
    size_t pos = 12; std::string tmp;
    for (uint16_t i=0; i<qd; ++i) { if (!decodeDnsName(d, len, pos, tmp) || pos+4 > len) return res; pos += 4; }
    struct Srv { std::string host; uint16_t port=0; };
    std::unordered_map<std::string, std::string> ptrMap, txtMap, aMap;
    std::unordered_map<std::string, Srv> srvMap;
    uint32_t total = uint32_t(an) + ns + ar;
    for (uint32_t i=0; i<total && pos < len; ++i) {
        std::string rn; if (!decodeDnsName(d, len, pos, rn) || pos+10 > len) break;
        uint16_t rt = readBe16(d+pos), rdl = readBe16(d+pos+8); pos += 10;
        if (pos + rdl > len) break;
        size_t rs = pos;
        if (rt == 12) { size_t p=rs; std::string t; if (decodeDnsName(d, len, p, t)) ptrMap[t] = rn; }
        else if (rt == 33 && rdl >= 6) { uint16_t port=readBe16(d+rs+4); size_t p=rs+6; std::string h; if (decodeDnsName(d, len, p, h)) srvMap[rn] = Srv{h, port}; }
        else if (rt == 1 && rdl == 4) { char ip[32]; std::snprintf(ip, sizeof(ip), "%u.%u.%u.%u", d[rs], d[rs+1], d[rs+2], d[rs+3]); aMap[rn] = ip; }
        else if (rt == 16) { std::string tx; size_t p=rs; while (p < rs+rdl) { uint8_t l=d[p++]; if (p+l > rs+rdl) break; if (!tx.empty()) tx += "; "; tx.append(reinterpret_cast<const char*>(d+p), l); p += l; } txtMap[rn] = tx; }
        pos = rs + rdl;
    }
    for (const auto& [inst, srv] : srvMap) {
        DiscoveredService ds; ds.instanceName = inst;
        ds.serviceType = ptrMap.count(inst) ? ptrMap[inst] : (inst.find('.') != std::string::npos ? inst.substr(inst.find('.')+1) : "");
        ds.hostName = srv.host; ds.port = srv.port;
        ds.ipv4 = aMap.count(srv.host) ? aMap[srv.host] : senderIp;
        if (txtMap.count(inst)) ds.txtSummary = txtMap[inst];
        if (!ds.ipv4.empty() && ds.port > 0) res.push_back(std::move(ds));
    }
    return res;
}
} // namespace syncframe::transport
