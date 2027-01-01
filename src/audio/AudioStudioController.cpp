#include "AudioStudioController.hpp"
#include "../transport/CompanionClient.hpp"

#include <QColor>
#include <QImage>
#include <QJsonArray>
#include <QJsonObject>
#include <QSet>
#include <QVariantMap>
#include <algorithm>
#include <cmath>
#include <thread>

namespace syncframe::audio {

AudioStudioController::AudioStudioController(syncframe::transport::ConnectivityController* netCtrl,
                                             syncframe::core::AppState* appState,
                                             syncframe::core::WallpaperImageProvider* imgProv,
                                             QObject* parent)
    : QObject(parent), m_netCtrl(netCtrl), m_appState(appState), m_imgProv(imgProv) {
    m_folders << QStringLiteral("All");
    refreshOutputDevices();
}

AudioStudioController::~AudioStudioController() { m_engine.stop(); }

QString AudioStudioController::formatMmSs(double sec) {
    int s = std::max(0, static_cast<int>(std::floor(sec)));
    return QStringLiteral("%1:%2").arg(s / 60, 2, 10, QChar('0')).arg(s % 60, 2, 10, QChar('0'));
}

QString AudioStudioController::positionText() const { return formatMmSs(m_posSec); }
QString AudioStudioController::durationText() const { return formatMmSs(m_durSec); }

void AudioStudioController::refreshOutputDevices() {
    m_devices = WasapiAudioEngine::enumerateOutputDevices();
    m_devicesList.clear();
    for (const auto& d : m_devices) {
        QVariantMap m;
        m.insert(QStringLiteral("id"), d.id);
        m.insert(QStringLiteral("name"), d.name);
        m.insert(QStringLiteral("isDefault"), d.isDefault);
        m_devicesList.append(m);
    }
    if (m_selectedDevIdx >= m_devices.size()) m_selectedDevIdx = 0;
    emit devicesChanged();
}

void AudioStudioController::setSelectedDeviceIndex(int idx) {
    if (idx < 0 || idx >= m_devices.size() || idx == m_selectedDevIdx) return;
    m_selectedDevIdx = idx;
    emit devicesChanged();
    emit toastRequested(QStringLiteral("Audio Output: %1").arg(m_devices[idx].name));
    if (!m_curPath.isEmpty() && m_engine.isActive()) playTrackAtPath(m_curPath);
}

void AudioStudioController::setPreferExclusive(bool v) {
    if (m_preferExclusive == v) return;
    m_preferExclusive = v;
    emit settingsChanged();
    if (!m_curPath.isEmpty() && m_engine.isActive()) playTrackAtPath(m_curPath);
}

void AudioStudioController::setCoverMonetSync(bool v) { if (m_coverMonetSync == v) return; m_coverMonetSync = v; emit settingsChanged(); }
void AudioStudioController::setVolume(double v) { m_engine.setVolume(v); emit settingsChanged(); }
void AudioStudioController::setSelectedFolder(const QString& f) { if (m_selectedFolder == f) return; m_selectedFolder = f; emit libraryChanged(); }
void AudioStudioController::setSearchQuery(const QString& q) { if (m_searchQuery == q) return; m_searchQuery = q; emit libraryChanged(); }

QVariantList AudioStudioController::filteredTracks() const {
    QString needle = m_searchQuery.trimmed();
    QVariantList out;
    for (const QVariant& v : m_allTracks) {
        auto m = v.toMap();
        if (m_selectedFolder != QStringLiteral("All") && m.value(QStringLiteral("folder")).toString() != m_selectedFolder) continue;
        if (!needle.isEmpty()) {
            bool hit = m.value(QStringLiteral("title")).toString().contains(needle, Qt::CaseInsensitive) ||
                       m.value(QStringLiteral("artist")).toString().contains(needle, Qt::CaseInsensitive) ||
                       m.value(QStringLiteral("album")).toString().contains(needle, Qt::CaseInsensitive);
            if (!hit) continue;
        }
        out.append(v);
    }
    return out;
}

void AudioStudioController::scanPhoneLibrary() {
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    if (ip.isEmpty()) { emit toastRequested(QStringLiteral("Connect phone & open SyncFrame Link 2.0 to stream phone music")); return; }
    if (m_scanning) return;
    m_scanning = true;
    emit libraryChanged();

    std::thread([this, ip]() {
        QJsonObject obj; QString err;
        QVariantList tracks;
        QSet<QString> folderSet;
        bool ok = syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("AUDIO_SCAN"), obj, err, 6000);
        if (ok) {
            for (const QJsonValue& v : obj.value(QStringLiteral("tracks")).toArray()) {
                QJsonObject t = v.toObject();
                QString path = t.value(QStringLiteral("path")).toString();
                if (path.isEmpty()) continue;
                QString folder = t.value(QStringLiteral("folder")).toString(QStringLiteral("Music"));
                folderSet.insert(folder);
                double durS = t.value(QStringLiteral("durationMs")).toDouble(0) / 1000.0;
                QVariantMap m;
                m.insert(QStringLiteral("path"), path);
                m.insert(QStringLiteral("title"), t.value(QStringLiteral("title")).toString());
                m.insert(QStringLiteral("artist"), t.value(QStringLiteral("artist")).toString());
                m.insert(QStringLiteral("album"), t.value(QStringLiteral("album")).toString());
                m.insert(QStringLiteral("folder"), folder);
                m.insert(QStringLiteral("ext"), t.value(QStringLiteral("ext")).toString());
                m.insert(QStringLiteral("durationSec"), durS);
                m.insert(QStringLiteral("durationText"), formatMmSs(durS));
                tracks.append(m);
            }
        }
        QStringList foldersList; foldersList << QStringLiteral("All");
        QStringList sortedF = folderSet.values(); sortedF.sort(Qt::CaseInsensitive);
        foldersList.append(sortedF);

        QMetaObject::invokeMethod(this, [this, ok, tracks, foldersList, err]() {
            m_scanning = false;
            if (ok) {
                m_allTracks = tracks; m_folders = foldersList;
                emit toastRequested(QStringLiteral("Indexed %1 phone audio tracks (Zero PC Cache)").arg(tracks.size()));
            } else {
                emit toastRequested(QStringLiteral("Phone audio scan failed: %1").arg(err));
            }
            emit libraryChanged();
        }, Qt::QueuedConnection);
    }).detach();
}

