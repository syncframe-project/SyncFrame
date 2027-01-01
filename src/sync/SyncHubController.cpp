#include "SyncHubController.hpp"
#include "../core/Win32GlassHelper.hpp"
#include "Win32VirtualDrag.hpp"
#include "../transport/CompanionClient.hpp"

#include <QClipboard>
#include <QDir>
#include <QDrag>
#include <QEventLoop>
#include <QFile>
#include <QFileInfo>
#include <QGuiApplication>
#include <QImage>
#include <QJsonArray>
#include <QJsonDocument>
#include <QJsonObject>
#include <QMimeData>
#include <QStandardPaths>
#include <QUrl>
#include <QVariantMap>
#include <algorithm>
#include <chrono>
#include <thread>

namespace syncframe::sync {

namespace {
QString formatSpeed(double bytesPerSec) {
    if (bytesPerSec >= 1048576.0) return QStringLiteral("%1 MB/s").arg(bytesPerSec / 1048576.0, 0, 'f', 1);
    if (bytesPerSec >= 1024.0)    return QStringLiteral("%1 KB/s").arg(bytesPerSec / 1024.0, 0, 'f', 0);
    return QStringLiteral("%1 B/s").arg(static_cast<int>(bytesPerSec));
}
} // namespace

SyncHubController::SyncHubController(syncframe::transport::ConnectivityController* netCtrl,
                                     syncframe::core::AppState* appState,
                                     QObject* parent)
    : QObject(parent), m_netCtrl(netCtrl), m_appState(appState) {
    if (QClipboard* cb = QGuiApplication::clipboard()) {
        m_lastSyncedClipText = cb->text();
        connect(cb, &QClipboard::dataChanged, this, [this]() {
            inspectPcClipboard();
            if (m_ignoreNextPcClipEvent) { m_ignoreNextPcClipEvent = false; return; }
            if (!m_appState || !m_appState->autoSyncClipboard()) return;
            if (!m_netCtrl || !m_netCtrl->isConnected()) return;
            QString txt = QGuiApplication::clipboard() ? QGuiApplication::clipboard()->text() : QString();
            if (txt.isEmpty() || txt == m_lastSyncedClipText || m_clipboardSensitive) return;
            m_lastSyncedClipText = txt;
            QString ip = m_netCtrl->activePhoneIp();
            bool hasDaemon = m_netCtrl->daemonRunning();
            QString b64 = QString::fromLatin1(txt.toUtf8().toBase64());
            // Companion App TCP FIRST (port 53560 — zero ADB mutex lock even during live Mirror/DeX!)
            std::thread([this, ip, hasDaemon, b64]() {
                bool ok = false;
                if (!ip.isEmpty()) {
                    QJsonObject obj; QString cErr;
                    ok = syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("CLIP_SET_B64 ") + b64, obj, cErr, 1500);
                }
                if (!ok && hasDaemon) {
                    std::string rep, err;
                    m_netCtrl->sendDaemonRequestSync("CLIP_SET_B64 " + b64.toStdString(), rep, err);
                }
            }).detach();
        });
    }
    inspectPcClipboard();

    m_otpClearTimer.setSingleShot(true);
    m_otpClearTimer.setInterval(60000);
    connect(&m_otpClearTimer, &QTimer::timeout, this, [this]() {
        if (!m_appState || !m_appState->otpAutoClear60s()) return;
        if (auto* cb = QGuiApplication::clipboard()) {
            if (!m_detectedOtp.isEmpty() && cb->text() == m_detectedOtp) {
                cb->clear();
                emit toastRequested(QStringLiteral("Sensitive OTP auto-cleared from clipboard (60s guard)"));
            }
        }
        m_detectedOtp.clear();
        emit otpChanged();
    });
    m_clipSyncTimer.setInterval(1800);
    connect(&m_clipSyncTimer, &QTimer::timeout, this, [this]() {
        if (!m_appState || !m_appState->autoSyncClipboard()) return;
        if (!m_netCtrl || !m_netCtrl->isConnected()) return;
        if (m_clipPollBusy.exchange(true)) return;
        QString ip = m_netCtrl->activePhoneIp();
        bool hasDaemon = m_netCtrl->daemonRunning();
        std::thread([this, ip, hasDaemon]() {
            QString pulled;
            // Companion App TCP FIRST (non-blocking across Mirror, DeX, Webcam, Sync, Launcher!)
            if (!ip.isEmpty()) {
                QJsonObject obj; QString cErr;
                if (syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("CLIP_GET_B64"), obj, cErr, 1200)) {
                    pulled = QString::fromUtf8(QByteArray::fromBase64(obj.value(QStringLiteral("b64")).toString().toLatin1()));
                }
            }
            if (pulled.isEmpty() && hasDaemon) {
                std::string rep, err;
                if (m_netCtrl->sendDaemonRequestSync("CLIP_GET_B64", rep, err)) {
                    QJsonObject obj = QJsonDocument::fromJson(QByteArray::fromStdString(rep)).object();
                    if (obj.value(QStringLiteral("ok")).toBool(false)) {
                        pulled = QString::fromUtf8(QByteArray::fromBase64(obj.value(QStringLiteral("b64")).toString().toLatin1()));
                    }
                }
            }
            m_clipPollBusy.store(false);
            if (!pulled.isEmpty()) {
                QMetaObject::invokeMethod(this, [this, pulled]() {
                    if (pulled == m_lastSyncedClipText) return;
                    m_lastSyncedClipText = pulled;
                    m_ignoreNextPcClipEvent = true;
                    if (QClipboard* cb = QGuiApplication::clipboard()) cb->setText(pulled);
                    inspectPcClipboard();
                }, Qt::QueuedConnection);
            }
        }).detach();
    });
    m_clipSyncTimer.start();
}

