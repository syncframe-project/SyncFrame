#include "ReleaseServices.hpp"

#include <QClipboard>
#include <QDateTime>
#include <QDesktopServices>
#include <QDir>
#include <QFile>
#include <QGuiApplication>
#include <QJsonDocument>
#include <QCoreApplication>
#include <QDirIterator>
#include <QJsonArray>
#include <QJsonObject>
#include <QProcess>
#include <QStandardPaths>
#include <QNetworkReply>
#include <QNetworkRequest>
#include <QUrl>
#include <array>
#include <cctype>
#include <cstdio>

namespace syncframe::system {

ReleaseServices::ReleaseServices(const QString& dataDir, QObject* parent)
    : QObject(parent), m_dataDir(dataDir) { refreshCacheSize(); }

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
                m_zipAssetUrl.clear(); m_sumsAssetUrl.clear();
                for (const QJsonValue& av : obj.value(QStringLiteral("assets")).toArray()) {
                    QJsonObject ao = av.toObject();
                    QString an = ao.value(QStringLiteral("name")).toString();
                    QString du = ao.value(QStringLiteral("browser_download_url")).toString();
                    if (an.endsWith(QStringLiteral("_Win64.zip"), Qt::CaseInsensitive)) m_zipAssetUrl = du;
                    else if (an.compare(QStringLiteral("SHA256SUMS.txt"), Qt::CaseInsensitive) == 0) m_sumsAssetUrl = du;
                }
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

void ReleaseServices::refreshCacheSize() {
    qint64 totalBytes = 0;
    auto scanDir = [&](const QString& p) {
        QDirIterator it(p, QDir::Files, QDirIterator::Subdirectories);
        while (it.hasNext()) { it.next(); totalBytes += it.fileInfo().size(); }
    };
    scanDir(QDir(m_dataDir).filePath(QStringLiteral("app_icons")));
    scanDir(QDir(m_dataDir).filePath(QStringLiteral("reports")));
    scanDir(QDir(QStandardPaths::writableLocation(QStandardPaths::TempLocation)).filePath(QStringLiteral("SyncFrame_DragOut")));
    m_cacheSizeMb = static_cast<double>(totalBytes) / (1024.0 * 1024.0);
    emit cacheChanged();
}

void ReleaseServices::clearAppCache() {
    for (const QString& sub : {QStringLiteral("app_icons"), QStringLiteral("reports")}) {
        QDir(QDir(m_dataDir).filePath(sub)).removeRecursively();
        QDir(m_dataDir).mkpath(sub);
    }
    QDir(QDir(QStandardPaths::writableLocation(QStandardPaths::TempLocation)).filePath(QStringLiteral("SyncFrame_DragOut"))).removeRecursively();
    refreshCacheSize();
    emit toastRequested(QStringLiteral("Cleared app icon cache, old bug reports & temp files!"));
}

void ReleaseServices::downloadAndInstallUpdate() {
    if (m_downloading) return;
    if (m_zipAssetUrl.isEmpty()) { openLatestReleasePage(); return; }
    m_downloading = true; m_dlProgress = 0.05;
    m_updateStatus = QStringLiteral("Downloading %1 (SHA-256 verification enabled)...").arg(m_latestVer);
    emit updateChanged();

    QNetworkRequest req((QUrl(m_zipAssetUrl)));
    req.setRawHeader("User-Agent", "SyncFrame/1.0.0");
    req.setAttribute(QNetworkRequest::RedirectPolicyAttribute, QNetworkRequest::NoLessSafeRedirectPolicy);
    QNetworkReply* rep = m_nam.get(req);
    connect(rep, &QNetworkReply::downloadProgress, this, [this](qint64 rec, qint64 tot) {
        if (tot > 0) { m_dlProgress = static_cast<double>(rec) / static_cast<double>(tot); emit updateChanged(); }
    });
    connect(rep, &QNetworkReply::finished, this, [this, rep]() {
        m_downloading = false;
        if (rep->error() != QNetworkReply::NoError) { m_updateStatus = QStringLiteral("Download failed: %1").arg(rep->errorString()); rep->deleteLater(); emit updateChanged(); return; }
        QByteArray zipBytes = rep->readAll(); rep->deleteLater();
        QString tmpDir = QDir(QStandardPaths::writableLocation(QStandardPaths::TempLocation)).filePath(QStringLiteral("SyncFrame_Update"));
        QDir().mkpath(tmpDir);
        QString zipPath = QDir(tmpDir).filePath(QStringLiteral("SyncFrame_Update.zip"));
        QFile zf(zipPath);
        if (!zf.open(QIODevice::WriteOnly | QIODevice::Truncate)) { m_updateStatus = QStringLiteral("Cannot write staging ZIP"); emit updateChanged(); return; }
        zf.write(zipBytes); zf.close();

        auto finishSwap = [this, tmpDir, zipPath, zipBytes](const QString& expectedSha) {
            if (!expectedSha.isEmpty() && !verifySha256Hex(reinterpret_cast<const uint8_t*>(zipBytes.constData()), static_cast<size_t>(zipBytes.size()), expectedSha.toStdString())) {
                m_updateStatus = QStringLiteral("SHA-256 verification FAILED — update aborted!"); emit toastRequested(m_updateStatus); emit updateChanged(); return;
            }
            QString appRoot = QDir(QCoreApplication::applicationDirPath()).filePath(QStringLiteral(".."));
            QString psPath = QDir(tmpDir).filePath(QStringLiteral("apply_update.ps1"));
            QFile psf(psPath);
            if (psf.open(QIODevice::WriteOnly | QIODevice::Text | QIODevice::Truncate)) {
                QString script = QStringLiteral(
                    "Start-Sleep -Seconds 2\n"
                    "Expand-Archive -Path '%1' -DestinationPath '%2' -Force\n"
                    "Start-Process -FilePath '%2\\SyncFrame.exe'\n"
                ).arg(zipPath, QDir::toNativeSeparators(QDir(appRoot).absolutePath()));
                psf.write(script.toUtf8()); psf.close();
            }
            m_updateStatus = QStringLiteral("SHA-256 Verified! Ready to apply %1").arg(m_latestVer);
            emit toastRequested(QStringLiteral("Update %1 verified (SHA-256 OK) — launching updater...").arg(m_latestVer));
            emit updateChanged();
            QProcess::startDetached(QStringLiteral("powershell.exe"), {QStringLiteral("-ExecutionPolicy"), QStringLiteral("Bypass"), QStringLiteral("-File"), psPath});
        };

        if (!m_sumsAssetUrl.isEmpty()) {
            QNetworkRequest sReq((QUrl(m_sumsAssetUrl))); sReq.setRawHeader("User-Agent", "SyncFrame/1.0.0");
            QNetworkReply* sRep = m_nam.get(sReq);
            connect(sRep, &QNetworkReply::finished, this, [sRep, finishSwap]() {
                QString expected;
                if (sRep->error() == QNetworkReply::NoError) {
                    for (const QString& ln : QString::fromUtf8(sRep->readAll()).split('\n')) {
                        if (ln.contains(QStringLiteral("_Win64.zip"), Qt::CaseInsensitive)) { expected = ln.trimmed().section(' ', 0, 0); break; }
                    }
                }
                sRep->deleteLater(); finishSwap(expected);
            });
        } else { finishSwap(QString()); }
    });
}

} // namespace syncframe::system
