#pragma once

#include "ProgressiveAudioBuffer.hpp"
#include <QByteArray>
#include <memory>
#include <QList>
#include <QString>
#include <atomic>
#include <functional>
#include <mutex>
#include <thread>

namespace syncframe::audio {

struct AudioOutputDeviceInfo {
    QString id;
    QString name;
    bool isDefault = false;
};

struct AudioStreamFormatInfo {
    QString codecName;
    int sampleRate = 0;
    int bitDepth = 16;
    int channels = 2;
    int bitrateKbps = 0;
    double durationSec = 0.0;
    bool exclusiveActive = false;
    QString activeModeLabel;
};

class WasapiAudioEngine {
public:
    WasapiAudioEngine();
    ~WasapiAudioEngine();

    static QList<AudioOutputDeviceInfo> enumerateOutputDevices();

    bool startFromProgressiveBuffer(std::shared_ptr<ProgressiveAudioBuffer> progBuf,
                                    const QString& deviceId,
                                    bool preferExclusive,
                                    std::function<void(const AudioStreamFormatInfo&)> onFormatReady,
                                    std::function<void(double posSec, double durSec)> onProgress,
                                    std::function<void(bool endedNaturally, const QString& err)> onFinished);

    bool startFromMemory(QByteArray rawAudioBytes,
                         const QString& deviceId,
                         bool preferExclusive,
                         std::function<void(const AudioStreamFormatInfo&)> onFormatReady,
                         std::function<void(double posSec, double durSec)> onProgress,
                         std::function<void(bool endedNaturally, const QString& err)> onFinished);

    void stop();
    void setPaused(bool paused);
    bool isPaused() const { return m_paused.load(); }
    bool isPlaying() const { return m_active.load() && !m_paused.load(); }
    bool isActive() const { return m_active.load(); }

    void seekToSeconds(double sec);
    bool startLivePcmLoop(const QString& deviceId,
                          const std::function<void(const std::atomic<bool>&, const std::function<void(const uint8_t*, size_t)>&)>& streamPump,
                          std::function<void(const QString&)> onStatus);
    void setVolume(double linear01);
    double volume() const { return m_volume.load(); }

private:
    void joinWorker();

    std::mutex m_workerMutex;
    std::thread m_worker;
    std::atomic<bool> m_active{false};
    std::atomic<bool> m_stopFlag{false};
    std::atomic<bool> m_paused{false};
    std::atomic<double> m_volume{1.0};
    std::atomic<double> m_pendingSeekSec{-1.0};
    std::shared_ptr<ProgressiveAudioBuffer> m_activeProgBuf;
};

} // namespace syncframe::audio
