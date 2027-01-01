#include "WebcamController.hpp"
#include "MirrorVideoItem.hpp"
#include "VideoDecoder.hpp"
#include "VideoStreamFraming.hpp"
#include "../transport/CompanionClient.hpp"

#include <QJsonObject>
#include <QTimer>
#include <algorithm>
#include <chrono>
#include <cmath>

namespace syncframe::video {

WebcamController::WebcamController(syncframe::transport::ConnectivityController* netCtrl,
                                   MirrorController* mirrorCtrl,
                                   QObject* parent)
    : QObject(parent), m_netCtrl(netCtrl), m_mirrorCtrl(mirrorCtrl) {}

WebcamController::~WebcamController() { stopWebcam(); }

void WebcamController::joinWorkerThread() {
    m_stopFlag = true;
    ++m_sessionId;
    std::thread old;
    { std::lock_guard<std::mutex> lk(m_workerMutex); old = std::move(m_worker); }
    if (old.joinable()) old.join();
}

void WebcamController::startWebcam() {
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    if (ip.isEmpty()) {
        emit toastRequested(QStringLiteral("Connect phone (or enter IP) and open SyncFrame Link 2.0 first"));
        return;
    }

    joinWorkerThread();

    const uint64_t mySession = ++m_sessionId;
    m_stopFlag = false;
    m_active = true;
    m_fps = 0;
    m_statusText = QStringLiteral("Connecting raw Camera2 (%1 %2x%3)...")
                       .arg(m_frontLens ? QStringLiteral("Front") : QStringLiteral("Rear"))
                       .arg(m_reqW).arg(m_reqH);
    emit webcamChanged();

    bool front = m_frontLens, torch = m_torchOn;
    int w = m_reqW, h = m_reqH;

    std::lock_guard<std::mutex> lk(m_workerMutex);
    m_worker = std::thread([this, mySession, ip, front, w, h, torch]() {
        VideoDecoder decoder;
        decoder.initialize(VideoCodecId::Hevc, true);
        VideoStreamAssembler assembler;

        int frameCount = 0;
        auto winStart = std::chrono::steady_clock::now();
        QString err;

        bool ok = syncframe::transport::CompanionClient::streamWebcamSfv3(
            ip, front, w, h, torch, m_stopFlag,
            [&](const uint8_t* bytes, size_t len) {
                if (m_sessionId.load() != mySession) return;
                assembler.feed(bytes, len);
                VideoAccessUnit au;
                while (assembler.popUnit(au)) {
                    if (m_sessionId.load() != mySession) return;
                    QImage rgba;
                    if (decoder.decodeAccessUnit(au.codec, au.nalBytes.data(), au.nalBytes.size(), au.ptsUs, rgba)) {
                        ++frameCount;
                        auto now = std::chrono::steady_clock::now();
                        auto ms = std::chrono::duration_cast<std::chrono::milliseconds>(now - winStart).count();
                        int nextFps = -1;
                        if (ms >= 1000) {
                            nextFps = static_cast<int>(std::lround(frameCount * 1000.0 / static_cast<double>(ms)));
                            frameCount = 0; winStart = now;
                        }
                        QMetaObject::invokeMethod(this, [this, mySession, rgba, nextFps]() {
                            if (m_sessionId.load() != mySession) return;
                            if (auto* item = MirrorVideoItem::instanceForChannel(QStringLiteral("webcam"))) {
                                item->presentFrame(rgba);
                            }
                            if (nextFps >= 0) {
                                m_fps = nextFps;
                                m_statusText = QStringLiteral("Live Camera2 (%1 • %2 FPS)")
                                                   .arg(m_frontLens ? QStringLiteral("Front") : QStringLiteral("Rear"))
                                                   .arg(m_fps);
                                emit webcamChanged();
                            }
                        }, Qt::QueuedConnection);
                    }
                }
            },
            err);

        QMetaObject::invokeMethod(this, [this, mySession, ok, err]() {
            if (m_sessionId.load() != mySession) return;
            m_active = false;
            m_fps = 0;
            if (!m_stopFlag.load() && !ok) { m_statusText = err; emit toastRequested(err); }
            else { m_statusText = QStringLiteral("Webcam stopped"); }
            emit webcamChanged();
        }, Qt::QueuedConnection);
    });
}

void WebcamController::stopWebcam() {
    joinWorkerThread();
    m_active = false; m_fps = 0; m_cleanFeed = false;
    if (auto* item = MirrorVideoItem::instanceForChannel(QStringLiteral("webcam"))) item->clearFrame();
    m_statusText = QStringLiteral("Webcam stopped");
    emit webcamChanged();
}

void WebcamController::restartIfActive() {
    if (!m_active.load()) return;
    stopWebcam();
    QTimer::singleShot(180, this, &WebcamController::startWebcam);
}

void WebcamController::pushLiveCameraControls() {
    if (!m_active.load()) return;
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    if (ip.isEmpty()) return;
    QString cmd = QStringLiteral("WEBCAM_CTRL %1 %2 %3")
                      .arg(m_frontLens ? QStringLiteral("front") : QStringLiteral("rear"))
                      .arg(m_torchOn ? 1 : 0).arg(m_zoom, 0, 'f', 2);
    std::thread([ip, cmd]() {
        QJsonObject dummy; QString err;
        syncframe::transport::CompanionClient::requestJson(ip, cmd, dummy, err, 1000);
    }).detach();
}

void WebcamController::switchLens() { m_frontLens = !m_frontLens; if (m_frontLens) m_torchOn = false; emit webcamChanged(); restartIfActive(); }
void WebcamController::toggleTorch() { if (m_frontLens) { emit toastRequested(QStringLiteral("Torch is only available on Rear Lens")); return; } m_torchOn = !m_torchOn; emit webcamChanged(); pushLiveCameraControls(); }
void WebcamController::toggleMirrorFlip() { m_mirrorFlip = !m_mirrorFlip; emit webcamChanged(); }
void WebcamController::rotateCamera() { m_rotDeg = (m_rotDeg + 90) % 360; emit webcamChanged(); }
void WebcamController::setZoomFactor(double z) { double c = std::clamp(z, 1.0, 4.0); if (std::abs(m_zoom - c) < 0.02) return; m_zoom = c; emit webcamChanged(); pushLiveCameraControls(); }
void WebcamController::setCleanFeedMode(bool v) { if (m_cleanFeed == v) return; m_cleanFeed = v; emit webcamChanged(); if (v) emit toastRequested(QStringLiteral("OBS Clean Feed ON — click video to restore controls")); }
void WebcamController::cycleResolution() {
    if (m_reqW == 1280) { m_reqW = 1920; m_reqH = 1080; m_resLabel = QStringLiteral("1080p • Camera2"); }
    else { m_reqW = 1280; m_reqH = 720; m_resLabel = QStringLiteral("720p • Camera2"); }
    emit webcamChanged();
    restartIfActive();
}

} // namespace syncframe::video
