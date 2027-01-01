import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import QtQuick.Window

Window {
    id: win
    property bool miniCapsule: false

    width: miniCapsule ? 390 : 856
    height: miniCapsule ? 96 : 566
    minimumWidth: miniCapsule ? 350 : 720
    minimumHeight: miniCapsule ? 90 : 480
    visible: true
    color: "transparent"
    title: "SyncFrame 2.0 — Audio Studio (Bit-Perfect)"
    flags: Qt.Window | Qt.FramelessWindowHint | (miniCapsule ? Qt.WindowStaysOnTopHint : 0)
    transientParent: null

    signal closedRequested()

    Component.onCompleted: {
        appState.registerGlassWindow(win, true, true);
        audioState.refreshOutputDevices();
        if (audioState.totalTrackCount === 0 && netState.isConnected) {
            audioState.scanPhoneLibrary();
        }
    }
    onMiniCapsuleChanged: { if (visible) Qt.callLater(function() { appState.registerGlassWindow(win, true, !miniCapsule); }); }
    onClosing: closedRequested()

    LuminaTheme { id: lumina }
    LuminaMotion { id: luminaMotion }

    AcrylicShell {
        anchors.fill: parent
        theme: lumina
        cornerRadius: win.miniCapsule ? 28 : 18
        LayoutMirroring.enabled: false
        LayoutMirroring.childrenInherit: true

        RowLayout {
            visible: win.miniCapsule
            anchors.fill: parent; anchors.margins: 12; spacing: 10
            MouseArea { anchors.fill: parent; onPressed: win.startSystemMove() }

            Rectangle {
                Layout.preferredWidth: 64; Layout.preferredHeight: 64; radius: 16; clip: true
                gradient: Gradient { orientation: Gradient.Horizontal; GradientStop { position: 0.0; color: lumina.primary } GradientStop { position: 1.0; color: lumina.secondary } }
                Image { visible: audioState.hasCover; anchors.fill: parent; source: "image://sfwall/audiocover?v=" + audioState.coverRevision; fillMode: Image.PreserveAspectCrop; smooth: true }
                LuminaIcon { visible: !audioState.hasCover; anchors.centerIn: parent; name: "audio"; width: 26; height: 26; color: "#FFFFFF" }
            }
            ColumnLayout {
                Layout.fillWidth: true; spacing: 2
                Text { text: audioState.currentTitle; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 13; font.weight: Font.Bold; Layout.fillWidth: true; elide: Text.ElideRight }
                Text { text: audioState.currentArtist; color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 10; Layout.fillWidth: true; elide: Text.ElideRight }
                Text { text: audioState.positionText + " / " + audioState.durationText; color: lumina.primary; font.family: "Consolas"; font.pixelSize: 10 }
            }
            LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "prev"; onClicked: audioState.playPrev() }
            LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; active: true; iconName: audioState.isPlaying ? "pause" : "play"; onClicked: audioState.togglePlayPause() }
            LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "next"; onClicked: audioState.playNext() }
            LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "maximize"; tipText: appState.isRtl ? "بازگشت به استودیوی کامل" : "Expand Studio"; onClicked: win.miniCapsule = false }
        }

        ColumnLayout {
            visible: !win.miniCapsule
            anchors.fill: parent; anchors.margins: 14; spacing: 10

            Item {
                Layout.fillWidth: true; Layout.preferredHeight: 34
                MouseArea { anchors.fill: parent; onPressed: win.startSystemMove() }
                RowLayout {
                    anchors.fill: parent; spacing: 8
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "home"; tipText: appState.isRtl ? "بازگشت به صفحه اصلی" : "Back to Launcher"; onClicked: win.close() }
                    LuminaIcon { name: "audio"; width: 18; height: 18; color: lumina.primary }
                    Text { text: appState.isRtl ? "استودیوی صوتی Audiophile (پخش مستقیم Bit-Perfect از گوشی)" : "Audiophile Studio (Direct Phone Bit-Perfect • Zero PC Cache)"; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 13; font.weight: Font.Bold; Layout.fillWidth: true; elide: Text.ElideRight }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; active: audioState.preferExclusive; text: audioState.preferExclusive ? "WASAPI Exclusive" : "WASAPI Shared"; tipText: appState.isRtl ? "خروجی مستقیم بیت‌پرفکت روی DAC/IEM" : "Toggle Bit-Perfect WASAPI Exclusive"; onClicked: audioState.preferExclusive = !audioState.preferExclusive }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; active: audioState.coverMonetSync; text: appState.isRtl ? "رنگ کاور" : "Cover Monet"; tipText: appState.isRtl ? "هماهنگی خودکار رنگ برنامه با کاور آهنگ" : "Sync global Monet palette to album cover"; onClicked: audioState.coverMonetSync = !audioState.coverMonetSync }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "pin"; tipText: appState.isRtl ? "حالت کپسول شناور کوچک" : "Switch to Mini Capsule"; onClicked: win.miniCapsule = true }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "minimize"; tipText: appState.isRtl ? "مینیمایز در تسکبار" : "Minimize"; onClicked: win.showMinimized() }
                }
            }

            RowLayout {
                Layout.fillWidth: true; Layout.fillHeight: true; spacing: 12

                ColumnLayout {
                    Layout.preferredWidth: 330; Layout.fillHeight: true; spacing: 8

                    RowLayout {
                        Layout.fillWidth: true; spacing: 6
                        Rectangle {
                            Layout.fillWidth: true; Layout.preferredHeight: 34; radius: 11
                            color: Qt.rgba(0, 0, 0, 0.30); border.width: 1; border.color: aSrch.activeFocus ? lumina.primary : Qt.rgba(1, 1, 1, 0.14)
                            RowLayout {
                                anchors.fill: parent; anchors.leftMargin: 8; anchors.rightMargin: 8; spacing: 6
                                LuminaIcon { name: "search"; width: 14; height: 14; color: lumina.textSecondary }
                                TextField {
                                    id: aSrch; Layout.fillWidth: true
                                    placeholderText: appState.isRtl ? "جستجوی آهنگ / خواننده..." : "Search phone FLAC/MP3..."
                                    color: "#FFFFFF"; placeholderTextColor: "#8C98B0"; font.family: lumina.fontFamily; font.pixelSize: 11
                                    background: Rectangle { color: "transparent" }
                                    onTextChanged: audioState.searchQuery = text
                                }
                            }
                        }
                        LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "refresh"; tipText: appState.isRtl ? "اسکن آرشیو موسیقی گوشی" : "Scan Phone Music"; onClicked: audioState.scanPhoneLibrary() }
                    }

                    ListView {
                        Layout.fillWidth: true; Layout.preferredHeight: 28
                        orientation: ListView.Horizontal; spacing: 5; clip: true
                        model: audioState.folders
                        delegate: Rectangle {
                            required property string modelData
                            width: fTxt.implicitWidth + 18; height: 26; radius: 13
                            color: audioState.selectedFolder === modelData ? lumina.primary : Qt.rgba(1, 1, 1, 0.08)
                            Text { id: fTxt; anchors.centerIn: parent; text: modelData; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 10; font.weight: Font.Medium }
                            MouseArea { anchors.fill: parent; cursorShape: Qt.PointingHandCursor; onClicked: audioState.selectedFolder = modelData }
                        }
                    }

                    Rectangle {
                        Layout.fillWidth: true; Layout.fillHeight: true; radius: 14
                        color: Qt.rgba(0, 0, 0, 0.26); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)

                        Text {
                            anchors.centerIn: parent; width: parent.width - 28; horizontalAlignment: Text.AlignHCenter; wrapMode: Text.Wrap
                            visible: audioState.tracks.length === 0
                            text: audioState.scanning
                                ? (appState.isRtl ? "در حال اسکن فایل‌های FLAC و MP3 گوشی..." : "Scanning phone audio archive...")
                                : (appState.isRtl ? "دکمه ↻ را بزن تا لیست آهنگ‌های گوشی (بدون کش روی سیستم) بارگذاری شود." : "Click ↻ to index phone music library (zero PC disk cache).")
                            color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 11
                        }

                        ListView {
                            anchors.fill: parent; anchors.margins: 6; clip: true; spacing: 4
                            ScrollBar.vertical: ScrollBar { policy: ScrollBar.AsNeeded }
                            model: audioState.tracks
                            delegate: Rectangle {
                                required property var modelData
                                property bool isCur: audioState.currentPath === modelData.path
                                width: ListView.view.width; height: 48; radius: 10
                                color: isCur ? Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.28) : (trMa.containsMouse ? Qt.rgba(1, 1, 1, 0.08) : Qt.rgba(1, 1, 1, 0.03))
                                border.width: isCur ? 1 : 0; border.color: lumina.primary
                                RowLayout {
                                    anchors.fill: parent; anchors.leftMargin: 9; anchors.rightMargin: 9; spacing: 8
                                    ColumnLayout {
                                        Layout.fillWidth: true; spacing: 1
                                        Text { text: modelData.title; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 11; font.weight: isCur ? Font.Bold : Font.Medium; Layout.fillWidth: true; elide: Text.ElideRight }
                                        Text { text: modelData.artist; color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 9; Layout.fillWidth: true; elide: Text.ElideRight }
                                    }
                                    Rectangle {
                                        implicitWidth: extTxt.implicitWidth + 10; implicitHeight: 17; radius: 8
                                        color: modelData.ext === "FLAC" ? Qt.rgba(0.06, 0.72, 0.50, 0.28) : Qt.rgba(1, 1, 1, 0.10)
                                        Text { id: extTxt; anchors.centerIn: parent; text: modelData.ext; color: modelData.ext === "FLAC" ? "#6EE7B7" : "#CBD5E1"; font.family: "Consolas"; font.pixelSize: 8; font.weight: Font.Bold }
                                    }
                                    Text { text: modelData.durationText; color: lumina.textSecondary; font.family: "Consolas"; font.pixelSize: 9 }
                                }
                                MouseArea { id: trMa; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: audioState.playTrackAtPath(modelData.path) }
                            }
                        }
                    }

                    RowLayout {
                        Layout.fillWidth: true; spacing: 6
                        Text { text: appState.isRtl ? "خروجی DAC:" : "Output:"; color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 10 }
                        ComboBox {
                            Layout.fillWidth: true; implicitHeight: 30
                            model: audioState.outputDevices
                            textRole: "name"
                            currentIndex: audioState.selectedDeviceIndex
                            onActivated: function(idx) { audioState.selectedDeviceIndex = idx; }
                        }
                    }
                }

                ColumnLayout {
                    Layout.fillWidth: true; Layout.fillHeight: true; spacing: 10

                    RowLayout {
                        Layout.fillWidth: true; spacing: 14
                        Rectangle {
                            Layout.preferredWidth: 112; Layout.preferredHeight: 112; radius: 18; clip: true
                            border.width: 1; border.color: Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.55)
                            gradient: Gradient { orientation: Gradient.Horizontal; GradientStop { position: 0.0; color: lumina.primary } GradientStop { position: 1.0; color: lumina.secondary } }
                            Image { visible: audioState.hasCover; anchors.fill: parent; source: "image://sfwall/audiocover?v=" + audioState.coverRevision; fillMode: Image.PreserveAspectCrop; smooth: true }
                            LuminaIcon { visible: !audioState.hasCover; anchors.centerIn: parent; name: "audio"; width: 42; height: 42; color: "#FFFFFF" }
                        }
                        ColumnLayout {
                            Layout.fillWidth: true; spacing: 4
                            Text { text: audioState.currentTitle; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 18; font.weight: Font.Bold; Layout.fillWidth: true; elide: Text.ElideRight }
                            Text { text: audioState.currentArtist + (audioState.currentAlbum.length > 0 ? ("  •  " + audioState.currentAlbum) : ""); color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 12; Layout.fillWidth: true; elide: Text.ElideRight }
                            Rectangle {
                                implicitWidth: fmtTxt.implicitWidth + 18; implicitHeight: 24; radius: 12
                                color: audioState.exclusiveActive ? Qt.rgba(0.06, 0.72, 0.50, 0.28) : Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.22)
                                border.width: 1; border.color: audioState.exclusiveActive ? "#10B981" : lumina.primary
                                Text { id: fmtTxt; anchors.centerIn: parent; text: audioState.formatBadge; color: audioState.exclusiveActive ? "#6EE7B7" : "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 10; font.weight: Font.Bold }
                            }
                            Text { text: appState.isRtl ? "پخش مستقیم از گوشی به DAC — صفر مگابایت کش روی هارد" : "Direct Phone-to-DAC RAM Stream — 0 MB PC Disk Cache"; color: "#94A3B8"; font.family: lumina.fontFamily; font.pixelSize: 10 }
                        }
                    }

                    Rectangle {
                        Layout.fillWidth: true; Layout.fillHeight: true; radius: 16
                        color: Qt.rgba(0, 0, 0, 0.28); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)

                        Text {
                            anchors.centerIn: parent; width: parent.width - 40; horizontalAlignment: Text.AlignHCenter; wrapMode: Text.Wrap
                            visible: audioState.lyricLines.length === 0
                            text: appState.isRtl ? "فایل .lrc هم‌نام کنار آهنگ روی گوشی باشد، متن اصلی و ترجمه فارسی به‌صورت هم‌زمان اینجا نمایش داده می‌شوند." : "Place a matching .lrc file beside the track on your phone for synced dual-language lyrics."
                            color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 11
                        }

                        ListView {
                            id: lyricsView
                            anchors.fill: parent; anchors.margins: 12; clip: true; spacing: 10
                            model: audioState.lyricLines
                            highlightMoveDuration: 280
                            preferredHighlightBegin: height * 0.36
                            preferredHighlightEnd: height * 0.56
                            highlightRangeMode: ListView.ApplyRange
                            currentIndex: Math.max(0, audioState.activeLyricIndex)

                            delegate: Item {
                                required property var modelData
                                required property int index
                                property bool isActive: index === audioState.activeLyricIndex
                                width: ListView.view.width
                                height: lCol.implicitHeight + 10

                                Column {
                                    id: lCol; anchors.centerIn: parent; width: parent.width - 8; spacing: 3
                                    Text {
                                        width: parent.width; horizontalAlignment: Text.AlignHCenter; wrapMode: Text.Wrap
                                        text: modelData.primary
                                        color: isActive ? "#FFFFFF" : Qt.rgba(0.85, 0.89, 0.96, 0.45)
                                        font.family: lumina.fontFamily
                                        font.pixelSize: isActive ? 15 : 12
                                        font.weight: isActive ? Font.Bold : Font.Normal
                                        Behavior on color { ColorAnimation { duration: 180 } }
                                    }
                                    Text {
                                        visible: modelData.translation.length > 0
                                        width: parent.width; horizontalAlignment: Text.AlignHCenter; wrapMode: Text.Wrap
                                        text: modelData.translation
                                        color: isActive ? lumina.primary : Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.42)
                                        font.family: appState.persianFontFamily
                                        font.pixelSize: isActive ? 13 : 11
                                        font.weight: isActive ? Font.DemiBold : Font.Normal
                                        Behavior on color { ColorAnimation { duration: 180 } }
                                    }
                                }
                                MouseArea { anchors.fill: parent; cursorShape: Qt.PointingHandCursor; onClicked: audioState.seekTo(modelData.timeSec) }
                            }
                        }
                    }

                    ColumnLayout {
                        Layout.fillWidth: true; spacing: 6
                        RowLayout {
                            Layout.fillWidth: true; spacing: 8
                            Text { text: audioState.positionText; color: lumina.textSecondary; font.family: "Consolas"; font.pixelSize: 10 }
                            LuminaSlider { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; from: 0.0; to: Math.max(1.0, audioState.durationSec); value: audioState.positionSec; onMoved: function(v) { audioState.seekTo(v); } }
                            Text { text: audioState.durationText; color: lumina.textSecondary; font.family: "Consolas"; font.pixelSize: 10 }
                        }
                        RowLayout {
                            Layout.fillWidth: true; spacing: 8
                            LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "prev"; onClicked: audioState.playPrev() }
                            LuminaButton { theme: lumina; motion: luminaMotion; compact: false; active: true; iconName: audioState.isPlaying ? "pause" : "play"; text: audioState.isPlaying ? (appState.isRtl ? "مکث" : "Pause") : (appState.isRtl ? "پخش" : "Play"); onClicked: audioState.togglePlayPause() }
                            LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "next"; onClicked: audioState.playNext() }
                            Item { Layout.fillWidth: true }
                            Text { text: audioState.exclusiveActive ? "Bit-Perfect Vol (DAC)" : ("Vol " + Math.round(audioState.volume * 100) + "%"); color: lumina.textSecondary; font.family: "Consolas"; font.pixelSize: 10 }
                            LuminaSlider { visible: !audioState.exclusiveActive; Layout.preferredWidth: 110; theme: lumina; motion: luminaMotion; from: 0.0; to: 1.0; value: audioState.volume; onMoved: function(v) { audioState.volume = v; } }
                        }
                    }
                }
            }
        }

        LuminaToastBanner { theme: lumina; bottomOffset: 16 }
        WindowResizeEdges { visible: !win.miniCapsule; targetWindow: win }
    }
}
