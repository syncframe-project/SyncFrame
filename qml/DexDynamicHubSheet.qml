import QtQuick
import QtQuick.Controls
import QtQuick.Layouts

LuminaMorphSheet {
    id: root
    signal closeRequested()
    signal openAudioStudioRequested()
    signal openFilesRequested()

    property int hubTab: 0
    targetWidth: 420
    targetHeight: 420

    ColumnLayout {
        anchors.fill: parent; spacing: 10

        RowLayout {
            Layout.fillWidth: true; spacing: 8
            Text { text: appState.isRtl ? "مرکز فرمان هوشمند (Dynamic Center)" : "Dynamic Center Command Hub"; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 13; font.weight: Font.Bold; Layout.fillWidth: true }
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "close"; danger: true; onClicked: root.closeRequested() }
        }

        SlidingPillToggle {
            Layout.fillWidth: true; theme: root.theme; motion: root.motion
            options: appState.isRtl ? ["مدیا و لایریکس", "ابزار و تمرکز", "جستجو"] : ["Media", "Tools", "Search"]
            selectedIndex: root.hubTab
            onSelected: function(idx) { root.hubTab = idx; dynPager.setCurrentIndex(idx); }
        }

        SwipeView {
            id: dynPager
            Layout.fillWidth: true; Layout.fillHeight: true; clip: true
            interactive: !dynSeek.dragging
            onCurrentIndexChanged: root.hubTab = currentIndex

            ColumnLayout {
                spacing: 10
                RowLayout {
                    Layout.fillWidth: true; spacing: 10
                    LayoutMirroring.enabled: false
                    Rectangle {
                        Layout.preferredWidth: 58; Layout.preferredHeight: 58; radius: 14; clip: true
                        gradient: Gradient { orientation: Gradient.Horizontal; GradientStop { position: 0.0; color: root.theme.primary } GradientStop { position: 1.0; color: root.theme.secondary } }
                        Image { visible: audioState.hasCover; anchors.fill: parent; source: "image://sfwall/audiocover?v=" + audioState.coverRevision; fillMode: Image.PreserveAspectCrop }
                        LuminaIcon { visible: !audioState.hasCover; anchors.centerIn: parent; name: "audio"; width: 24; height: 24; color: "#FFFFFF" }
                    }
                    ColumnLayout {
                        Layout.fillWidth: true; spacing: 2
                        Text { text: (audioState.isPlaying || audioState.isPaused) ? audioState.currentTitle : syncState.mediaTitle; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 13; font.weight: Font.Bold; Layout.fillWidth: true; elide: Text.ElideRight }
                        Text { text: (audioState.isPlaying || audioState.isPaused) ? audioState.currentArtist : syncState.mediaArtist; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 11; Layout.fillWidth: true; elide: Text.ElideRight }
                        Text { text: audioState.formatBadge; color: root.theme.primary; font.family: "Consolas"; font.pixelSize: 9; Layout.fillWidth: true; elide: Text.ElideRight }
                    }
                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; active: true; iconName: "audio"; tipText: appState.isRtl ? "باز کردن استودیوی صوتی" : "Open Audio Studio"; onClicked: { root.closeRequested(); root.openAudioStudioRequested(); } }
                }

                ColumnLayout {
                    Layout.fillWidth: true; spacing: 2
                    LuminaSlider {
                        id: dynSeek; Layout.fillWidth: true; theme: root.theme; motion: root.motion
                        from: 0.0; to: Math.max(1.0, audioState.durationSec); value: audioState.positionSec
                        onMoved: function(v) { audioState.seekTo(v); }
                    }
                    RowLayout {
                        Layout.fillWidth: true
                        Text { text: audioState.positionText; color: root.theme.textSecondary; font.family: "Consolas"; font.pixelSize: 10 }
                        Item { Layout.fillWidth: true }
                        Text { text: audioState.durationText; color: root.theme.textSecondary; font.family: "Consolas"; font.pixelSize: 10 }
                    }
                }

                RowLayout {
                    Layout.alignment: Qt.AlignHCenter; spacing: 12
                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "volDown"; onClicked: syncState.sendPhoneVolumeKey(25) }
                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "prev"; onClicked: { if (audioState.isPlaying || audioState.isPaused) audioState.playPrev(); else syncState.sendMediaAction("PREV"); } }
                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; active: true; iconName: (audioState.isPlaying || syncState.mediaPlaying) ? "pause" : "play"; onClicked: { if (audioState.isPlaying || audioState.isPaused) audioState.togglePlayPause(); else syncState.sendMediaAction("PLAY_PAUSE"); } }
                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "next"; onClicked: { if (audioState.isPlaying || audioState.isPaused) audioState.playNext(); else syncState.sendMediaAction("NEXT"); } }
                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "volUp"; onClicked: syncState.sendPhoneVolumeKey(24) }
                }

                Rectangle {
                    visible: syncState.detectedOtp.length > 0
                    Layout.fillWidth: true; Layout.preferredHeight: 38; radius: 12
                    color: Qt.rgba(0.06, 0.72, 0.50, 0.22); border.width: 1; border.color: "#10B981"
                    RowLayout {
                        anchors.fill: parent; anchors.leftMargin: 10; anchors.rightMargin: 6
                        Text { text: "OTP: " + syncState.detectedOtp; color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 12; font.weight: Font.Bold; Layout.fillWidth: true }
                        LuminaButton { theme: root.theme; motion: root.motion; compact: true; active: true; text: appState.isRtl ? "کپی" : "Copy"; onClicked: syncState.copyDetectedOtp() }
                    }
                }
                Item { Layout.fillHeight: true }
            }

            ColumnLayout {
                spacing: 10
                Rectangle {
                    Layout.fillWidth: true; Layout.preferredHeight: 68; radius: 16
                    color: Qt.rgba(0, 0, 0, 0.30); border.width: 1; border.color: Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.42)
                    RowLayout {
                        anchors.fill: parent; anchors.margins: 12; spacing: 10
                        ColumnLayout {
                            Layout.fillWidth: true; spacing: 2
                            Text { text: appState.isRtl ? "تایمر تمرکز (Pomodoro)" : "Focus Pomodoro Timer"; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 10 }
                            Text { text: dexState.pomodoroText; color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 22; font.weight: Font.Bold }
                        }
                        LuminaButton { theme: root.theme; motion: root.motion; compact: true; active: dexState.pomodoroRunning; text: dexState.pomodoroRunning ? (appState.isRtl ? "مکث" : "Pause") : (appState.isRtl ? "شروع" : "Start"); onClicked: dexState.togglePomodoro() }
                        LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "refresh"; onClicked: dexState.resetPomodoro() }
                    }
                }
                GridLayout {
                    Layout.fillWidth: true; columns: 2; columnSpacing: 8; rowSpacing: 8
                    LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; iconName: "clipPush"; text: appState.isRtl ? "ارسال کلیپ" : "Push Clip"; onClicked: syncState.pushPcClipboardToPhone() }
                    LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; iconName: "clipPull"; text: appState.isRtl ? "دریافت کلیپ" : "Pull Clip"; onClicked: syncState.pullPhoneClipboard() }
                    LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; iconName: "screenshot"; text: appState.isRtl ? "اسکرین‌شات" : "Screenshot"; onClicked: syncState.pullLatestScreenshot() }
                    LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; iconName: "files"; text: appState.isRtl ? "فایل‌ها" : "Files"; onClicked: { root.closeRequested(); root.openFilesRequested(); } }
                    LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: netState.phonePanelOff; iconName: "power"; text: appState.isRtl ? "خاموش صفحه" : "Screen Off"; onClicked: dexState.togglePhoneScreenFromDex() }
                    LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: syncState.phoneDndOn; iconName: "dnd"; text: "DND"; onClicked: syncState.togglePhoneDnd() }
                }
                RowLayout {
                    Layout.fillWidth: true; spacing: 6
                    Rectangle {
                        Layout.fillWidth: true; Layout.preferredHeight: 32; radius: 10; color: Qt.rgba(0, 0, 0, 0.30); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.14)
                        TextField {
                            id: dialField
                            anchors.fill: parent; anchors.leftMargin: 8; anchors.rightMargin: 8
                            placeholderText: appState.isRtl ? "شماره‌گیر سریع (0912...)" : "Quick Dial (number)..."
                            color: "#FFFFFF"; placeholderTextColor: "#8C98B0"; font.family: "Consolas"; font.pixelSize: 11
                            background: Rectangle { color: "transparent" }
                            onAccepted: { dexState.dialPhoneNumber(text); text = ""; }
                        }
                    }
                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; active: true; iconName: "call"; text: appState.isRtl ? "تماس" : "Dial"; onClicked: { dexState.dialPhoneNumber(dialField.text); dialField.text = ""; } }
                }
                Item { Layout.fillHeight: true }
            }

            ColumnLayout {
                spacing: 8
                Rectangle {
                    Layout.fillWidth: true; Layout.preferredHeight: 34; radius: 12; color: Qt.rgba(0, 0, 0, 0.30); border.width: 1; border.color: root.theme.primary
                    TextField {
                        anchors.fill: parent; anchors.leftMargin: 10; anchors.rightMargin: 10
                        placeholderText: appState.isRtl ? "جستجوی سریع برنامه روی گوشی..." : "Quick search Android apps..."
                        color: "#FFFFFF"; placeholderTextColor: "#8C98B0"; font.family: root.theme.fontFamily; font.pixelSize: 11
                        background: Rectangle { color: "transparent" }
                        onTextChanged: dexState.appSearchQuery = text
                    }
                }
                ListView {
                    Layout.fillWidth: true; Layout.fillHeight: true; clip: true; spacing: 4
                    model: dexState.filteredApps
                    delegate: Rectangle {
                        required property var modelData
                        width: ListView.view.width; height: 38; radius: 10
                        color: qsMa.containsMouse ? Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.22) : Qt.rgba(1, 1, 1, 0.04)
                        RowLayout {
                            anchors.fill: parent; anchors.leftMargin: 8; anchors.rightMargin: 8; spacing: 8
                            Image { visible: modelData.iconUrl.length > 0; Layout.preferredWidth: 24; Layout.preferredHeight: 24; source: modelData.iconUrl; fillMode: Image.PreserveAspectFit }
                            Text { text: modelData.label; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 11; Layout.fillWidth: true; elide: Text.ElideRight }
                        }
                        MouseArea { id: qsMa; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: { dexState.launchAndroidApp(modelData.pkg, modelData.label, modelData.iconUrl); root.closeRequested(); } }
                    }
                }
            }
        }
    }
}
