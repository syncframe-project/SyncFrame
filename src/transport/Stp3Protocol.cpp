#include "Stp3Protocol.hpp"
#include "../security/CryptoPrimitives.hpp"
#include <cstddef>
#include <cstring>

namespace syncframe::transport {
namespace {
inline void writeLe16(uint8_t* p, uint16_t v) { p[0]=v&0xFFu; p[1]=(v>>8)&0xFFu; }
inline void writeLe32(uint8_t* p, uint32_t v) { p[0]=v&0xFFu; p[1]=(v>>8)&0xFFu; p[2]=(v>>16)&0xFFu; p[3]=(v>>24)&0xFFu; }
inline uint16_t readLe16(const uint8_t* p) { return uint16_t(p[0]) | (uint16_t(p[1])<<8); }
inline uint32_t readLe32(const uint8_t* p) { return uint32_t(p[0]) | (uint32_t(p[1])<<8) | (uint32_t(p[2])<<16) | (uint32_t(p[3])<<24); }
}
std::vector<uint8_t> Stp3Codec::encode(const Stp3Frame& f) {
    std::vector<uint8_t> o(kHeaderSize + f.payload.size());
    o[0]='S'; o[1]='F'; o[2]='3'; o[3]=0;
    o[4]=static_cast<uint8_t>(f.channel); o[5]=f.flags;
    writeLe16(o.data()+6, f.streamId); writeLe32(o.data()+8, f.sequence);
    writeLe32(o.data()+12, static_cast<uint32_t>(f.payload.size()));
    writeLe32(o.data()+16, security::CryptoPrimitives::crc32c(o.data(), 16));
    if (!f.payload.empty()) std::memcpy(o.data()+kHeaderSize, f.payload.data(), f.payload.size());
    return o;
}
bool Stp3Codec::decodeSingle(const uint8_t* b, size_t len, Stp3Frame& f, size_t& consumed) {
    consumed = 0;
    if (!b || len < kHeaderSize || b[0]!='S' || b[1]!='F' || b[2]!='3' || b[3]!=0) return false;
    if (readLe32(b+16) != security::CryptoPrimitives::crc32c(b, 16)) return false;
    uint32_t pl = readLe32(b+12);
    if (pl > kMaxPayloadBytes || len < kHeaderSize + pl) return false;
    f.channel = static_cast<Stp3Channel>(b[4]); f.flags = b[5]; f.streamId = readLe16(b+6); f.sequence = readLe32(b+8);
    f.payload.assign(b+kHeaderSize, b+kHeaderSize+pl);
    consumed = kHeaderSize + pl;
    return true;
}
void Stp3StreamDecoder::feed(const uint8_t* d, size_t len) { if (d && len) m_buf.insert(m_buf.end(), d, d+len); }
bool Stp3StreamDecoder::popFrame(Stp3Frame& f) {
    while (m_buf.size() >= 4 && !(m_buf[0]=='S' && m_buf[1]=='F' && m_buf[2]=='3' && m_buf[3]==0)) m_buf.erase(m_buf.begin());
    size_t consumed = 0;
    if (!Stp3Codec::decodeSingle(m_buf.data(), m_buf.size(), f, consumed)) return false;
    m_buf.erase(m_buf.begin(), m_buf.begin() + static_cast<ptrdiff_t>(consumed));
    return true;
}
} // namespace syncframe::transport
