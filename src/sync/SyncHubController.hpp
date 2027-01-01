#pragma once

#include "ContinuityEngines.hpp"
#include "../core/AppState.hpp"
#include "../transport/ConnectivityController.hpp"
#include <QTimer>
#include <atomic>

#include <QObject>
#include <QSet>
#include <QString>
#include <QStringList>
#include <QVariantList>
#include <QWindow>

namespace syncframe::sync {

class SyncHubController : public QObject {
    Q_OBJECT

    Q_PROPERTY(QString currentPath READ currentPath NOTIFY filesChanged)
    Q_PROPERTY(QString searchQuery READ searchQuery WRITE setSearchQuery NOTIFY filesChanged)
    Q_PROPERTY(QVariantList fileEntries READ filteredFileEntries NOTIFY filesChanged)
    Q_PROPERTY(QStringList selectedPaths READ selectedPaths NOTIFY selectionChanged)
    Q_PROPERTY(int selectedCount READ selectedCount NOTIFY selectionChanged)

    Q_PROPERTY(bool isTransferring READ isTransferring NOTIFY transferChanged)
    Q_PROPERTY(double transferProgress READ transferProgress NOTIFY transferChanged)
    Q_PROPERTY(QString transferSpeedText READ transferSpeedText NOTIFY transferChanged)
    Q_PROPERTY(QString transferStatus READ transferStatus NOTIFY transferChanged)

    Q_PROPERTY(QString clipboardPreview READ clipboardPreview NOTIFY clipboardChanged)
    Q_PROPERTY(bool clipboardIsSensitive READ clipboardIsSensitive NOTIFY clipboardChanged)
    Q_PROPERTY(QString clipboardGuardReason READ clipboardGuardReason NOTIFY clipboardChanged)
    Q_PROPERTY(QString detectedOtp READ detectedOtp NOTIFY otpChanged)
    Q_PROPERTY(QString detectedOtpSource READ detectedOtpSource NOTIFY otpChanged)

    Q_PROPERTY(QVariantList notifications READ notifications NOTIFY notificationsChanged)

    Q_PROPERTY(QString mediaTitle READ mediaTitle NOTIFY mediaChanged)
    Q_PROPERTY(QString mediaArtist READ mediaArtist NOTIFY mediaChanged)
    Q_PROPERTY(bool mediaPlaying READ mediaPlaying NOTIFY mediaChanged)

    Q_PROPERTY(int phoneBrightness READ phoneBrightness WRITE setPhoneBrightness NOTIFY quickControlsChanged)
    Q_PROPERTY(bool phoneWifiOn READ phoneWifiOn NOTIFY quickControlsChanged)
    Q_PROPERTY(bool phoneDndOn READ phoneDndOn NOTIFY quickControlsChanged)
    Q_PROPERTY(QString callAudioRoute READ callAudioRoute NOTIFY quickControlsChanged)

public:
    explicit SyncHubController(syncframe::transport::ConnectivityController* netCtrl, syncframe::core::AppState* appState, QObject* parent = nullptr);
    void attachWindow(QWindow* win) { m_window = win; }

    QString currentPath() const { return m_currentPath; }
    QString searchQuery() const { return m_searchQuery; }
    void setSearchQuery(const QString& q);
    QVariantList filteredFileEntries() const;
    QStringList selectedPaths() const { return m_selectedPaths; }
    int selectedCount() const { return m_selectedPaths.size(); }

    bool isTransferring() const { return m_transferring; }
    double transferProgress() const { return m_transferProgress; }
    QString transferSpeedText() const { return m_transferSpeedText; }
    QString transferStatus() const { return m_transferStatus; }

    QString clipboardPreview() const { return m_clipboardPreview; }
    bool clipboardIsSensitive() const { return m_clipboardSensitive; }
    QString clipboardGuardReason() const { return m_clipboardReason; }
    QString detectedOtp() const { return m_detectedOtp; }
    QString detectedOtpSource() const { return m_detectedOtpSource; }

    QVariantList notifications() const { return m_notifications; }

    QString mediaTitle() const { return m_mediaTitle; }
    QString mediaArtist() const { return m_mediaArtist; }
    bool mediaPlaying() const { return m_mediaPlaying; }

