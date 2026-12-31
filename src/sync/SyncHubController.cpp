#include "SyncHubController.hpp"
#include "../core/Win32GlassHelper.hpp"

#include <QClipboard>
#include <QDir>
#include <QFile>
#include <QFileInfo>
#include <QGuiApplication>
#include <QStandardPaths>
#include <QUrl>
#include <QVariantMap>
#include <algorithm>
#include <thread>

namespace syncframe::sync {

SyncHubController::SyncHubController(syncframe::transport::ConnectivityController* netCtrl, QObject* parent)
    : QObject(parent), m_netCtrl(netCtrl) {
    if (QClipboard* cb = QGuiApplication::clipboard()) {
        connect(cb, &QClipboard::dataChanged, this, &SyncHubController::inspectPcClipboard);
    }
    inspectPcClipboard();
}

void SyncHubController::triggerAndroidMediaScan(const std::string& remotePath) {
    if (!m_netCtrl) return;
    std::string out, err;
    m_netCtrl->runShellSync("am broadcast -a android.intent.action.MEDIA_SCANNER_SCAN_FILE -d \"file://" + remotePath + "\" >/dev/null 2>&1", out, err);
}

void SyncHubController::listPhoneDirectory(const QString& path) {
    if (!m_netCtrl || !m_netCtrl->isConnected()) {
        emit toastRequested(QStringLiteral("Connect your phone first to browse files"));
        return;
    }
    QString target = path.trimmed().isEmpty() ? QStringLiteral("/sdcard") : path.trimmed();
    m_transferStatus = QStringLiteral("Listing %1...").arg(target);
    emit transferChanged();

    std::thread([this, target]() {
        std::string out, err;
        std::string escaped = target.toStdString();
        bool ok = m_netCtrl->runShellSync("ls -la \"" + escaped + "\" 2>/dev/null", out, err);
        auto parsed = ContinuityEngines::parseLsOutput(escaped, out);

        QVariantList list;
        for (const auto& e : parsed) {
            QVariantMap m;
            m.insert(QStringLiteral("name"), QString::fromStdString(e.name));
            m.insert(QStringLiteral("fullPath"), QString::fromStdString(e.fullPath));
            m.insert(QStringLiteral("isDir"), e.isDirectory);
            m.insert(QStringLiteral("sizeBytes"), static_cast<qint64>(e.sizeBytes));
            QString szTxt = e.isDirectory
                ? QStringLiteral("Folder")
                : (e.sizeBytes >= 1048576 ? QStringLiteral("%1 MB").arg(e.sizeBytes / 1048576.0, 0, 'f', 1)
                                          : QStringLiteral("%1 KB").arg(std::max<int64_t>(1, e.sizeBytes / 1024)));
            m.insert(QStringLiteral("sizeText"), szTxt);
            m.insert(QStringLiteral("modified"), QString::fromStdString(e.modifiedDate));
            list.append(m);
        }

        QMetaObject::invokeMethod(this, [this, target, list, ok, err]() {
            m_currentPath = target;
            m_fileEntries = list;
            m_transferStatus = ok
                ? QStringLiteral("%1 items in %2").arg(list.size()).arg(target)
                : QStringLiteral("Browse failed: %1").arg(QString::fromStdString(err));
            emit filesChanged();
            emit transferChanged();
        }, Qt::QueuedConnection);
    }).detach();
}

void SyncHubController::navigateUp() {
    if (m_currentPath == QStringLiteral("/") || m_currentPath == QStringLiteral("/sdcard")) {
        listPhoneDirectory(QStringLiteral("/sdcard"));
        return;
    }
    int idx = m_currentPath.lastIndexOf('/');
    QString parent = (idx > 0) ? m_currentPath.left(idx) : QStringLiteral("/sdcard");
    listPhoneDirectory(parent);
}

void SyncHubController::downloadPhoneFile(const QString& remotePath, const QString& fileName) {
    if (!m_netCtrl || !m_netCtrl->isConnected()) { emit toastRequested(QStringLiteral("Connect phone first")); return; }
    m_transferring = true;
    m_transferProgress = 0.2;
    m_transferStatus = QStringLiteral("Downloading %1...").arg(fileName);
    emit transferChanged();

    std::thread([this, remotePath, fileName]() {
        std::vector<uint8_t> bytes;
        std::string err;
        bool ok = m_netCtrl->pullBytesSync(remotePath.toStdString(), bytes, err);

        QString savedPath;
        if (ok) {
            QString dlDir = QStandardPaths::writableLocation(QStandardPaths::DownloadLocation);
            if (dlDir.isEmpty()) dlDir = QDir::homePath();
            QString outDir = QDir(dlDir).filePath(QStringLiteral("SyncFrame"));
            QDir().mkpath(outDir);
            savedPath = QDir(outDir).filePath(fileName);
            QFile f(savedPath);
            if (f.open(QIODevice::WriteOnly | QIODevice::Truncate)) {
                f.write(reinterpret_cast<const char*>(bytes.data()), static_cast<qint64>(bytes.size()));
            } else {
                ok = false;
                err = "Cannot write file to Windows Downloads";
            }
        }

        QMetaObject::invokeMethod(this, [this, ok, savedPath, fileName, err]() {
            m_transferring = false;
            m_transferProgress = ok ? 1.0 : 0.0;
            m_transferStatus = ok ? QStringLiteral("Saved to %1").arg(savedPath) : QStringLiteral("Download failed: %1").arg(QString::fromStdString(err));
            emit transferChanged();
            emit toastRequested(ok ? QStringLiteral("Downloaded %1 -> Downloads/SyncFrame").arg(fileName) : m_transferStatus);
        }, Qt::QueuedConnection);
    }).detach();
}

void SyncHubController::uploadFileToCurrentDir() {
    QString localPath = syncframe::core::Win32GlassHelper::openAnyFileDialog(m_window);
    if (!localPath.isEmpty()) uploadLocalFilePath(localPath);
}

void SyncHubController::uploadLocalFilePath(const QString& localPath) {
    if (!m_netCtrl || !m_netCtrl->isConnected()) { emit toastRequested(QStringLiteral("Connect phone first")); return; }
    QFileInfo fi(localPath);
    if (!fi.exists() || !fi.isFile()) return;

    QString remoteDest = m_currentPath + (m_currentPath.endsWith('/') ? QString() : QStringLiteral("/")) + fi.fileName();
    m_transferring = true;
    m_transferProgress = 0.0;
    m_transferStatus = QStringLiteral("Streaming %1 (64KB chunks)...").arg(fi.fileName());
    emit transferChanged();

    std::thread([this, localPath, remoteDest, name = fi.fileName()]() {
        std::string err;
        bool ok = m_netCtrl->pushFileStreamSync(
            localPath.toUtf8().toStdString(),
            remoteDest.toUtf8().toStdString(),
            [this](int64_t sent, int64_t total) {
                double pct = std::clamp(static_cast<double>(sent) / static_cast<double>(std::max<int64_t>(1, total)), 0.0, 1.0);
                QMetaObject::invokeMethod(this, [this, pct]() {
                    m_transferProgress = pct;
                    emit transferChanged();
                }, Qt::QueuedConnection);
            },
            err);
        if (ok) triggerAndroidMediaScan(remoteDest.toUtf8().toStdString());

        QMetaObject::invokeMethod(this, [this, ok, name, err]() {
            m_transferring = false;
            m_transferProgress = ok ? 1.0 : 0.0;
            m_transferStatus = ok ? QStringLiteral("Uploaded %1 (Gallery updated)").arg(name) : QStringLiteral("Upload failed: %1").arg(QString::fromStdString(err));
            emit transferChanged();
            emit toastRequested(m_transferStatus);
            if (ok) listPhoneDirectory(m_currentPath);
        }, Qt::QueuedConnection);
    }).detach();
}

void SyncHubController::addFileToSuperHub() {
    QString localPath = syncframe::core::Win32GlassHelper::openAnyFileDialog(m_window);
    if (localPath.isEmpty()) return;
    QFileInfo fi(localPath);
    QVariantMap m;
    m.insert(QStringLiteral("kind"), QStringLiteral("file"));
    m.insert(QStringLiteral("title"), fi.fileName());
    m.insert(QStringLiteral("payload"), localPath);
    m.insert(QStringLiteral("sizeText"), fi.size() >= 1048576
        ? QStringLiteral("%1 MB").arg(fi.size() / 1048576.0, 0, 'f', 1)
        : QStringLiteral("%1 KB").arg(std::max<qint64>(1, fi.size() / 1024)));
    m_superHubItems.append(m);
    emit superHubChanged();
}

void SyncHubController::addDroppedUrls(const QVariantList& urls, bool directUploadToCurrentDir) {
    int added = 0;
    for (const QVariant& v : urls) {
        QUrl u = v.toUrl();
        QString localPath = u.isLocalFile() ? u.toLocalFile() : v.toString();
        QFileInfo fi(localPath);
        if (!fi.exists() || !fi.isFile()) continue;

        if (directUploadToCurrentDir && m_netCtrl && m_netCtrl->isConnected()) {
            uploadLocalFilePath(localPath);
            ++added;
        } else {
            QVariantMap m;
            m.insert(QStringLiteral("kind"), QStringLiteral("file"));
            m.insert(QStringLiteral("title"), fi.fileName());
            m.insert(QStringLiteral("payload"), localPath);
            m.insert(QStringLiteral("sizeText"), fi.size() >= 1048576
                ? QStringLiteral("%1 MB").arg(fi.size() / 1048576.0, 0, 'f', 1)
                : QStringLiteral("%1 KB").arg(std::max<qint64>(1, fi.size() / 1024)));
            m_superHubItems.append(m);
            ++added;
        }
    }
    if (added > 0 && !directUploadToCurrentDir) {
        emit superHubChanged();
        emit toastRequested(QStringLiteral("Added %1 dropped file(s) to SuperHub").arg(added));
    }
}

void SyncHubController::addClipboardTextToSuperHub() {
    QString txt = QGuiApplication::clipboard() ? QGuiApplication::clipboard()->text().trimmed() : QString();
    if (txt.isEmpty()) { emit toastRequested(QStringLiteral("PC Clipboard is empty")); return; }
    QVariantMap m;
    m.insert(QStringLiteral("kind"), QStringLiteral("text"));
    m.insert(QStringLiteral("title"), txt.left(42));
    m.insert(QStringLiteral("payload"), txt);
    m.insert(QStringLiteral("sizeText"), QStringLiteral("%1 chars").arg(txt.size()));
    m_superHubItems.append(m);
    emit superHubChanged();
}

void SyncHubController::removeSuperHubItem(int index) {
    if (index < 0 || index >= m_superHubItems.size()) return;
    m_superHubItems.removeAt(index);
    emit superHubChanged();
}

void SyncHubController::clearSuperHub() {
    m_superHubItems.clear();
    emit superHubChanged();
}

void SyncHubController::sendSuperHubToPhone() {
    if (!m_netCtrl || !m_netCtrl->isConnected()) { emit toastRequested(QStringLiteral("Connect phone first")); return; }
    if (m_superHubItems.isEmpty()) { emit toastRequested(QStringLiteral("SuperHub tray is empty")); return; }

    QVariantList copy = m_superHubItems;
    m_transferring = true;
    m_transferProgress = 0.0;
    m_transferStatus = QStringLiteral("Streaming %1 SuperHub item(s)...").arg(copy.size());
    emit transferChanged();

    std::thread([this, copy]() {
        std::string shOut, shErr;
        m_netCtrl->runShellSync("mkdir -p /sdcard/Download/SyncFrame_SuperHub", shOut, shErr);

        int sentCount = 0;
        QVariantList remainingFailed;

        for (int i = 0; i < copy.size(); ++i) {
            auto m = copy[i].toMap();
            QString kind = m.value(QStringLiteral("kind")).toString();
            QString payload = m.value(QStringLiteral("payload")).toString();
            std::string err;
            bool itemOk = false;
            std::string destPath;

            if (kind == QStringLiteral("file")) {
                destPath = QStringLiteral("/sdcard/Download/SyncFrame_SuperHub/%1").arg(m.value(QStringLiteral("title")).toString()).toUtf8().toStdString();
                itemOk = m_netCtrl->pushFileStreamSync(
                    payload.toUtf8().toStdString(), destPath,
                    [this, i, n = copy.size()](int64_t s, int64_t t) {
                        double frac = (static_cast<double>(i) + std::clamp(static_cast<double>(s) / std::max<int64_t>(1, t), 0.0, 1.0)) / std::max(1, static_cast<int>(n));
                        QMetaObject::invokeMethod(this, [this, frac]() {
                            m_transferProgress = frac;
                            emit transferChanged();
                        }, Qt::QueuedConnection);
                    }, err);
            } else if (kind == QStringLiteral("text")) {
                QByteArray utf = payload.toUtf8();
                std::vector<uint8_t> bytes(reinterpret_cast<const uint8_t*>(utf.constData()), reinterpret_cast<const uint8_t*>(utf.constData()) + utf.size());
                destPath = QStringLiteral("/sdcard/Download/SyncFrame_SuperHub/note_%1.txt").arg(i + 1).toUtf8().toStdString();
                itemOk = m_netCtrl->pushBytesSync(bytes, destPath, err);
            }

            if (itemOk) {
                ++sentCount;
                triggerAndroidMediaScan(destPath);
            } else {
                remainingFailed.append(m);
            }
        }

        QMetaObject::invokeMethod(this, [this, sentCount, remainingFailed]() {
            m_transferring = false;
            m_transferProgress = remainingFailed.isEmpty() ? 1.0 : 0.0;
            // ONLY remove succeeded items; preserve any failed items safely!
            m_superHubItems = remainingFailed;
            emit superHubChanged();
            m_transferStatus = remainingFailed.isEmpty()
                ? QStringLiteral("Sent %1 item(s) -> /sdcard/Download/SyncFrame_SuperHub").arg(sentCount)
                : QStringLiteral("Sent %1, %2 failed (kept in tray)").arg(sentCount).arg(remainingFailed.size());
            emit transferChanged();
            emit toastRequested(m_transferStatus);
        }, Qt::QueuedConnection);
    }).detach();
}

void SyncHubController::inspectPcClipboard() {
    QString txt = QGuiApplication::clipboard() ? QGuiApplication::clipboard()->text() : QString();
    std::string stdTxt = txt.toStdString();
    auto sc = ContinuityEngines::checkSensitiveClipboard(stdTxt);
    m_clipboardSensitive = sc.isSensitive;
    m_clipboardReason = QString::fromStdString(sc.reason);
    m_clipboardPreview = sc.isSensitive ? QString::fromStdString(sc.maskedPreview)
                                        : (txt.size() > 90 ? (txt.left(90) + QStringLiteral("...")) : txt);
    emit clipboardChanged();

    auto otp = ContinuityEngines::detectOtp(stdTxt);
    if (otp.found) {
        m_detectedOtp = QString::fromStdString(otp.code);
        m_detectedOtpSource = QStringLiteral("PC Clipboard (%1)").arg(QString::fromStdString(otp.sourceHint));
        emit otpChanged();
    }
}

void SyncHubController::pushPcClipboardToPhone() {
    if (!m_netCtrl || !m_netCtrl->isConnected()) { emit toastRequested(QStringLiteral("Connect phone first")); return; }
    QString txt = QGuiApplication::clipboard() ? QGuiApplication::clipboard()->text().trimmed() : QString();
    if (txt.isEmpty()) { emit toastRequested(QStringLiteral("Clipboard is empty")); return; }
    if (m_netCtrl->daemonRunning()) m_netCtrl->testPersianInjection(txt);
    else emit toastRequested(QStringLiteral("Start daemon to push clipboard directly to phone"));
}

void SyncHubController::copyDetectedOtp() {
    if (m_detectedOtp.isEmpty()) return;
    if (QClipboard* cb = QGuiApplication::clipboard()) cb->setText(m_detectedOtp);
    emit toastRequested(QStringLiteral("Copied OTP %1!").arg(m_detectedOtp));
}

void SyncHubController::clearSensitiveClipboardNow() {
    if (QClipboard* cb = QGuiApplication::clipboard()) cb->clear();
    m_clipboardSensitive = false; m_clipboardReason.clear(); m_clipboardPreview.clear();
    emit clipboardChanged();
    emit toastRequested(QStringLiteral("Sensitive clipboard cleared securely"));
}

void SyncHubController::refreshNotifications() {
    if (!m_netCtrl || !m_netCtrl->isConnected()) { emit toastRequested(QStringLiteral("Connect phone first")); return; }
    std::thread([this]() {
        std::string out, err;
        m_netCtrl->runShellSync("dumpsys notification --noredact 2>/dev/null", out, err);
        auto parsed = ContinuityEngines::parseNotificationsDump(out, 16);

        QVariantList list;
        QString latestOtp, latestOtpSrc;
        for (const auto& n : parsed) {
            QVariantMap m;
            m.insert(QStringLiteral("pkg"), QString::fromStdString(n.packageName));
            m.insert(QStringLiteral("title"), QString::fromStdString(n.title));
            m.insert(QStringLiteral("text"), QString::fromStdString(n.text));
            m.insert(QStringLiteral("otp"), QString::fromStdString(n.detectedOtp));
            if (latestOtp.isEmpty() && !n.detectedOtp.empty()) {
                latestOtp = QString::fromStdString(n.detectedOtp);
                latestOtpSrc = QString::fromStdString(n.title.empty() ? n.packageName : n.title);
            }
            list.append(m);
        }

        QMetaObject::invokeMethod(this, [this, list, latestOtp, latestOtpSrc]() {
            m_notifications = list;
            emit notificationsChanged();
            if (!latestOtp.isEmpty()) {
                m_detectedOtp = latestOtp;
                m_detectedOtpSource = latestOtpSrc;
                emit otpChanged();
                emit toastRequested(QStringLiteral("OTP detected from %1: %2").arg(latestOtpSrc, latestOtp));
            }
        }, Qt::QueuedConnection);
    }).detach();
}

void SyncHubController::setPhoneBrightness(int val) {
    int c = std::clamp(val, 10, 255);
    if (m_brightness == c) return;
    m_brightness = c;
    emit quickControlsChanged();
    if (m_netCtrl && m_netCtrl->daemonRunning()) m_netCtrl->sendDaemonCommandDirect(QStringLiteral("QUICK_BRIGHTNESS %1").arg(c));
}

void SyncHubController::togglePhoneWifi() {
    m_wifiOn = !m_wifiOn;
    emit quickControlsChanged();
    if (m_netCtrl && m_netCtrl->daemonRunning()) m_netCtrl->sendDaemonCommandDirect(m_wifiOn ? QStringLiteral("QUICK_WIFI 1") : QStringLiteral("QUICK_WIFI 0"));
}

void SyncHubController::togglePhoneDnd() {
    m_dndOn = !m_dndOn;
    emit quickControlsChanged();
    if (m_netCtrl && m_netCtrl->daemonRunning()) m_netCtrl->sendDaemonCommandDirect(m_dndOn ? QStringLiteral("QUICK_DND 1") : QStringLiteral("QUICK_DND 0"));
}

void SyncHubController::sendPhoneVolumeKey(int keyCode) {
    if (m_netCtrl && m_netCtrl->daemonRunning()) m_netCtrl->sendDaemonCommandDirect(QStringLiteral("INJECT_KEY %1").arg(keyCode));
}

} // namespace syncframe::sync
