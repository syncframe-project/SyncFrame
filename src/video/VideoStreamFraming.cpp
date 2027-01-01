#include "VideoStreamFraming.hpp"
#include <algorithm>
#include <cstring>

namespace syncframe::video {

namespace {
inline void writeBe16(uint8_t* p, uint16_t v) { p[0] = static_cast<uint8_t>((v >> 8) & 0xFFu); p[1] = static_cast<uint8_t>(v & 0xFFu); }
inline void writeBe32(uint8_t* p, uint32_t v) {
    p[0] = static_cast<uint8_t>((v >> 24) & 0xFFu); p[1] = static_cast<uint8_t>((v >> 16) & 0xFFu);
    p[2] = static_cast<uint8_t>((v >> 8) & 0xFFu);  p[3] = static_cast<uint8_t>(v & 0xFFu);
}
inline void writeBe64(uint8_t* p, uint64_t v) { for (int i = 0; i < 8; ++i) p[i] = static_cast<uint8_t>((v >> (56 - i * 8)) & 0xFFu); }
inline uint16_t readBe16(const uint8_t* p) { return (static_cast<uint16_t>(p[0]) << 8) | p[1]; }
inline uint32_t readBe32(const uint8_t* p) {
    return (static_cast<uint32_t>(p[0]) << 24) | (static_cast<uint32_t>(p[1]) << 16) |
           (static_cast<uint32_t>(p[2]) << 8) | p[3];
}
inline uint64_t readBe64(const uint8_t* p) { uint64_t v = 0; for (int i = 0; i < 8; ++i) v = (v << 8) | p[i]; return v; }
} // namespace

std::vector<uint8_t> VideoStreamFraming::encodeUnit(const VideoAccessUnit& u) {
    std::vector<uint8_t> out(kHeaderSize + u.nalBytes.size());
    out[0] = 'S'; out[1] = 'F'; out[2] = 'V'; out[3] = '3';
    out[4] = static_cast<uint8_t>(u.codec);
    out[5] = u.flags;
    out[6] = 0; out[7] = 0;
    writeBe32(out.data() + 8, static_cast<uint32_t>(u.nalBytes.size()));
    writeBe64(out.data() + 12, u.ptsUs);
    writeBe16(out.data() + 20, u.width);
    writeBe16(out.data() + 22, u.height);
    if (!u.nalBytes.empty()) std::memcpy(out.data() + kHeaderSize, u.nalBytes.data(), u.nalBytes.size());
    return out;
}

bool VideoStreamFraming::decodeSingle(const uint8_t* data, size_t len, VideoAccessUnit& outUnit, size_t& outConsumed) {
    outConsumed = 0;
    if (!data || len < kHeaderSize) return false;
    if (data[0] != 'S' || data[1] != 'F' || data[2] != 'V' || data[3] != '3') return false;
    uint32_t nalLen = readBe32(data + 8);
    if (nalLen > kMaxNalSize) return false;
    if (len < kHeaderSize + nalLen) return false;

    uint8_t cid = data[4];
    outUnit.codec = (cid == 3) ? VideoCodecId::Av1 : ((cid == 2) ? VideoCodecId::Hevc : VideoCodecId::H264);
    outUnit.flags = data[5];
    outUnit.ptsUs = readBe64(data + 12);
    outUnit.width = readBe16(data + 20);
    outUnit.height = readBe16(data + 22);
    outUnit.nalBytes.assign(data + kHeaderSize, data + kHeaderSize + nalLen);
    outConsumed = kHeaderSize + nalLen;
    return true;
}

void VideoStreamAssembler::feed(const uint8_t* data, size_t len) {
    if (data && len > 0) m_buf.insert(m_buf.end(), data, data + len);
}

bool VideoStreamAssembler::popUnit(VideoAccessUnit& outUnit) {
    while (m_buf.size() >= 4 && !(m_buf[0] == 'S' && m_buf[1] == 'F' && m_buf[2] == 'V' && m_buf[3] == '3')) {
        m_buf.erase(m_buf.begin());
    }
    size_t consumed = 0;
    if (!VideoStreamFraming::decodeSingle(m_buf.data(), m_buf.size(), outUnit, consumed)) return false;
    m_buf.erase(m_buf.begin(), m_buf.begin() + static_cast<ptrdiff_t>(consumed));
    return true;
}

MappedPoint TouchMapper::mapViewportToNormalized(double mouseX, double mouseY,
                                                 double viewW, double viewH,
                                                 double videoW, double videoH,
                                                 int rotationQuarterTurns, bool clampOutside) {
    if (viewW <= 1.0 || viewH <= 1.0 || videoW <= 1.0 || videoH <= 1.0) return MappedPoint{};
    int rot = ((rotationQuarterTurns % 4) + 4) % 4;
    double dispW = (rot % 2 == 1) ? videoH : videoW;
    double dispH = (rot % 2 == 1) ? videoW : videoH;
    double scale = std::min(viewW / dispW, viewH / dispH);
    double renW = dispW * scale, renH = dispH * scale;
    double offX = (viewW - renW) * 0.5, offY = (viewH - renH) * 0.5;
    if (!clampOutside && (mouseX < offX || mouseX > offX + renW || mouseY < offY || mouseY > offY + renH)) return MappedPoint{false, 0.0, 0.0};
    double u = std::clamp((mouseX - offX) / renW, 0.0, 1.0);
    double v = std::clamp((mouseY - offY) / renH, 0.0, 1.0);
    double pu = u, pv = v;
    if (rot == 1)      { pu = v;       pv = 1.0 - u; }
    else if (rot == 2) { pu = 1.0 - u; pv = 1.0 - v; }
    else if (rot == 3) { pu = 1.0 - v; pv = u; }
    return MappedPoint{true, pu, pv};
}

} // namespace syncframe::video
