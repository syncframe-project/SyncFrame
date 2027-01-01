#pragma once

#include "Mp4VideoRecorder.hpp"
#include "VideoDecoder.hpp"
#include "VideoStreamFraming.hpp"
#include "../input/MagicHomographySolver.hpp"
#include "../core/AppState.hpp"
#include "../transport/ConnectivityController.hpp"

#include <QObject>
#include <QString>
#include <QTimer>
#include <QUdpSocket>
#include <atomic>
#include <deque>
#include <mutex>
#include <thread>

namespace syncframe::video {

class MirrorController : public QObject {
    Q_OBJECT

    Q_PROPERTY(bool isStreaming READ isStreaming NOTIFY mirrorChanged)
    Q_PROPERTY(QString activeTargetChannel READ activeTargetChannel NOTIFY mirrorChanged)
    Q_PROPERTY(QString mirrorStatus READ mirrorStatus NOTIFY mirrorChanged)
    Q_PROPERTY(QString decoderBackend READ decoderBackend NOTIFY mirrorChanged)
    Q_PROPERTY(int streamFps READ streamFps NOTIFY statsChanged)
    Q_PROPERTY(int rotationQuarterTurns READ rotationQuarterTurns NOTIFY mirrorChanged)
    Q_PROPERTY(int videoWidth READ videoWidth NOTIFY statsChanged)
    Q_PROPERTY(int videoHeight READ videoHeight NOTIFY statsChanged)
    Q_PROPERTY(bool isLandscapeStream READ isLandscapeStream NOTIFY statsChanged)
    Q_PROPERTY(bool persianKeyboardMode READ persianKeyboardMode WRITE setPersianKeyboardMode NOTIFY mirrorChanged)
    Q_PROPERTY(bool isRecording READ isRecording NOTIFY mirrorChanged)
    Q_PROPERTY(int dockEdge READ dockEdge NOTIFY mirrorChanged)

    Q_PROPERTY(bool magicInputActive READ magicInputActive NOTIFY exclusiveChanged)
    Q_PROPERTY(bool magicCalibrated READ magicCalibrated NOTIFY exclusiveChanged)
    Q_PROPERTY(int magicUdpPort READ magicUdpPort CONSTANT)
    Q_PROPERTY(bool laserActive READ laserActive WRITE setLaserActive NOTIFY exclusiveChanged)
    Q_PROPERTY(double laserNormX READ laserNormX NOTIFY laserMoved)
    Q_PROPERTY(double laserNormY READ laserNormY NOTIFY laserMoved)

public:
    explicit MirrorController(syncframe::transport::ConnectivityController* netCtrl, syncframe::core::AppState* appState, QObject* parent = nullptr);
    ~MirrorController() override;

    bool isStreaming() const { return m_streaming.load(); }
    QString activeTargetChannel() const { return m_targetChannel; }
    QString mirrorStatus() const { return m_mirrorStatus; }
    QString decoderBackend() const { return m_decoderBackend; }
    int streamFps() const { return m_streamFps; }
    int rotationQuarterTurns() const { return m_rotTurns; }
    int videoWidth() const { return m_videoW; }
    int videoHeight() const { return m_videoH; }
    bool isLandscapeStream() const { return m_videoW > m_videoH; }
    bool persianKeyboardMode() const { return m_persianKbMode; }
    void setPersianKeyboardMode(bool v);
    bool isRecording() const { return m_recording.load(); }
    int dockEdge() const { return m_dockEdge; }

    bool magicInputActive() const { return m_magicActive; }
    bool magicCalibrated() const { return m_homography.isCalibrated(); }
    int magicUdpPort() const { return 53555; }
    bool laserActive() const { return m_laserActive; }
    void setLaserActive(bool v);
    double laserNormX() const { return m_laserX; }
    double laserNormY() const { return m_laserY; }