QString SyncHubController::downloadsOutDir() const {
    QString dlDir = QStandardPaths::writableLocation(QStandardPaths::DownloadLocation);
    if (dlDir.isEmpty()) dlDir = QDir::homePath();
    QString outDir = QDir(dlDir).filePath(QStringLiteral("SyncFrame"));
    QDir().mkpath(outDir);
    return outDir;
}

void SyncHubController::triggerAndroidMediaScan(const std::string& remotePath) {
    if (!m_netCtrl) return;
    std::string out, err;
    m_netCtrl->runShellSync("am broadcast -a android.intent.action.MEDIA_SCANNER_SCAN_FILE -d \"file://" + remotePath + "\" >/dev/null 2>&1", out, err);
}

void SyncHubController::updateTransferStats(int64_t bytesDone, int64_t totalBytes, double elapsedSec, const QString& label) {
    double pct = std::clamp(static_cast<double>(bytesDone) / static_cast<double>(std::max<int64_t>(1, totalBytes)), 0.0, 1.0);
    double bps = (elapsedSec > 0.02) ? (static_cast<double>(bytesDone) / elapsedSec) : 0.0;
    QString spd = QStringLiteral("%1%  •  %2").arg(static_cast<int>(pct * 100.0)).arg(formatSpeed(bps));
    QMetaObject::invokeMethod(this, [this, pct, spd, label]() {
        m_transferProgress = pct;
        m_transferSpeedText = spd;
        if (!label.isEmpty()) m_transferStatus = label;
        emit transferChanged();
    }, Qt::QueuedConnection);
}

void SyncHubController::setSearchQuery(const QString& q) {
    if (m_searchQuery == q) return;
    m_searchQuery = q;
    emit filesChanged();
}

QVariantList SyncHubController::filteredFileEntries() const {
    QString needle = m_searchQuery.trimmed();
    if (needle.isEmpty()) return m_fileEntries;
    QVariantList out;
    for (const QVariant& v : m_fileEntries) {
        if (v.toMap().value(QStringLiteral("name")).toString().contains(needle, Qt::CaseInsensitive)) {
            out.append(v);
        }
    }
    return out;
}

bool SyncHubController::isPathSelected(const QString& fullPath) const {
    return m_selectedPaths.contains(fullPath);
}

void SyncHubController::toggleSelectPath(const QString& fullPath) {
    if (m_selectedPaths.contains(fullPath)) m_selectedPaths.removeAll(fullPath);
    else m_selectedPaths.append(fullPath);
    emit selectionChanged();
}

void SyncHubController::selectOnlyPath(const QString& fullPath) {
    m_selectedPaths = QStringList{fullPath};
    emit selectionChanged();
}

void SyncHubController::selectAllVisible() {
    auto vis = filteredFileEntries();
    if (m_selectedPaths.size() == vis.size() && !vis.isEmpty()) {
        m_selectedPaths.clear();
    } else {
        m_selectedPaths.clear();
        for (const QVariant& v : vis) m_selectedPaths.append(v.toMap().value(QStringLiteral("fullPath")).toString());
    }
    emit selectionChanged();
}

