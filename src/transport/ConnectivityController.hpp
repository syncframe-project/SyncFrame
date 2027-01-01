#pragma once
#include "AdbCrypto.hpp"
#include "AdbTransport.hpp"
#include "DeviceProfiler.hpp"
#include "MdnsDiscovery.hpp"
#include "SessionFsm.hpp"
#include "../daemon/DaemonProtocol.hpp"
#include "../security/SecureChannel.hpp"
#include "../core/AppState.hpp"
#include "../core/WallpaperImageProvider.hpp"
#include <QObject>
#include <QString>
#include <QStringList>
#include <QTimer>
#include <QVariantList>
#include <atomic>
#include <functional>

namespace syncframe::transport {

class ConnectivityController : public QObject {
    Q_OBJECT
    Q_PROPERTY(QString sessionState READ sessionState NOTIFY stateChanged)
    Q_PROPERTY(bool isConnected READ isConnected NOTIFY stateChanged)
    Q_PROPERTY(bool isUsbActive READ isUsbActive NOTIFY stateChanged)
    Q_PROPERTY(bool isTlsActive READ isTlsActive NOTIFY stateChanged)
    Q_PROPERTY(bool isScanning READ isScanning NOTIFY stateChanged)
    Q_PROPERTY(int latencyMs READ latencyMs NOTIFY stateChanged)
    Q_PROPERTY(QString statusMessage READ statusMessage NOTIFY stateChanged)
    Q_PROPERTY(QString detectedWifiIp READ detectedWifiIp NOTIFY stateChanged)
    Q_PROPERTY(QString activePhoneIp READ activePhoneIp NOTIFY stateChanged)
    Q_PROPERTY(bool companionOnline READ companionOnline NOTIFY stateChanged)
    Q_PROPERTY(bool companionInstalled READ companionInstalled NOTIFY stateChanged)
    Q_PROPERTY(bool companionApkPresent READ companionApkPresent NOTIFY stateChanged)
    Q_PROPERTY(bool installingCompanion READ installingCompanion NOTIFY stateChanged)
    Q_PROPERTY(bool autoInstallCompanion READ autoInstallCompanion WRITE setAutoInstallCompanion NOTIFY stateChanged)
    Q_PROPERTY(QString fullDiagnosticsText READ fullDiagnosticsText NOTIFY shellOutputChanged)

    Q_PROPERTY(QString adbKeyFingerprint READ adbKeyFingerprint NOTIFY securityChanged)
    Q_PROPERTY(QString e2eSasCode READ e2eSasCode NOTIFY securityChanged)
    Q_PROPERTY(bool e2eVerified READ e2eVerified NOTIFY securityChanged)
    Q_PROPERTY(bool e2eChannelActive READ e2eChannelActive NOTIFY securityChanged)

    Q_PROPERTY(QString qrCodePayload READ qrCodePayload NOTIFY qrChanged)
    Q_PROPERTY(QString qrPairingCode READ qrPairingCode NOTIFY qrChanged)
    Q_PROPERTY(int qrRevision READ qrRevision NOTIFY qrChanged)

    Q_PROPERTY(QVariantList discoveredDevices READ discoveredDevices NOTIFY devicesChanged)
    Q_PROPERTY(QVariantList usbDevices READ usbDevices NOTIFY devicesChanged)

    Q_PROPERTY(QString deviceModel READ deviceModel NOTIFY profileChanged)
    Q_PROPERTY(QString deviceAndroid READ deviceAndroid NOTIFY profileChanged)
    Q_PROPERTY(QString deviceSoc READ deviceSoc NOTIFY profileChanged)
    Q_PROPERTY(QString deviceQuirkNote READ deviceQuirkNote NOTIFY profileChanged)
    Q_PROPERTY(QString lastShellOutput READ lastShellOutput NOTIFY shellOutputChanged)

    Q_PROPERTY(bool daemonBinaryPresent READ daemonBinaryPresent NOTIFY daemonChanged)
    Q_PROPERTY(bool daemonRunning READ daemonRunning NOTIFY daemonChanged)
    Q_PROPERTY(QString daemonVersion READ daemonVersion NOTIFY daemonChanged)
    Q_PROPERTY(int daemonUid READ daemonUid NOTIFY daemonChanged)
    Q_PROPERTY(QString daemonCodecs READ daemonCodecs NOTIFY daemonChanged)
    Q_PROPERTY(int daemonBattery READ daemonBattery NOTIFY daemonChanged)
    Q_PROPERTY(double daemonTempC READ daemonTempC NOTIFY daemonChanged)
    Q_PROPERTY(bool phonePanelOff READ phonePanelOff NOTIFY daemonChanged)

public:
    explicit ConnectivityController(syncframe::core::WallpaperImageProvider* imgProvider,
                                    syncframe::core::AppState* appState,
                                    const QString& appBaseDir,
                                    const QString& dataDir,
                                    QObject* parent = nullptr);
    ~ConnectivityController() override;

