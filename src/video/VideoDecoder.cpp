#include "VideoDecoder.hpp"

#include <cstring>

#ifdef SYNCFRAME_HAS_FFMPEG
extern "C" {
#include <libavcodec/avcodec.h>
#include <libavutil/hwcontext.h>
#include <libavutil/imgutils.h>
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

bool VideoDecoder::initialize(bool preferHardware) {
#ifdef SYNCFRAME_HAS_FFMPEG
    m_impl->cleanup();
    m_hwActive = false;

    m_impl->codec = avcodec_find_decoder(AV_CODEC_ID_H264);
    if (!m_impl->codec) return false;

    m_impl->parser = av_parser_init(AV_CODEC_ID_H264);
    if (!m_impl->parser) return false;
    m_impl->parser->flags |= PARSER_FLAG_ONCE;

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
        if (m_hwActive) {
            m_impl->cleanup();
            return initialize(false);
        }
        m_impl->cleanup();
        return false;
    }

    m_impl->pkt = av_packet_alloc();
    m_impl->frame = av_frame_alloc();
    m_impl->swFrame = av_frame_alloc();
    m_decoderName = m_hwActive ? "FFmpeg H.264 (D3D11VA GPU)" : "FFmpeg H.264 (Fast CPU)";
    return (m_impl->pkt && m_impl->frame && m_impl->swFrame);
#else
    (void)preferHardware;
    m_decoderName = "No FFmpeg";
    return false;
#endif
}

void VideoDecoder::reset() {
#ifdef SYNCFRAME_HAS_FFMPEG
    if (m_impl->ctx) avcodec_flush_buffers(m_impl->ctx);
#endif
}

bool VideoDecoder::decodeAccessUnit(const uint8_t* data, size_t len, uint64_t ptsUs, QImage& outRgbaFrame) {
#ifdef SYNCFRAME_HAS_FFMPEG
    if (!m_impl->ctx || !m_impl->parser || !data || len == 0) return false;

    bool gotFrame = false;
    const uint8_t* cur = data;
    int remaining = static_cast<int>(len);

    while (remaining > 0) {
        uint8_t* parsedData = nullptr;
        int parsedSize = 0;
        int consumed = av_parser_parse2(
            m_impl->parser, m_impl->ctx,
            &parsedData, &parsedSize,
            cur, remaining,
            static_cast<int64_t>(ptsUs), static_cast<int64_t>(ptsUs), 0);
        if (consumed < 0) break;
        cur += consumed;
        remaining -= consumed;

        if (parsedSize <= 0 || !parsedData) continue;

        av_packet_unref(m_impl->pkt);
        if (av_new_packet(m_impl->pkt, parsedSize) < 0) continue;
        std::memcpy(m_impl->pkt->data, parsedData, static_cast<size_t>(parsedSize));
        m_impl->pkt->pts = static_cast<int64_t>(ptsUs);

        if (avcodec_send_packet(m_impl->ctx, m_impl->pkt) < 0) continue;

        while (avcodec_receive_frame(m_impl->ctx, m_impl->frame) == 0) {
            AVFrame* src = m_impl->frame;
            if (src->format == AV_PIX_FMT_D3D11 || src->format == AV_PIX_FMT_DXVA2_VLD) {
                av_frame_unref(m_impl->swFrame);
                if (av_hwframe_transfer_data(m_impl->swFrame, src, 0) < 0) {
                    // Driver quirk with D3D11VA -> fall back cleanly to software H.264 for next frames
                    initialize(false);
                    return gotFrame;
                }
                src = m_impl->swFrame;
            }

            int w = src->width;
            int h = src->height;
            AVPixelFormat fmt = static_cast<AVPixelFormat>(src->format);
            if (w <= 0 || h <= 0) continue;

            if (!m_impl->sws || m_impl->swsW != w || m_impl->swsH != h || m_impl->swsFmt != fmt) {
                if (m_impl->sws) sws_freeContext(m_impl->sws);
                m_impl->sws = sws_getContext(w, h, fmt, w, h, AV_PIX_FMT_RGBA, SWS_BILINEAR, nullptr, nullptr, nullptr);
                m_impl->swsW = w; m_impl->swsH = h; m_impl->swsFmt = fmt;
            }
            if (!m_impl->sws) continue;

            QImage img(w, h, QImage::Format_RGBA8888);
            uint8_t* dstData[4] = { img.bits(), nullptr, nullptr, nullptr };
            int dstLines[4] = { static_cast<int>(img.bytesPerLine()), 0, 0, 0 };
            sws_scale(m_impl->sws, src->data, src->linesize, 0, h, dstData, dstLines);
            outRgbaFrame = std::move(img);
            gotFrame = true;
        }
    }
    return gotFrame;
#else
    (void)data; (void)len; (void)ptsUs; (void)outRgbaFrame;
    return false;
#endif
}

bool VideoDecoder::runSelfTest(std::string& outReport) {
    VideoDecoder dec;
    if (!dec.initialize(false)) {
        outReport = "FFmpeg H.264 parser/decoder init failed";
        return false;
    }
    outReport = "FFmpeg H.264 Parser+Decoder Ready (" + dec.activeDecoderName() + ")";
    return true;
}

} // namespace syncframe::video
