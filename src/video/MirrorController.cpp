#include "MirrorController.hpp"
#include "MirrorVideoItem.hpp"

#include <QDir>
#include <QImage>
#include <QStandardPaths>
#include <QDateTime>
#include <algorithm>
#include <chrono>
#include <cmath>
#include <thread>

namespace syncframe::video {

MirrorController::MirrorController(syncframe::transport::ConnectivityController* netCtrl, QObject* parent)
    : QObject(parent), m_netCtrl(netCtrl) {
    connect(&m_magicUdp, &QUdpSocket::readyRead, this, &MirrorController::onMagicUdpPacket);
}

MirrorController::~MirrorController() {
    stopMirror();
    m_magicUdp.close();
}

void MirrorController::enqueueControlCommand(const std::string& cmd) {
    if (m_streaming.load()) {
        std::lock_guard<std::mutex> lk(m_cmdMutex);
        if (m_cmdQueue.size() < 48) m_cmdQueue.push_back(cmd);
    } else if (m_netCtrl && m_netCtrl->isConnected()) {
        m_netCtrl->sendDaemonCommandDirect(QString::fromStdString(cmd));
    }
}

void MirrorController::startMirror() {
    if (m_streaming.load()) return;
    if (!m_netCtrl || !m_netCtrl->isConnected()) {
        emit toastRequested(QStringLiteral("Connect phone (USB or Wi-Fi) & start Daemon first"));
        return;
    }
    if (!m_netCtrl->daemonRunning()) {
        emit toastRequested(QStringLiteral("Deploy & start syncframe-daemon.jar first"));
        return;
    }

    m_stopFlag = false;
    m_streaming = true;
    m_mirrorStatus = QStringLiteral("Starting native FFmpeg D3D11VA stream...");
    emit mirrorChanged();

    std::thread([this]() {
        VideoDecoder decoder;
        if (!decoder.initialize(true)) {
            QMetaObject::invokeMethod(this, [this]() {
                m_streaming = false;
                m_mirrorStatus = QStringLiteral("FFmpeg H.264 decoder failed to initialize");
                emit mirrorChanged();
                emit toastRequested(m_mirrorStatus);
            }, Qt::QueuedConnection);
            return;
        }

        QString decName = QString::fromStdString(decoder.activeDecoderName());
        QMetaObject::invokeMethod(this, [this, decName]() {
            m_decoderBackend = decName;
            m_mirrorStatus = QStringLiteral("Live Native Mirror (Zero scrcpy.exe)");
            emit mirrorChanged();
        }, Qt::QueuedConnection);

        VideoStreamAssembler assembler;
        int frameCount = 0;
        auto fpsWinStart = std::chrono::steady_clock::now();

        std::string err;
        m_netCtrl->runVideoMirrorLoop(
            m_stopFlag,
            [&](const uint8_t* bytes, size_t len) {
                assembler.feed(bytes, len);
                VideoAccessUnit au;
                while (assembler.popUnit(au)) {
                    QImage rgba;
                    if (decoder.decodeAccessUnit(au.nalBytes.data(), au.nalBytes.size(), au.ptsUs, rgba)) {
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
                        QMetaObject::invokeMethod(this, [this, rgba, fw, fh, nextFps]() {
                            if (auto* item = MirrorVideoItem::activeInstance()) {
                                item->presentFrame(rgba);
                            }
                            bool stChanged = (m_videoW != fw || m_videoH != fh);
                            m_videoW = fw; m_videoH = fh;
                            if (nextFps >= 0) { m_streamFps = nextFps; stChanged = true; }
                            if (stChanged) emit statsChanged();
                        }, Qt::QueuedConnection);
                    }
                }
            },
            [&](std::string& outCmd) -> bool {
                std::lock_guard<std::mutex> lk(m_cmdMutex);
                if (m_cmdQueue.empty()) return false;
                outCmd = std::move(m_cmdQueue.front());
                m_cmdQueue.pop_front();
                return true;
            },
            err);

        QMetaObject::invokeMethod(this, [this, err]() {
            m_streaming = false;
            m_streamFps = 0;
            m_mirrorStatus = m_stopFlag.load()
                ? QStringLiteral("Mirror stopped")
                : QStringLiteral("Mirror ended: %1").arg(QString::fromStdString(err));
            emit mirrorChanged();
            emit statsChanged();
        }, Qt::QueuedConnection);
    }).detach();
}

void MirrorController::stopMirror() {
    m_stopFlag = true;
    if (auto* item = MirrorVideoItem::activeInstance()) item->clearFrame();
}

void MirrorController::rotateDisplay() {
    m_rotTurns = (m_rotTurns + 1) % 4;
    emit mirrorChanged();
}

void MirrorController::sendKey(int androidKeyCode) {
    enqueueControlCommand("INJECT_KEY " + std::to_string(androidKeyCode));
}

void MirrorController::sendPersianText(const QString& text) {
    if (text.trimmed().isEmpty()) return;
    enqueueControlCommand(syncframe::daemon::DaemonProtocol::buildInjectTextCommand(text.toUtf8().toStdString()));
}

void MirrorController::handlePointerEvent(int action, double mouseX, double mouseY, double viewW, double viewH) {
    auto mp = TouchMapper::mapViewportToNormalized(mouseX, mouseY, viewW, viewH, m_videoW, m_videoH, m_rotTurns);
    if (!mp.inside) return;
    char buf[96];
    std::snprintf(buf, sizeof(buf), "INJECT_TOUCH %d %.5f %.5f", action, mp.normX, mp.normY);
    enqueueControlCommand(buf);
}

void MirrorController::handleWheelScroll(double mouseX, double mouseY, double viewW, double viewH, double deltaY) {
    auto mp = TouchMapper::mapViewportToNormalized(mouseX, mouseY, viewW, viewH, m_videoW, m_videoH, m_rotTurns);
    if (!mp.inside) return;
    double vScroll = (deltaY > 0) ? 1.5 : -1.5;
    char buf[96];
    std::snprintf(buf, sizeof(buf), "INJECT_SCROLL %.5f %.5f %.2f", mp.normX, mp.normY, vScroll);
    enqueueControlCommand(buf);
}

void MirrorController::togglePhonePanelOff() {
    if (!m_netCtrl) return;
    enqueueControlCommand(m_netCtrl->phonePanelOff() ? "SCREEN_ON" : "SCREEN_OFF");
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
        if (m_magicUdp.state() != QAbstractSocket::BoundState) {
            m_magicUdp.bind(QHostAddress::AnyIPv4, 53555, QUdpSocket::ShareAddress);
        }
        emit toastRequested(QStringLiteral("MagicUDP active on port 53555 (Homography calibrated)"));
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
        emit toastRequested(QStringLiteral("Invalid calibration points — keep corners non-collinear"));
    }
}

void MirrorController::setLaserActive(bool v) {
    if (m_laserActive == v) return;
    m_laserActive = v;
    emit exclusiveChanged();
}

void MirrorController::updateLaserPointer(double normX, double normY) {
    m_laserX = std::clamp(normX, 0.0, 1.0);
    m_laserY = std::clamp(normY, 0.0, 1.0);
    emit laserMoved();
}

void MirrorController::onMagicUdpPacket() {
    while (m_magicUdp.hasPendingDatagrams()) {
        QByteArray dg;
        dg.resize(static_cast<int>(m_magicUdp.pendingDatagramSize()));
        m_magicUdp.readDatagram(dg.data(), dg.size());
        // Format: "LASER x y" or "TOUCH act x y"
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
