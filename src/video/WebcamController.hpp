#pragma once

#include "../transport/ConnectivityController.hpp"
#include "MirrorController.hpp"
#include "Mp4VideoRecorder.hpp"
#include <QFile>
#include <QImage>
#include <QObject>
#include <QString>
#include <QTimer>
#include <atomic>
#include <mutex>
#include <thread>

namespace syncframe::video {

class WebcamController : public QObject {
    Q_OBJECT
    Q_PROPERTY(bool webcamActive READ webcamActive NOTIFY webcamChanged)
    Q_PROPERTY(bool inStandby READ inStandby NOTIFY webcamChanged)
    Q_PROPERTY(bool obsAutoEnabled READ obsAutoEnabled WRITE setObsAutoEnabled NOTIFY webcamChanged)
    Q_PROPERTY(bool isRecording READ isRecording NOTIFY webcamChanged)
    Q_PROPERTY(bool frontLens READ frontLens NOTIFY webcamChanged)
    Q_PROPERTY(bool torchOn READ torchOn NOTIFY webcamChanged)
    Q_PROPERTY(bool mirrorFlip READ mirrorFlip NOTIFY webcamChanged)
    Q_PROPERTY(double zoomFactor READ zoomFactor WRITE setZoomFactor NOTIFY webcamChanged)
    Q_PROPERTY(int rotationDeg READ rotationDeg NOTIFY webcamChanged)
    Q_PROPERTY(int targetFps READ targetFps NOTIFY webcamChanged)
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
    bool inStandby() const { return m_standby; }
    bool obsAutoEnabled() const { return m_obsAuto; }
    void setObsAutoEnabled(bool v);
    bool isRecording() const { return m_recording.load(); }
    bool frontLens() const { return m_frontLens; }
    bool torchOn() const { return m_torchOn; }
    bool mirrorFlip() const { return m_mirrorFlip; }
    double zoomFactor() const { return m_zoom; }
    void setZoomFactor(double z);
    int rotationDeg() const { return m_rotDeg; }
    int targetFps() const { return m_reqFps; }
    QString resolutionLabel() const { return m_resLabel; }
    bool cleanFeedMode() const { return m_cleanFeed; }
    void setCleanFeedMode(bool v);
    QString statusText() const { return m_statusText; }
    int webcamFps() const { return m_fps; }

    Q_INVOKABLE void startWebcam();
    Q_INVOKABLE void stopWebcam();
    Q_INVOKABLE void toggleStandby();
    Q_INVOKABLE void switchLens();
    Q_INVOKABLE void toggleTorch();
    Q_INVOKABLE void toggleMirrorFlip();
    Q_INVOKABLE void rotateCamera();
    Q_INVOKABLE void cycleResolution();
    Q_INVOKABLE void cycleFps();
    Q_INVOKABLE void capturePhoto();
    Q_INVOKABLE void toggleVideoRecording();
    Q_INVOKABLE void openCameraFolder();

signals:
    void webcamChanged();
    void toastRequested(const QString& msg);

private:
    QString cameraSaveDir() const;
    void joinWorkerThread();
    void restartIfActive();
    void pushLiveCameraControls();
    void checkObsProcessState();

    syncframe::transport::ConnectivityController* m_netCtrl = nullptr;
    MirrorController* m_mirrorCtrl = nullptr;
    std::mutex m_workerMutex;
    std::thread m_worker;
    std::atomic<uint64_t> m_sessionId{0};
    std::atomic<bool> m_active{false};
    std::atomic<bool> m_stopFlag{false};
    std::atomic<bool> m_recording{false};
    std::mutex m_recMutex;
    Mp4VideoRecorder m_mp4Recorder;
    std::mutex m_frameMutex;
    QImage m_lastFrame;

    bool m_standby = false;
    bool m_obsAuto = false;
    QTimer m_obsTimer;
    bool m_frontLens = false;
    bool m_torchOn = false;
    bool m_mirrorFlip = false;
    double m_zoom = 1.0;
    int m_rotDeg = 0;
    int m_reqW = 1920, m_reqH = 1080, m_reqFps = 30;
    int m_fps = 0;
    QString m_resLabel = QStringLiteral("1080p");
    bool m_cleanFeed = false;
    QString m_statusText = QStringLiteral("Starting raw Camera2 4K/1080p Webcam...");
};

} // namespace syncframe::video
