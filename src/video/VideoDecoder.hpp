#pragma once

#include <QImage>
#include <cstdint>
#include <memory>
#include <string>

namespace syncframe::video {

class VideoDecoder {
public:
    VideoDecoder();
    ~VideoDecoder();

    bool initialize(bool preferHardware = true);
    void reset();
    bool isHardwareAccelerated() const { return m_hwActive; }
    std::string activeDecoderName() const { return m_decoderName; }

    // Decodes an Annex-B H.264 NALU access unit into an RGBA8888 QImage (returns true if a new frame was produced)
    bool decodeAccessUnit(const uint8_t* data, size_t len, uint64_t ptsUs, QImage& outRgbaFrame);

    static bool runSelfTest(std::string& outReport);

private:
    struct Impl;
    std::unique_ptr<Impl> m_impl;
    bool m_hwActive = false;
    std::string m_decoderName = "none";
};

} // namespace syncframe::video
