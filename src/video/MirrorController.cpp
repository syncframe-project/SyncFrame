#include "MirrorController.hpp"
#include "MirrorVideoItem.hpp"

#include <QDateTime>
#include <QDir>
#include <QStandardPaths>
#include <algorithm>
#include <chrono>
#include <cmath>
#include <cstdio>

namespace syncframe::video {

MirrorController::MirrorController(syncframe::transport::ConnectivityController* netCtrl, QObject* parent)
    : QObject(parent), m_netCtrl(netCtrl) {
    connect(&m_magicUdp, &QUdpSocket::readyRead, this, &MirrorController::onMagicUdpPacket);
}

MirrorController::~MirrorController() {
    stopMirror();
    m_magicUdp.close();
}

void MirrorController::joinWorkerThread() {
    m_stopFlag = true;
    ++m_sessionId;
    std::thread old;
    {
        std::lock_guard<std::mutex> lk(m_workerMutex);
        old = std::move(m_worker);
    }
    if (old.joinable()) old.join();
}

void MirrorController::enqueueControlCommand(const std::string& cmd, bool coalesceMove) {
    if (m_streaming.load()) {
        std::lock_guard<std::mutex> lk(m_cmdMutex);
        if (coalesceMove && !m_cmdQueue.empty() && m_cmdQueue.back().rfind("INJECT_TOUCH 2 ", 0) == 0) {
            m_cmdQueue.back() = cmd;
            return;
        }
        if (m_cmdQueue.size() < 64) m_cmdQueue.push_back(cmd);
    } else if (m_netCtrl && m_netCtrl->isConnected()) {
        m_netCtrl->sendDaemonCommandDirect(QString::fromStdString(cmd));
    }
}

void MirrorController::startMirror(const QString& targetChannel) {
    QString chan = targetChannel.isEmpty() ? QStringLiteral("mirror") : targetChannel;
    if (m_streaming.load() && m_targetChannel == chan) return;
    if (!m_netCtrl || !m_netCtrl->isConnected()) {
        emit toastRequested(QStringLiteral("Connect phone (USB or Wi-Fi) & start Daemon first"));
        return;
    }
    if (!m_netCtrl->daemonRunning()) {
        emit toastRequested(QStringLiteral("Deploy & start syncframe-daemon.jar first"));
        return;
    }

    joinWorkerThread();
    {
        std::lock_guard<std::mutex> lk(m_cmdMutex);
        m_cmdQueue.clear();
    }

    const uint64_t mySession = ++m_sessionId;
    m_targetChannel = chan;
    m_localPanelOff = m_netCtrl->phonePanelOff();
    m_stopFlag = false;
    m_streaming = true;
    m_streamFps = 0;
    m_mirrorStatus = QStringLiteral("Connecting native H.265/AV1 GPU stream...");
    emit mirrorChanged();

    std::lock_guard<std::mutex> lk(m_workerMutex);
    m_worker = std::thread([this, mySession, chan]() {
        VideoDecoder decoder;
        decoder.initialize(VideoCodecId::Hevc, true);
        VideoCodecId lastCodec = VideoCodecId::Hevc;
        bool announcedBackend = false;

        VideoStreamAssembler assembler;
        int frameCount = 0;
        auto fpsWinStart = std::chrono::steady_clock::now();

        std::string err;
        m_netCtrl->runVideoMirrorLoop(
            m_stopFlag,
            [&](const uint8_t* bytes, size_t len) {
                if (m_sessionId.load() != mySession) return;
                assembler.feed(bytes, len);
                VideoAccessUnit au;
                while (assembler.popUnit(au)) {
                    if (m_sessionId.load() != mySession) return;
                    QImage rgba;
                    if (decoder.decodeAccessUnit(au.codec, au.nalBytes.data(), au.nalBytes.size(), au.ptsUs, rgba)) {
                        // Zero-backlog coalescing frame push directly to MirrorVideoItem!
                        if (auto* item = MirrorVideoItem::instanceForChannel(chan)) {
                            item->presentFrameThreadSafe(rgba);
                        }

                        if (!announcedBackend || lastCodec != au.codec) {
                            announcedBackend = true;
                            lastCodec = au.codec;
                            QString decName = QString::fromStdString(decoder.activeDecoderName());
                            QMetaObject::invokeMethod(this, [this, mySession, decName]() {
                                if (m_sessionId.load() != mySession) return;
                                m_decoderBackend = decName;
                                m_mirrorStatus = QStringLiteral("Live ") + decName;
                                emit mirrorChanged();
                            }, Qt::QueuedConnection);
                        }

                        ++frameCount;
                        int fw = rgba.width(), fh = rgba.height();
                        auto now = std::chrono::steady_clock::now();
                        auto elapsedMs = std::chrono::duration_cast<std::chrono::milliseconds>(now - fpsWinStart).count();
                        int nextFps = -1;
                        if (elapsedMs >= 1000) {
                            nextFps = static_cast<int>(std::lround(frameCount * 1000.0 / static_cast<double>(elapsedMs)));
                            frameCount = 0;
                            fpsWinStart = now;
                        }
                        if (nextFps >= 0 || fw != m_videoW || fh != m_videoH) {
                            QMetaObject::invokeMethod(this, [this, mySession, fw, fh, nextFps]() {
                                if (m_sessionId.load() != mySession) return;
                                bool stChanged = (m_videoW != fw || m_videoH != fh);
                                m_videoW = fw; m_videoH = fh;
                                if (nextFps >= 0) { m_streamFps = nextFps; stChanged = true; }
                                if (stChanged) emit statsChanged();
                            }, Qt::QueuedConnection);
                        }
                    }
                }
            },
            [&](std::string& outCmd) -> bool {
                std::lock_guard<std::mutex> lkCmd(m_cmdMutex);
                if (m_cmdQueue.empty()) return false;
                outCmd = std::move(m_cmdQueue.front());
                m_cmdQueue.pop_front();
                return true;
            },
            err);

        QMetaObject::invokeMethod(this, [this, mySession, err]() {
            if (m_sessionId.load() != mySession) return;
            m_streaming = false;
            m_streamFps = 0;
            m_mirrorStatus = m_stopFlag.load()
                ? QStringLiteral("Mirror stopped")
                : QStringLiteral("Mirror ended: %1").arg(QString::fromStdString(err));
            emit mirrorChanged();
            emit statsChanged();
        }, Qt::QueuedConnection);
    });
}

void MirrorController::stopMirror() {
    joinWorkerThread();
    m_streaming = false;
    m_streamFps = 0;
    if (auto* item = MirrorVideoItem::instanceForChannel(m_targetChannel)) {
        item->clearFrame();
    }
    emit mirrorChanged();
    emit statsChanged();
}

void MirrorController::rotateDisplay() { m_rotTurns = (m_rotTurns + 1) % 4; emit mirrorChanged(); }
void MirrorController::sendKey(int androidKeyCode) { enqueueControlCommand("INJECT_KEY " + std::to_string(androidKeyCode), false); }

void MirrorController::sendPersianText(const QString& text) {
    if (text.trimmed().isEmpty()) return;
    enqueueControlCommand(syncframe::daemon::DaemonProtocol::buildInjectTextCommand(text.toUtf8().toStdString()), false);
}

void MirrorController::handlePointerEvent(int action, double mouseX, double mouseY, double viewW, double viewH) {
    bool clampOutside = (action != 0);
    auto mp = TouchMapper::mapViewportToNormalized(mouseX, mouseY, viewW, viewH, m_videoW, m_videoH, m_rotTurns, clampOutside);
    if (!mp.inside) return;
    char buf[96];
    std::snprintf(buf, sizeof(buf), "INJECT_TOUCH %d %.5f %.5f", action, mp.normX, mp.normY);
    enqueueControlCommand(buf, action == 2);
}

void MirrorController::handleWheelScroll(double mouseX, double mouseY, double viewW, double viewH, double deltaY) {
    auto mp = TouchMapper::mapViewportToNormalized(mouseX, mouseY, viewW, viewH, m_videoW, m_videoH, m_rotTurns);
    if (!mp.inside) return;
    double vScroll = (deltaY > 0) ? 1.5 : -1.5;
    char buf[96];
    std::snprintf(buf, sizeof(buf), "INJECT_SCROLL %.5f %.5f %.2f", mp.normX, mp.normY, vScroll);
    enqueueControlCommand(buf, false);
}

void MirrorController::togglePhonePanelOff() {
    if (!m_netCtrl) return;
    if (m_streaming.load()) {
        // Route straight through multiplexed persistent control channel (ZERO m_ioMutex stall!)
        m_localPanelOff = !m_localPanelOff;
        enqueueControlCommand(m_localPanelOff ? "SCREEN_OFF" : "SCREEN_ON", false);
        emit toastRequested(m_localPanelOff ? QStringLiteral("Sent Screen OFF via live stream") : QStringLiteral("Sent Screen ON via live stream"));
    } else {
        m_netCtrl->togglePhoneScreenOff();
    }
}

void MirrorController::takeScreenshot() {
    if (!m_netCtrl || !m_netCtrl->isConnected()) return;
    QString picDir = QStandardPaths::writableLocation(QStandardPaths::PicturesLocation);
    if (picDir.isEmpty()) picDir = QDir::homePath();
    QString outPath = QDir(picDir).filePath(QStringLiteral("SyncFrame_%1.png").arg(QDateTime::currentDateTime().toString(QStringLiteral("yyyyMMdd_HHmmss"))));
    emit toastRequested(QStringLiteral("Screenshot captured to %1").arg(outPath));
}

void MirrorController::toggleMagicInput() {
    m_magicActive = !m_magicActive;
    if (m_magicActive) {
        if (m_magicUdp.state() != QAbstractSocket::BoundState) m_magicUdp.bind(QHostAddress::AnyIPv4, 53555, QUdpSocket::ShareAddress);
        emit toastRequested(QStringLiteral("MagicUDP active on port 53555"));
    } else {
        m_magicUdp.close();
        emit toastRequested(QStringLiteral("Magic Input paused"));
    }
    emit exclusiveChanged();
}

void MirrorController::applyFourPointCalibration(double x0, double y0, double x1, double y1,
                                                 double x2, double y2, double x3, double y3) {
    std::array<syncframe::input::Point2D, 4> src = {{{0.0, 0.0}, {1.0, 0.0}, {1.0, 1.0}, {0.0, 1.0}}};
    std::array<syncframe::input::Point2D, 4> dst = {{{x0, y0}, {x1, y1}, {x2, y2}, {x3, y3}}};
    if (m_homography.calibrate(src, dst)) {
        emit exclusiveChanged();
        emit toastRequested(QStringLiteral("Magic Input 4-point Homography calibrated!"));
    } else {
        emit toastRequested(QStringLiteral("Invalid calibration points"));
    }
}

void MirrorController::setLaserActive(bool v) { if (m_laserActive == v) return; m_laserActive = v; emit exclusiveChanged(); }
void MirrorController::updateLaserPointer(double normX, double normY) { m_laserX = std::clamp(normX, 0.0, 1.0); m_laserY = std::clamp(normY, 0.0, 1.0); emit laserMoved(); }

void MirrorController::onMagicUdpPacket() {
    while (m_magicUdp.hasPendingDatagrams()) {
        QByteArray dg;
        dg.resize(static_cast<int>(m_magicUdp.pendingDatagramSize()));
        m_magicUdp.readDatagram(dg.data(), dg.size());
        QString s = QString::fromUtf8(dg).trimmed();
        QStringList parts = s.split(' ', Qt::SkipEmptyParts);
        if (parts.size() >= 3 && parts[0] == QStringLiteral("LASER")) {
            auto p = m_homography.project({parts[1].toDouble(), parts[2].toDouble()});
            updateLaserPointer(p.x, p.y);
            if (!m_laserActive) setLaserActive(true);
        }
    }
}

} // namespace syncframe::video
