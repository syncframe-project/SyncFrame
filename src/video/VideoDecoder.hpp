#pragma once

#include "VideoStreamFraming.hpp"
#include <QImage>
#include <cstdint>
#include <memory>
#include <string>

namespace syncframe::video {

class VideoDecoder {
public:
    VideoDecoder();
    ~VideoDecoder();

    bool initialize(VideoCodecId codecId = VideoCodecId::Hevc, bool preferHardware = true);
    void reset();
    bool isHardwareAccelerated() const { return m_hwActive; }
    VideoCodecId activeCodec() const { return m_activeCodec; }
    std::string activeDecoderName() const { return m_decoderName; }

    // Decodes AV1 / H.265 (HEVC) / H.264 access unit into RGBA8888 QImage on background thread (AVX2 SIMD)
    bool decodeAccessUnit(VideoCodecId codecId, const uint8_t* data, size_t len, uint64_t ptsUs, QImage& outRgbaFrame);

    static bool runSelfTest(std::string& outReport);

private:
    struct Impl;
    std::unique_ptr<Impl> m_impl;
    bool m_hwActive = false;
    VideoCodecId m_activeCodec = VideoCodecId::Hevc;
    std::string m_decoderName = "none";
};

} // namespace syncframe::video
