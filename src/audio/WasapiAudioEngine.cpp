#include "WasapiAudioEngine.hpp"

#include <algorithm>
#include <chrono>
#include <cmath>
#include <cstring>
#include <vector>

#ifdef SYNCFRAME_HAS_FFMPEG
extern "C" {
#include <libavcodec/avcodec.h>
#include <libavformat/avformat.h>
#include <libavformat/avio.h>
#include <libavutil/channel_layout.h>
#include <libavutil/opt.h>
#include <libswresample/swresample.h>
}
#endif

#ifdef _WIN32
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#include <mmdeviceapi.h>
#include <audioclient.h>
#include <functiondiscoverykeys_devpkey.h>
#include <ksmedia.h>
#endif

namespace syncframe::audio {

namespace {

#ifdef SYNCFRAME_HAS_FFMPEG
struct MemIoState { std::shared_ptr<ProgressiveAudioBuffer> prog; int64_t pos = 0; };

int memReadPacket(void* opaque, uint8_t* buf, int bufSize) {
    auto* st = static_cast<MemIoState*>(opaque);
    if (!st || !st->prog) return AVERROR_EOF;
    int got = st->prog->readAt(st->pos, buf, bufSize);
    if (got <= 0) return AVERROR_EOF;
    st->pos += got;
    return got;
}

int64_t memSeek(void* opaque, int64_t offset, int whence) {
    auto* st = static_cast<MemIoState*>(opaque);
    if (!st || !st->prog) return -1;
    int64_t total = st->prog->knownSize();
    if (whence == AVSEEK_SIZE) return total > 0 ? total : -1;
    // Prevent FFmpeg probing ID3v1/EOF tags from stalling on progressive streams before download finishes!
    if (whence == SEEK_END && !st->prog->isFinished()) return -1;
    int64_t target = st->pos;
    if (whence == SEEK_SET) target = offset;
    else if (whence == SEEK_CUR) target = st->pos + offset;
    else if (whence == SEEK_END) target = total + offset;
    if (target < 0) return -1;
    if (!st->prog->isFinished() && target > static_cast<int64_t>(st->prog->bufferedBytes()) + 262144) return -1;
    if (total > 0 && target > total) return -1;
    st->pos = target;
    return st->pos;
}
#endif

#ifdef _WIN32
WAVEFORMATEXTENSIBLE makePcmExtFormat(int sampleRate, int channels, int containerBits, int validBits) {
    WAVEFORMATEXTENSIBLE wf{};
    wf.Format.wFormatTag = WAVE_FORMAT_EXTENSIBLE;
    wf.Format.nChannels = static_cast<WORD>(channels);
    wf.Format.nSamplesPerSec = static_cast<DWORD>(sampleRate);
    wf.Format.wBitsPerSample = static_cast<WORD>(containerBits);
    wf.Format.nBlockAlign = static_cast<WORD>(channels * (containerBits / 8));
    wf.Format.nAvgBytesPerSec = wf.Format.nSamplesPerSec * wf.Format.nBlockAlign;
    wf.Format.cbSize = sizeof(WAVEFORMATEXTENSIBLE) - sizeof(WAVEFORMATEX);
    wf.Samples.wValidBitsPerSample = static_cast<WORD>(validBits);
    wf.dwChannelMask = (channels == 1) ? SPEAKER_FRONT_CENTER : (SPEAKER_FRONT_LEFT | SPEAKER_FRONT_RIGHT);
    wf.SubFormat = KSDATAFORMAT_SUBTYPE_PCM;
    return wf;
}
#endif

} // namespace

WasapiAudioEngine::WasapiAudioEngine() = default;
WasapiAudioEngine::~WasapiAudioEngine() { stop(); }

QList<AudioOutputDeviceInfo> WasapiAudioEngine::enumerateOutputDevices() {
    QList<AudioOutputDeviceInfo> list;
    AudioOutputDeviceInfo defEntry;
    defEntry.id = QString();
    defEntry.name = QStringLiteral("System Default Output (DAC / Speakers)");
    defEntry.isDefault = true;
    list.append(defEntry);

#ifdef _WIN32
    HRESULT hrCo = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    IMMDeviceEnumerator* en = nullptr;
    if (SUCCEEDED(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL, __uuidof(IMMDeviceEnumerator), reinterpret_cast<void**>(&en))) && en) {
        QString defId;
        IMMDevice* defDev = nullptr;
        if (SUCCEEDED(en->GetDefaultAudioEndpoint(eRender, eConsole, &defDev)) && defDev) {
            LPWSTR wId = nullptr;
            if (SUCCEEDED(defDev->GetId(&wId)) && wId) { defId = QString::fromWCharArray(wId); CoTaskMemFree(wId); }
            defDev->Release();
        }
        IMMDeviceCollection* col = nullptr;
        if (SUCCEEDED(en->EnumAudioEndpoints(eRender, DEVICE_STATE_ACTIVE, &col)) && col) {
            UINT cnt = 0; col->GetCount(&cnt);
            for (UINT i = 0; i < cnt; ++i) {
                IMMDevice* dev = nullptr;
                if (FAILED(col->Item(i, &dev)) || !dev) continue;
                LPWSTR wId = nullptr; QString idStr, nameStr;
                if (SUCCEEDED(dev->GetId(&wId)) && wId) { idStr = QString::fromWCharArray(wId); CoTaskMemFree(wId); }
                IPropertyStore* ps = nullptr;
                if (SUCCEEDED(dev->OpenPropertyStore(STGM_READ, &ps)) && ps) {
                    PROPVARIANT pv; PropVariantInit(&pv);
                    if (SUCCEEDED(ps->GetValue(PKEY_Device_FriendlyName, &pv)) && pv.vt == VT_LPWSTR && pv.pwszVal) {
                        nameStr = QString::fromWCharArray(pv.pwszVal);
                    }
                    PropVariantClear(&pv);
                    ps->Release();
                }
                if (!idStr.isEmpty() && !nameStr.isEmpty()) {
                    list.append(AudioOutputDeviceInfo{idStr, nameStr, idStr == defId});
                }
                dev->Release();
            }
            col->Release();
        }
        en->Release();
    }
    if (SUCCEEDED(hrCo)) CoUninitialize();
#endif
    return list;
}