    QString sessionState() const { return QString::fromStdString(m_fsm.stateName()); }
    bool isConnected() const { return m_transport.isConnected(); }
    bool isUsbActive() const { return m_transport.isUsbActive(); }
    bool isTlsActive() const { return m_transport.isTlsActive(); }
    bool isScanning() const { return m_mdns.isRunning(); }
    int latencyMs() const { return m_transport.lastLatencyMs(); }
    QString statusMessage() const { return m_statusMessage; }
    QString detectedWifiIp() const { return m_detectedWifiIp; }
    QString activePhoneIp() const { return !m_detectedWifiIp.isEmpty() ? m_detectedWifiIp : m_lastHost; }
    bool companionOnline() const { return m_companionOnline; }
    bool companionInstalled() const { return m_companionInstalled; }
    bool companionApkPresent() const { return !resolveCompanionApkPath().isEmpty(); }
    bool installingCompanion() const { return m_installingCompanion; }
    bool autoInstallCompanion() const { return m_autoInstallCompanion; }
    void setAutoInstallCompanion(bool v);
    QString fullDiagnosticsText() const;

    QString adbKeyFingerprint() const { return QString::fromStdString(m_crypto.keyFingerprint()); }
    QString e2eSasCode() const { return m_e2eSasCode; }
    bool e2eVerified() const { return m_e2eVerified; }
    bool e2eChannelActive() const { return m_e2eChannel.isEstablished(); }

    QString qrCodePayload() const { return m_qrPayload; }
    QString qrPairingCode() const { return m_qrPin; }
    int qrRevision() const { return m_qrRevision; }

    QVariantList discoveredDevices() const { return m_discoveredDevices; }
    QVariantList usbDevices() const { return m_usbDevices; }

    QString deviceModel() const { return m_deviceModel; }
    QString deviceAndroid() const { return m_deviceAndroid; }
    QString deviceSoc() const { return m_deviceSoc; }
    QString deviceQuirkNote() const { return m_deviceQuirkNote; }
    QString lastShellOutput() const { return m_lastShellOutput; }

    bool daemonBinaryPresent() const { return !resolveDaemonDexPath().isEmpty(); }
    bool daemonRunning() const { return m_daemonRunning; }
    QString daemonVersion() const { return m_daemonVersion; }
    int daemonUid() const { return m_daemonUid; }
    QString daemonCodecs() const { return m_daemonCodecs; }
    int daemonBattery() const { return m_daemonBattery; }
    double daemonTempC() const { return m_daemonTempC; }
    bool phonePanelOff() const { return m_phonePanelOff; }

    Q_INVOKABLE void startDiscovery();
    Q_INVOKABLE void clearAndRescanDiscovery();
    Q_INVOKABLE void stopDiscovery();
    Q_INVOKABLE void refreshUsbScan();
    Q_INVOKABLE void regeneratePairingQr();

    Q_INVOKABLE void connectUsb(const QString& devicePath);
    Q_INVOKABLE void enableWirelessFromUsb();
    Q_INVOKABLE void connectWireless(const QString& host, int port);
    Q_INVOKABLE void disconnectDevice();

    Q_INVOKABLE void runShellTest(const QString& command);
    Q_INVOKABLE void pushTestFile();
    Q_INVOKABLE void runE2eSecurityCheck();
    Q_INVOKABLE QString copyMaskedDiagnostics();
    Q_INVOKABLE void probeCompanionApp();
    Q_INVOKABLE void wakeCompanionService();
    Q_INVOKABLE void launchMagicMouseOnPhone();
    Q_INVOKABLE void findMyPhoneRing();
    Q_INVOKABLE void syncThemeToCompanion(const QString& designMode, const QString& primaryHex, const QString& secondaryHex, const QString& language, double blurLevel);
    Q_INVOKABLE void notifyCompanionShutdown();
    Q_INVOKABLE void tryAutoConnectLastDevice();
    Q_INVOKABLE void testDaemonPing();
    Q_INVOKABLE void clearDiagLog();
    Q_INVOKABLE void logMessage(const QString& line);
    Q_INVOKABLE void installCompanionApk();
    Q_INVOKABLE void launchCompanionApp();
    Q_INVOKABLE void openGitHubRepository();