void SyncHubController::clearSelection() {
    if (m_selectedPaths.isEmpty()) return;
    m_selectedPaths.clear();
    emit selectionChanged();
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

        if (!ip.isEmpty()) {
            QJsonObject obj; QString cErr;
            if (syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("LIST_DIR ") + target, obj, cErr, 2500)) {
                ok = true;
                for (const QJsonValue& val : obj.value(QStringLiteral("entries")).toArray()) {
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
            } else { errMsg = cErr; }
        }

        if (!ok && hasAdb) {
            std::string out, err;
            ok = m_netCtrl->runShellSync("ls -la \"" + target.toStdString() + "\" 2>/dev/null", out, err);
            for (const auto& e : ContinuityEngines::parseLsOutput(target.toStdString(), out)) {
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
            m_selectedPaths.clear();
            m_transferStatus = ok ? QStringLiteral("%1 items in %2").arg(list.size()).arg(target)
                                  : QStringLiteral("Browse failed: %1").arg(errMsg);
            emit filesChanged();
            emit selectionChanged();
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

bool SyncHubController::pullRemoteRecursive(const QString& ip, bool hasAdb,
                                            const QString& remotePath, const QString& name, bool isDir,
                                            const QString& localParentDir, QString& outLocalPath, QString& outErr) {
    if (!isDir) {
        auto t0 = std::chrono::steady_clock::now();
        bool ok = false;
        if (!ip.isEmpty()) {
            ok = syncframe::transport::CompanionClient::pullBinaryToFile(
                ip, QStringLiteral("PULL_FILE ") + remotePath, localParentDir, outLocalPath,
                [this, t0, name](int64_t done, int64_t total) {
                    double sec = std::chrono::duration<double>(std::chrono::steady_clock::now() - t0).count();
                    updateTransferStats(done, total, sec, QStringLiteral("Downloading %1").arg(name));
                }, outErr);
        }
        if (!ok && hasAdb) {
            std::vector<uint8_t> bytes; std::string err;
            if (m_netCtrl->pullBytesSync(remotePath.toStdString(), bytes, err)) {
                QDir().mkpath(localParentDir);
                outLocalPath = QDir(localParentDir).filePath(name);
                QFile f(outLocalPath);
                if (f.open(QIODevice::WriteOnly | QIODevice::Truncate)) {
                    f.write(reinterpret_cast<const char*>(bytes.data()), static_cast<qint64>(bytes.size()));
                    double sec = std::chrono::duration<double>(std::chrono::steady_clock::now() - t0).count();
                    updateTransferStats(static_cast<int64_t>(bytes.size()), static_cast<int64_t>(bytes.size()), sec, QStringLiteral("Downloaded %1").arg(name));
                    ok = true;
                }
            } else outErr = QString::fromStdString(err);
        }
        return ok;
    }

    QString localFolder = QDir(localParentDir).filePath(name);
    QDir().mkpath(localFolder);
    outLocalPath = localFolder;

    QVariantList children;
    if (!ip.isEmpty()) {
        QJsonObject obj; QString cErr;
        if (syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("LIST_DIR ") + remotePath, obj, cErr, 2500)) {
            for (const QJsonValue& val : obj.value(QStringLiteral("entries")).toArray()) {
                QJsonObject e = val.toObject();
                QVariantMap m;
                m.insert(QStringLiteral("name"), e.value(QStringLiteral("name")).toString());
                m.insert(QStringLiteral("fullPath"), e.value(QStringLiteral("fullPath")).toString());
                m.insert(QStringLiteral("isDir"), e.value(QStringLiteral("isDir")).toBool(false));
                children.append(m);
            }
        }
    }
    if (children.isEmpty() && hasAdb) {
        std::string out, err;
        if (m_netCtrl->runShellSync("ls -la \"" + remotePath.toStdString() + "\" 2>/dev/null", out, err)) {
            for (const auto& e : ContinuityEngines::parseLsOutput(remotePath.toStdString(), out)) {
                QVariantMap m;
                m.insert(QStringLiteral("name"), QString::fromStdString(e.name));
                m.insert(QStringLiteral("fullPath"), QString::fromStdString(e.fullPath));
                m.insert(QStringLiteral("isDir"), e.isDirectory);
                children.append(m);
            }
        }
    }

    for (const QVariant& cv : children) {
        auto cm = cv.toMap();
        QString dummyOut, cErr;
        pullRemoteRecursive(ip, hasAdb,
                            cm.value(QStringLiteral("fullPath")).toString(),
                            cm.value(QStringLiteral("name")).toString(),
                            cm.value(QStringLiteral("isDir")).toBool(),
                            localFolder, dummyOut, cErr);
    }
    return true;
}

void SyncHubController::downloadSelected() {
    if (m_selectedPaths.isEmpty()) { emit toastRequested(QStringLiteral("Select one or more files/folders first")); return; }
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    bool hasAdb = m_netCtrl && m_netCtrl->isConnected();
    if (ip.isEmpty() && !hasAdb) { emit toastRequested(QStringLiteral("Connect phone first")); return; }

    QVariantList targets;
    for (const QVariant& v : m_fileEntries) {
        auto m = v.toMap();
        if (m_selectedPaths.contains(m.value(QStringLiteral("fullPath")).toString())) targets.append(m);
    }
    if (targets.isEmpty()) return;

    QString outDir = downloadsOutDir();
    m_transferring = true; m_transferProgress = 0.0; m_transferSpeedText = QStringLiteral("0%");
    m_transferStatus = QStringLiteral("Downloading %1 item(s)...").arg(targets.size());
    emit transferChanged();

    std::thread([this, ip, hasAdb, targets, outDir]() {
        int okCount = 0;
        QString lastErr;
        for (const QVariant& v : targets) {
            auto m = v.toMap();
            QString localOut, err;
            if (pullRemoteRecursive(ip, hasAdb,
                                    m.value(QStringLiteral("fullPath")).toString(),
                                    m.value(QStringLiteral("name")).toString(),
                                    m.value(QStringLiteral("isDir")).toBool(),
                                    outDir, localOut, err)) {
                ++okCount;
            } else { lastErr = err; }
        }
        QMetaObject::invokeMethod(this, [this, okCount, total = targets.size(), outDir, lastErr]() {
            m_transferring = false;
            m_transferProgress = (okCount == total) ? 1.0 : 0.0;
            m_transferSpeedText.clear();
            m_transferStatus = (okCount > 0)
                ? QStringLiteral("Downloaded %1/%2 item(s) -> %3").arg(okCount).arg(total).arg(outDir)
                : QStringLiteral("Download failed: %1").arg(lastErr);
            emit transferChanged();
            emit toastRequested(m_transferStatus);
        }, Qt::QueuedConnection);
    }).detach();
}

void SyncHubController::deleteSelected() {
    if (m_selectedPaths.isEmpty()) { emit toastRequested(QStringLiteral("Select item(s) to delete")); return; }
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    bool hasAdb = m_netCtrl && m_netCtrl->isConnected();
    if (ip.isEmpty() && !hasAdb) { emit toastRequested(QStringLiteral("Connect phone first")); return; }

    QStringList paths = m_selectedPaths;
    std::thread([this, ip, hasAdb, paths]() {
        int deleted = 0;
        for (const QString& p : paths) {
            bool ok = false;
            if (!ip.isEmpty()) {
                QJsonObject obj; QString err;
                ok = syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("DELETE ") + p, obj, err, 2500);
            }
            if (!ok && hasAdb) {
                std::string out, err;
                ok = m_netCtrl->runShellSync("rm -rf \"" + p.toStdString() + "\"", out, err);
            }
            if (ok) ++deleted;
        }
        QMetaObject::invokeMethod(this, [this, deleted]() {
            emit toastRequested(QStringLiteral("Deleted %1 item(s) from phone").arg(deleted));
            listPhoneDirectory(m_currentPath);
        }, Qt::QueuedConnection);
    }).detach();
}

void SyncHubController::createNewFolder(const QString& folderName) {
    QString clean = folderName.trimmed();
    clean.replace('/', '_');
    if (clean.isEmpty()) { emit toastRequested(QStringLiteral("Enter a folder name")); return; }
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    bool hasAdb = m_netCtrl && m_netCtrl->isConnected();
    if (ip.isEmpty() && !hasAdb) { emit toastRequested(QStringLiteral("Connect phone first")); return; }

    QString dest = m_currentPath + (m_currentPath.endsWith('/') ? QString() : QStringLiteral("/")) + clean;
    std::thread([this, ip, hasAdb, dest, clean]() {
        bool ok = false;
        if (!ip.isEmpty()) {
            QJsonObject obj; QString err;
            ok = syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("MKDIR ") + dest, obj, err, 2000);
        }
        if (!ok && hasAdb) {
            std::string out, err;
            ok = m_netCtrl->runShellSync("mkdir -p \"" + dest.toStdString() + "\"", out, err);
        }
        QMetaObject::invokeMethod(this, [this, ok, clean]() {
            emit toastRequested(ok ? QStringLiteral("Created folder: %1").arg(clean) : QStringLiteral("Failed to create folder"));
            if (ok) listPhoneDirectory(m_currentPath);
        }, Qt::QueuedConnection);
    }).detach();
}

