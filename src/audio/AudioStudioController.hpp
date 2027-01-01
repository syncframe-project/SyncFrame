#pragma once

#include "LrcParser.hpp"
#include "WasapiAudioEngine.hpp"
#include "../core/AppState.hpp"
#include "../core/WallpaperImageProvider.hpp"
#include "../transport/ConnectivityController.hpp"

#include <QObject>
#include <QString>
#include <QStringList>
#include <QVariantList>
#include <vector>

namespace syncframe::audio {

class AudioStudioController : public QObject {
    Q_OBJECT

    Q_PROPERTY(QVariantList tracks READ filteredTracks NOTIFY libraryChanged)
    Q_PROPERTY(QStringList folders READ folders NOTIFY libraryChanged)
    Q_PROPERTY(QString selectedFolder READ selectedFolder WRITE setSelectedFolder NOTIFY libraryChanged)
    Q_PROPERTY(QString searchQuery READ searchQuery WRITE setSearchQuery NOTIFY libraryChanged)
    Q_PROPERTY(bool scanning READ scanning NOTIFY libraryChanged)
    Q_PROPERTY(int totalTrackCount READ totalTrackCount NOTIFY libraryChanged)

    Q_PROPERTY(bool isPlaying READ isPlaying NOTIFY playbackChanged)
    Q_PROPERTY(bool isPaused READ isPaused NOTIFY playbackChanged)
    Q_PROPERTY(bool isBuffering READ isBuffering NOTIFY playbackChanged)
    Q_PROPERTY(QString currentTitle READ currentTitle NOTIFY playbackChanged)
    Q_PROPERTY(QString currentArtist READ currentArtist NOTIFY playbackChanged)
    Q_PROPERTY(QString currentAlbum READ currentAlbum NOTIFY playbackChanged)
    Q_PROPERTY(QString currentPath READ currentPath NOTIFY playbackChanged)
    Q_PROPERTY(QString formatBadge READ formatBadge NOTIFY playbackChanged)
    Q_PROPERTY(bool exclusiveActive READ exclusiveActive NOTIFY playbackChanged)
    Q_PROPERTY(bool preferExclusive READ preferExclusive WRITE setPreferExclusive NOTIFY settingsChanged)
    Q_PROPERTY(bool coverMonetSync READ coverMonetSync WRITE setCoverMonetSync NOTIFY settingsChanged)
    Q_PROPERTY(double positionSec READ positionSec NOTIFY positionChanged)
    Q_PROPERTY(double durationSec READ durationSec NOTIFY positionChanged)
    Q_PROPERTY(QString positionText READ positionText NOTIFY positionChanged)
    Q_PROPERTY(QString durationText READ durationText NOTIFY positionChanged)
    Q_PROPERTY(double volume READ volume WRITE setVolume NOTIFY settingsChanged)

    Q_PROPERTY(int coverRevision READ coverRevision NOTIFY coverChanged)
    Q_PROPERTY(bool hasCover READ hasCover NOTIFY coverChanged)

    Q_PROPERTY(QVariantList lyricLines READ lyricLines NOTIFY lyricsChanged)
    Q_PROPERTY(int activeLyricIndex READ activeLyricIndex NOTIFY activeLyricChanged)

