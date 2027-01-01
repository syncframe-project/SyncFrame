#pragma once
#include "VideoStreamFraming.hpp"
#include <QString>
#include <cstdint>
#include <mutex>
#include <vector>

struct AVFormatContext;
struct AVStream;

namespace syncframe::video {

class Mp4VideoRecorder {
public:
    Mp4VideoRecorder() = default;
    ~Mp4VideoRecorder();

    bool start(const QString& filePath, VideoCodecId codec, int width, int height, int fps = 60);
    bool writeAccessUnit(VideoCodecId codec, const uint8_t* nalBytes, size_t size, int64_t ptsUs, bool isKeyFrame, bool isConfig);
    void stop();
    bool isRecording() const { return m_active; }
    QString currentPath() const { return m_path; }

private:
    std::mutex m_mutex;
    bool m_active = false;
    bool m_headerWritten = false;
    QString m_path;
    VideoCodecId m_codec = VideoCodecId::Hevc;
    int m_w = 1920, m_h = 1080, m_fps = 60;
    int64_t m_firstPtsUs = -1;
    std::vector<uint8_t> m_extradata;
    AVFormatContext* m_fmtCtx = nullptr;
    AVStream* m_stream = nullptr;
};

} // namespace syncframe::video