void AudioStudioController::playTrackAtPath(const QString& remotePath) {
    QString ip = m_netCtrl ? m_netCtrl->activePhoneIp() : QString();
    if (ip.isEmpty() || remotePath.isEmpty()) return;

    for (const QVariant& v : m_allTracks) {
        auto m = v.toMap();
        if (m.value(QStringLiteral("path")).toString() == remotePath) {
            m_curTitle = m.value(QStringLiteral("title")).toString();
            m_curArtist = m.value(QStringLiteral("artist")).toString();
            m_curAlbum = m.value(QStringLiteral("album")).toString();
            m_durSec = m.value(QStringLiteral("durationSec")).toDouble();
            break;
        }
    }
    m_curPath = remotePath; m_posSec = 0.0; m_buffering = true;
    m_formatBadge = QStringLiteral("Streaming directly from phone -> RAM...");
    m_engine.stop();
    emit playbackChanged(); emit positionChanged();

    fetchCoverAndLyricsAsync(ip, remotePath);

    QString devId = (m_selectedDevIdx >= 0 && m_selectedDevIdx < m_devices.size()) ? m_devices[m_selectedDevIdx].id : QString();
    bool wantExcl = m_preferExclusive;

    std::thread([this, ip, remotePath, devId, wantExcl]() {
        QByteArray rawBytes; QString err;
        bool ok = syncframe::transport::CompanionClient::pullBinaryToBytes(
            ip, QStringLiteral("AUDIO_STREAM 0 ") + remotePath, rawBytes, nullptr, err);

        QMetaObject::invokeMethod(this, [this, ok, rawBytes, devId, wantExcl, err, remotePath]() {
            if (m_curPath != remotePath) return;
            m_buffering = false;
            if (!ok || rawBytes.isEmpty()) {
                m_formatBadge = QStringLiteral("Stream error");
                emit playbackChanged();
                emit toastRequested(QStringLiteral("Direct phone audio stream failed: %1").arg(err));
                return;
            }
            m_engine.startFromMemory(
                rawBytes, devId, wantExcl,
                [this](const AudioStreamFormatInfo& info) {
                    QMetaObject::invokeMethod(this, [this, info]() {
                        m_exclusiveActive = info.exclusiveActive;
                        if (info.durationSec > 0.1) m_durSec = info.durationSec;
                        double khz = info.sampleRate / 1000.0;
                        m_formatBadge = QStringLiteral("%1 • %2-bit / %3 kHz • %4")
                                            .arg(info.codecName).arg(info.bitDepth).arg(khz, 0, 'f', 1)
                                            .arg(info.exclusiveActive ? QStringLiteral("Bit-Perfect Exclusive") : QStringLiteral("WASAPI Shared"));
                        emit playbackChanged(); emit positionChanged();
                    }, Qt::QueuedConnection);
                },
                [this](double posSec, double durSec) {
                    QMetaObject::invokeMethod(this, [this, posSec, durSec]() {
                        m_posSec = posSec;
                        if (durSec > 0.1) m_durSec = durSec;
                        emit positionChanged();
                        int idx = LrcParser::activeIndexAtTime(m_parsedLyrics, posSec);
                        if (idx != m_activeLyricIdx) { m_activeLyricIdx = idx; emit activeLyricChanged(); }
                    }, Qt::QueuedConnection);
                },
                [this, remotePath](bool endedNaturally, const QString& playErr) {
                    QMetaObject::invokeMethod(this, [this, endedNaturally, playErr, remotePath]() {
                        if (m_curPath != remotePath) return;
                        emit playbackChanged();
                        if (!playErr.isEmpty()) emit toastRequested(playErr);
                        else if (endedNaturally) playNext();
                    }, Qt::QueuedConnection);
                });
            emit playbackChanged();
        }, Qt::QueuedConnection);
    }).detach();
}