void SyncHubController::openDownloadsFolder() {
    syncframe::core::Win32GlassHelper::openLocalFolder(downloadsOutDir());
}

void SyncHubController::uploadFileToCurrentDir() {
    QString localPath = syncframe::core::Win32GlassHelper::openAnyFileDialog(m_window);
    if (!localPath.isEmpty()) uploadDroppedUrls(QStringList{QUrl::fromLocalFile(localPath).toString()});
}

void SyncHubController::uploadDroppedUrls(const QStringList& urlStrings) {
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    bool hasAdb = m_netCtrl && m_netCtrl->isConnected();
    if (ip.isEmpty() && !hasAdb) { emit toastRequested(QStringLiteral("Connect phone first")); return; }

    struct UploadJob { QString localFile; QString remoteDest; QString label; };
    QList<UploadJob> jobs;

    std::function<void(const QString&, const QString&)> collectLocal = [&](const QString& localPath, const QString& remoteBase) {
        QFileInfo fi(localPath);
        if (!fi.exists()) return;
        QString dest = remoteBase + (remoteBase.endsWith('/') ? QString() : QStringLiteral("/")) + fi.fileName();
        if (fi.isFile()) {
            jobs.append(UploadJob{fi.absoluteFilePath(), dest, fi.fileName()});
        } else if (fi.isDir()) {
            QDir d(localPath);
            for (const QFileInfo& child : d.entryInfoList(QDir::Files | QDir::Dirs | QDir::NoDotAndDotDot)) {
                collectLocal(child.absoluteFilePath(), dest);
            }
        }
    };

    for (const QString& raw : urlStrings) {
        QUrl u(raw);
        collectLocal(u.isLocalFile() ? u.toLocalFile() : raw, m_currentPath);
    }
    if (jobs.isEmpty()) return;

    m_transferring = true; m_transferProgress = 0.0; m_transferSpeedText = QStringLiteral("0%");
    m_transferStatus = QStringLiteral("Uploading %1 file(s)...").arg(jobs.size());
    emit transferChanged();

    std::thread([this, ip, hasAdb, jobs]() {
        int sentCount = 0;
        QString lastErr;
        for (const auto& j : jobs) {
            auto t0 = std::chrono::steady_clock::now();
            bool ok = false;
            QString cErr;
            auto prog = [this, t0, lbl = j.label](int64_t s, int64_t t) {
                double sec = std::chrono::duration<double>(std::chrono::steady_clock::now() - t0).count();
                updateTransferStats(s, t, sec, QStringLiteral("Uploading %1").arg(lbl));
            };
            if (!ip.isEmpty()) {
                ok = syncframe::transport::CompanionClient::pushFileStream(ip, j.localFile, j.remoteDest, prog, cErr);
            }
            if (!ok && hasAdb) {
                std::string shOut, shErr, err;
                QString parentDir = j.remoteDest.left(j.remoteDest.lastIndexOf('/'));
                m_netCtrl->runShellSync("mkdir -p \"" + parentDir.toStdString() + "\"", shOut, shErr);
                ok = m_netCtrl->pushFileStreamSync(j.localFile.toUtf8().toStdString(), j.remoteDest.toUtf8().toStdString(), prog, err);
                if (ok) triggerAndroidMediaScan(j.remoteDest.toUtf8().toStdString());
                else cErr = QString::fromStdString(err);
            }
            if (ok) ++sentCount; else lastErr = cErr;
        }
        QMetaObject::invokeMethod(this, [this, sentCount, total = jobs.size(), lastErr]() {
            m_transferring = false; m_transferProgress = (sentCount == total) ? 1.0 : 0.0;
            m_transferSpeedText.clear();
            m_transferStatus = (sentCount > 0)
                ? QStringLiteral("Uploaded %1/%2 file(s)").arg(sentCount).arg(total)
                : QStringLiteral("Upload failed: %1").arg(lastErr);
            emit transferChanged();
            emit toastRequested(m_transferStatus);
            if (sentCount > 0) listPhoneDirectory(m_currentPath);
        }, Qt::QueuedConnection);
    }).detach();
}

