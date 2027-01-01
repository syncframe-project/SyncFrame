#pragma once

#include "../security/CryptoPrimitives.hpp"
#include "../security/PrivacyMasker.hpp"
#include <QNetworkAccessManager>
#include <QObject>
#include <QString>
#include <string>

namespace syncframe::system {

class ReleaseServices : public QObject {
    Q_OBJECT
    Q_PROPERTY(QString currentVersion READ currentVersion CONSTANT)
    Q_PROPERTY(QString latestVersion READ latestVersion NOTIFY updateChanged)
    Q_PROPERTY(QString releaseNotes READ releaseNotes NOTIFY updateChanged)
    Q_PROPERTY(QString updateStatus READ updateStatus NOTIFY updateChanged)
    Q_PROPERTY(bool updateAvailable READ updateAvailable NOTIFY updateChanged)
    Q_PROPERTY(bool checkingUpdate READ checkingUpdate NOTIFY updateChanged)
    Q_PROPERTY(bool downloadingUpdate READ downloadingUpdate NOTIFY updateChanged)
    Q_PROPERTY(double updateProgress READ updateProgress NOTIFY updateChanged)
    Q_PROPERTY(double cacheSizeMb READ cacheSizeMb NOTIFY cacheChanged)

public:
    explicit ReleaseServices(const QString& dataDir, QObject* parent = nullptr);

    QString currentVersion() const { return QStringLiteral("1.0.0"); }
    QString latestVersion() const { return m_latestVer; }
    QString releaseNotes() const { return m_releaseNotes; }
    QString updateStatus() const { return m_updateStatus; }
    bool updateAvailable() const { return m_updateAvailable; }
    bool checkingUpdate() const { return m_checking; }
    bool downloadingUpdate() const { return m_downloading; }
    double updateProgress() const { return m_dlProgress; }
    double cacheSizeMb() const { return m_cacheSizeMb; }

    static bool verifySha256Hex(const uint8_t* data, size_t len, const std::string& expectedHex);
    static int compareSemVer(const std::string& a, const std::string& b);

    Q_INVOKABLE void checkForUpdates();
    Q_INVOKABLE void openLatestReleasePage();
    Q_INVOKABLE void openGitHubBugIssue();
    Q_INVOKABLE QString exportMaskedBugReport(const QString& rawDiagnostics);
    Q_INVOKABLE void downloadAndInstallUpdate();
    Q_INVOKABLE void refreshCacheSize();
    Q_INVOKABLE void clearAppCache();

signals:
    void updateChanged();
    void cacheChanged();
    void toastRequested(const QString& msg);

private:
    QString m_dataDir;
    QNetworkAccessManager m_nam;
    QString m_latestVer = QStringLiteral("1.0.0");
    QString m_releaseNotes;
    QString m_releaseUrl = QStringLiteral("https://github.com/ehsanmokhtari/SyncFrame/releases");
    QString m_updateStatus = QStringLiteral("SyncFrame 1.0.0 (Final Release)");
    bool m_updateAvailable = false;
    bool m_checking = false;
    bool m_downloading = false;
    double m_dlProgress = 0.0;
    double m_cacheSizeMb = 0.0;
    QString m_zipAssetUrl;
    QString m_sumsAssetUrl;
};

} // namespace syncframe::system