    Q_PROPERTY(QVariantList outputDevices READ outputDevices NOTIFY devicesChanged)
    Q_PROPERTY(int selectedDeviceIndex READ selectedDeviceIndex WRITE setSelectedDeviceIndex NOTIFY devicesChanged)
    Q_PROPERTY(bool shuffleOn READ shuffleOn WRITE setShuffleOn NOTIFY settingsChanged)
    Q_PROPERTY(bool repeatOne READ repeatOne WRITE setRepeatOne NOTIFY settingsChanged)
    Q_PROPERTY(bool isCurrentFavorite READ isCurrentFavorite NOTIFY playbackChanged)
    Q_PROPERTY(bool playOnPc READ playOnPc WRITE setPlayOnPc NOTIFY settingsChanged)
    Q_PROPERTY(bool livePhoneAudioActive READ livePhoneAudioActive NOTIFY playbackChanged)
    Q_PROPERTY(QString sourceScopeLabel READ sourceScopeLabel NOTIFY libraryChanged)
    Q_PROPERTY(bool favoritesOnly READ favoritesOnly WRITE setFavoritesOnly NOTIFY libraryChanged)
    Q_PROPERTY(QVariantList phonePlayers READ phonePlayers NOTIFY libraryChanged)
    Q_PROPERTY(QString preferredPhonePlayer READ preferredPhonePlayer WRITE setPreferredPhonePlayer NOTIFY settingsChanged)
    Q_PROPERTY(QStringList playlistNames READ playlistNames NOTIFY playlistsChanged)
    Q_PROPERTY(QString selectedPlaylist READ selectedPlaylist WRITE setSelectedPlaylist NOTIFY playlistsChanged)

public:
    explicit AudioStudioController(syncframe::transport::ConnectivityController* netCtrl,
                                   syncframe::core::AppState* appState,
                                   syncframe::core::WallpaperImageProvider* imgProv,
                                   const QString& dataDir = QString(),
                                   QObject* parent = nullptr);
    ~AudioStudioController() override;

    QVariantList filteredTracks() const;
    QStringList folders() const { return m_folders; }
    QString selectedFolder() const { return m_selectedFolder; }
    void setSelectedFolder(const QString& f);
    QString searchQuery() const { return m_searchQuery; }
    void setSearchQuery(const QString& q);
    bool scanning() const { return m_scanning; }
    int totalTrackCount() const { return m_allTracks.size(); }

    bool isPlaying() const { return m_engine.isPlaying(); }
    bool isPaused() const { return m_engine.isPaused(); }
    bool isBuffering() const { return m_buffering; }
    QString currentTitle() const { return m_curTitle; }
    QString currentArtist() const { return m_curArtist; }
    QString currentAlbum() const { return m_curAlbum; }
    QString currentPath() const { return m_curPath; }
    QString formatBadge() const { return m_formatBadge; }
    bool exclusiveActive() const { return m_exclusiveActive; }
    bool preferExclusive() const { return m_preferExclusive; }
    void setPreferExclusive(bool v);
    bool coverMonetSync() const { return m_coverMonetSync; }
    void setCoverMonetSync(bool v);
    double positionSec() const { return m_posSec; }
    double durationSec() const { return m_durSec; }
    QString positionText() const;
    QString durationText() const;
    double volume() const { return m_engine.volume(); }
    void setVolume(double v);

    int coverRevision() const { return m_coverRev; }
    bool hasCover() const { return m_hasCover; }

    QVariantList lyricLines() const { return m_lyricList; }
    int activeLyricIndex() const { return m_activeLyricIdx; }

    QVariantList outputDevices() const { return m_devicesList; }
    int selectedDeviceIndex() const { return m_selectedDevIdx; }
    void setSelectedDeviceIndex(int idx);
    bool shuffleOn() const { return m_shuffleOn; }
    void setShuffleOn(bool v) { if (m_shuffleOn != v) { m_shuffleOn = v; emit settingsChanged(); } }
    bool repeatOne() const { return m_repeatOne; }
    void setRepeatOne(bool v) { if (m_repeatOne != v) { m_repeatOne = v; emit settingsChanged(); } }
    bool isCurrentFavorite() const { return m_favorites.contains(m_curPath); }
    bool playOnPc() const { return m_playOnPc; }
    void setPlayOnPc(bool v) { if (m_playOnPc != v) { m_playOnPc = v; emit settingsChanged(); } }
    bool livePhoneAudioActive() const { return m_livePhoneAudio; }
    QString sourceScopeLabel() const { return m_sourceScopeLabel; }
    bool favoritesOnly() const { return m_favoritesOnly; }
    void setFavoritesOnly(bool v) { if (m_favoritesOnly != v) { m_favoritesOnly = v; emit libraryChanged(); } }
    QVariantList phonePlayers() const { return m_phonePlayers; }
    QString preferredPhonePlayer() const { return m_prefPhonePlayer; }
    void setPreferredPhonePlayer(const QString& pkg) { if (m_prefPhonePlayer != pkg) { m_prefPhonePlayer = pkg; emit settingsChanged(); } }
    QStringList playlistNames() const;
    QString selectedPlaylist() const { return m_selectedPlaylist; }
    void setSelectedPlaylist(const QString& name);