void AudioStudioController::fetchCoverAndLyricsAsync(const QString& ip, const QString& remotePath) {
    m_hasCover = false; m_parsedLyrics.clear(); m_lyricList.clear(); m_activeLyricIdx = -1;
    emit coverChanged(); emit lyricsChanged(); emit activeLyricChanged();

    std::thread([this, ip, remotePath]() {
        QJsonObject covObj; QString cErr; QImage coverImg;
        if (syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("AUDIO_COVER ") + remotePath, covObj, cErr, 2500)) {
            QByteArray raw = QByteArray::fromBase64(covObj.value(QStringLiteral("b64")).toString().toLatin1());
            if (!raw.isEmpty()) coverImg.loadFromData(raw);
        }
        QJsonObject lyrObj; QString lErr; std::vector<SyncedLyricLine> parsed;
        if (syncframe::transport::CompanionClient::requestJson(ip, QStringLiteral("AUDIO_LYRICS ") + remotePath, lyrObj, lErr, 2200)) {
            QByteArray lrcRaw = QByteArray::fromBase64(lyrObj.value(QStringLiteral("b64")).toString().toLatin1());
            if (!lrcRaw.isEmpty()) parsed = LrcParser::parseBilingualLrc(lrcRaw.toStdString());
        }

        QMetaObject::invokeMethod(this, [this, remotePath, coverImg, parsed]() {
            if (m_curPath != remotePath) return;
            if (!coverImg.isNull() && m_imgProv) {
                QImage scaled = coverImg.scaled(420, 420, Qt::KeepAspectRatioByExpanding, Qt::SmoothTransformation);
                m_imgProv->setAudioCoverImage(scaled);
                m_hasCover = true; ++m_coverRev;
                emit coverChanged();
                if (m_coverMonetSync) applyMonetFromCoverImage(scaled);
            }
            m_parsedLyrics = parsed; m_lyricList.clear();
            for (const auto& l : m_parsedLyrics) {
                QVariantMap m;
                m.insert(QStringLiteral("timeSec"), l.timeSec);
                m.insert(QStringLiteral("primary"), QString::fromStdString(l.primaryText));
                m.insert(QStringLiteral("translation"), QString::fromStdString(l.translationText));
                m_lyricList.append(m);
            }
            emit lyricsChanged();
        }, Qt::QueuedConnection);
    }).detach();
}