void WasapiAudioEngine::joinWorker() {
    m_stopFlag = true;
    if (m_activeProgBuf) m_activeProgBuf->abort();
    std::thread old;
    { std::lock_guard<std::mutex> lk(m_workerMutex); old = std::move(m_worker); }
    if (old.joinable()) old.join();
}

void WasapiAudioEngine::stop() { joinWorker(); m_active = false; m_paused = false; }
void WasapiAudioEngine::setPaused(bool paused) { m_paused.store(paused); }
void WasapiAudioEngine::seekToSeconds(double sec) { m_pendingSeekSec.store(std::max(0.0, sec)); }
void WasapiAudioEngine::setVolume(double linear01) { m_volume.store(std::clamp(linear01, 0.0, 1.0)); }

bool WasapiAudioEngine::startLivePcmLoop(
    const QString& deviceId,
    const std::function<void(const std::atomic<bool>&, const std::function<void(const uint8_t*, size_t)>&)>& streamPump,
    std::function<void(const QString&)> onStatus) {
    joinWorker(); m_stopFlag = false; m_paused = false; m_active = true;
    std::lock_guard<std::mutex> lk(m_workerMutex);
    m_worker = std::thread([this, deviceId, streamPump = std::move(streamPump), onStatus = std::move(onStatus)]() {
#ifdef _WIN32
        HRESULT hrCo = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
        IMMDeviceEnumerator* en = nullptr; IMMDevice* dev = nullptr; IAudioClient* ac = nullptr; IAudioRenderClient* rc = nullptr; WAVEFORMATEX* mixFmt = nullptr;
        bool ready = false; UINT32 bufFrames = 0;
        if (SUCCEEDED(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL, __uuidof(IMMDeviceEnumerator), reinterpret_cast<void**>(&en))) && en) {
            if (!deviceId.isEmpty()) { std::wstring wid = deviceId.toStdWString(); if (FAILED(en->GetDevice(wid.c_str(), &dev)) || !dev) en->GetDefaultAudioEndpoint(eRender, eConsole, &dev); }
            else { en->GetDefaultAudioEndpoint(eRender, eConsole, &dev); }
            if (dev && SUCCEEDED(dev->Activate(__uuidof(IAudioClient), CLSCTX_ALL, nullptr, reinterpret_cast<void**>(&ac))) && ac) {
                if (SUCCEEDED(ac->GetMixFormat(&mixFmt)) && mixFmt) {
                    if (SUCCEEDED(ac->Initialize(AUDCLNT_SHAREMODE_SHARED, 0, 600000, 0, mixFmt, nullptr))) {
                        ac->GetBufferSize(&bufFrames);
                        if (SUCCEEDED(ac->GetService(__uuidof(IAudioRenderClient), reinterpret_cast<void**>(&rc))) && rc) { ac->Start(); ready = true; }
                    }
                }
            }
        }
        if (ready && onStatus) onStatus(QStringLiteral("Live Phone Audio -> WASAPI Active (48kHz Stereo)"));
        bool hdrSkipped = false; int hdrRemain = 16;
        if (ready && streamPump) {
            streamPump(m_stopFlag, [&](const uint8_t* bytes, size_t len) {
                if (m_stopFlag.load() || len == 0) return;
                size_t off = 0;
                if (!hdrSkipped) {
                    if (len >= static_cast<size_t>(hdrRemain)) { off = static_cast<size_t>(hdrRemain); hdrRemain = 0; hdrSkipped = true; }
                    else { hdrRemain -= static_cast<int>(len); return; }
                }
                const int16_t* s16 = reinterpret_cast<const int16_t*>(bytes + off);
                size_t totalFrames = (len - off) / 4;
                float gain = static_cast<float>(m_volume.load());
                size_t pos = 0;
                while (pos < totalFrames && !m_stopFlag.load()) {
                    UINT32 pad = 0; if (FAILED(ac->GetCurrentPadding(&pad))) break;
                    UINT32 avail = (bufFrames > pad) ? (bufFrames - pad) : 0;
                    if (avail == 0) { std::this_thread::sleep_for(std::chrono::milliseconds(3)); continue; }
                    UINT32 n = std::min<UINT32>(avail, static_cast<UINT32>(totalFrames - pos));
                    BYTE* dst = nullptr; if (FAILED(rc->GetBuffer(n, &dst)) || !dst) break;
                    float* fDst = reinterpret_cast<float*>(dst);
                    int outCh = mixFmt ? mixFmt->nChannels : 2;
                    for (UINT32 i = 0; i < n; ++i) {
                        float l = (s16[(pos + i) * 2] / 32768.0f) * gain;
                        float r = (s16[(pos + i) * 2 + 1] / 32768.0f) * gain;
                        if (outCh >= 2) { fDst[i * outCh] = l; fDst[i * outCh + 1] = r; }
                        else { fDst[i] = (l + r) * 0.5f; }
                    }
                    rc->ReleaseBuffer(n, 0);
                    pos += n;
                }
            });
        }
        if (ac) ac->Stop();
        if (mixFmt) CoTaskMemFree(mixFmt);
        if (rc) rc->Release(); if (ac) ac->Release(); if (dev) dev->Release(); if (en) en->Release();
        if (SUCCEEDED(hrCo)) CoUninitialize();
#else
        (void)deviceId; (void)streamPump; (void)onStatus;
#endif
        m_active = false;
    });
    return true;
}

