#include "WebcamController.hpp"
#include "MirrorVideoItem.hpp"
#include "VideoDecoder.hpp"
#include "VideoStreamFraming.hpp"
#include "../transport/CompanionClient.hpp"

#include <QJsonObject>
#include <algorithm>
#include <chrono>
#include <cmath>
#include <thread>

namespace syncframe::video {

WebcamController::WebcamController(syncframe::transport::ConnectivityController* netCtrl,
                                   MirrorController* mirrorCtrl,
                                   QObject* parent)
    : QObject(parent), m_netCtrl(netCtrl), m_mirrorCtrl(mirrorCtrl) {}

WebcamController::~WebcamController() {
    stopWebcam();
}

void WebcamController::startWebcam() {
    if (m_active.load()) return;
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    if (ip.isEmpty()) {
        emit toastRequested(QStringLiteral("Connect phone (or enter IP) and open SyncFrame Link 2.0 first"));
        return;
    }

    m_stopFlag = false;
    m_active = true;
    m_statusText = QStringLiteral("Connecting raw Camera2 H.265 stream (%1)...").arg(ip);
    emit webcamChanged();

    bool front = m_frontLens;
    bool torch = m_torchOn;
    int w = m_reqW, h = m_reqH;

    std::thread([this, ip, front, w, h, torch]() {
        VideoDecoder decoder;
        decoder.initialize(VideoCodecId::Hevc, true);
        VideoStreamAssembler assembler;

        int frameCount = 0;
        auto winStart = std::chrono::steady_clock::now();
        QString err;

        bool ok = syncframe::transport::CompanionClient::streamWebcamSfv3(
            ip, front, w, h, torch, m_stopFlag,
            [&](const uint8_t* bytes, size_t len) {
                assembler.feed(bytes, len);
                VideoAccessUnit au;
                while (assembler.popUnit(au)) {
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
                        QMetaObject::invokeMethod(this, [this, rgba, nextFps]() {
                            if (auto* item = MirrorVideoItem::instanceForChannel(QStringLiteral("webcam"))) {
                                item->presentFrame(rgba);
                            }
                            if (nextFps >= 0) {
                                m_fps = nextFps;
                                m_statusText = QStringLiteral("Live Raw Camera2 Sensor (%1 FPS)").arg(m_fps);
                                emit webcamChanged();
                            }
                        }, Qt::QueuedConnection);
                    }
                }
            },
            err);

        QMetaObject::invokeMethod(this, [this, ok, err]() {
            m_active = false;
            m_fps = 0;
            if (!m_stopFlag.load() && !ok) {
                m_statusText = err;
                emit toastRequested(err);
            } else {
                m_statusText = QStringLiteral("Webcam stopped");
            }
            emit webcamChanged();
        }, Qt::QueuedConnection);
    }).detach();
}

void WebcamController::stopWebcam() {
    m_stopFlag = true;
    m_active = false;
    m_cleanFeed = false;
    if (auto* item = MirrorVideoItem::instanceForChannel(QStringLiteral("webcam"))) item->clearFrame();
    emit webcamChanged();
}

void WebcamController::pushLiveCameraControls() {
    if (!m_active.load()) return;
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    if (ip.isEmpty()) return;
    QString cmd = QStringLiteral("WEBCAM_CTRL %1 %2 %3")
                      .arg(m_frontLens ? QStringLiteral("front") : QStringLiteral("rear"))
                      .arg(m_torchOn ? 1 : 0)
                      .arg(m_zoom, 0, 'f', 2);
    std::thread([ip, cmd]() {
        QJsonObject dummy; QString err;
        syncframe::transport::CompanionClient::requestJson(ip, cmd, dummy, err, 1000);
    }).detach();
}

void WebcamController::switchLens() {
    m_frontLens = !m_frontLens;
    if (m_frontLens) m_torchOn = false;
    emit webcamChanged();
    if (m_active.load()) {
        stopWebcam();
        QMetaObject::invokeMethod(this, [this]() { startWebcam(); }, Qt::QueuedConnection);
    }
}

void WebcamController::toggleTorch() {
    if (m_frontLens) { emit toastRequested(QStringLiteral("Torch is only available on Rear Lens")); return; }
    m_torchOn = !m_torchOn;
    emit webcamChanged();
    pushLiveCameraControls();
}

void WebcamController::toggleMirrorFlip() { m_mirrorFlip = !m_mirrorFlip; emit webcamChanged(); }
void WebcamController::rotateCamera() { m_rotDeg = (m_rotDeg + 90) % 360; emit webcamChanged(); }

void WebcamController::setZoomFactor(double z) {
    double c = std::clamp(z, 1.0, 4.0);
    if (std::abs(m_zoom - c) < 0.02) return;
    m_zoom = c;
    emit webcamChanged();
    pushLiveCameraControls();
}

void WebcamController::setCleanFeedMode(bool v) {
    if (m_cleanFeed == v) return;
    m_cleanFeed = v;
    emit webcamChanged();
    if (v) emit toastRequested(QStringLiteral("Clean OBS/Meet Feed ON — click video to restore controls"));
}

void WebcamController::cycleResolution() {
    if (m_reqW == 1280) { m_reqW = 1920; m_reqH = 1080; m_resLabel = QStringLiteral("1080p • Camera2"); }
    else { m_reqW = 1280; m_reqH = 720; m_resLabel = QStringLiteral("720p • Camera2"); }
    emit webcamChanged();
    if (m_active.load()) {
        stopWebcam();
        QMetaObject::invokeMethod(this, [this]() { startWebcam(); }, Qt::QueuedConnection);
    }
}

} // namespace syncframe::video
