#include "AdbPacket.hpp"
#include <cstring>

namespace syncframe::transport {
namespace {
inline void writeLe32(uint8_t* dst, uint32_t v) { dst[0]=v&0xFFu; dst[1]=(v>>8)&0xFFu; dst[2]=(v>>16)&0xFFu; dst[3]=(v>>24)&0xFFu; }
inline uint32_t readLe32(const uint8_t* s) { return uint32_t(s[0]) | (uint32_t(s[1])<<8) | (uint32_t(s[2])<<16) | (uint32_t(s[3])<<24); }
}
std::string AdbPacket::payloadAsString() const {
    if (payload.empty()) return {};
    size_t n = payload.size();
    while (n > 0 && payload[n - 1] == 0) --n;
    return std::string(reinterpret_cast<const char*>(payload.data()), n);
}
uint32_t AdbWire::payloadChecksum(const uint8_t* data, size_t len) {
    uint32_t s = 0; for (size_t i = 0; i < len; ++i) s += data[i]; return s;
}
AdbPacket AdbWire::makePacket(AdbCommand cmd, uint32_t arg0, uint32_t arg1, const std::vector<uint8_t>& payload) {
    AdbPacket p; p.header.command = static_cast<uint32_t>(cmd); p.header.arg0 = arg0; p.header.arg1 = arg1;
    p.header.dataLength = static_cast<uint32_t>(payload.size());
    p.header.dataCrc32 = payloadChecksum(payload.data(), payload.size());
    p.header.magic = p.header.command ^ 0xFFFFFFFFu;
    p.payload = payload;
    return p;
}
AdbPacket AdbWire::makePacket(AdbCommand cmd, uint32_t arg0, uint32_t arg1, const std::string& text, bool nul) {
    std::vector<uint8_t> b(text.begin(), text.end()); if (nul) b.push_back(0);
    return makePacket(cmd, arg0, arg1, b);
}
std::vector<uint8_t> AdbWire::serialize(const AdbPacket& pkt) {
    std::vector<uint8_t> out(kHeaderSize + pkt.payload.size());
    writeLe32(out.data()+0, pkt.header.command); writeLe32(out.data()+4, pkt.header.arg0);
    writeLe32(out.data()+8, pkt.header.arg1); writeLe32(out.data()+12, static_cast<uint32_t>(pkt.payload.size()));
    writeLe32(out.data()+16, pkt.header.dataCrc32); writeLe32(out.data()+20, pkt.header.command ^ 0xFFFFFFFFu);
    if (!pkt.payload.empty()) std::memcpy(out.data()+kHeaderSize, pkt.payload.data(), pkt.payload.size());
    return out;
}
bool AdbWire::parseHeader(const uint8_t* bytes, size_t len, AdbHeader& h) {
    if (!bytes || len < kHeaderSize) return false;
    h.command=readLe32(bytes); h.arg0=readLe32(bytes+4); h.arg1=readLe32(bytes+8);
    h.dataLength=readLe32(bytes+12); h.dataCrc32=readLe32(bytes+16); h.magic=readLe32(bytes+20);
    return ((h.command ^ 0xFFFFFFFFu) == h.magic) && (h.dataLength <= 4 * 1024 * 1024);
}
bool AdbWire::verifyPayload(const AdbHeader& h, const std::vector<uint8_t>& p, bool allowZero) {
    if (p.size() != h.dataLength) return false;
    if (allowZero && h.dataCrc32 == 0) return true;
    return payloadChecksum(p.data(), p.size()) == h.dataCrc32;
}
std::vector<uint8_t> AdbWire::makeSyncRequest(const char id[4], const std::string& pathWithMode) {
    std::vector<uint8_t> out(8 + pathWithMode.size());
    std::memcpy(out.data(), id, 4); writeLe32(out.data()+4, static_cast<uint32_t>(pathWithMode.size()));
    std::memcpy(out.data()+8, pathWithMode.data(), pathWithMode.size()); return out;
}
std::vector<uint8_t> AdbWire::makeSyncDataChunk(const uint8_t* data, uint32_t len) {
    std::vector<uint8_t> out(8 + len); std::memcpy(out.data(), "DATA", 4); writeLe32(out.data()+4, len);
    if (len > 0 && data) std::memcpy(out.data()+8, data, len);
    return out;
}
std::vector<uint8_t> AdbWire::makeSyncDone(uint32_t mtime) {
    std::vector<uint8_t> out(8); std::memcpy(out.data(), "DONE", 4); writeLe32(out.data()+4, mtime); return out;
}
std::vector<uint8_t> AdbWire::makeSyncQuit() {
    std::vector<uint8_t> out(8, 0); std::memcpy(out.data(), "QUIT", 4); return out;
}
} // namespace syncframe::transport
