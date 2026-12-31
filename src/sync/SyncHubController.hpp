#pragma once

#include "ContinuityEngines.hpp"
#include "../transport/ConnectivityController.hpp"

#include <QObject>
#include <QString>
#include <QTimer>
#include <QVariantList>
#include <QWindow>

namespace syncframe::sync {

class SyncHubController : public QObject {
    Q_OBJECT

    // Native File Explorer (Zero adb.exe!)
    Q_PROPERTY(QString currentPath READ currentPath NOTIFY filesChanged)
    Q_PROPERTY(QVariantList fileEntries READ fileEntries NOTIFY filesChanged)
    Q_PROPERTY(bool isTransferring READ isTransferring NOTIFY transferChanged)
    Q_PROPERTY(QString transferStatus READ transferStatus NOTIFY transferChanged)

    // SuperHub Smart Transfer Tray
    Q_PROPERTY(QVariantList superHubItems READ superHubItems NOTIFY superHubChanged)

    // Clipboard Tunnel + SensitiveClipboardGuard + OtpDetector
    Q_PROPERTY(QString clipboardPreview READ clipboardPreview NOTIFY clipboardChanged)
    Q_PROPERTY(bool clipboardIsSensitive READ clipboardIsSensitive NOTIFY clipboardChanged)
    Q_PROPERTY(QString clipboardGuardReason READ clipboardGuardReason NOTIFY clipboardChanged)
    Q_PROPERTY(QString detectedOtp READ detectedOtp NOTIFY otpChanged)
    Q_PROPERTY(QString detectedOtpSource READ detectedOtpSource NOTIFY otpChanged)

    // Notifications Bridge
    Q_PROPERTY(QVariantList notifications READ notifications NOTIFY notificationsChanged)

    // Phone Quick Controls
    Q_PROPERTY(int phoneBrightness READ phoneBrightness WRITE setPhoneBrightness NOTIFY quickControlsChanged)
    Q_PROPERTY(bool phoneWifiOn READ phoneWifiOn NOTIFY quickControlsChanged)
    Q_PROPERTY(bool phoneDndOn READ phoneDndOn NOTIFY quickControlsChanged)

public:
    explicit SyncHubController(syncframe::transport::ConnectivityController* netCtrl, QObject* parent = nullptr);
    void attachWindow(QWindow* win) { m_window = win; }

    QString currentPath() const { return m_currentPath; }
    QVariantList fileEntries() const { return m_fileEntries; }
    bool isTransferring() const { return m_transferring; }
    QString transferStatus() const { return m_transferStatus; }

    QVariantList superHubItems() const { return m_superHubItems; }

    QString clipboardPreview() const { return m_clipboardPreview; }
    bool clipboardIsSensitive() const { return m_clipboardSensitive; }
    QString clipboardGuardReason() const { return m_clipboardReason; }
    QString detectedOtp() const { return m_detectedOtp; }
    QString detectedOtpSource() const { return m_detectedOtpSource; }

    QVariantList notifications() const { return m_notifications; }

    int phoneBrightness() const { return m_brightness; }
    void setPhoneBrightness(int val);
    bool phoneWifiOn() const { return m_wifiOn; }
    bool phoneDndOn() const { return m_dndOn; }

    // File Explorer Actions (Native ADB SYNC)
    Q_INVOKABLE void listPhoneDirectory(const QString& path);
    Q_INVOKABLE void navigateUp();
    Q_INVOKABLE void downloadPhoneFile(const QString& remotePath, const QString& fileName);
    Q_INVOKABLE void uploadFileToCurrentDir();

    // SuperHub Actions
    Q_INVOKABLE void addFileToSuperHub();
    Q_INVOKABLE void addClipboardTextToSuperHub();
    Q_INVOKABLE void removeSuperHubItem(int index);
    Q_INVOKABLE void clearSuperHub();
    Q_INVOKABLE void sendSuperHubToPhone();

    // Clipboard + OTP Actions
    Q_INVOKABLE void inspectPcClipboard();
    Q_INVOKABLE void pushPcClipboardToPhone();
    Q_INVOKABLE void copyDetectedOtp();
    Q_INVOKABLE void clearSensitiveClipboardNow();

    // Notifications & Quick Controls
    Q_INVOKABLE void refreshNotifications();
    Q_INVOKABLE void togglePhoneWifi();
    Q_INVOKABLE void togglePhoneDnd();
    Q_INVOKABLE void sendPhoneVolumeKey(int keyCode);

signals:
    void filesChanged();
    void transferChanged();
    void superHubChanged();
    void clipboardChanged();
    void otpChanged();
    void notificationsChanged();
    void quickControlsChanged();
    void toastRequested(const QString& msg);

private:
    syncframe::transport::ConnectivityController* m_netCtrl = nullptr;
    QWindow* m_window = nullptr;

    QString m_currentPath = QStringLiteral("/sdcard");
    QVariantList m_fileEntries;
    bool m_transferring = false;
    QString m_transferStatus;

    QVariantList m_superHubItems;

    QString m_clipboardPreview;
    bool m_clipboardSensitive = false;
    QString m_clipboardReason;
    QString m_detectedOtp;
    QString m_detectedOtpSource;

    QVariantList m_notifications;
    int m_brightness = 140;
    bool m_wifiOn = true;
    bool m_dndOn = false;
};

} // namespace syncframe::sync