void SyncHubController::startDragOutItem(const QString& fullPath, const QString& name, bool isDir) {
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    bool hasAdb = m_netCtrl && m_netCtrl->isConnected();
    if (ip.isEmpty() && !hasAdb) { emit toastRequested(QStringLiteral("Connect phone first")); return; }

    QList<VirtualDragItem> virtItems;
    auto collectMeta = [&](const QString& rPath, const QString& relName, bool dirFlag, int64_t sz, auto& selfRef) -> void {
        if (!dirFlag) { virtItems.append(VirtualDragItem{relName, rPath, sz}); return; }
        if (!ip.isEmpty()) {
            QJsonObject obj; QString cErr;
            if (syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("LIST_DIR ") + rPath, obj, cErr, 1800)) {
                for (const QJsonValue& val : obj.value(QStringLiteral("entries")).toArray()) {
                    QJsonObject e = val.toObject();
                    QString cn = e.value(QStringLiteral("name")).toString();
                    selfRef(e.value(QStringLiteral("fullPath")).toString(),
                            relName + QStringLiteral("/") + cn,
                            e.value(QStringLiteral("isDir")).toBool(false),
                            static_cast<int64_t>(e.value(QStringLiteral("size")).toDouble(0)),
                            selfRef);
                }
            }
        }
    };

    if (m_selectedPaths.contains(fullPath) && m_selectedPaths.size() > 1) {
        for (const QVariant& v : m_fileEntries) {
            auto m = v.toMap();
            QString fp = m.value(QStringLiteral("fullPath")).toString();
            if (m_selectedPaths.contains(fp)) {
                collectMeta(fp, m.value(QStringLiteral("name")).toString(),
                            m.value(QStringLiteral("isDir")).toBool(),
                            m.value(QStringLiteral("sizeBytes")).toLongLong(), collectMeta);
            }
        }
    } else {
        int64_t sz = 0;
        for (const QVariant& v : m_fileEntries) {
            auto m = v.toMap();
            if (m.value(QStringLiteral("fullPath")).toString() == fullPath) { sz = m.value(QStringLiteral("sizeBytes")).toLongLong(); break; }
        }
        collectMeta(fullPath, name, isDir, sz, collectMeta);
    }

    if (virtItems.isEmpty()) { emit toastRequested(QStringLiteral("Folder is empty — nothing to drag")); return; }

    bool dropped = Win32VirtualDrag::performVirtualDragOut(
        virtItems,
        [this, ip, hasAdb](const QString& remotePath, QByteArray& outBytes) -> bool {
            QString fn = QFileInfo(remotePath).fileName();
            auto t0 = std::chrono::steady_clock::now();
            m_transferring = true; m_transferProgress = 0.0; m_transferSpeedText = QStringLiteral("0%");
            m_transferStatus = QStringLiteral("Transferring %1 -> Windows...").arg(fn);
            emit transferChanged();

            bool ok = false; QString errMsg; QEventLoop waitLoop;
            std::thread t([&]() {
                if (!ip.isEmpty()) {
                    ok = syncframe::transport::CompanionClient::pullBinaryToBytes(
                        ip, QStringLiteral("PULL_FILE ") + remotePath, outBytes,
                        [this, t0, fn](int64_t d, int64_t tot) {
                            double sec = std::chrono::duration<double>(std::chrono::steady_clock::now() - t0).count();
                            updateTransferStats(d, tot, sec, QStringLiteral("Transferring %1").arg(fn));
                        }, errMsg);
                }
                if (!ok && hasAdb) {
                    std::vector<uint8_t> vec; std::string adbErr;
                    if (m_netCtrl->pullBytesSync(remotePath.toStdString(), vec, adbErr)) {
                        outBytes = QByteArray(reinterpret_cast<const char*>(vec.data()), static_cast<int>(vec.size()));
                        ok = true;
                    }
                }
                QMetaObject::invokeMethod(&waitLoop, &QEventLoop::quit, Qt::QueuedConnection);
            });
            waitLoop.exec();
            if (t.joinable()) t.join();

            m_transferring = false; m_transferProgress = ok ? 1.0 : 0.0; m_transferSpeedText.clear();
            emit transferChanged();
            return ok;
        });

    if (dropped) {
        emit toastRequested(QStringLiteral("Dropped %1 item(s) directly into Windows!").arg(virtItems.size()));
    }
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
    QString txt = QGuiApplication::clipboard() ? QGuiApplication::clipboard()->text() : QString();
    if (txt.isEmpty()) { emit toastRequested(QStringLiteral("PC Clipboard is empty")); return; }
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    bool hasDaemon = m_netCtrl && m_netCtrl->daemonRunning();
    if (ip.isEmpty() && !hasDaemon) { emit toastRequested(QStringLiteral("Connect phone first")); return; }

    QString b64 = QString::fromLatin1(txt.toUtf8().toBase64());
    std::thread([this, ip, hasDaemon, b64]() {
        bool ok = false;
        QString errMsg;
        if (hasDaemon) {
            std::string rep, err;
            if (m_netCtrl->sendDaemonRequestSync("CLIP_SET_B64 " + b64.toStdString(), rep, err) &&
                rep.find("\"ok\":true") != std::string::npos) {
                ok = true;
            } else { errMsg = QString::fromStdString(err); }
        }
        if (!ok && !ip.isEmpty()) {
            QJsonObject obj; QString cErr;
            ok = syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("CLIP_SET_B64 ") + b64, obj, cErr, 2000);
            if (!ok) errMsg = cErr;
        }
        QMetaObject::invokeMethod(this, [this, ok, errMsg]() {
            emit toastRequested(ok ? QStringLiteral("Clipboard sent to phone!") : QStringLiteral("Push clipboard failed: %1").arg(errMsg));
        }, Qt::QueuedConnection);
    }).detach();
}

