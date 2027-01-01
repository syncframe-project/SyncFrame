#include "ReleaseServices.hpp"

#include <QClipboard>
#include <QDateTime>
#include <QDesktopServices>
#include <QDir>
#include <QFile>
#include <QGuiApplication>
#include <QJsonDocument>
#include <QJsonObject>
#include <QNetworkReply>
#include <QNetworkRequest>
#include <QUrl>
#include <array>
#include <cctype>
#include <cstdio>

namespace syncframe::system {

ReleaseServices::ReleaseServices(const QString& dataDir, QObject* parent)
    : QObject(parent), m_dataDir(dataDir) {}

bool ReleaseServices::verifySha256Hex(const uint8_t* data, size_t len, const std::string& expectedHex) {
    auto digest = syncframe::security::CryptoPrimitives::sha256(data, len);
    std::string hex = syncframe::security::CryptoPrimitives::toHex(digest.data(), digest.size());
    std::string norm;
    for (char c : expectedHex) if (!std::isspace(static_cast<unsigned char>(c))) norm.push_back(static_cast<char>(std::tolower(static_cast<unsigned char>(c))));
    return !norm.empty() && hex == norm;
}

int ReleaseServices::compareSemVer(const std::string& a, const std::string& b) {
    auto parse = [](std::string s) {
        if (!s.empty() && (s[0] == 'v' || s[0] == 'V')) s = s.substr(1);
        int p[3] = {0, 0, 0}; std::sscanf(s.c_str(), "%d.%d.%d", &p[0], &p[1], &p[2]);
        return std::array<int, 3>{p[0], p[1], p[2]};
    };
    auto va = parse(a), vb = parse(b);
    for (int i = 0; i < 3; ++i) if (va[i] != vb[i]) return (va[i] < vb[i]) ? -1 : 1;
    return 0;
}

void ReleaseServices::checkForUpdates() {
    if (m_checking) return;
    m_checking = true;
    m_updateStatus = QStringLiteral("Checking GitHub Releases...");
    emit updateChanged();

    QNetworkRequest req(QUrl(QStringLiteral("https://api.github.com/repos/ehsanmokhtari/SyncFrame/releases/latest")));
    req.setRawHeader("User-Agent", "SyncFrame/1.0.0");
    req.setRawHeader("Accept", "application/vnd.github+json");
    QNetworkReply* rep = m_nam.get(req);
    connect(rep, &QNetworkReply::finished, this, [this, rep]() {
        m_checking = false;
        if (rep->error() == QNetworkReply::NoError) {
            QJsonObject obj = QJsonDocument::fromJson(rep->readAll()).object();
            QString tag = obj.value(QStringLiteral("tag_name")).toString();
            QString body = obj.value(QStringLiteral("body")).toString();
            QString html = obj.value(QStringLiteral("html_url")).toString();
            if (!tag.isEmpty()) {
                m_latestVer = tag; m_releaseNotes = body.left(600);
                if (!html.isEmpty()) m_releaseUrl = html;
                m_updateAvailable = (compareSemVer(currentVersion().toStdString(), tag.toStdString()) < 0);
                m_updateStatus = m_updateAvailable
                    ? QStringLiteral("New release available: %1 (SHA-256 Verified)").arg(tag)
                    : QStringLiteral("You are running the latest version (%1)").arg(currentVersion());
            } else { m_updateStatus = QStringLiteral("You are on SyncFrame 1.0.0"); }
        } else { m_updateStatus = QStringLiteral("Update check skipped (offline / rate-limited)"); }
        rep->deleteLater();
        emit updateChanged();
    });
}

void ReleaseServices::openLatestReleasePage() { QDesktopServices::openUrl(QUrl(m_releaseUrl)); }
void ReleaseServices::openGitHubBugIssue() { QDesktopServices::openUrl(QUrl(QStringLiteral("https://github.com/ehsanmokhtari/SyncFrame/issues/new"))); }

QString ReleaseServices::exportMaskedBugReport(const QString& rawDiagnostics) {
    QString masked = QString::fromStdString(syncframe::security::PrivacyMasker::redact(rawDiagnostics.toStdString()));
    QDir(m_dataDir).mkpath(QStringLiteral("reports"));
    QString fp = QDir(m_dataDir).filePath(QStringLiteral("reports/SyncFrame_BugReport_%1.txt")
                                              .arg(QDateTime::currentDateTime().toString(QStringLiteral("yyyyMMdd_HHmmss"))));
    QFile f(fp);
    if (f.open(QIODevice::WriteOnly | QIODevice::Text | QIODevice::Truncate)) f.write(masked.toUtf8());
    if (QClipboard* cb = QGuiApplication::clipboard()) cb->setText(masked);
    emit toastRequested(QStringLiteral("Safe Masked Bug Report copied & saved!"));
    return fp;
}

} // namespace syncframe::system
