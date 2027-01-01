#include "WebcamController.hpp"
#include "MirrorVideoItem.hpp"
#include "VideoDecoder.hpp"
#include "VideoStreamFraming.hpp"
#include "../core/Win32GlassHelper.hpp"
#include "../transport/CompanionClient.hpp"

#include <QClipboard>
#include <QDateTime>
#include <QDir>
#include <QGuiApplication>
#include <QJsonObject>
#include <QStandardPaths>
#include <algorithm>
#include <chrono>
#include <cmath>

#ifdef _WIN32
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#include <tlhelp32.h>
#endif

namespace syncframe::video {

WebcamController::WebcamController(syncframe::transport::ConnectivityController* netCtrl,
                                   MirrorController* mirrorCtrl,
                                   QObject* parent)
    : QObject(parent), m_netCtrl(netCtrl), m_mirrorCtrl(mirrorCtrl) {
    m_obsTimer.setInterval(3000);
    connect(&m_obsTimer, &QTimer::timeout, this, &WebcamController::checkObsProcessState);
}

WebcamController::~WebcamController() { stopWebcam(); }

QString WebcamController::cameraSaveDir() const {
    QString vids = QStandardPaths::writableLocation(QStandardPaths::MoviesLocation);
    if (vids.isEmpty()) vids = QDir::homePath();
    QString out = QDir(vids).filePath(QStringLiteral("SyncFrameCamera"));
    QDir().mkpath(out);
    return out;
}

void WebcamController::joinWorkerThread() {
    m_stopFlag = true; ++m_sessionId;
    std::thread old;
    { std::lock_guard<std::mutex> lk(m_workerMutex); old = std::move(m_worker); }
    if (old.joinable()) old.join();
}

void WebcamController::startWebcam() {
    if (m_netCtrl && m_netCtrl->isConnected() && !m_netCtrl->companionOnline()) m_netCtrl->wakeCompanionService();
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    if (ip.isEmpty()) { emit toastRequested(QStringLiteral("Connect phone (or enter IP) first")); return; }

    joinWorkerThread();

    const uint64_t mySession = ++m_sessionId;
    m_stopFlag = false; m_standby = false; m_active = true; m_fps = 0;
    m_statusText = QStringLiteral("Connecting Camera2 (%1 %2x%3 @ %4 FPS)...")
                       .arg(m_frontLens ? QStringLiteral("Front") : QStringLiteral("Rear"))
                       .arg(m_reqW).arg(m_reqH).arg(m_reqFps);
    emit webcamChanged();

    bool front = m_frontLens, torch = m_torchOn;
    int w = m_reqW, h = m_reqH, fps = m_reqFps;

    std::lock_guard<std::mutex> lk(m_workerMutex);
    m_worker = std::thread([this, mySession, ip, front, w, h, fps, torch]() {
        VideoDecoder decoder; decoder.initialize(VideoCodecId::Hevc, true);
        VideoStreamAssembler assembler;
        int frameCount = 0; auto winStart = std::chrono::steady_clock::now(); QString err;
        bool ok = false;
        for (int attempt = 0; attempt < 2 && !m_stopFlag.load(); ++attempt) {
            if (attempt == 1) { if (m_netCtrl) m_netCtrl->wakeCompanionService(); std::this_thread::sleep_for(std::chrono::milliseconds(700)); }
            ok = syncframe::transport::CompanionClient::streamWebcamSfv3(
                ip, front, w, h, fps, torch, m_stopFlag,
                [&](const uint8_t* bytes, size_t len) {
                    if (m_sessionId.load() != mySession) return;
                    assembler.feed(bytes, len);
                    VideoAccessUnit au;
                    while (assembler.popUnit(au)) {
                        if (m_sessionId.load() != mySession) return;
                        if (m_recording.load()) m_mp4Recorder.writeAccessUnit(au.codec, au.nalBytes.data(), au.nalBytes.size(), static_cast<int64_t>(au.ptsUs), (au.flags & 2) != 0, (au.flags & 1) != 0);
                        QImage rgba;
                        if (decoder.decodeAccessUnit(au.codec, au.nalBytes.data(), au.nalBytes.size(), au.ptsUs, rgba)) {
                            { std::lock_guard<std::mutex> fl(m_frameMutex); m_lastFrame = rgba; }
                            if (auto* item = MirrorVideoItem::instanceForChannel(QStringLiteral("webcam"))) item->presentFrameThreadSafe(rgba);
                            ++frameCount;
                            auto now = std::chrono::steady_clock::now();
                            auto ms = std::chrono::duration_cast<std::chrono::milliseconds>(now - winStart).count();
                            if (ms >= 1000) {
                                int nextFps = static_cast<int>(std::lround(frameCount * 1000.0 / static_cast<double>(ms)));
                                frameCount = 0; winStart = now;
                                QMetaObject::invokeMethod(this, [this, mySession, nextFps]() {
                                    if (m_sessionId.load() != mySession) return;
                                    m_fps = nextFps;
                                    m_statusText = QStringLiteral("Live Camera2 (%1 %2 • %3 FPS)").arg(m_frontLens ? QStringLiteral("Front") : QStringLiteral("Rear"), m_resLabel).arg(m_fps);
                                    emit webcamChanged();
                                }, Qt::QueuedConnection);
                            }
                        }
                    }
                },
                err);
            if (ok || m_stopFlag.load()) break;
        }
        QMetaObject::invokeMethod(this, [this, mySession, ok, err]() {
            if (m_sessionId.load() != mySession) return;
            m_active = false; m_fps = 0;
            if (!m_stopFlag.load() && !ok) { m_statusText = err; emit toastRequested(err); }
            else { m_statusText = m_standby ? QStringLiteral("Standby (Phone sensor sleeping — 0% drain)") : QStringLiteral("Webcam stopped"); }
            emit webcamChanged();
        }, Qt::QueuedConnection);
    });
}

void WebcamController::stopWebcam() {
    if (m_recording.load()) toggleVideoRecording();
    joinWorkerThread(); m_active = false; m_fps = 0; m_cleanFeed = false;
    if (auto* item = MirrorVideoItem::instanceForChannel(QStringLiteral("webcam"))) item->clearFrame();
    m_statusText = m_standby ? QStringLiteral("Standby (Phone sensor OFF — Battery Saver)") : QStringLiteral("Webcam stopped");
    emit webcamChanged();
}

void WebcamController::toggleStandby() {
    m_standby = !m_standby;
    if (m_standby) { stopWebcam(); emit toastRequested(QStringLiteral("Camera Standby active (Zero battery drain)")); }
    else { startWebcam(); emit toastRequested(QStringLiteral("Camera woken up!")); }
    emit webcamChanged();
}

void WebcamController::setObsAutoEnabled(bool v) {
    if (m_obsAuto == v) return;
    m_obsAuto = v;
    if (v) { m_obsTimer.start(); checkObsProcessState(); } else { m_obsTimer.stop(); }
    emit webcamChanged();
}

void WebcamController::checkObsProcessState() {
#ifdef _WIN32
    bool obsRunning = false;
    HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
    if (snap != INVALID_HANDLE_VALUE) {
        PROCESSENTRY32W pe{}; pe.dwSize = sizeof(pe);
        if (Process32FirstW(snap, &pe)) {
            do { if (_wcsicmp(pe.szExeFile, L"obs64.exe") == 0 || _wcsicmp(pe.szExeFile, L"obs32.exe") == 0) { obsRunning = true; break; } } while (Process32NextW(snap, &pe));
        }
        CloseHandle(snap);
    }
    if (obsRunning && m_standby) { m_standby = false; startWebcam(); }
    else if (!obsRunning && !m_standby && m_active.load()) { m_standby = true; stopWebcam(); }
#endif
}

void WebcamController::restartIfActive() { if (!m_active.load()) return; stopWebcam(); QTimer::singleShot(420, this, &WebcamController::startWebcam); }

void WebcamController::pushLiveCameraControls() {
    if (!m_active.load()) return;
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    if (ip.isEmpty()) return;
    QString cmd = QStringLiteral("WEBCAM_CTRL %1 %2 %3").arg(m_frontLens ? QStringLiteral("front") : QStringLiteral("rear")).arg(m_torchOn ? 1 : 0).arg(m_zoom, 0, 'f', 2);
    std::thread([ip, cmd]() { QJsonObject dummy; QString err; syncframe::transport::CompanionClient::requestJson(ip, cmd, dummy, err, 1000); }).detach();
}

void WebcamController::switchLens() { m_frontLens = !m_frontLens; if (m_frontLens) m_torchOn = false; emit webcamChanged(); restartIfActive(); }
void WebcamController::toggleTorch() { if (m_frontLens) { emit toastRequested(QStringLiteral("Torch is only available on Rear Lens")); return; } m_torchOn = !m_torchOn; emit webcamChanged(); pushLiveCameraControls(); }
void WebcamController::toggleMirrorFlip() { m_mirrorFlip = !m_mirrorFlip; emit webcamChanged(); }
void WebcamController::rotateCamera() { m_rotDeg = (m_rotDeg + 90) % 360; emit webcamChanged(); }
void WebcamController::setZoomFactor(double z) { double c = std::clamp(z, 1.0, 4.0); if (std::abs(m_zoom - c) < 0.02) return; m_zoom = c; emit webcamChanged(); pushLiveCameraControls(); }
void WebcamController::setCleanFeedMode(bool v) { if (m_cleanFeed == v) return; m_cleanFeed = v; emit webcamChanged(); if (v) emit toastRequested(QStringLiteral("OBS Clean Feed ON — click video to restore controls")); }

void WebcamController::cycleResolution() {
    if (m_reqW == 1920)      { m_reqW = 3840; m_reqH = 2160; m_resLabel = QStringLiteral("4K UHD"); }
    else if (m_reqW == 3840) { m_reqW = 1280; m_reqH = 720;  m_resLabel = QStringLiteral("720p"); }
    else                     { m_reqW = 1920; m_reqH = 1080; m_resLabel = QStringLiteral("1080p"); }
    emit webcamChanged(); restartIfActive();
}

void WebcamController::cycleFps() {
    if (m_reqFps == 30) m_reqFps = 60; else if (m_reqFps == 60) m_reqFps = 24; else m_reqFps = 30;
    emit webcamChanged(); restartIfActive();
}

void WebcamController::capturePhoto() {
    QImage snap; { std::lock_guard<std::mutex> lk(m_frameMutex); snap = m_lastFrame; }
    if (snap.isNull()) { emit toastRequested(QStringLiteral("No live camera frame yet")); return; }
    QString outPath = QDir(cameraSaveDir()).filePath(QStringLiteral("Photo_%1.png").arg(QDateTime::currentDateTime().toString(QStringLiteral("yyyyMMdd_HHmmss"))));
    snap.save(outPath);
    if (QClipboard* cb = QGuiApplication::clipboard()) cb->setImage(snap);
    emit toastRequested(QStringLiteral("Photo saved & copied to Clipboard!"));
}

void WebcamController::toggleVideoRecording() {
    if (m_recording.load()) {
        m_recording = false; m_mp4Recorder.stop();
        emit toastRequested(QStringLiteral("MP4 Camera video saved to Videos/SyncFrameCamera!"));
    } else {
        if (!m_active.load()) { emit toastRequested(QStringLiteral("Start camera first to record")); return; }
        QString outPath = QDir(cameraSaveDir()).filePath(QStringLiteral("Cam_%1.mp4").arg(QDateTime::currentDateTime().toString(QStringLiteral("yyyyMMdd_HHmmss"))));
        if (m_mp4Recorder.start(outPath, VideoCodecId::Hevc, m_reqW, m_reqH, m_reqFps)) {
            m_recording = true; emit toastRequested(QStringLiteral("Recording standard MP4 video to Videos/SyncFrameCamera..."));
        } else { emit toastRequested(QStringLiteral("Failed to open MP4 muxer")); }
    }
    emit webcamChanged();
}

void WebcamController::openCameraFolder() { syncframe::core::Win32GlassHelper::openLocalFolder(cameraSaveDir()); }

} // namespace syncframe::video