    Q_INVOKABLE void deployAndStartDaemon();
    Q_INVOKABLE void stopDaemon();
    Q_INVOKABLE void testPersianInjection(const QString& text);
    Q_INVOKABLE void togglePhoneScreenOff();
    Q_INVOKABLE void refreshDaemonTelemetry();

    // Direct bridge for Phase 3 MirrorController
    void sendDaemonCommandDirect(const QString& cmd);
    bool sendDaemonRequestSync(const std::string& cmd, std::string& outResp, std::string& outErr);
    bool runShellSync(const std::string& cmd, std::string& outOut, std::string& outErr);
    bool pushBytesSync(const std::vector<uint8_t>& data, const std::string& remotePath, std::string& outErr);
    bool pushFileStreamSync(const std::string& localPath, const std::string& remotePath,
                            const std::function<void(int64_t, int64_t)>& progressCb, std::string& outErr);
    bool pullBytesSync(const std::string& remotePath, std::vector<uint8_t>& outData, std::string& outErr);
    bool runVideoMirrorLoop(const std::atomic<bool>& stopFlag,
                            const std::function<void(const uint8_t*, size_t)>& onVideoBytes,
                            const std::function<bool(std::string&)>& popControlCmd,
                            std::string& outError);
    bool runDexVideoLoop(const std::atomic<bool>& stopFlag,
                         const std::function<void(const uint8_t*, size_t)>& onVideoBytes,
                         const std::function<bool(std::string&)>& popControlCmd,
                         std::string& outError);
    bool runDexSlotVideoLoop(int slot,
                             const std::atomic<bool>& stopFlag,
                             const std::function<void(const uint8_t*, size_t)>& onVideoBytes,
                             const std::function<bool(std::string&)>& popControlCmd,
                             std::string& outError);
    bool runLivePhoneAudioLoop(const std::atomic<bool>& stopFlag,
                               const std::function<void(const uint8_t*, size_t)>& onAudioBytes,
                               std::string& outError);

    QString resolveDaemonDexPath() const;
    QString resolveCompanionApkPath() const;
    void detachImageProvider() { m_imgProvider = nullptr; }

signals:
    void stateChanged();
    void securityChanged();
    void qrChanged();
    void devicesChanged();
    void profileChanged();
    void shellOutputChanged();
    void daemonChanged();
    void toastRequested(const QString& msg);

private:
    void appendLog(const QString& line);
    void scheduleReconnectIfNeeded();
    void finalizeConnectedDeviceOnWorker(const std::string& banner, bool viaUsb);

    syncframe::core::WallpaperImageProvider* m_imgProvider = nullptr;
    syncframe::core::AppState* m_appState = nullptr;
    QString m_appBaseDir;
    QString m_dataDir;
    AdbCrypto m_crypto;
    AdbTransport m_transport;
    MdnsDiscovery m_mdns;
    SessionFsm m_fsm;
    QTimer m_usbTimer;
    QTimer m_reconnectTimer;
    QTimer m_heartbeatTimer;

    QString m_lastHost;
    int m_lastPort = 0;
    bool m_userDisconnected = false;
    std::atomic<bool> m_connectInProgress{false};

    QString m_statusMessage = QStringLiteral("Ready (Zero adb.exe Native Core)");
    QString m_detectedWifiIp;
    QString m_e2eSasCode = QStringLiteral("--- ---");
    syncframe::security::SecureChannel m_e2eChannel;
    bool m_e2eVerified = false;

    QString m_qrPayload;
    QString m_qrPin;
    int m_qrRevision = 0;

    QVariantList m_discoveredDevices;
    QVariantList m_usbDevices;

    QString m_deviceModel = QStringLiteral("-");
    QString m_deviceAndroid = QStringLiteral("-");
    QString m_deviceSoc = QStringLiteral("-");
    QString m_deviceQuirkNote;
    QString m_lastShellOutput;
    QStringList m_diagLog;

    bool m_companionOnline = false;
    bool m_companionInstalled = false;
    bool m_installingCompanion = false;
    bool m_autoInstallCompanion = true;
    bool m_daemonRunning = false;
    QString m_daemonVersion = QStringLiteral("-");
    int m_daemonUid = 0;
    QString m_daemonCodecs = QStringLiteral("-");
    int m_daemonBattery = -1;
    double m_daemonTempC = 0.0;
    bool m_phonePanelOff = false;
};

} // namespace syncframe::transport
