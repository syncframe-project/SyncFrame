#include <QDrag>
#include <QMimeData>
#include "SyncHubController.hpp"
#include "../core/Win32GlassHelper.hpp"
#include "../transport/CompanionClient.hpp"

#include <QClipboard>
#include <QDir>
#include <QFile>
#include <QFileInfo>
#include <QGuiApplication>
#include <QImage>
#include <QJsonArray>
#include <QJsonObject>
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

void SyncHubController::refreshSyncHubAll() {
    inspectPcClipboard();
    if (m_netCtrl) m_netCtrl->probeCompanionApp();
    refreshNotifications();

    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    if (ip.isEmpty()) return;
    std::thread([this, ip]() {
        QJsonObject obj; QString err;
        if (syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("HELLO"), obj, err, 1800)) {
            QString t = obj.value(QStringLiteral("mediaTitle")).toString();
            QString a = obj.value(QStringLiteral("mediaArtist")).toString();
            bool pl = obj.value(QStringLiteral("mediaPlaying")).toBool(false);
            QMetaObject::invokeMethod(this, [this, t, a, pl]() {
                m_mediaTitle = t.isEmpty() ? QStringLiteral("No active media") : t;
                m_mediaArtist = a;
                m_mediaPlaying = pl;
                emit mediaChanged();
            }, Qt::QueuedConnection);
        }
    }).detach();
}

