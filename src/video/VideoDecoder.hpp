#pragma once

#include "VideoStreamFraming.hpp"
#include <QImage>
#include <cstdint>
#include <memory>
#include <string>

namespace syncframe::video {

struct YuvVideoFrame {
    int width = 0;
    int height = 0;
    QImage planeY; // Format_Grayscale8 (W x H)
    QImage planeU; // Format_Grayscale8 (W/2 x H/2)
    QImage planeV; // Format_Grayscale8 (W/2 x H/2)
    bool isValid() const { return width > 0 && height > 0 && !planeY.isNull() && !planeU.isNull() && !planeV.isNull(); }
};

class VideoDecoder {
public:
    VideoDecoder();
    ~VideoDecoder();

    bool initialize(VideoCodecId codecId = VideoCodecId::Hevc, bool preferHardware = true);
    void reset();
    bool isHardwareAccelerated() const { return m_hwActive; }
    VideoCodecId activeCodec() const { return m_activeCodec; }
    std::string activeDecoderName() const { return m_decoderName; }

    // Decodes an SFV3 access unit (AV1 / H.265 / H.264) directly into raw Y/U/V planes for GPU shader!
    bool decodeAccessUnit(VideoCodecId codecId, const uint8_t* data, size_t len, uint64_t ptsUs, YuvVideoFrame& outYuv);

    static bool runSelfTest(std::string& outReport);

private:
    struct Impl;
    std::unique_ptr<Impl> m_impl;
    bool m_hwActive = false;
    VideoCodecId m_activeCodec = VideoCodecId::Hevc;
    std::string m_decoderName = "none";
};

} // namespace syncframe::video
