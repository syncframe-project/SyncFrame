#pragma once

#include <cstddef>
#include <cstdint>
#include <vector>

namespace syncframe::video {

enum class VideoCodecId : uint8_t {
    H264 = 1,
    Hevc = 2,
    Av1  = 3
};

struct VideoAccessUnit {
    VideoCodecId codec = VideoCodecId::Hevc;
    uint8_t flags = 0; // bit0=config, bit1=keyframe
    uint64_t ptsUs = 0;
    uint16_t width = 0;
    uint16_t height = 0;
    std::vector<uint8_t> nalBytes;
};

class VideoStreamFraming {
public:
    static constexpr size_t kHeaderSize = 24; // SFV3 24-byte header
    static constexpr uint32_t kMaxNalSize = 8 * 1024 * 1024;

    static std::vector<uint8_t> encodeUnit(const VideoAccessUnit& unit);
    static bool decodeSingle(const uint8_t* data, size_t len, VideoAccessUnit& outUnit, size_t& outConsumed);
};

class VideoStreamAssembler {
public:
    void feed(const uint8_t* data, size_t len);
    bool popUnit(VideoAccessUnit& outUnit);
    void clear() { m_buf.clear(); }
    size_t bufferedBytes() const { return m_buf.size(); }

private:
    std::vector<uint8_t> m_buf;
};

struct MappedPoint {
    bool inside = false;
    double normX = 0.0;
    double normY = 0.0;
};

class TouchMapper {
public:
    static MappedPoint mapViewportToNormalized(double mouseX, double mouseY,
                                               double viewW, double viewH,
                                               double videoW, double videoH,
                                               int rotationQuarterTurns = 0, bool clampOutside = false);
};

} // namespace syncframe::video