    Q_INVOKABLE void startMirror(const QString& targetChannel = QStringLiteral("mirror"));
    Q_INVOKABLE void stopMirror(bool restorePanel = true);
    Q_INVOKABLE void rotateDisplay();
    Q_INVOKABLE void sendKey(int androidKeyCode);
    Q_INVOKABLE void sendPersianText(const QString& text);
    Q_INVOKABLE bool handlePhysicalKeyPress(int qtKey, int qtModifiers, const QString& text);
    Q_INVOKABLE void handlePointerEvent(int action, double mouseX, double mouseY, double viewW, double viewH);
    Q_INVOKABLE void handleWheelScroll(double mouseX, double mouseY, double viewW, double viewH, double deltaY);
    Q_INVOKABLE void togglePhonePanelOff();
    Q_INVOKABLE void takeScreenshot();
    Q_INVOKABLE void expandPhoneNotifications();
    Q_INVOKABLE void expandPhoneQuickSettings();
    Q_INVOKABLE void toggleRecording();
    Q_INVOKABLE void cycleDockEdge();
    Q_INVOKABLE void setUhidFocus(bool focused);
    Q_INVOKABLE void startDexSlot(int slot);
    Q_INVOKABLE void stopDexSlot(int slot);
    Q_INVOKABLE void stopAllDexSlots();
    Q_INVOKABLE void handleDexSlotPointer(int slot, int action, double mouseX, double mouseY, double viewW, double viewH);
    Q_INVOKABLE void handleDexSlotScroll(int slot, double mouseX, double mouseY, double viewW, double viewH, double deltaY);
    static int qtKeyToHidUsage(int qtKey);

    Q_INVOKABLE void toggleMagicInput();
    Q_INVOKABLE void applyFourPointCalibration(double x0, double y0, double x1, double y1,
                                               double x2, double y2, double x3, double y3);
    Q_INVOKABLE void updateLaserPointer(double normX, double normY);

signals:
    void mirrorChanged();
    void statsChanged();
    void exclusiveChanged();
    void laserMoved();
    void toastRequested(const QString& msg);

private slots:
    void onMagicUdpPacket();

private:
    void joinWorkerThread();
    void enqueueControlCommand(const std::string& cmd, bool coalesceMove = false);

    syncframe::transport::ConnectivityController* m_netCtrl = nullptr;
    syncframe::core::AppState* m_appState = nullptr;
    std::mutex m_workerMutex;
    std::thread m_worker;
    std::atomic<uint64_t> m_sessionId{0};
    std::atomic<bool> m_streaming{false};
    std::atomic<bool> m_stopFlag{false};
    std::mutex m_cmdMutex;
    std::deque<std::string> m_cmdQueue;

    QString m_targetChannel = QStringLiteral("mirror");
    QString m_mirrorStatus = QStringLiteral("Ready (H.265/AV1 GPU Mirror)");
    QString m_decoderBackend = QStringLiteral("FFmpeg HEVC/AV1 GPU");
    int m_streamFps = 0;
    int m_rotTurns = 0;
    int m_videoW = 1080;
    int m_videoH = 2400;
    bool m_localPanelOff = false;
    bool m_autoDimmedPanel = false;
    bool m_persianKbMode = false;
    struct DexSlotWorker {
        std::thread worker;
        std::atomic<bool> stopFlag{true};
        std::atomic<bool> active{false};
        std::atomic<int> videoW{1280};
        std::atomic<int> videoH{720};
    };
    std::mutex m_dexSlotsMutex;
    DexSlotWorker m_dexSlots[3];
    std::atomic<bool> m_uhidFocused{false};
    std::atomic<bool> m_recording{false};
    Mp4VideoRecorder m_mp4Recorder;
    VideoCodecId m_lastCodec = VideoCodecId::Hevc;
    int m_dockEdge = 0;

    QTimer m_keepAwakeTimer;
    QUdpSocket m_magicUdp;
    syncframe::input::MagicHomographySolver m_homography;
    bool m_magicActive = false;
    bool m_laserActive = false;
    double m_laserX = 0.5;
    double m_laserY = 0.5;
};

} // namespace syncframe::video