void SyncHubController::listPhoneDirectory(const QString& path) {
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    bool hasAdb = m_netCtrl && m_netCtrl->isConnected();
    if (ip.isEmpty() && !hasAdb) {
        emit toastRequested(QStringLiteral("Connect phone or open SyncFrame Link 2.0 first"));
        return;
    }

    QString target = path.trimmed().isEmpty() ? QStringLiteral("/sdcard") : path.trimmed();
    m_transferStatus = QStringLiteral("Loading %1...").arg(target);
    emit transferChanged();

    std::thread([this, ip, hasAdb, target]() {
        QVariantList list;
        bool ok = false;
        QString errMsg;

        // FAST PATH (Milliseconds, ZERO ADB lock!): Direct TCP to SyncFrame Link 2.0 Companion App!
        if (!ip.isEmpty()) {
            QJsonObject obj; QString cErr;
            if (syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("LIST_DIR ") + target, obj, cErr, 2200)) {
                ok = true;
                QJsonArray arr = obj.value(QStringLiteral("entries")).toArray();
                for (const QJsonValue& val : arr) {
                    QJsonObject e = val.toObject();
                    bool isDir = e.value(QStringLiteral("isDir")).toBool(false);
                    int64_t sz = static_cast<int64_t>(e.value(QStringLiteral("size")).toDouble(0));
                    QVariantMap m;
                    m.insert(QStringLiteral("name"), e.value(QStringLiteral("name")).toString());
                    m.insert(QStringLiteral("fullPath"), e.value(QStringLiteral("fullPath")).toString());
                    m.insert(QStringLiteral("isDir"), isDir);
                    m.insert(QStringLiteral("sizeBytes"), static_cast<qint64>(sz));
                    m.insert(QStringLiteral("sizeText"), isDir ? QStringLiteral("Folder")
                        : (sz >= 1048576 ? QStringLiteral("%1 MB").arg(sz / 1048576.0, 0, 'f', 1)
                                         : QStringLiteral("%1 KB").arg(std::max<int64_t>(1, sz / 1024))));
                    list.append(m);
                }
            } else {
                errMsg = cErr;
            }
        }

        // FALLBACK PATH: Native ADB shell ls (when Companion App isn't open)
        if (!ok && hasAdb) {
            std::string out, err;
            ok = m_netCtrl->runShellSync("ls -la \"" + target.toStdString() + "\" 2>/dev/null", out, err);
            auto parsed = ContinuityEngines::parseLsOutput(target.toStdString(), out);
            for (const auto& e : parsed) {
                QVariantMap m;
                m.insert(QStringLiteral("name"), QString::fromStdString(e.name));
                m.insert(QStringLiteral("fullPath"), QString::fromStdString(e.fullPath));
                m.insert(QStringLiteral("isDir"), e.isDirectory);
                m.insert(QStringLiteral("sizeBytes"), static_cast<qint64>(e.sizeBytes));
                m.insert(QStringLiteral("sizeText"), e.isDirectory ? QStringLiteral("Folder")
                    : (e.sizeBytes >= 1048576 ? QStringLiteral("%1 MB").arg(e.sizeBytes / 1048576.0, 0, 'f', 1)
                                              : QStringLiteral("%1 KB").arg(std::max<int64_t>(1, e.sizeBytes / 1024))));
                list.append(m);
            }
            if (!ok) errMsg = QString::fromStdString(err);
        }

        QMetaObject::invokeMethod(this, [this, target, list, ok, errMsg]() {
            m_currentPath = target;
            m_fileEntries = list;
            m_transferStatus = ok ? QStringLiteral("%1 items in %2").arg(list.size()).arg(target)
                                  : QStringLiteral("Browse failed: %1").arg(errMsg);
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
    listPhoneDirectory((idx > 0) ? m_currentPath.left(idx) : QStringLiteral("/sdcard"));
}

void SyncHubController::downloadPhoneFile(const QString& remotePath, const QString& fileName) {
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    bool hasAdb = m_netCtrl && m_netCtrl->isConnected();
    if (ip.isEmpty() && !hasAdb) { emit toastRequested(QStringLiteral("Connect phone first")); return; }

    m_transferring = true; m_transferProgress = 0.05;
    m_transferStatus = QStringLiteral("Downloading %1...").arg(fileName);
    emit transferChanged();

    std::thread([this, ip, hasAdb, remotePath, fileName]() {
        QString dlDir = QStandardPaths::writableLocation(QStandardPaths::DownloadLocation);
        if (dlDir.isEmpty()) dlDir = QDir::homePath();
        QString outDir = QDir(dlDir).filePath(QStringLiteral("SyncFrame"));
        QDir().mkpath(outDir);

        QString savedPath, errMsg;
        bool ok = false;

        if (!ip.isEmpty()) {
            ok = syncframe::transport::CompanionClient::pullBinaryToFile(
                ip, QStringLiteral("PULL_FILE ") + remotePath, outDir, savedPath,
                [this](int64_t r, int64_t t) {
                    double pct = std::clamp(static_cast<double>(r) / std::max<int64_t>(1, t), 0.0, 1.0);
                    QMetaObject::invokeMethod(this, [this, pct]() { m_transferProgress = pct; emit transferChanged(); }, Qt::QueuedConnection);
                }, errMsg);
        }

        if (!ok && hasAdb) {
            std::vector<uint8_t> bytes; std::string err;
            if (m_netCtrl->pullBytesSync(remotePath.toStdString(), bytes, err)) {
                savedPath = QDir(outDir).filePath(fileName);
                QFile f(savedPath);
                if (f.open(QIODevice::WriteOnly | QIODevice::Truncate)) {
                    f.write(reinterpret_cast<const char*>(bytes.data()), static_cast<qint64>(bytes.size()));
                    ok = true;
                }
            } else errMsg = QString::fromStdString(err);
        }

        QMetaObject::invokeMethod(this, [this, ok, savedPath, fileName, errMsg]() {
            m_transferring = false; m_transferProgress = ok ? 1.0 : 0.0;
            m_transferStatus = ok ? QStringLiteral("Saved to %1").arg(savedPath) : QStringLiteral("Download failed: %1").arg(errMsg);
            emit transferChanged();
            emit toastRequested(ok ? QStringLiteral("Downloaded %1 -> Downloads/SyncFrame").arg(fileName) : m_transferStatus);
        }, Qt::QueuedConnection);
    }).detach();
}

void SyncHubController::startDragOutPhoneFile(const QString& remotePath, const QString& fileName) {
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    bool hasAdb = m_netCtrl && m_netCtrl->isConnected();
    if (ip.isEmpty() && !hasAdb) { emit toastRequested(QStringLiteral("Connect phone first")); return; }

    QString tmpDir = QDir(QStandardPaths::writableLocation(QStandardPaths::TempLocation)).filePath(QStringLiteral("SyncFrame_DragOut"));
    QDir().mkpath(tmpDir);
    QString localFile = QDir(tmpDir).filePath(fileName);

    // Pull file cleanly to local temp cache, then initiate real native OS QDrag with file URL!
    QString savedPath, errMsg;
    bool ok = false;
    if (!ip.isEmpty()) {
        ok = syncframe::transport::CompanionClient::pullBinaryToFile(
            ip, QStringLiteral("PULL_FILE ") + remotePath, tmpDir, savedPath, nullptr, errMsg);
    }
    if (!ok && hasAdb) {
        std::vector<uint8_t> bytes; std::string err;
        if (m_netCtrl->pullBytesSync(remotePath.toStdString(), bytes, err)) {
            savedPath = localFile;
            QFile f(savedPath);
            if (f.open(QIODevice::WriteOnly | QIODevice::Truncate)) {
                f.write(reinterpret_cast<const char*>(bytes.data()), static_cast<qint64>(bytes.size()));
                ok = true;
            }
        } else errMsg = QString::fromStdString(err);
    }

    if (!ok || savedPath.isEmpty()) {
        emit toastRequested(QStringLiteral("Drag-out pull failed: %1").arg(errMsg));
        return;
    }

    auto* drag = new QDrag(this);
    auto* mime = new QMimeData();
    mime->setUrls({QUrl::fromLocalFile(savedPath)});
    drag->setMimeData(mime);
    drag->exec(Qt::CopyAction);
}

void SyncHubController::uploadFileToCurrentDir() {
    QString localPath = syncframe::core::Win32GlassHelper::openAnyFileDialog(m_window);
    if (!localPath.isEmpty()) uploadLocalFilePath(localPath);
}

void SyncHubController::uploadLocalFilePath(const QString& localPath) {
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    bool hasAdb = m_netCtrl && m_netCtrl->isConnected();
    if (ip.isEmpty() && !hasAdb) { emit toastRequested(QStringLiteral("Connect phone first")); return; }

    QFileInfo fi(localPath);
    if (!fi.exists() || !fi.isFile()) return;

    QString remoteDest = m_currentPath + (m_currentPath.endsWith('/') ? QString() : QStringLiteral("/")) + fi.fileName();
    m_transferring = true; m_transferProgress = 0.0;
    m_transferStatus = QStringLiteral("Uploading %1...").arg(fi.fileName());
    emit transferChanged();

    std::thread([this, ip, hasAdb, localPath, remoteDest, name = fi.fileName()]() {
        bool ok = false;
        QString errMsg;
        auto prog = [this](int64_t s, int64_t t) {
            double pct = std::clamp(static_cast<double>(s) / std::max<int64_t>(1, t), 0.0, 1.0);
            QMetaObject::invokeMethod(this, [this, pct]() { m_transferProgress = pct; emit transferChanged(); }, Qt::QueuedConnection);
        };

        if (!ip.isEmpty()) {
            ok = syncframe::transport::CompanionClient::pushFileStream(ip, localPath, remoteDest, prog, errMsg);
        }
        if (!ok && hasAdb) {
            std::string err;
            ok = m_netCtrl->pushFileStreamSync(localPath.toUtf8().toStdString(), remoteDest.toUtf8().toStdString(), prog, err);
            if (ok) triggerAndroidMediaScan(remoteDest.toUtf8().toStdString());
            else errMsg = QString::fromStdString(err);
        }

        QMetaObject::invokeMethod(this, [this, ok, name, errMsg]() {
            m_transferring = false; m_transferProgress = ok ? 1.0 : 0.0;
            m_transferStatus = ok ? QStringLiteral("Uploaded %1 (Gallery updated)").arg(name) : QStringLiteral("Upload failed: %1").arg(errMsg);
            emit transferChanged();
            emit toastRequested(m_transferStatus);
            if (ok) listPhoneDirectory(m_currentPath);
        }, Qt::QueuedConnection);
    }).detach();
}

void SyncHubController::addFileToSuperHub() {
    QString localPath = syncframe::core::Win32GlassHelper::openAnyFileDialog(m_window);
    if (!localPath.isEmpty()) addDroppedUrls(QStringList{QUrl::fromLocalFile(localPath).toString()}, false);
}

void SyncHubController::addDroppedUrls(const QStringList& urlStrings, bool directUploadToCurrentDir) {
    int added = 0;
    for (const QString& raw : urlStrings) {
        QUrl u(raw);
        QString localPath = u.isLocalFile() ? u.toLocalFile() : raw;
        QFileInfo fi(localPath);
        if (!fi.exists() || !fi.isFile()) continue;

        if (directUploadToCurrentDir) {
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

void SyncHubController::clearSuperHub() { m_superHubItems.clear(); emit superHubChanged(); }

void SyncHubController::sendSuperHubToPhone() {
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    bool hasAdb = m_netCtrl && m_netCtrl->isConnected();
    if (ip.isEmpty() && !hasAdb) { emit toastRequested(QStringLiteral("Connect phone first")); return; }
    if (m_superHubItems.isEmpty()) { emit toastRequested(QStringLiteral("SuperHub tray is empty")); return; }

    QVariantList copy = m_superHubItems;
    m_transferring = true; m_transferProgress = 0.0;
    m_transferStatus = QStringLiteral("Streaming %1 item(s)...").arg(copy.size());
    emit transferChanged();

    std::thread([this, ip, hasAdb, copy]() {
        int sentCount = 0;
        QVariantList remainingFailed;
        for (int i = 0; i < copy.size(); ++i) {
            auto m = copy[i].toMap();
            QString kind = m.value(QStringLiteral("kind")).toString();
            QString payload = m.value(QStringLiteral("payload")).toString();
            bool itemOk = false;
            QString destPath;

            if (kind == QStringLiteral("file")) {
                destPath = QStringLiteral("/sdcard/Download/SyncFrame_SuperHub/%1").arg(m.value(QStringLiteral("title")).toString());
                QString cErr;
                auto prog = [this, i, n = copy.size()](int64_t s, int64_t t) {
                    double frac = (static_cast<double>(i) + std::clamp(static_cast<double>(s) / std::max<int64_t>(1, t), 0.0, 1.0)) / std::max(1, static_cast<int>(n));
                    QMetaObject::invokeMethod(this, [this, frac]() { m_transferProgress = frac; emit transferChanged(); }, Qt::QueuedConnection);
                };
                if (!ip.isEmpty()) itemOk = syncframe::transport::CompanionClient::pushFileStream(ip, payload, destPath, prog, cErr);
                if (!itemOk && hasAdb) {
                    std::string err;
                    itemOk = m_netCtrl->pushFileStreamSync(payload.toUtf8().toStdString(), destPath.toUtf8().toStdString(), prog, err);
                    if (itemOk) triggerAndroidMediaScan(destPath.toUtf8().toStdString());
                }
            } else if (kind == QStringLiteral("text") && hasAdb) {
                QByteArray utf = payload.toUtf8();
                std::vector<uint8_t> bytes(reinterpret_cast<const uint8_t*>(utf.constData()), reinterpret_cast<const uint8_t*>(utf.constData()) + utf.size());
                std::string err;
                itemOk = m_netCtrl->pushBytesSync(bytes, QStringLiteral("/sdcard/Download/SyncFrame_SuperHub/note_%1.txt").arg(i + 1).toStdString(), err);
            }
            if (itemOk) ++sentCount; else remainingFailed.append(m);
        }

        QMetaObject::invokeMethod(this, [this, sentCount, remainingFailed]() {
            m_transferring = false; m_transferProgress = remainingFailed.isEmpty() ? 1.0 : 0.0;
            m_superHubItems = remainingFailed; emit superHubChanged();
            m_transferStatus = remainingFailed.isEmpty()
                ? QStringLiteral("Sent %1 item(s) to SyncFrame_SuperHub").arg(sentCount)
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
        m_detectedOtpSource = QStringLiteral("Clipboard");
        emit otpChanged();
    }
}

void SyncHubController::pushPcClipboardToPhone() {
    QString txt = QGuiApplication::clipboard() ? QGuiApplication::clipboard()->text().trimmed() : QString();
    if (txt.isEmpty()) { emit toastRequested(QStringLiteral("PC Clipboard is empty")); return; }
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    if (!ip.isEmpty()) {
        std::thread([this, ip, txt]() {
            QJsonObject obj; QString err;
            bool ok = syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("CLIP_SET ") + txt, obj, err, 2000);
            QMetaObject::invokeMethod(this, [this, ok, txt]() {
                if (ok) emit toastRequested(QStringLiteral("Clipboard pushed to phone!"));
                else if (m_netCtrl && m_netCtrl->daemonRunning()) m_netCtrl->testPersianInjection(txt);
                else emit toastRequested(QStringLiteral("Open SyncFrame Link 2.0 or start Daemon"));
            }, Qt::QueuedConnection);
        }).detach();
    } else if (m_netCtrl && m_netCtrl->daemonRunning()) {
        m_netCtrl->testPersianInjection(txt);
    } else {
        emit toastRequested(QStringLiteral("Connect phone first"));
    }
}

void SyncHubController::pullPhoneClipboard() {
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    if (ip.isEmpty()) { emit toastRequested(QStringLiteral("Connect phone & open SyncFrame Link 2.0")); return; }
    std::thread([this, ip]() {
        QJsonObject obj; QString err;
        bool ok = syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("CLIP_GET"), obj, err, 2000);
        QString pulled = ok ? obj.value(QStringLiteral("text")).toString() : QString();
        QMetaObject::invokeMethod(this, [this, ok, pulled, err]() {
            if (ok && !pulled.isEmpty()) {
                if (QClipboard* cb = QGuiApplication::clipboard()) cb->setText(pulled);
                inspectPcClipboard();
                emit toastRequested(QStringLiteral("Pulled phone clipboard to PC!"));
            } else {
                emit toastRequested(ok ? QStringLiteral("Phone clipboard is empty") : QStringLiteral("Open SyncFrame Link 2.0 on phone (%1)").arg(err));
            }
        }, Qt::QueuedConnection);
    }).detach();
}

void SyncHubController::pullLatestScreenshot() {
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    bool hasAdb = m_netCtrl && m_netCtrl->isConnected();
    if (ip.isEmpty() && !hasAdb) { emit toastRequested(QStringLiteral("Connect phone first")); return; }

    std::thread([this, ip, hasAdb]() {
        QString picDir = QStandardPaths::writableLocation(QStandardPaths::PicturesLocation);
        if (picDir.isEmpty()) picDir = QDir::homePath();
        QString outDir = QDir(picDir).filePath(QStringLiteral("SyncFrame_Screenshots"));
        QDir().mkpath(outDir);

        QString savedPath, errMsg;
        bool ok = false;
        if (!ip.isEmpty()) {
            ok = syncframe::transport::CompanionClient::pullBinaryToFile(ip, QStringLiteral("LATEST_SCREENSHOT"), outDir, savedPath, nullptr, errMsg);
        }
        if (!ok && hasAdb) {
            // Fallback: capture live screencap over native ADB
            std::string shOut, shErr;
            if (m_netCtrl->runShellSync("screencap -p /data/local/tmp/sf_shot.png", shOut, shErr)) {
                std::vector<uint8_t> bytes;
                if (m_netCtrl->pullBytesSync("/data/local/tmp/sf_shot.png", bytes, shErr)) {
                    savedPath = QDir(outDir).filePath(QStringLiteral("phone_screenshot.png"));
                    QFile f(savedPath);
                    if (f.open(QIODevice::WriteOnly | QIODevice::Truncate)) {
                        f.write(reinterpret_cast<const char*>(bytes.data()), static_cast<qint64>(bytes.size()));
                        ok = true;
                    }
                }
            }
        }
        QMetaObject::invokeMethod(this, [this, ok, savedPath, errMsg]() {
            if (ok) {
                QImage img(savedPath);
                if (!img.isNull() && QGuiApplication::clipboard()) QGuiApplication::clipboard()->setImage(img);
                emit toastRequested(QStringLiteral("Screenshot saved & copied to clipboard!"));
            } else {
                emit toastRequested(QStringLiteral("Screenshot failed: %1").arg(errMsg));
            }
        }, Qt::QueuedConnection);
    }).detach();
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
    emit toastRequested(QStringLiteral("Clipboard cleared securely"));
}

void SyncHubController::refreshNotifications() {
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    bool hasAdb = m_netCtrl && m_netCtrl->isConnected();
    if (ip.isEmpty() && !hasAdb) return;

    std::thread([this, ip, hasAdb]() {
        QVariantList list;
        QString latestOtp, latestOtpSrc;
        bool ok = false;

        // FAST PATH: Live Notifications from SyncFrame Link 2.0 (instant, zero dumpsys!)
        if (!ip.isEmpty()) {
            QJsonObject obj; QString err;
            if (syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("NOTIFS"), obj, err, 2000)) {
                ok = true;
                for (const QJsonValue& v : obj.value(QStringLiteral("items")).toArray()) {
                    QJsonObject o = v.toObject();
                    QString title = o.value(QStringLiteral("title")).toString();
                    QString text = o.value(QStringLiteral("text")).toString();
                    QString pkg = o.value(QStringLiteral("pkg")).toString();
                    auto otp = ContinuityEngines::detectOtp((title + " " + text).toStdString());
                    QString otpStr = otp.found ? QString::fromStdString(otp.code) : QString();
                    QVariantMap m;
                    m.insert(QStringLiteral("pkg"), pkg);
                    m.insert(QStringLiteral("title"), title);
                    m.insert(QStringLiteral("text"), text);
                    m.insert(QStringLiteral("otp"), otpStr);
                    if (latestOtp.isEmpty() && !otpStr.isEmpty()) { latestOtp = otpStr; latestOtpSrc = title.isEmpty() ? pkg : title; }
                    list.append(m);
                }
            }
        }

        if (!ok && hasAdb) {
            std::string out, err;
            m_netCtrl->runShellSync("dumpsys notification --noredact 2>/dev/null", out, err);
            for (const auto& n : ContinuityEngines::parseNotificationsDump(out, 16)) {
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
        }

        QMetaObject::invokeMethod(this, [this, list, latestOtp, latestOtpSrc]() {
            m_notifications = list;
            emit notificationsChanged();
            if (!latestOtp.isEmpty()) {
                m_detectedOtp = latestOtp; m_detectedOtpSource = latestOtpSrc;
                emit otpChanged();
            }
        }, Qt::QueuedConnection);
    }).detach();
}

void SyncHubController::sendMediaAction(const QString& action) {
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    if (!ip.isEmpty()) {
        std::thread([this, ip, action]() {
            QJsonObject obj; QString err;
            if (syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("MEDIA ") + action, obj, err, 1800)) {
                QString t = obj.value(QStringLiteral("title")).toString();
                QString a = obj.value(QStringLiteral("artist")).toString();
                bool pl = obj.value(QStringLiteral("playing")).toBool(false);
                QMetaObject::invokeMethod(this, [this, t, a, pl]() {
                    if (!t.isEmpty()) m_mediaTitle = t;
                    m_mediaArtist = a; m_mediaPlaying = pl;
                    emit mediaChanged();
                }, Qt::QueuedConnection);
                return;
            }
            // Fallback via daemon keycode
            int kc = (action == QStringLiteral("NEXT")) ? 87 : ((action == QStringLiteral("PREV")) ? 88 : 85);
            if (m_netCtrl && m_netCtrl->daemonRunning()) m_netCtrl->sendDaemonCommandDirect(QStringLiteral("INJECT_KEY %1").arg(kc));
        }).detach();
    } else if (m_netCtrl && m_netCtrl->daemonRunning()) {
        int kc = (action == QStringLiteral("NEXT")) ? 87 : ((action == QStringLiteral("PREV")) ? 88 : 85);
        m_netCtrl->sendDaemonCommandDirect(QStringLiteral("INJECT_KEY %1").arg(kc));
    }
}

void SyncHubController::setPhoneBrightness(int val) {
    int c = std::clamp(val, 10, 255);
    if (m_brightness == c) return;
    m_brightness = c; emit quickControlsChanged();
    if (m_netCtrl && m_netCtrl->daemonRunning()) m_netCtrl->sendDaemonCommandDirect(QStringLiteral("QUICK_BRIGHTNESS %1").arg(c));
}

void SyncHubController::togglePhoneWifi() {
    m_wifiOn = !m_wifiOn; emit quickControlsChanged();
    if (m_netCtrl && m_netCtrl->daemonRunning()) m_netCtrl->sendDaemonCommandDirect(m_wifiOn ? QStringLiteral("QUICK_WIFI 1") : QStringLiteral("QUICK_WIFI 0"));
}

void SyncHubController::togglePhoneDnd() {
    m_dndOn = !m_dndOn; emit quickControlsChanged();
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    if (!ip.isEmpty()) {
        bool target = m_dndOn;
        std::thread([this, ip, target]() {
            QJsonObject obj; QString err;
            if (!syncframe::transport::CompanionClient::requestJson(ip, target ? QStringLiteral("DND 1") : QStringLiteral("DND 0"), obj, err, 1500)) {
                if (m_netCtrl && m_netCtrl->daemonRunning()) m_netCtrl->sendDaemonCommandDirect(target ? QStringLiteral("QUICK_DND 1") : QStringLiteral("QUICK_DND 0"));
            }
        }).detach();
    } else if (m_netCtrl && m_netCtrl->daemonRunning()) {
        m_netCtrl->sendDaemonCommandDirect(m_dndOn ? QStringLiteral("QUICK_DND 1") : QStringLiteral("QUICK_DND 0"));
    }
}

void SyncHubController::toggleCallAudioRoute() {
    m_callRoute = (m_callRoute == QStringLiteral("Phone")) ? QStringLiteral("PC") : QStringLiteral("Phone");
    emit quickControlsChanged();
    emit toastRequested(m_callRoute == QStringLiteral("PC")
        ? QStringLiteral("Call Audio Route: PC Headset / Mic")
        : QStringLiteral("Call Audio Route: Phone Speaker"));
}

void SyncHubController::sendPhoneVolumeKey(int keyCode) {
    if (m_netCtrl && m_netCtrl->daemonRunning()) m_netCtrl->sendDaemonCommandDirect(QStringLiteral("INJECT_KEY %1").arg(keyCode));
}

} // namespace syncframe::sync
