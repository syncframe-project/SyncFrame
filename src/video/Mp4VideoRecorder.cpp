#include "Mp4VideoRecorder.hpp"
#include <cstring>
#ifdef SYNCFRAME_HAS_FFMPEG
extern "C" {
#include <libavcodec/avcodec.h>
#include <libavformat/avformat.h>
#include <libavutil/mathematics.h>
}
#endif

namespace syncframe::video {

Mp4VideoRecorder::~Mp4VideoRecorder() { stop(); }

bool Mp4VideoRecorder::start(const QString& filePath, VideoCodecId codec, int width, int height, int fps) {
    stop();
    std::lock_guard<std::mutex> lk(m_mutex);
    m_path = filePath; m_codec = codec;
    m_w = width > 0 ? width : 1920; m_h = height > 0 ? height : 1080; m_fps = fps > 0 ? fps : 60;
    m_firstPtsUs = -1; m_headerWritten = false; m_extradata.clear();

#ifdef SYNCFRAME_HAS_FFMPEG
    QByteArray utf8 = filePath.toUtf8();
    if (avformat_alloc_output_context2(&m_fmtCtx, nullptr, "mp4", utf8.constData()) < 0 || !m_fmtCtx) return false;
    m_stream = avformat_new_stream(m_fmtCtx, nullptr);
    if (!m_stream) { avformat_free_context(m_fmtCtx); m_fmtCtx = nullptr; return false; }

    m_stream->codecpar->codec_type = AVMEDIA_TYPE_VIDEO;
    m_stream->codecpar->codec_id = (codec == VideoCodecId::Hevc) ? AV_CODEC_ID_HEVC : AV_CODEC_ID_H264;
    m_stream->codecpar->width = m_w;
    m_stream->codecpar->height = m_h;
    m_stream->time_base = AVRational{1, 90000};

    if (!(m_fmtCtx->oformat->flags & AVFMT_NOFILE)) {
        if (avio_open(&m_fmtCtx->pb, utf8.constData(), AVIO_FLAG_WRITE) < 0) {
            avformat_free_context(m_fmtCtx); m_fmtCtx = nullptr; m_stream = nullptr; return false;
        }
    }
    m_active = true;
    return true;
#else
    return false;
#endif
}

bool Mp4VideoRecorder::writeAccessUnit(VideoCodecId codec, const uint8_t* nalBytes, size_t size, int64_t ptsUs, bool isKeyFrame, bool isConfig) {
    std::lock_guard<std::mutex> lk(m_mutex);
    if (!m_active || !nalBytes || size == 0) return false;
#ifdef SYNCFRAME_HAS_FFMPEG
    if (!m_fmtCtx || !m_stream) return false;
    if (isConfig) { m_extradata.insert(m_extradata.end(), nalBytes, nalBytes + size); return true; }
    if (!m_headerWritten) {
        if (!isKeyFrame) return true;
        m_stream->codecpar->codec_id = (codec == VideoCodecId::Hevc) ? AV_CODEC_ID_HEVC : AV_CODEC_ID_H264;
        if (!m_extradata.empty()) {
            m_stream->codecpar->extradata = static_cast<uint8_t*>(av_mallocz(m_extradata.size() + AV_INPUT_BUFFER_PADDING_SIZE));
            std::memcpy(m_stream->codecpar->extradata, m_extradata.data(), m_extradata.size());
            m_stream->codecpar->extradata_size = static_cast<int>(m_extradata.size());
        }
        if (avformat_write_header(m_fmtCtx, nullptr) < 0) return false;
        m_headerWritten = true;
    }
    if (m_firstPtsUs < 0) m_firstPtsUs = ptsUs;
    int64_t relUs = (ptsUs >= m_firstPtsUs) ? (ptsUs - m_firstPtsUs) : 0;
    int64_t pts90 = av_rescale_q(relUs, AVRational{1, 1000000}, m_stream->time_base);
    AVPacket* pkt = av_packet_alloc();
    if (!pkt) return false;
    if (av_new_packet(pkt, static_cast<int>(size)) == 0) {
        std::memcpy(pkt->data, nalBytes, size);
        pkt->stream_index = m_stream->index; pkt->pts = pts90; pkt->dts = pts90;
        if (isKeyFrame) pkt->flags |= AV_PKT_FLAG_KEY;
        av_interleaved_write_frame(m_fmtCtx, pkt);
    }
    av_packet_free(&pkt);
    return true;
#else
    (void)codec; (void)ptsUs; (void)isKeyFrame; (void)isConfig; return false;
#endif
}

void Mp4VideoRecorder::stop() {
    std::lock_guard<std::mutex> lk(m_mutex);
    m_active = false;
#ifdef SYNCFRAME_HAS_FFMPEG
    if (m_fmtCtx) {
        if (m_headerWritten) av_write_trailer(m_fmtCtx);
        if (!(m_fmtCtx->oformat->flags & AVFMT_NOFILE) && m_fmtCtx->pb) avio_closep(&m_fmtCtx->pb);
        avformat_free_context(m_fmtCtx);
        m_fmtCtx = nullptr; m_stream = nullptr;
    }
#endif
    m_headerWritten = false;
}

} // namespace syncframe::video
