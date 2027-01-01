import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import QtQuick.Window

Window {
    id: win
    property string viewMode: "Pro"
    property bool showLibrary: true
    property bool showLyrics: true
    property int leftTab: 1

    width: viewMode === "Compact" ? 432 : (viewMode === "Cover" ? 236 : (showLibrary && showLyrics ? 980 : 720))
    height: viewMode === "Compact" ? 90 : (viewMode === "Cover" ? 310 : 590)
    minimumWidth: viewMode === "Compact" ? 380 : (viewMode === "Cover" ? 220 : 620)
    minimumHeight: viewMode === "Compact" ? 84 : (viewMode === "Cover" ? 280 : 480)
    visible: true
    color: "transparent"
    title: "SyncFrame 1.0 — Audio Studio (Bit-Perfect)"
    flags: Qt.Window | Qt.FramelessWindowHint | (viewMode !== "Pro" ? Qt.WindowStaysOnTopHint : 0)
    transientParent: null

    signal closedRequested()

    Component.onCompleted: {
        appState.registerGlassWindow(win, true, true);
        audioState.refreshOutputDevices();
        if (audioState.totalTrackCount === 0 && netState.isConnected) { audioState.scanPhoneLibrary(); }
        if (netState.isConnected) audioState.refreshPhonePlayers();
    }
    onViewModeChanged: { if (visible) Qt.callLater(function() { appState.registerGlassWindow(win, true, viewMode === "Pro"); }); }
    onClosing: closedRequested()

    LuminaTheme { id: lumina }
    LuminaMotion { id: luminaMotion }

    AcrylicShell {
        anchors.fill: parent
        theme: lumina
        cornerRadius: win.viewMode === "Compact" ? 28 : (win.viewMode === "Cover" ? 24 : 18)
        LayoutMirroring.enabled: false
        LayoutMirroring.childrenInherit: true

        Item {
            visible: win.viewMode === "Compact"
            anchors.fill: parent
            MouseArea { anchors.fill: parent; onPressed: win.startSystemMove() }

            RowLayout {
                anchors.fill: parent; anchors.margins: 10; spacing: 10
                Rectangle {
                    Layout.preferredWidth: 62; Layout.preferredHeight: 62; radius: 16; clip: true
                    gradient: Gradient { orientation: Gradient.Horizontal; GradientStop { position: 0.0; color: lumina.primary } GradientStop { position: 1.0; color: lumina.secondary } }
                    Image { visible: audioState.hasCover; anchors.fill: parent; source: "image://sfwall/audiocover?v=" + audioState.coverRevision; fillMode: Image.PreserveAspectCrop; smooth: true }
                    LuminaIcon { visible: !audioState.hasCover; anchors.centerIn: parent; name: "audio"; width: 24; height: 24; color: "#FFFFFF" }
                }
                ColumnLayout {
                    Layout.fillWidth: true; spacing: 2
                    Text { text: audioState.currentTitle; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 13; font.weight: Font.Bold; Layout.fillWidth: true; elide: Text.ElideRight }
                    Text { text: audioState.currentArtist; color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 10; Layout.fillWidth: true; elide: Text.ElideRight }
                    Text { text: audioState.positionText + " / " + audioState.durationText; color: lumina.primary; font.family: "Consolas"; font.pixelSize: 9 }
                }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "prev"; onClicked: audioState.playPrev() }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; active: true; iconName: audioState.isPlaying ? "pause" : "play"; onClicked: audioState.togglePlayPause() }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "next"; onClicked: audioState.playNext() }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "maximize"; tipText: "Pro Studio"; onClicked: win.viewMode = "Pro" }
            }
        }

        Item {
            visible: win.viewMode === "Cover"
            anchors.fill: parent; clip: true
            MouseArea { anchors.fill: parent; onPressed: win.startSystemMove() }

            Rectangle {
                anchors.fill: parent; radius: 24; clip: true
                gradient: Gradient { orientation: Gradient.Vertical; GradientStop { position: 0.0; color: lumina.primary } GradientStop { position: 1.0; color: "#090B12" } }
                Image { visible: audioState.hasCover; anchors.fill: parent; source: "image://sfwall/audiocover?v=" + audioState.coverRevision; fillMode: Image.PreserveAspectCrop; smooth: true }
                Rectangle {
                    anchors.left: parent.left; anchors.right: parent.right; anchors.bottom: parent.bottom; height: 180
                    gradient: Gradient { GradientStop { position: 0.0; color: "transparent" } GradientStop { position: 0.5; color: Qt.rgba(0.04, 0.05, 0.09, 0.80) } GradientStop { position: 1.0; color: Qt.rgba(0.04, 0.05, 0.09, 0.96) } }
                }
            }

            RowLayout {
                anchors.top: parent.top; anchors.left: parent.left; anchors.right: parent.right; anchors.margins: 10
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "maximize"; tipText: "Pro Studio"; onClicked: win.viewMode = "Pro" }
                Item { Layout.fillWidth: true }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "home"; onClicked: win.close() }
            }

            ColumnLayout {
                anchors.left: parent.left; anchors.right: parent.right; anchors.bottom: parent.bottom; anchors.margins: 12; spacing: 5
                Text { Layout.fillWidth: true; horizontalAlignment: Text.AlignHCenter; text: audioState.currentTitle; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 13; font.weight: Font.Bold; elide: Text.ElideRight }
                Text { Layout.fillWidth: true; horizontalAlignment: Text.AlignHCenter; text: audioState.currentArtist; color: lumina.primary; font.family: lumina.fontFamily; font.pixelSize: 10; elide: Text.ElideRight }
                RowLayout {
                    Layout.alignment: Qt.AlignHCenter; spacing: 10; Layout.topMargin: 4
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "prev"; onClicked: audioState.playPrev() }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; active: true; iconName: audioState.isPlaying ? "pause" : "play"; onClicked: audioState.togglePlayPause() }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "next"; onClicked: audioState.playNext() }
                }
            }
        }

        ColumnLayout {
            visible: win.viewMode === "Pro"
            anchors.fill: parent; anchors.margins: 14; spacing: 10

            Item {
                Layout.fillWidth: true; Layout.preferredHeight: 34
                MouseArea { anchors.fill: parent; onPressed: win.startSystemMove() }
                RowLayout {
                    anchors.fill: parent; spacing: 6
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "home"; tipText: appState.isRtl ? "بازگشت به لانچر" : "Back to Launcher"; onClicked: win.close() }
                    LuminaIcon { name: "audio"; width: 17; height: 17; color: lumina.primary }
                    Text { text: "Audio Studio"; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 13; font.weight: Font.Bold }
                    Item { Layout.fillWidth: true }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; active: win.viewMode === "Pro"; text: appState.isRtl ? "استودیو" : "Pro"; onClicked: win.viewMode = "Pro" }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; text: appState.isRtl ? "کامپکت" : "Compact"; onClicked: win.viewMode = "Compact" }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; text: appState.isRtl ? "کاور" : "Cover"; onClicked: win.viewMode = "Cover" }
                    Rectangle { width: 1; height: 18; color: Qt.rgba(1, 1, 1, 0.16) }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; active: win.showLibrary; text: appState.isRtl ? "کتابخانه" : "Library"; onClicked: win.showLibrary = !win.showLibrary }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; active: win.showLyrics; text: appState.isRtl ? "لایریکس" : "Lyrics"; onClicked: win.showLyrics = !win.showLyrics }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; active: audioState.coverMonetSync; text: appState.isRtl ? "رنگ کاور" : "Cover Sync"; onClicked: audioState.coverMonetSync = !audioState.coverMonetSync }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "minimize"; onClicked: win.showMinimized() }
                }
            }

            RowLayout {
                Layout.fillWidth: true; Layout.fillHeight: true; spacing: 12

                ColumnLayout {
                    visible: win.showLibrary
                    Layout.preferredWidth: 296; Layout.fillHeight: true; spacing: 8

                    RowLayout {
                        Layout.fillWidth: true; spacing: 5
                        LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; iconName: "refresh"; text: appState.isRtl ? "آرشیو گوشی" : "Phone Music"; onClicked: audioState.scanPhoneLibrary() }
                        LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; iconName: "files"; text: appState.isRtl ? "فایل سیستم" : "Open PC File"; onClicked: audioState.openLocalAudioFile() }
                    }

                    SlidingPillToggle {
                        Layout.fillWidth: true; implicitHeight: 28; theme: lumina; motion: luminaMotion
                        options: appState.isRtl ? ["پوشه", "آهنگ", "علاقه", "پلی‌لیست"] : ["Dirs", "Tracks", "Favs", "Lists"]
                        selectedIndex: win.leftTab
                        onSelected: function(i) {
                            win.leftTab = i;
                            audioState.favoritesOnly = (i === 2);
                            if (i !== 3) audioState.selectedPlaylist = "";
                        }
                    }

                    Rectangle {
                        Layout.fillWidth: true; Layout.preferredHeight: 32; radius: 11
                        color: Qt.rgba(0, 0, 0, 0.30); border.width: 1; border.color: aSrch.activeFocus ? lumina.primary : Qt.rgba(1, 1, 1, 0.14)
                        RowLayout {
                            anchors.fill: parent; anchors.leftMargin: 8; anchors.rightMargin: 8; spacing: 6
                            LuminaIcon { name: "search"; width: 13; height: 13; color: lumina.textSecondary }
                            TextField {
                                id: aSrch; Layout.fillWidth: true
                                placeholderText: appState.isRtl ? "جستجو..." : "Search FLAC/MP3..."
                                color: "#FFFFFF"; placeholderTextColor: "#8C98B0"; font.family: lumina.fontFamily; font.pixelSize: 11
                                background: Rectangle { color: "transparent" }
                                onTextChanged: audioState.searchQuery = text
                            }
                        }
                    }

                    Rectangle {
                        Layout.fillWidth: true; Layout.fillHeight: true; radius: 14
                        color: Qt.rgba(0, 0, 0, 0.25); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)

                        ListView {
                            visible: win.leftTab === 0
                            anchors.fill: parent; anchors.margins: 6; clip: true; spacing: 4
                            model: audioState.folders
                            delegate: Rectangle {
                                required property string modelData
                                width: ListView.view.width; height: 36; radius: 10
                                color: audioState.selectedFolder === modelData ? Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.26) : Qt.rgba(1, 1, 1, 0.04)
                                RowLayout {
                                    anchors.fill: parent; anchors.leftMargin: 10; anchors.rightMargin: 10; spacing: 8
                                    LuminaIcon { name: "files"; width: 14; height: 14; color: lumina.primary }
                                    Text { text: modelData; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 11; Layout.fillWidth: true; elide: Text.ElideRight }
                                }
                                MouseArea { anchors.fill: parent; cursorShape: Qt.PointingHandCursor; onClicked: { audioState.selectedFolder = modelData; win.leftTab = 1; } }
                            }
                        }

                        ColumnLayout {
                            visible: win.leftTab === 3
                            anchors.fill: parent; anchors.margins: 6; spacing: 6
                            RowLayout {
                                Layout.fillWidth: true; spacing: 4
                                Rectangle {
                                    Layout.fillWidth: true; Layout.preferredHeight: 28; radius: 8; color: Qt.rgba(0, 0, 0, 0.30); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.14)
                                    TextField {
                                        id: newPlField; anchors.fill: parent; anchors.leftMargin: 6; anchors.rightMargin: 6
                                        placeholderText: appState.isRtl ? "نام پلی‌لیست جدید..." : "New playlist..."
                                        color: "#FFFFFF"; placeholderTextColor: "#8C98B0"; font.family: lumina.fontFamily; font.pixelSize: 10
                                        background: Rectangle { color: "transparent" }
                                        onAccepted: { audioState.createPlaylist(text); text = ""; }
                                    }
                                }
                                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; active: true; text: "+"; onClicked: { audioState.createPlaylist(newPlField.text); newPlField.text = ""; } }
                            }
                            ListView {
                                Layout.fillWidth: true; Layout.fillHeight: true; clip: true; spacing: 4
                                model: audioState.playlistNames
                                delegate: Rectangle {
                                    required property string modelData
                                    width: ListView.view.width; height: 34; radius: 9
                                    color: audioState.selectedPlaylist === modelData ? Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.28) : Qt.rgba(1, 1, 1, 0.04)
                                    RowLayout {
                                        anchors.fill: parent; anchors.leftMargin: 8; anchors.rightMargin: 6; spacing: 4
                                        Text { text: modelData; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 11; Layout.fillWidth: true; elide: Text.ElideRight }
                                        LuminaButton { theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 34; text: "+♪"; tipText: appState.isRtl ? "افزودن آهنگ فعلی" : "Add Current"; onClicked: audioState.addCurrentTrackToPlaylist(modelData) }
                                        LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "close"; danger: true; onClicked: audioState.deletePlaylist(modelData) }
                                    }
                                    MouseArea { anchors.fill: parent; z: -1; cursorShape: Qt.PointingHandCursor; onClicked: { audioState.selectedPlaylist = modelData; win.leftTab = 1; } }
                                }
                            }
                        }

                        ListView {
                            visible: win.leftTab === 1 || win.leftTab === 2
                            anchors.fill: parent; anchors.margins: 6; clip: true; spacing: 4
                            ScrollBar.vertical: ScrollBar { policy: ScrollBar.AsNeeded }
                            model: audioState.tracks
                            delegate: Rectangle {
                                required property var modelData
                                property bool isCur: audioState.currentPath === modelData.path
                                width: ListView.view.width; height: 46; radius: 10
                                color: isCur ? Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.28) : (trMa.containsMouse ? Qt.rgba(1, 1, 1, 0.08) : Qt.rgba(1, 1, 1, 0.03))
                                border.width: isCur ? 1 : 0; border.color: lumina.primary
                                RowLayout {
                                    anchors.fill: parent; anchors.leftMargin: 9; anchors.rightMargin: 9; spacing: 7
                                    ColumnLayout {
                                        Layout.fillWidth: true; spacing: 1
                                        Text { text: modelData.title; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 11; font.weight: isCur ? Font.Bold : Font.Medium; Layout.fillWidth: true; elide: Text.ElideRight }
                                        Text { text: modelData.artist; color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 9; Layout.fillWidth: true; elide: Text.ElideRight }
                                    }
                                    Rectangle { implicitWidth: extTxt.implicitWidth + 8; implicitHeight: 16; radius: 8; color: modelData.ext === "FLAC" ? Qt.rgba(0.06, 0.72, 0.50, 0.28) : Qt.rgba(1, 1, 1, 0.10); Text { id: extTxt; anchors.centerIn: parent; text: modelData.ext; color: modelData.ext === "FLAC" ? "#6EE7B7" : "#CBD5E1"; font.family: "Consolas"; font.pixelSize: 8; font.weight: Font.Bold } }
                                }
                                MouseArea { id: trMa; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: audioState.playTrackAtPath(modelData.path) }
                            }
                        }
                    }
                }

                ColumnLayout {
                    Layout.fillWidth: true; Layout.fillHeight: true; spacing: 10

                    Rectangle {
                        Layout.fillWidth: true; Layout.fillHeight: true; radius: 18; clip: true
                        border.width: 1; border.color: Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.45)
                        gradient: Gradient { orientation: Gradient.Vertical; GradientStop { position: 0.0; color: Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.35) } GradientStop { position: 1.0; color: Qt.rgba(0.04, 0.05, 0.09, 0.90) } }

                        Image { visible: audioState.hasCover; anchors.fill: parent; source: "image://sfwall/audiocover?v=" + audioState.coverRevision; fillMode: Image.PreserveAspectCrop; smooth: true }
                        LuminaIcon { visible: !audioState.hasCover; anchors.centerIn: parent; name: "audio"; width: 64; height: 64; color: Qt.rgba(1, 1, 1, 0.55) }

                        Rectangle {
                            anchors.left: parent.left; anchors.right: parent.right; anchors.bottom: parent.bottom; height: 110
                            gradient: Gradient { GradientStop { position: 0.0; color: "transparent" } GradientStop { position: 1.0; color: Qt.rgba(0.03, 0.04, 0.07, 0.94) } }
                        }

                        Rectangle {
                            anchors.top: parent.top; anchors.left: parent.left; anchors.margins: 10
                            width: 34; height: 34; radius: 17; color: Qt.rgba(0, 0, 0, 0.48); border.width: 1; border.color: audioState.isCurrentFavorite ? lumina.primary : Qt.rgba(1, 1, 1, 0.20)
                            Text { anchors.centerIn: parent; text: audioState.isCurrentFavorite ? "♥" : "♡"; color: audioState.isCurrentFavorite ? lumina.primary : "#FFFFFF"; font.pixelSize: 16 }
                            MouseArea { anchors.fill: parent; cursorShape: Qt.PointingHandCursor; onClicked: audioState.toggleFavoriteCurrent() }
                        }

                        Rectangle {
                            anchors.top: parent.top; anchors.right: parent.right; anchors.margins: 10
                            implicitWidth: fmtTxt.implicitWidth + 16; implicitHeight: 24; radius: 12
                            color: Qt.rgba(0.03, 0.04, 0.07, 0.80); border.width: 1; border.color: audioState.exclusiveActive ? "#10B981" : lumina.primary
                            Text { id: fmtTxt; anchors.centerIn: parent; text: audioState.formatBadge; color: audioState.exclusiveActive ? "#6EE7B7" : "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 9; font.weight: Font.Bold }
                        }

                        ColumnLayout {
                            anchors.left: parent.left; anchors.right: parent.right; anchors.bottom: parent.bottom; anchors.margins: 14; spacing: 2
                            Text { text: audioState.currentTitle; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 17; font.weight: Font.Bold; Layout.fillWidth: true; elide: Text.ElideRight }
                            Text { text: audioState.currentArtist; color: lumina.primary; font.family: lumina.fontFamily; font.pixelSize: 12; Layout.fillWidth: true; elide: Text.ElideRight }
                        }

                        MouseArea {
                            anchors.fill: parent; anchors.topMargin: 48
                            onWheel: function(w) { audioState.adjustVolumeDelta(w.angleDelta.y > 0 ? 0.06 : -0.06); }
                            onDoubleClicked: win.viewMode = "Cover"
                        }
                    }

                    RowLayout {
                        Layout.fillWidth: true; spacing: 8
                        Text { text: audioState.positionText; color: lumina.textSecondary; font.family: "Consolas"; font.pixelSize: 10 }
                        LuminaSlider { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; from: 0.0; to: Math.max(1.0, audioState.durationSec); value: audioState.positionSec; onMoved: function(v) { audioState.seekTo(v); } }
                        Text { text: audioState.durationText; color: lumina.textSecondary; font.family: "Consolas"; font.pixelSize: 10 }
                    }

                    RowLayout {
                        Layout.alignment: Qt.AlignHCenter; spacing: 10
                        LuminaButton { theme: lumina; motion: luminaMotion; compact: true; active: audioState.shuffleOn; text: "⇄"; tipText: appState.isRtl ? "پخش تصادفی" : "Shuffle"; onClicked: audioState.shuffleOn = !audioState.shuffleOn }
                        LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "prev"; onClicked: audioState.playPrev() }
                        LuminaButton { theme: lumina; motion: luminaMotion; compact: false; active: true; iconName: audioState.isPlaying ? "pause" : "play"; text: audioState.isPlaying ? (appState.isRtl ? "مکث" : "Pause") : (appState.isRtl ? "پخش" : "Play"); onClicked: audioState.togglePlayPause() }
                        LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "next"; onClicked: audioState.playNext() }
                        LuminaButton { theme: lumina; motion: luminaMotion; compact: true; active: audioState.repeatOne; text: "↻1"; tipText: appState.isRtl ? "تکرار تک‌آهنگ" : "Repeat One"; onClicked: audioState.repeatOne = !audioState.repeatOne }
                    }

                    RowLayout {
                        Layout.fillWidth: true; spacing: 6
                        LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; active: audioState.livePhoneAudioActive; text: audioState.livePhoneAudioActive ? (appState.isRtl ? "صدای گوشی: فعال" : "Phone Audio: ON") : (appState.isRtl ? "صدای زنده گوشی" : "Live Phone Audio"); tipText: appState.isRtl ? "پخش زنده صدای سیستم و ویدیوهای گوشی روی ویندوز" : "Stream live phone system audio to Windows"; onClicked: audioState.toggleLivePhoneAudio() }
                        LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; active: audioState.preferExclusive; text: audioState.preferExclusive ? "Bit-Perfect Excl." : "WASAPI Shared"; onClicked: audioState.preferExclusive = !audioState.preferExclusive }
                        LuminaButton { theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 68; text: appState.isRtl ? "پلیر گوشی" : "Player"; tipText: appState.isRtl ? "باز کردن آخرین موزیک‌پلیر گوشی" : "Launch preferred phone player"; onClicked: audioState.launchPreferredPhonePlayer() }
                        ComboBox { Layout.fillWidth: true; implicitHeight: 32; model: audioState.outputDevices; textRole: "name"; currentIndex: audioState.selectedDeviceIndex; onActivated: function(idx) { audioState.selectedDeviceIndex = idx; } }
                    }
                }

                Rectangle {
                    visible: win.showLyrics
                    Layout.preferredWidth: 288; Layout.fillHeight: true; radius: 16
                    color: Qt.rgba(0, 0, 0, 0.28); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)

                    Text {
                        anchors.centerIn: parent; width: parent.width - 30; horizontalAlignment: Text.AlignHCenter; wrapMode: Text.Wrap
                        visible: audioState.lyricLines.length === 0
                        text: appState.isRtl ? "لایریکس دوزبانه هم‌زمان (فایل .lrc هم‌نام کنار آهنگ)" : "Synced Dual-Language Lyrics (.lrc beside track)"
                        color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 11
                    }

                    ListView {
                        anchors.fill: parent; anchors.margins: 12; clip: true; spacing: 10
                        model: audioState.lyricLines
                        highlightMoveDuration: 280
                        preferredHighlightBegin: height * 0.36; preferredHighlightEnd: height * 0.56
                        highlightRangeMode: ListView.ApplyRange
                        currentIndex: Math.max(0, audioState.activeLyricIndex)
                        delegate: Item {
                            required property var modelData
                            required property int index
                            property bool isActive: index === audioState.activeLyricIndex
                            width: ListView.view.width; height: lCol.implicitHeight + 10
                            Column {
                                id: lCol; anchors.centerIn: parent; width: parent.width - 8; spacing: 3
                                Text { width: parent.width; horizontalAlignment: Text.AlignHCenter; wrapMode: Text.Wrap; text: modelData.primary; color: isActive ? "#FFFFFF" : Qt.rgba(0.85, 0.89, 0.96, 0.45); font.family: lumina.fontFamily; font.pixelSize: isActive ? 14 : 11; font.weight: isActive ? Font.Bold : Font.Normal }
                                Text { visible: modelData.translation.length > 0; width: parent.width; horizontalAlignment: Text.AlignHCenter; wrapMode: Text.Wrap; text: modelData.translation; color: isActive ? lumina.primary : Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.42); font.family: appState.persianFontFamily; font.pixelSize: isActive ? 12 : 10; font.weight: isActive ? Font.DemiBold : Font.Normal }
                            }
                            MouseArea { anchors.fill: parent; cursorShape: Qt.PointingHandCursor; onClicked: audioState.seekTo(modelData.timeSec) }
                        }
                    }
                }
            }
        }

        LuminaToastBanner { theme: lumina; bottomOffset: 16 }
        WindowResizeEdges { visible: win.viewMode === "Pro"; targetWindow: win }
    }
}