void SyncHubController::pullPhoneClipboard() {
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    bool hasDaemon = m_netCtrl && m_netCtrl->daemonRunning();
    if (ip.isEmpty() && !hasDaemon) { emit toastRequested(QStringLiteral("Connect phone & start Daemon first")); return; }

    std::thread([this, ip, hasDaemon]() {
        QString pulled;
        bool ok = false;
        QString errMsg;

        if (hasDaemon) {
            std::string rep, err;
            if (m_netCtrl->sendDaemonRequestSync("CLIP_GET_B64", rep, err)) {
                QJsonObject obj = QJsonDocument::fromJson(QByteArray::fromStdString(rep)).object();
                if (obj.value(QStringLiteral("ok")).toBool(false)) {
                    QByteArray raw = QByteArray::fromBase64(obj.value(QStringLiteral("b64")).toString().toLatin1());
                    pulled = QString::fromUtf8(raw);
                    ok = true;
                }
            } else { errMsg = QString::fromStdString(err); }
        }
        if ((!ok || pulled.isEmpty()) && !ip.isEmpty()) {
            QJsonObject obj; QString cErr;
            if (syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("CLIP_GET_B64"), obj, cErr, 2000)) {
                QByteArray raw = QByteArray::fromBase64(obj.value(QStringLiteral("b64")).toString().toLatin1());
                QString cTxt = QString::fromUtf8(raw);
                if (!cTxt.isEmpty()) { pulled = cTxt; ok = true; }
            }
        }

        QMetaObject::invokeMethod(this, [this, ok, pulled, errMsg]() {
            if (ok && !pulled.isEmpty()) {
                if (QClipboard* cb = QGuiApplication::clipboard()) cb->setText(pulled);
                inspectPcClipboard();
                emit toastRequested(QStringLiteral("Phone clipboard copied to PC!"));
            } else {
                emit toastRequested(ok ? QStringLiteral("Phone clipboard is empty") : QStringLiteral("Pull clipboard failed: %1").arg(errMsg));
            }
        }, Qt::QueuedConnection);
    }).detach();
}