bool WasapiAudioEngine::startFromMemory(QByteArray rawAudioBytes,
                                        const QString& deviceId,
                                        bool preferExclusive,
                                        std::function<void(const AudioStreamFormatInfo&)> onFormatReady,
                                        std::function<void(double, double)> onProgress,
                                        std::function<void(bool, const QString&)> onFinished) {
    if (rawAudioBytes.isEmpty()) return false;
    auto buf = std::make_shared<ProgressiveAudioBuffer>();
    buf->setExpectedTotalSize(rawAudioBytes.size());
    buf->append(reinterpret_cast<const uint8_t*>(rawAudioBytes.constData()), static_cast<size_t>(rawAudioBytes.size()));
    buf->markFinished(false);
    return startFromProgressiveBuffer(std::move(buf), deviceId, preferExclusive, std::move(onFormatReady), std::move(onProgress), std::move(onFinished));
}

bool WasapiAudioEngine::startFromProgressiveBuffer(std::shared_ptr<ProgressiveAudioBuffer> progBuf,
                                                   const QString& deviceId,
                                                   bool preferExclusive,
                                                   std::function<void(const AudioStreamFormatInfo&)> onFormatReady,
                                                   std::function<void(double, double)> onProgress,
                                                   std::function<void(bool, const QString&)> onFinished) {
    if (!progBuf) return false;
    joinWorker();

    m_stopFlag = false;
    m_paused = false;
    m_pendingSeekSec.store(-1.0);
    m_activeProgBuf = progBuf;
    m_active = true;

    std::lock_guard<std::mutex> lk(m_workerMutex);
    m_worker = std::thread([this, progBuf = std::move(progBuf), deviceId, preferExclusive,
                            onFormatReady = std::move(onFormatReady),
                            onProgress = std::move(onProgress),
                            onFinished = std::move(onFinished)]() {
        QString errOut;
        bool endedCleanly = false;

#if defined(_WIN32) && defined(SYNCFRAME_HAS_FFMPEG)
        HRESULT hrCo = CoInitializeEx(nullptr, COINIT_MULTITHREADED);

        MemIoState memSt{progBuf, 0};
        unsigned char* avioBuf = static_cast<unsigned char*>(av_malloc(65536));
        AVIOContext* avioCtx = avio_alloc_context(avioBuf, 65536, 0, &memSt, &memReadPacket, nullptr, &memSeek);
        AVFormatContext* fmtCtx = avformat_alloc_context();
        fmtCtx->pb = avioCtx;
        fmtCtx->flags |= AVFMT_FLAG_CUSTOM_IO;

        AVCodecContext* decCtx = nullptr;
        SwrContext* swr = nullptr;
        AVPacket* pkt = nullptr;
        AVFrame* frame = nullptr;
        IMMDeviceEnumerator* en = nullptr;
        IMMDevice* dev = nullptr;
        IAudioClient* audioClient = nullptr;
        IAudioRenderClient* renderClient = nullptr;

        do {
            if (!progBuf->waitForInitialBytes(32768, 4500)) { errOut = QStringLiteral("Timed out waiting for phone audio stream"); break; }
            if (avformat_open_input(&fmtCtx, nullptr, nullptr, nullptr) < 0) { errOut = QStringLiteral("Cannot parse audio stream"); break; }
            if (avformat_find_stream_info(fmtCtx, nullptr) < 0) { errOut = QStringLiteral("Cannot read audio stream metadata"); break; }

            int streamIdx = av_find_best_stream(fmtCtx, AVMEDIA_TYPE_AUDIO, -1, -1, nullptr, 0);
            if (streamIdx < 0) { errOut = QStringLiteral("No audio stream found"); break; }

            AVStream* aStream = fmtCtx->streams[streamIdx];
            const AVCodec* dec = avcodec_find_decoder(aStream->codecpar->codec_id);
            if (!dec) { errOut = QStringLiteral("Unsupported audio codec"); break; }

            decCtx = avcodec_alloc_context3(dec);
            avcodec_parameters_to_context(decCtx, aStream->codecpar);
            if (avcodec_open2(decCtx, dec, nullptr) < 0) { errOut = QStringLiteral("Failed to open audio decoder"); break; }

            int srcRate = decCtx->sample_rate > 0 ? decCtx->sample_rate : 44100;
            int srcBits = av_get_bytes_per_sample(decCtx->sample_fmt) * 8;
            if (aStream->codecpar->bits_per_raw_sample > 0) srcBits = aStream->codecpar->bits_per_raw_sample;
            if (srcBits <= 0) srcBits = 16;
            double totalDurSec = (fmtCtx->duration > 0) ? (static_cast<double>(fmtCtx->duration) / AV_TIME_BASE) : 0.0;

            if (FAILED(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL, __uuidof(IMMDeviceEnumerator), reinterpret_cast<void**>(&en))) || !en) {
                errOut = QStringLiteral("WASAPI enumerator failed"); break;
            }
            if (!deviceId.isEmpty()) {
                std::wstring wid = deviceId.toStdWString();
                if (FAILED(en->GetDevice(wid.c_str(), &dev)) || !dev) en->GetDefaultAudioEndpoint(eRender, eConsole, &dev);
            } else {
                en->GetDefaultAudioEndpoint(eRender, eConsole, &dev);
            }
            if (!dev || FAILED(dev->Activate(__uuidof(IAudioClient), CLSCTX_ALL, nullptr, reinterpret_cast<void**>(&audioClient))) || !audioClient) {
                errOut = QStringLiteral("Failed to activate WASAPI output device"); break;
            }

            bool isExclusive = false;
            int outRate = srcRate, outChannels = 2, outBitDepth = 16, bytesPerFrame = 4;
            AVSampleFormat outAvFmt = AV_SAMPLE_FMT_S16;
            REFERENCE_TIME bufDur = 600000;

            if (preferExclusive) {
                struct Cand { int containerBits; int validBits; AVSampleFormat avFmt; };
                std::vector<Cand> cands;
                if (srcBits > 16) { cands.push_back({32, 24, AV_SAMPLE_FMT_S32}); cands.push_back({32, 32, AV_SAMPLE_FMT_S32}); cands.push_back({16, 16, AV_SAMPLE_FMT_S16}); }
                else { cands.push_back({16, 16, AV_SAMPLE_FMT_S16}); cands.push_back({32, 24, AV_SAMPLE_FMT_S32}); }

                for (const auto& c : cands) {
                    WAVEFORMATEXTENSIBLE tryFmt = makePcmExtFormat(srcRate, 2, c.containerBits, c.validBits);
                    if (audioClient->IsFormatSupported(AUDCLNT_SHAREMODE_EXCLUSIVE, reinterpret_cast<WAVEFORMATEX*>(&tryFmt), nullptr) == S_OK) {
                        REFERENCE_TIME defPeriod = 0, minPeriod = 0;
                        audioClient->GetDevicePeriod(&defPeriod, &minPeriod);
                        REFERENCE_TIME excDur = std::max<REFERENCE_TIME>(defPeriod * 2, 400000);
                        HRESULT hrInit = audioClient->Initialize(AUDCLNT_SHAREMODE_EXCLUSIVE, 0, excDur, 0, reinterpret_cast<WAVEFORMATEX*>(&tryFmt), nullptr);
                        if (hrInit == AUDCLNT_E_BUFFER_SIZE_NOT_ALIGNED) {
                            UINT32 alignedFrames = 0; audioClient->GetBufferSize(&alignedFrames);
                            excDur = static_cast<REFERENCE_TIME>((10000.0 * 1000.0 / srcRate * alignedFrames) + 0.5);
                            audioClient->Release(); audioClient = nullptr;
                            dev->Activate(__uuidof(IAudioClient), CLSCTX_ALL, nullptr, reinterpret_cast<void**>(&audioClient));
                            if (audioClient) hrInit = audioClient->Initialize(AUDCLNT_SHAREMODE_EXCLUSIVE, 0, excDur, 0, reinterpret_cast<WAVEFORMATEX*>(&tryFmt), nullptr);
                        }
                        if (SUCCEEDED(hrInit)) {
                            isExclusive = true; outRate = srcRate; outChannels = 2;
                            outAvFmt = c.avFmt; outBitDepth = c.validBits; bytesPerFrame = tryFmt.Format.nBlockAlign;
                            break;
                        }
                    }
                }
            }

            if (!isExclusive) {
                WAVEFORMATEX* mixFmt = nullptr;
                if (FAILED(audioClient->GetMixFormat(&mixFmt)) || !mixFmt) { errOut = QStringLiteral("WASAPI GetMixFormat failed"); break; }
                HRESULT hrInit = audioClient->Initialize(AUDCLNT_SHAREMODE_SHARED, 0, bufDur, 0, mixFmt, nullptr);
                if (FAILED(hrInit)) { CoTaskMemFree(mixFmt); errOut = QStringLiteral("WASAPI Shared init failed"); break; }
                outRate = static_cast<int>(mixFmt->nSamplesPerSec);
                outChannels = static_cast<int>(mixFmt->nChannels);
                outAvFmt = AV_SAMPLE_FMT_FLT; outBitDepth = 32;
                bytesPerFrame = static_cast<int>(mixFmt->nBlockAlign);
                CoTaskMemFree(mixFmt);
            }

            UINT32 bufferFrameCount = 0;
            audioClient->GetBufferSize(&bufferFrameCount);
            if (FAILED(audioClient->GetService(__uuidof(IAudioRenderClient), reinterpret_cast<void**>(&renderClient))) || !renderClient) {
                errOut = QStringLiteral("WASAPI RenderClient failed"); break;
            }

            AVChannelLayout outLayout{};
            av_channel_layout_default(&outLayout, outChannels);
            AVChannelLayout inLayout = decCtx->ch_layout;
            if (inLayout.nb_channels <= 0) av_channel_layout_default(&inLayout, 2);

            if (swr_alloc_set_opts2(&swr, &outLayout, outAvFmt, outRate, &inLayout, decCtx->sample_fmt, decCtx->sample_rate, 0, nullptr) < 0 ||
                swr_init(swr) < 0) {
                errOut = QStringLiteral("Audio resampler init failed"); break;
            }

            if (onFormatReady) {
                AudioStreamFormatInfo info;
                info.codecName = QString::fromLatin1(dec->name).toUpper();
                info.sampleRate = outRate;
                info.bitDepth = isExclusive ? outBitDepth : srcBits;
                info.channels = outChannels;
                info.bitrateKbps = static_cast<int>(aStream->codecpar->bit_rate / 1000);
                info.durationSec = totalDurSec;
                info.exclusiveActive = isExclusive;
                info.activeModeLabel = isExclusive ? QStringLiteral("WASAPI Exclusive (Bit-Perfect)") : QStringLiteral("WASAPI Shared");
                onFormatReady(info);
            }

            audioClient->Start();
            pkt = av_packet_alloc();
            frame = av_frame_alloc();

            std::vector<uint8_t> pcmBuf;
            auto lastProgTime = std::chrono::steady_clock::now();
            double currentPosSec = 0.0;

            auto writePcmToWasapi = [&](const uint8_t* data, int nbSamples) -> bool {
                int offsetFrames = 0;
                while (offsetFrames < nbSamples && !m_stopFlag.load()) {
                    if (m_paused.load()) { std::this_thread::sleep_for(std::chrono::milliseconds(15)); continue; }
                    if (m_pendingSeekSec.load() >= 0.0) return false;

                    UINT32 padding = 0;
                    if (FAILED(audioClient->GetCurrentPadding(&padding))) return false;
                    UINT32 avail = (bufferFrameCount > padding) ? (bufferFrameCount - padding) : 0;
                    if (avail == 0) { std::this_thread::sleep_for(std::chrono::milliseconds(4)); continue; }

                    UINT32 toWrite = std::min<UINT32>(avail, static_cast<UINT32>(nbSamples - offsetFrames));
                    BYTE* pDst = nullptr;
                    if (FAILED(renderClient->GetBuffer(toWrite, &pDst)) || !pDst) { std::this_thread::sleep_for(std::chrono::milliseconds(4)); continue; }
                    std::memcpy(pDst, data + static_cast<size_t>(offsetFrames) * static_cast<size_t>(bytesPerFrame),
                                static_cast<size_t>(toWrite) * static_cast<size_t>(bytesPerFrame));

                    if (!isExclusive && outAvFmt == AV_SAMPLE_FMT_FLT) {
                        float gain = static_cast<float>(m_volume.load());
                        if (gain < 0.999f) {
                            auto* flt = reinterpret_cast<float*>(pDst);
                            size_t totalFloats = static_cast<size_t>(toWrite) * static_cast<size_t>(outChannels);
                            for (size_t k = 0; k < totalFloats; ++k) flt[k] *= gain;
                        }
                    }

                    renderClient->ReleaseBuffer(toWrite, 0);
                    offsetFrames += static_cast<int>(toWrite);
                }
                return !m_stopFlag.load();
            };

            while (!m_stopFlag.load()) {
                double seekTarget = m_pendingSeekSec.exchange(-1.0);
                if (seekTarget >= 0.0) {
                    int64_t ts = static_cast<int64_t>(seekTarget / av_q2d(aStream->time_base));
                    av_seek_frame(fmtCtx, streamIdx, ts, AVSEEK_FLAG_BACKWARD);
                    avcodec_flush_buffers(decCtx);
                    currentPosSec = seekTarget;
                    if (onProgress) onProgress(currentPosSec, totalDurSec);
                }
                if (m_paused.load()) { std::this_thread::sleep_for(std::chrono::milliseconds(20)); continue; }

                int rr = av_read_frame(fmtCtx, pkt);
                if (rr < 0) { endedCleanly = true; break; }
                if (pkt->stream_index != streamIdx) { av_packet_unref(pkt); continue; }

                if (avcodec_send_packet(decCtx, pkt) == 0) {
                    while (!m_stopFlag.load() && avcodec_receive_frame(decCtx, frame) == 0) {
                        if (frame->pts != AV_NOPTS_VALUE) currentPosSec = static_cast<double>(frame->pts) * av_q2d(aStream->time_base);
                        int outSamplesMax = static_cast<int>(av_rescale_rnd(
                            swr_get_delay(swr, decCtx->sample_rate) + frame->nb_samples,
                            outRate, decCtx->sample_rate, AV_ROUND_UP));
                        pcmBuf.resize(static_cast<size_t>(outSamplesMax) * static_cast<size_t>(bytesPerFrame));
                        uint8_t* outPtrs[1] = { pcmBuf.data() };
                        int converted = swr_convert(swr, outPtrs, outSamplesMax,
                                                    const_cast<const uint8_t**>(frame->extended_data), frame->nb_samples);
                        if (converted > 0) {
                            if (!writePcmToWasapi(pcmBuf.data(), converted)) break;
                            currentPosSec += static_cast<double>(converted) / static_cast<double>(outRate);
                        }
                        auto now = std::chrono::steady_clock::now();
                        if (onProgress && std::chrono::duration_cast<std::chrono::milliseconds>(now - lastProgTime).count() >= 180) {
                            lastProgTime = now;
                            onProgress(currentPosSec, totalDurSec);
                        }
                    }
                }
                av_packet_unref(pkt);
            }

            audioClient->Stop();
        } while (false);

        if (frame) av_frame_free(&frame);
        if (pkt) av_packet_free(&pkt);
        if (swr) swr_free(&swr);
        if (decCtx) avcodec_free_context(&decCtx);
        if (fmtCtx) avformat_close_input(&fmtCtx);
        if (avioCtx) { av_freep(&avioCtx->buffer); avio_context_free(&avioCtx); }
        if (renderClient) renderClient->Release();
        if (audioClient) audioClient->Release();
        if (dev) dev->Release();
        if (en) en->Release();
        if (SUCCEEDED(hrCo)) CoUninitialize();
#else
        (void)progBuf; (void)deviceId; (void)preferExclusive; (void)onFormatReady; (void)onProgress;
        errOut = QStringLiteral("WASAPI Audio Engine requires Windows + FFmpeg");
#endif

        m_active = false;
        if (onFinished) onFinished(endedCleanly && !m_stopFlag.load(), errOut);
    });
    return true;
}

} // namespace syncframe::audio