    int phoneBrightness() const { return m_brightness; }
    void setPhoneBrightness(int val);
    bool phoneWifiOn() const { return m_wifiOn; }
    bool phoneDndOn() const { return m_dndOn; }
    QString callAudioRoute() const { return m_callRoute; }

    Q_INVOKABLE void listPhoneDirectory(const QString& path);
    Q_INVOKABLE void navigateUp();
    Q_INVOKABLE bool isPathSelected(const QString& fullPath) const;
    Q_INVOKABLE void toggleSelectPath(const QString& fullPath);
    Q_INVOKABLE void selectOnlyPath(const QString& fullPath);
    Q_INVOKABLE void selectAllVisible();
    Q_INVOKABLE void clearSelection();

    Q_INVOKABLE void downloadSelected();
    Q_INVOKABLE void deleteSelected();
    Q_INVOKABLE void createNewFolder(const QString& folderName);
    Q_INVOKABLE void openDownloadsFolder();
    Q_INVOKABLE void uploadFileToCurrentDir();
    Q_INVOKABLE void uploadDroppedUrls(const QStringList& urlStrings);
    Q_INVOKABLE void startDragOutItem(const QString& fullPath, const QString& name, bool isDir);

    Q_INVOKABLE void inspectPcClipboard();
    Q_INVOKABLE void pushPcClipboardToPhone();
    Q_INVOKABLE void pullPhoneClipboard();
    Q_INVOKABLE void pullLatestScreenshot();
    Q_INVOKABLE void copyDetectedOtp();
    Q_INVOKABLE void clearSensitiveClipboardNow();

    Q_INVOKABLE void refreshSyncHubAll();
    Q_INVOKABLE void refreshNotifications();
    Q_INVOKABLE void dismissPhoneNotification(const QString& notifKey);
    Q_INVOKABLE void replyPhoneNotification(const QString& notifKey, const QString& replyText);
    Q_INVOKABLE void sendMediaAction(const QString& action);
    Q_INVOKABLE void togglePhoneWifi();
    Q_INVOKABLE void togglePhoneDnd();
    Q_INVOKABLE void toggleCallAudioRoute();
    Q_INVOKABLE void sendPhoneVolumeKey(int keyCode);

signals:
    void filesChanged();
    void selectionChanged();
    void transferChanged();
    void clipboardChanged();
    void otpChanged();
    void notificationsChanged();
    void mediaChanged();
    void quickControlsChanged();
    void toastRequested(const QString& msg);

private:
    QString downloadsOutDir() const;
    void triggerAndroidMediaScan(const std::string& remotePath);
    bool pullRemoteRecursive(const QString& ip, bool hasAdb,
                             const QString& remotePath, const QString& name, bool isDir,
                             const QString& localParentDir, QString& outLocalPath, QString& outErr);
    void updateTransferStats(int64_t bytesDone, int64_t totalBytes, double elapsedSec, const QString& label);

    syncframe::transport::ConnectivityController* m_netCtrl = nullptr;
    syncframe::core::AppState* m_appState = nullptr;
    QTimer m_clipSyncTimer;
    QString m_lastSyncedClipText;
    std::atomic<bool> m_clipPollBusy{false};
    bool m_ignoreNextPcClipEvent = false;
    QWindow* m_window = nullptr;

    QString m_currentPath = QStringLiteral("/sdcard");
    QString m_searchQuery;
    QVariantList m_fileEntries;
    QStringList m_selectedPaths;

    bool m_transferring = false;
    double m_transferProgress = 0.0;
    QString m_transferSpeedText;
    QString m_transferStatus;

    QString m_clipboardPreview;
    bool m_clipboardSensitive = false;
    QString m_clipboardReason;
    QString m_detectedOtp;
    QStringList m_seenNotifKeys;
    QTimer m_otpClearTimer;
    QString m_detectedOtpSource;

    QVariantList m_notifications;
    QString m_mediaTitle = QStringLiteral("No active media");
    QString m_mediaArtist;
    bool m_mediaPlaying = false;

    int m_brightness = 140;
    bool m_wifiOn = true;
    bool m_dndOn = false;
    QString m_callRoute = QStringLiteral("Phone");
};

} // namespace syncframe::sync
