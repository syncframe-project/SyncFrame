#pragma once
#include "AdbCrypto.hpp"
#include "AdbTransport.hpp"
#include "DeviceProfiler.hpp"
#include "MdnsDiscovery.hpp"
#include "SessionFsm.hpp"
#include "../security/SecureChannel.hpp"
#include "../core/WallpaperImageProvider.hpp"
#include <QObject>
#include <QString>
#include <QStringList>
#include <QTimer>
#include <QVariantList>

namespace syncframe::transport {
class ConnectivityController : public QObject {
    Q_OBJECT
    Q_PROPERTY(QString sessionState READ sessionState NOTIFY stateChanged)
    Q_PROPERTY(bool isConnected READ isConnected NOTIFY stateChanged)
    Q_PROPERTY(bool isTlsActive READ isTlsActive NOTIFY stateChanged)
    Q_PROPERTY(bool isScanning READ isScanning NOTIFY stateChanged)
    Q_PROPERTY(int latencyMs READ latencyMs NOTIFY stateChanged)
    Q_PROPERTY(QString statusMessage READ statusMessage NOTIFY stateChanged)
    Q_PROPERTY(QString adbKeyFingerprint READ adbKeyFingerprint NOTIFY securityChanged)
    Q_PROPERTY(QString e2eSasCode READ e2eSasCode NOTIFY securityChanged)
    Q_PROPERTY(bool e2eVerified READ e2eVerified NOTIFY securityChanged)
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
public:
    explicit ConnectivityController(syncframe::core::WallpaperImageProvider* imgProvider, const QString& dataDir, QObject* parent = nullptr);
    ~ConnectivityController() override;
    QString sessionState() const { return QString::fromStdString(m_fsm.stateName()); }
    bool isConnected() const { return m_transport.isConnected(); }
    bool isTlsActive() const { return m_transport.isTlsActive(); }
    bool isScanning() const { return m_mdns.isRunning(); }
    int latencyMs() const { return m_transport.lastLatencyMs(); }
    QString statusMessage() const { return m_statusMessage; }
    QString adbKeyFingerprint() const { return QString::fromStdString(m_crypto.keyFingerprint()); }
    QString e2eSasCode() const { return m_e2eSasCode; }
    bool e2eVerified() const { return m_e2eVerified; }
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

    Q_INVOKABLE void startDiscovery();
    Q_INVOKABLE void stopDiscovery();
    Q_INVOKABLE void refreshUsbScan();
    Q_INVOKABLE void regeneratePairingQr();
    Q_INVOKABLE void connectWireless(const QString& host, int port);
    Q_INVOKABLE void disconnectDevice();
    Q_INVOKABLE void runShellTest(const QString& command);
    Q_INVOKABLE void pushTestFile();
    Q_INVOKABLE void runE2eSecurityCheck();
    Q_INVOKABLE QString copyMaskedDiagnostics();
signals:
    void stateChanged(); void securityChanged(); void qrChanged();
    void devicesChanged(); void profileChanged(); void shellOutputChanged();
    void toastRequested(const QString& msg);
private:
    void appendLog(const QString& line);
    void scheduleReconnectIfNeeded();
    syncframe::core::WallpaperImageProvider* m_imgProvider = nullptr;
    QString m_dataDir;
    AdbCrypto m_crypto; AdbTransport m_transport; MdnsDiscovery m_mdns; SessionFsm m_fsm;
    QTimer m_usbTimer, m_reconnectTimer;
    QString m_lastHost; int m_lastPort = 0; bool m_userDisconnected = false;
    QString m_statusMessage = QStringLiteral("Ready (Zero adb.exe Native Core)");
    QString m_e2eSasCode = QStringLiteral("--- ---"); bool m_e2eVerified = false;
    QString m_qrPayload, m_qrPin; int m_qrRevision = 0;
    QVariantList m_discoveredDevices, m_usbDevices;
    QString m_deviceModel = QStringLiteral("-"), m_deviceAndroid = QStringLiteral("-"), m_deviceSoc = QStringLiteral("-"), m_deviceQuirkNote, m_lastShellOutput;
    QStringList m_diagLog;
};
} // namespace syncframe::transport
