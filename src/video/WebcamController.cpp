#include "WebcamController.hpp"
#include <algorithm>
#include <thread>

namespace syncframe::video {

WebcamController::WebcamController(syncframe::transport::ConnectivityController* netCtrl,
                                   MirrorController* mirrorCtrl,
                                   QObject* parent)
    : QObject(parent), m_netCtrl(netCtrl), m_mirrorCtrl(mirrorCtrl) {}

void WebcamController::startWebcam() {
    if (!m_netCtrl || !m_netCtrl->isConnected() || !m_netCtrl->daemonRunning()) {
        emit toastRequested(QStringLiteral("Connect phone & start Daemon first to launch Virtual Webcam"));
        return;
    }
    m_active = true;
    m_statusText = QStringLiteral("Live Phone Camera Feed Active (%1)").arg(m_resLabel);
    emit webcamChanged();

    // Launch phone camera app cleanly & stream hardware video into SyncFrame Webcam Canvas!
    std::thread([this]() {
        std::string out, err;
        m_netCtrl->runShellSync("am start -a android.media.action.VIDEO_CAMERA >/dev/null 2>&1", out, err);
    }).detach();

    if (m_mirrorCtrl && !m_mirrorCtrl->isStreaming()) {
        m_mirrorCtrl->startMirror(QStringLiteral("webcam"));
    }
}

void WebcamController::stopWebcam() {
    m_active = false;
    m_cleanFeed = false;
    m_statusText = QStringLiteral("Webcam feed stopped");
    emit webcamChanged();
    if (m_mirrorCtrl && m_mirrorCtrl->isStreaming()) {
        m_mirrorCtrl->stopMirror();
    }
}

void WebcamController::switchLens() {
    m_frontLens = !m_frontLens;
    emit webcamChanged();
    if (m_netCtrl && m_netCtrl->isConnected()) {
        // Trigger camera lens switch intent / shortcut
        m_netCtrl->sendDaemonCommandDirect(QStringLiteral("INJECT_KEY 27"));
    }
    emit toastRequested(m_frontLens ? QStringLiteral("Switched to Front Lens") : QStringLiteral("Switched to Rear Main Lens"));
}

void WebcamController::toggleTorch() {
    m_torchOn = !m_torchOn;
    emit webcamChanged();
    emit toastRequested(m_torchOn ? QStringLiteral("Camera Torch ON") : QStringLiteral("Camera Torch OFF"));
}

void WebcamController::toggleMirrorFlip() {
    m_mirrorFlip = !m_mirrorFlip;
    emit webcamChanged();
}

void WebcamController::rotateCamera() {
    m_rotDeg = (m_rotDeg + 90) % 360;
    emit webcamChanged();
}

void WebcamController::setZoomFactor(double z) {
    double c = std::clamp(z, 1.0, 4.0);
    if (std::abs(m_zoom - c) < 0.02) return;
    m_zoom = c;
    emit webcamChanged();
}

void WebcamController::setCleanFeedMode(bool v) {
    if (m_cleanFeed == v) return;
    m_cleanFeed = v;
    emit webcamChanged();
    if (v) emit toastRequested(QStringLiteral("Clean OBS/Meet Capture Mode ON — press ESC or click feed to show controls"));
}

void WebcamController::cycleResolution() {
    m_resLabel = (m_resLabel.startsWith(QStringLiteral("1080p")))
        ? QStringLiteral("720p • 60 FPS")
        : QStringLiteral("1080p • 60 FPS");
    emit webcamChanged();
}

} // namespace syncframe::video