void SyncHubController::pullLatestScreenshot() {
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    bool hasAdb = m_netCtrl && m_netCtrl->isConnected();
    if (ip.isEmpty() && !hasAdb) { emit toastRequested(QStringLiteral("Connect phone first")); return; }

    emit toastRequested(QStringLiteral("Fetching latest phone screenshot..."));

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
            std::string lsOut, shErr;
            m_netCtrl->runShellSync("ls -t /sdcard/Pictures/Screenshots/* /sdcard/DCIM/Screenshots/* 2>/dev/null | head -n 1", lsOut, shErr);
            QString newestRemote = QString::fromStdString(lsOut).trimmed();
            std::vector<uint8_t> bytes;
            if (!newestRemote.isEmpty() && m_netCtrl->pullBytesSync(newestRemote.toStdString(), bytes, shErr)) {
                savedPath = QDir(outDir).filePath(QFileInfo(newestRemote).fileName());
                QFile f(savedPath);
                if (f.open(QIODevice::WriteOnly | QIODevice::Truncate)) {
                    f.write(reinterpret_cast<const char*>(bytes.data()), static_cast<qint64>(bytes.size()));
                    ok = true;
                }
            }
            if (!ok) {
                std::string capOut;
                if (m_netCtrl->runShellSync("screencap -p /data/local/tmp/sf_shot.png", capOut, shErr) &&
                    m_netCtrl->pullBytesSync("/data/local/tmp/sf_shot.png", bytes, shErr)) {
                    savedPath = QDir(outDir).filePath(QStringLiteral("phone_screencap.png"));
                    QFile f(savedPath);
                    if (f.open(QIODevice::WriteOnly | QIODevice::Truncate)) {
                        f.write(reinterpret_cast<const char*>(bytes.data()), static_cast<qint64>(bytes.size()));
                        ok = true;
                    }
                } else { errMsg = QString::fromStdString(shErr); }
            }
        }

        QMetaObject::invokeMethod(this, [this, ok, savedPath, errMsg]() {
            if (ok) {
                QImage img(savedPath);
                if (!img.isNull() && QGuiApplication::clipboard()) QGuiApplication::clipboard()->setImage(img);
                emit toastRequested(QStringLiteral("Screenshot copied to PC clipboard & saved!"));
            } else {
                emit toastRequested(QStringLiteral("Screenshot failed: %1").arg(errMsg));
            }
        }, Qt::QueuedConnection);
    }).detach();
}

