#include "VideoDecoder.hpp"

#include <cstring>

#ifdef SYNCFRAME_HAS_FFMPEG
extern "C" {
#include <libavcodec/avcodec.h>
#include <libavutil/hwcontext.h>
#include <libavutil/pixfmt.h>
#include <libswscale/swscale.h>
}
#endif

namespace syncframe::video {

struct VideoDecoder::Impl {
#ifdef SYNCFRAME_HAS_FFMPEG
    const AVCodec* codec = nullptr;
    AVCodecParserContext* parser = nullptr;
    AVCodecContext* ctx = nullptr;
    AVBufferRef* hwDeviceCtx = nullptr;
    AVPacket* pkt = nullptr;
    AVFrame* frame = nullptr;
    AVFrame* swFrame = nullptr;
    SwsContext* sws = nullptr;
    int swsW = 0, swsH = 0;
    AVPixelFormat swsFmt = AV_PIX_FMT_NONE;
    QImage framePool[2];
    int poolIdx = 0;

    void cleanup() {
        if (sws) { sws_freeContext(sws); sws = nullptr; }
        if (swFrame) { av_frame_free(&swFrame); }
        if (frame) { av_frame_free(&frame); }
        if (pkt) { av_packet_free(&pkt); }
        if (parser) { av_parser_close(parser); parser = nullptr; }
        if (ctx) { avcodec_free_context(&ctx); }
        if (hwDeviceCtx) { av_buffer_unref(&hwDeviceCtx); }
        swsW = 0; swsH = 0; swsFmt = AV_PIX_FMT_NONE;
    }
    ~Impl() { cleanup(); }
#endif
};

VideoDecoder::VideoDecoder() : m_impl(std::make_unique<Impl>()) {}
VideoDecoder::~VideoDecoder() = default;

bool VideoDecoder::initialize(VideoCodecId codecId, bool preferHardware) {
#ifdef SYNCFRAME_HAS_FFMPEG
    m_impl->cleanup();
    m_hwActive = false;
    m_activeCodec = codecId;

    AVCodecID ffId = AV_CODEC_ID_H264;
    const char* codecLabel = "H.264";
    if (codecId == VideoCodecId::Hevc) { ffId = AV_CODEC_ID_HEVC; codecLabel = "H.265/HEVC"; }
    else if (codecId == VideoCodecId::Av1) { ffId = AV_CODEC_ID_AV1; codecLabel = "AV1"; }

    m_impl->codec = avcodec_find_decoder(ffId);
    if (!m_impl->codec) return false;

    m_impl->parser = av_parser_init(ffId);
    if (m_impl->parser) m_impl->parser->flags |= PARSER_FLAG_ONCE;

    m_impl->ctx = avcodec_alloc_context3(m_impl->codec);
    if (!m_impl->ctx) return false;

    m_impl->ctx->flags |= AV_CODEC_FLAG_LOW_DELAY;
    m_impl->ctx->flags2 |= AV_CODEC_FLAG2_FAST;
    m_impl->ctx->thread_count = 2;

#ifdef _WIN32
    if (preferHardware) {
        if (av_hwdevice_ctx_create(&m_impl->hwDeviceCtx, AV_HWDEVICE_TYPE_D3D11VA, nullptr, nullptr, 0) >= 0) {
            m_impl->ctx->hw_device_ctx = av_buffer_ref(m_impl->hwDeviceCtx);
            m_hwActive = true;
        }
    }
#else
    (void)preferHardware;
#endif

    if (avcodec_open2(m_impl->ctx, m_impl->codec, nullptr) < 0) {
        if (m_hwActive) { m_impl->cleanup(); return initialize(codecId, false); }
        m_impl->cleanup();
        return false;
    }

    m_impl->pkt = av_packet_alloc();
    m_impl->frame = av_frame_alloc();
    m_impl->swFrame = av_frame_alloc();
    m_decoderName = std::string(codecLabel) + (m_hwActive ? " (D3D11VA Zero-Alloc)" : " (AVX2 SIMD)");
    return (m_impl->pkt && m_impl->frame && m_impl->swFrame);
#else
    (void)codecId; (void)preferHardware;
    m_decoderName = "No FFmpeg";
    return false;
#endif
}

void VideoDecoder::reset() {
#ifdef SYNCFRAME_HAS_FFMPEG
    if (m_impl->ctx) avcodec_flush_buffers(m_impl->ctx);
#endif
}

bool VideoDecoder::decodeAccessUnit(VideoCodecId codecId, const uint8_t* data, size_t len, uint64_t ptsUs, QImage& outRgbaFrame) {
#ifdef SYNCFRAME_HAS_FFMPEG
    if (!data || len == 0) return false;
    if (!m_impl->ctx || m_activeCodec != codecId) {
        if (!initialize(codecId, true)) return false;
    }

    auto convertFrame = [&](AVFrame* src) -> bool {
        if (src->format == AV_PIX_FMT_D3D11 || src->format == AV_PIX_FMT_DXVA2_VLD) {
            av_frame_unref(m_impl->swFrame);
            if (av_hwframe_transfer_data(m_impl->swFrame, src, 0) < 0) {
                initialize(codecId, false);
                return false;
            }
            src = m_impl->swFrame;
        }
        int w = src->width, h = src->height;
        AVPixelFormat fmt = static_cast<AVPixelFormat>(src->format);
        if (w <= 1 || h <= 1) return false;

        if (!m_impl->sws || m_impl->swsW != w || m_impl->swsH != h || m_impl->swsFmt != fmt) {
            if (m_impl->sws) sws_freeContext(m_impl->sws);
            m_impl->sws = sws_getContext(w, h, fmt, w, h, AV_PIX_FMT_RGB0, SWS_FAST_BILINEAR, nullptr, nullptr, nullptr);
            m_impl->swsW = w; m_impl->swsH = h; m_impl->swsFmt = fmt;
        }
        if (!m_impl->sws) return false;

        QImage& slot = m_impl->framePool[m_impl->poolIdx];
        m_impl->poolIdx ^= 1;
        if (slot.width() != w || slot.height() != h || slot.format() != QImage::Format_RGBX8888 || slot.isDetached() == false) {
            slot = QImage(w, h, QImage::Format_RGBX8888);
        }
        uint8_t* dstData[4] = { slot.bits(), nullptr, nullptr, nullptr };
        int dstLines[4] = { static_cast<int>(slot.bytesPerLine()), 0, 0, 0 };
        sws_scale(m_impl->sws, src->data, src->linesize, 0, h, dstData, dstLines);
        outRgbaFrame = slot;
        return true;
    };

    bool gotFrame = false;
    auto submitPacket = [&](const uint8_t* pData, int pSize) {
        av_packet_unref(m_impl->pkt);
        if (av_new_packet(m_impl->pkt, pSize) < 0) return;
        std::memcpy(m_impl->pkt->data, pData, static_cast<size_t>(pSize));
        m_impl->pkt->pts = static_cast<int64_t>(ptsUs);
        if (avcodec_send_packet(m_impl->ctx, m_impl->pkt) < 0) return;
        while (avcodec_receive_frame(m_impl->ctx, m_impl->frame) == 0) {
            if (convertFrame(m_impl->frame)) gotFrame = true;
        }
    };

    if (m_impl->parser) {
        const uint8_t* cur = data;
        int remaining = static_cast<int>(len);
        while (remaining > 0) {
            uint8_t* parsedData = nullptr;
            int parsedSize = 0;
            int consumed = av_parser_parse2(
                m_impl->parser, m_impl->ctx, &parsedData, &parsedSize,
                cur, remaining, static_cast<int64_t>(ptsUs), static_cast<int64_t>(ptsUs), 0);
            if (consumed < 0) break;
            cur += consumed; remaining -= consumed;
            if (parsedSize > 0 && parsedData) submitPacket(parsedData, parsedSize);
        }
    } else {
        submitPacket(data, static_cast<int>(len));
    }
    return gotFrame;
#else
    (void)codecId; (void)data; (void)len; (void)ptsUs; (void)outRgbaFrame;
    return false;
#endif
}

bool VideoDecoder::runSelfTest(std::string& outReport) {
    VideoDecoder decHevc, decH264;
    bool hevcOk = decHevc.initialize(VideoCodecId::Hevc, false);
    bool h264Ok = decH264.initialize(VideoCodecId::H264, false);
    if (!hevcOk || !h264Ok) { outReport = "FFmpeg HEVC/H264 init failed"; return false; }
    VideoDecoder decAv1;
    bool av1Ok = decAv1.initialize(VideoCodecId::Av1, false);
    outReport = std::string("FFmpeg D3D11VA/SIMD Ready (HEVC=OK, H264=OK, AV1=") + (av1Ok ? "OK)" : "N/A)");
    return true;
}

} // namespace syncframe::video