    void detachImageProvider() { m_imgProv = nullptr; }

    Q_INVOKABLE void scanPhoneLibrary();
    Q_INVOKABLE void refreshOutputDevices();
    Q_INVOKABLE void playTrackAtPath(const QString& remotePath);
    Q_INVOKABLE void togglePlayPause();
    Q_INVOKABLE void stopPlayback();
    Q_INVOKABLE void playNext();
    Q_INVOKABLE void playPrev();
    Q_INVOKABLE void seekTo(double seconds);
    Q_INVOKABLE void openLocalAudioFile();
    Q_INVOKABLE void toggleFavoriteCurrent();
    Q_INVOKABLE void toggleLivePhoneAudio();
    Q_INVOKABLE void adjustVolumeDelta(double delta);
    Q_INVOKABLE void refreshPhonePlayers();
    Q_INVOKABLE void launchPreferredPhonePlayer();
    Q_INVOKABLE void createPlaylist(const QString& name);
    Q_INVOKABLE void deletePlaylist(const QString& name);
    Q_INVOKABLE void addCurrentTrackToPlaylist(const QString& name);
    Q_INVOKABLE void removeTrackFromPlaylist(const QString& name, const QString& path);

signals:
    void libraryChanged();
    void playbackChanged();
    void positionChanged();
    void settingsChanged();
    void coverChanged();
    void lyricsChanged();
    void activeLyricChanged();
    void devicesChanged();
    void playlistsChanged();
    void toastRequested(const QString& msg);

private:
    void fetchCoverAndLyricsAsync(const QString& ip, const QString& remotePath);
    void applyMonetFromCoverImage(const QImage& cover);
    static QString formatMmSs(double sec);

    syncframe::transport::ConnectivityController* m_netCtrl = nullptr;
    syncframe::core::AppState* m_appState = nullptr;
    syncframe::core::WallpaperImageProvider* m_imgProv = nullptr;

    WasapiAudioEngine m_engine;
    QVariantList m_allTracks;
    QStringList m_folders;
    QString m_selectedFolder = QStringLiteral("All");
    QString m_searchQuery;
    bool m_scanning = false;

    bool m_buffering = false;
    QString m_curPath;
    QString m_curTitle = QStringLiteral("Ready — Direct Phone Bit-Perfect Audio");
    QString m_curArtist = QStringLiteral("Zero PC Cache • WASAPI Exclusive");
    QString m_curAlbum;
    QString m_formatBadge = QStringLiteral("Bit-Perfect Ready");
    bool m_exclusiveActive = false;
    bool m_preferExclusive = true;
    bool m_coverMonetSync = true;
    double m_posSec = 0.0;
    double m_durSec = 0.0;

    int m_coverRev = 1;
    bool m_hasCover = false;

    std::vector<SyncedLyricLine> m_parsedLyrics;
    QVariantList m_lyricList;
    int m_activeLyricIdx = -1;

    QList<AudioOutputDeviceInfo> m_devices;
    QVariantList m_devicesList;
    int m_selectedDevIdx = 0;
    bool m_shuffleOn = false;
    bool m_repeatOne = false;
    bool m_playOnPc = true;
    bool m_livePhoneAudio = false;
    QStringList m_favorites;
    QString m_sourceScopeLabel = QStringLiteral("Phone Music (0 MB Cache)");
    bool m_favoritesOnly = false;
    QVariantList m_phonePlayers;
    QString m_prefPhonePlayer;
    QString m_playlistsPath;
    QHash<QString, QStringList> m_playlists;
    QString m_selectedPlaylist;
    std::shared_ptr<std::atomic<bool>> m_streamAbortToken;
    void loadPlaylists();
    void savePlaylists();
};

} // namespace syncframe::audio