void SyncHubController::copyDetectedOtp() {
    if (m_appState && m_appState->otpAutoClear60s()) m_otpClearTimer.start();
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

void SyncHubController::dismissPhoneNotification(const QString& notifKey) {
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    if (ip.isEmpty() || notifKey.isEmpty()) return;
    std::thread([this, ip, notifKey]() {
        QJsonObject o; QString e;
        if (syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("DISMISS_NOTIF ") + notifKey, o, e, 1800)) {
            QMetaObject::invokeMethod(this, &SyncHubController::refreshNotifications, Qt::QueuedConnection);
        }
    }).detach();
}
void SyncHubController::replyPhoneNotification(const QString& notifKey, const QString& replyText) {
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    if (ip.isEmpty() || notifKey.isEmpty() || replyText.trimmed().isEmpty()) return;
    QString b64 = QString::fromLatin1(replyText.toUtf8().toBase64());
    std::thread([this, ip, notifKey, b64]() {
        QJsonObject o; QString e;
        if (syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("REPLY_NOTIF ") + notifKey + QStringLiteral(" ") + b64, o, e, 2200)) {
            QMetaObject::invokeMethod(this, [this]() { emit toastRequested(QStringLiteral("Reply sent to phone!")); refreshNotifications(); }, Qt::QueuedConnection);
        }
    }).detach();
}
void SyncHubController::refreshNotifications() {
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    bool hasAdb = m_netCtrl && m_netCtrl->isConnected();
    if (ip.isEmpty() && !hasAdb) return;

    std::thread([this, ip, hasAdb]() {
        QVariantList list;
        QString latestOtp, latestOtpSrc;
        bool ok = false;

        if (!ip.isEmpty()) {
            QJsonObject obj; QString err;
            if (syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("NOTIFS"), obj, err, 2000)) {
                ok = true;
                for (const QJsonValue& v : obj.value(QStringLiteral("items")).toArray()) {
                    QJsonObject o = v.toObject();
                    QString key   = o.value(QStringLiteral("key")).toString();
                    QString title = o.value(QStringLiteral("title")).toString();
                    QString text  = o.value(QStringLiteral("text")).toString();
                    QString pkg   = o.value(QStringLiteral("pkg")).toString();
                    bool canReply = o.value(QStringLiteral("canReply")).toBool(false);
                    auto otp = ContinuityEngines::detectOtp((title + " " + text).toStdString());
                    QString otpStr = otp.found ? QString::fromStdString(otp.code) : QString();
                    QVariantMap m;
                    m.insert(QStringLiteral("key"), key);
                    m.insert(QStringLiteral("canReply"), canReply);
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
            if (m_appState && m_appState->forwardNotifsToWindows()) {
                bool firstBoot = m_seenNotifKeys.isEmpty();
                int pushed = 0;
                for (const QVariant& item : list) {
                    auto nm = item.toMap();
                    QString k = nm.value(QStringLiteral("key")).toString();
                    if (k.isEmpty()) k = nm.value(QStringLiteral("title")).toString() + nm.value(QStringLiteral("text")).toString();
                    if (!m_seenNotifKeys.contains(k)) {
                        m_seenNotifKeys.append(k);
                        if (m_seenNotifKeys.size() > 120) m_seenNotifKeys.removeFirst();
                        if (!firstBoot && pushed < 2) {
                            QString nt = nm.value(QStringLiteral("title")).toString();
                            QString nb = nm.value(QStringLiteral("text")).toString();
                            m_appState->notifyDesktop(nt.isEmpty() ? QStringLiteral("Phone Notification") : nt, nb.left(180));
                            ++pushed;
                        }
                    }
                }
            }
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
