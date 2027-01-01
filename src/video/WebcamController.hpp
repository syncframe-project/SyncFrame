#pragma once

#include "../transport/ConnectivityController.hpp"
#include "MirrorController.hpp"
#include <QObject>
#include <QString>
#include <atomic>
#include <mutex>
#include <thread>

namespace syncframe::video {

class WebcamController : public QObject {
    Q_OBJECT
    Q_PROPERTY(bool webcamActive READ webcamActive NOTIFY webcamChanged)
    Q_PROPERTY(bool frontLens READ frontLens NOTIFY webcamChanged)
    Q_PROPERTY(bool torchOn READ torchOn NOTIFY webcamChanged)
    Q_PROPERTY(bool mirrorFlip READ mirrorFlip NOTIFY webcamChanged)
    Q_PROPERTY(double zoomFactor READ zoomFactor WRITE setZoomFactor NOTIFY webcamChanged)
    Q_PROPERTY(int rotationDeg READ rotationDeg NOTIFY webcamChanged)
    Q_PROPERTY(QString resolutionLabel READ resolutionLabel NOTIFY webcamChanged)
    Q_PROPERTY(bool cleanFeedMode READ cleanFeedMode WRITE setCleanFeedMode NOTIFY webcamChanged)
    Q_PROPERTY(QString statusText READ statusText NOTIFY webcamChanged)
    Q_PROPERTY(int webcamFps READ webcamFps NOTIFY webcamChanged)

public:
    explicit WebcamController(syncframe::transport::ConnectivityController* netCtrl,
                              MirrorController* mirrorCtrl,
                              QObject* parent = nullptr);
    ~WebcamController() override;

    bool webcamActive() const { return m_active.load(); }
    bool frontLens() const { return m_frontLens; }
    bool torchOn() const { return m_torchOn; }
    bool mirrorFlip() const { return m_mirrorFlip; }
    double zoomFactor() const { return m_zoom; }
    void setZoomFactor(double z);
    int rotationDeg() const { return m_rotDeg; }
    QString resolutionLabel() const { return m_resLabel; }
    bool cleanFeedMode() const { return m_cleanFeed; }
    void setCleanFeedMode(bool v);
    QString statusText() const { return m_statusText; }
    int webcamFps() const { return m_fps; }

    Q_INVOKABLE void startWebcam();
    Q_INVOKABLE void stopWebcam();
    Q_INVOKABLE void switchLens();
    Q_INVOKABLE void toggleTorch();
    Q_INVOKABLE void toggleMirrorFlip();
    Q_INVOKABLE void rotateCamera();
    Q_INVOKABLE void cycleResolution();

signals:
    void webcamChanged();
    void toastRequested(const QString& msg);

private:
    void joinWorkerThread();
    void restartIfActive();
    void pushLiveCameraControls();

    syncframe::transport::ConnectivityController* m_netCtrl = nullptr;
    MirrorController* m_mirrorCtrl = nullptr;
    std::mutex m_workerMutex;
    std::thread m_worker;
    std::atomic<uint64_t> m_sessionId{0};
    std::atomic<bool> m_active{false};
    std::atomic<bool> m_stopFlag{false};
    bool m_frontLens = false;
    bool m_torchOn = false;
    bool m_mirrorFlip = false;
    double m_zoom = 1.0;
    int m_rotDeg = 0;
    int m_reqW = 1280, m_reqH = 720;
    int m_fps = 0;
    QString m_resLabel = QStringLiteral("720p • Camera2");
    bool m_cleanFeed = false;
    QString m_statusText = QStringLiteral("Open SyncFrame Link 2.0 on phone & click Start for raw Camera2 H.265 Webcam");
};

} // namespace syncframe::video