void AudioStudioController::applyMonetFromCoverImage(const QImage& cover) {
    if (!m_appState || cover.isNull()) return;
    QImage small = cover.scaled(32, 32, Qt::IgnoreAspectRatio, Qt::SmoothTransformation).convertToFormat(QImage::Format_RGBA8888);
    int bestR = 247, bestG = 37, bestB = 133; double bestScore = -1.0;
    for (int y = 0; y < small.height(); ++y) {
        const uchar* row = small.constScanLine(y);
        for (int x = 0; x < small.width(); ++x) {
            int r = row[x * 4], g = row[x * 4 + 1], b = row[x * 4 + 2];
            int mx = std::max({r, g, b}), mn = std::min({r, g, b});
            if (mx < 55 || mx - mn < 35) continue;
            double sat = static_cast<double>(mx - mn) / std::max(1, mx);
            double lum = (r * 0.299 + g * 0.587 + b * 0.114) / 255.0;
            double score = sat * (1.0 - std::fabs(lum - 0.55));
            if (score > bestScore) { bestScore = score; bestR = r; bestG = g; bestB = b; }
        }
    }
    if (bestScore > 0.12) {
        QString hex = QStringLiteral("#%1%2%3").arg(bestR, 2, 16, QChar('0')).arg(bestG, 2, 16, QChar('0')).arg(bestB, 2, 16, QChar('0')).toUpper();
        m_appState->applyMonetSeed(hex);
    }
}

void AudioStudioController::togglePlayPause() {
    if (!m_engine.isActive()) {
        auto vis = filteredTracks();
        if (!vis.isEmpty()) playTrackAtPath(vis.first().toMap().value(QStringLiteral("path")).toString());
        return;
    }
    m_engine.setPaused(!m_engine.isPaused());
    emit playbackChanged();
}

void AudioStudioController::stopPlayback() { m_engine.stop(); m_posSec = 0.0; emit playbackChanged(); emit positionChanged(); }

void AudioStudioController::playNext() {
    auto vis = filteredTracks(); if (vis.isEmpty()) return;
    int curIdx = -1;
    for (int i = 0; i < vis.size(); ++i) if (vis[i].toMap().value(QStringLiteral("path")).toString() == m_curPath) { curIdx = i; break; }
    playTrackAtPath(vis[(curIdx + 1) % vis.size()].toMap().value(QStringLiteral("path")).toString());
}

void AudioStudioController::playPrev() {
    auto vis = filteredTracks(); if (vis.isEmpty()) return;
    int curIdx = 0;
    for (int i = 0; i < vis.size(); ++i) if (vis[i].toMap().value(QStringLiteral("path")).toString() == m_curPath) { curIdx = i; break; }
    playTrackAtPath(vis[(curIdx - 1 + vis.size()) % vis.size()].toMap().value(QStringLiteral("path")).toString());
}

void AudioStudioController::seekTo(double seconds) {
    m_engine.seekToSeconds(seconds);
    m_posSec = std::clamp(seconds, 0.0, std::max(0.0, m_durSec));
    emit positionChanged();
}

} // namespace syncframe::audio
