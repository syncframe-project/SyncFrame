import QtQuick
import QtQuick.Controls
import QtQuick.Layouts

Item {
    id: root
    required property Item backdropTarget
    required property var sharedBackdrop
    required property var theme
    required property var motion

    property string selectedWidgetId: ""

    LayoutMirroring.enabled: false
    LayoutMirroring.childrenInherit: true

    function clearSelection() { selectedWidgetId = ""; }

    Repeater {
        model: dexState.activeDesktopWidgets
        delegate: Item {
            id: wHost
            required property var modelData
            property string wId: modelData.id
            property string wKind: modelData.kind
            property int tier: modelData.sizeTier !== undefined ? modelData.sizeTier : 1
            property real scaleMul: tier === 0 ? 0.84 : (tier === 2 ? 1.22 : 1.0)
            property bool isSelected: root.selectedWidgetId === wId

            property real baseW: wId === "neon_clock" ? 324 : (wId === "jalali_cal" ? 290 : 284)
            property real baseH: wId === "neon_clock" ? 154 : (wId === "jalali_cal" ? 248 : (wId === "quick_note" ? 154 : (wId === "telemetry" ? 128 : (wKind === "phone" ? 176 : 114))))

            width: Math.round(baseW * scaleMul)
            height: Math.round(baseH * scaleMul)

            x: Math.max(110, Math.min(root.width - width - 18, modelData.nx * root.width))
            y: Math.max(16, Math.min(root.height - height - 86, modelData.ny * root.height))

            onXChanged: wSurface.syncBackdropRect()
            onYChanged: wSurface.syncBackdropRect()
            onWidthChanged: wSurface.syncBackdropRect()
            onHeightChanged: wSurface.syncBackdropRect()

            LuminaSurface {
                id: wSurface
                anchors.fill: parent
                backdropTarget: root.backdropTarget
                sharedBackdrop: root.sharedBackdrop
                theme: root.theme
                radius: root.theme.isLiquidGlass ? 20 : 26
                accentColor: wHost.isSelected ? "#FFFFFF" : root.theme.primary
            }

            Rectangle {
                visible: wHost.isSelected
                anchors.fill: parent
                radius: root.theme.isLiquidGlass ? 20 : 26
                color: "transparent"
                border.width: 2
                border.color: root.theme.primary
            }

            MouseArea {
                id: dragMa
                anchors.fill: parent
                hoverEnabled: true
                acceptedButtons: Qt.LeftButton | Qt.RightButton
                drag.target: wHost
                drag.minimumX: 100
                drag.maximumX: Math.max(100, root.width - wHost.width - 14)
                drag.minimumY: 14
                drag.maximumY: Math.max(14, root.height - wHost.height - 84)
                property real downX: 0; property real downY: 0
                onPressed: function(m) {
                    if (m.button === Qt.RightButton) {
                        root.selectedWidgetId = (root.selectedWidgetId === wHost.wId) ? "" : wHost.wId;
                        m.accepted = true;
                        return;
                    }
                    downX = wHost.x; downY = wHost.y;
                }
                onReleased: function(m) {
                    if (m.button === Qt.RightButton) return;
                    var moved = Math.abs(wHost.x - downX) > 4 || Math.abs(wHost.y - downY) > 4;
                    if (moved && root.width > 10 && root.height > 10) {
                        dexState.moveDesktopWidget(wHost.wId, wHost.x / root.width, wHost.y / root.height);
                    }
                }
            }

            Rectangle {
                z: 40
                visible: wHost.isSelected
                anchors.horizontalCenter: parent.horizontalCenter
                anchors.bottom: parent.top
                anchors.bottomMargin: 8
                width: editRow.implicitWidth + 14; height: 32; radius: 16
                color: Qt.rgba(0.05, 0.065, 0.11, 0.94)
                border.width: 1; border.color: root.theme.primary

                Row {
                    id: editRow; anchors.centerIn: parent; spacing: 4
                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; minWidthOverride: 28; active: wHost.tier === 0; text: "S"; onClicked: dexState.setDesktopWidgetScale(wHost.wId, 0) }
                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; minWidthOverride: 28; active: wHost.tier === 1; text: "M"; onClicked: dexState.setDesktopWidgetScale(wHost.wId, 1) }
                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; minWidthOverride: 28; active: wHost.tier === 2; text: "L"; onClicked: dexState.setDesktopWidgetScale(wHost.wId, 2) }
                    Rectangle { width: 1; height: 18; anchors.verticalCenter: parent.verticalCenter; color: Qt.rgba(1, 1, 1, 0.18) }
                    LuminaButton {
                        theme: root.theme; motion: root.motion; compact: true; iconOnly: true; danger: true; iconName: "trash"
                        tipText: appState.isRtl ? "حذف ویجت" : "Remove Widget"
                        onClicked: { root.selectedWidgetId = ""; dexState.removeDesktopWidget(wHost.wId); }
                    }
                }
            }

            DexNeonClockWidget { visible: wHost.wId === "neon_clock"; anchors.fill: parent; theme: root.theme; motion: root.motion }

            ColumnLayout {
                visible: wHost.wId === "jalali_cal"
                anchors.fill: parent; anchors.margins: 12; spacing: 6
                RowLayout {
                    Layout.fillWidth: true
                    LuminaIcon { name: "calendar"; width: 16; height: 16; color: root.theme.primary }
                    Text { text: dexState.jalaliMonthHeader; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 13; font.weight: Font.Bold; Layout.fillWidth: true }
                    Text { text: dexState.gregorianDate; color: root.theme.textSecondary; font.family: "Consolas"; font.pixelSize: 10 }
                }
                GridLayout {
                    Layout.fillWidth: true; columns: 7; columnSpacing: 2; rowSpacing: 2
                    Repeater {
                        model: ["ش","ی","د","س","چ","پ","ج"]
                        delegate: Text { required property string modelData; Layout.fillWidth: true; horizontalAlignment: Text.AlignHCenter; text: modelData; color: root.theme.primary; font.family: root.theme.fontFamily; font.pixelSize: 10; font.weight: Font.Bold }
                    }
                    Repeater {
                        model: dexState.jalaliCalendarDays
                        delegate: Rectangle {
                            required property var modelData
                            Layout.fillWidth: true; Layout.preferredHeight: 24; radius: 12
                            color: modelData.isToday ? root.theme.primary : "transparent"
                            Text { anchors.centerIn: parent; text: modelData.label; color: modelData.isToday ? "#FFFFFF" : "#E2E8F0"; font.family: root.theme.fontFamily; font.pixelSize: 10; font.weight: modelData.isToday ? Font.Bold : Font.Normal }
                        }
                    }
                }
            }

            ColumnLayout {
                visible: wHost.wId === "telemetry"
                anchors.fill: parent; anchors.margins: 14; spacing: 8
                RowLayout {
                    Layout.fillWidth: true; spacing: 8
                    LuminaIcon { name: "battery"; width: 18; height: 18; color: root.theme.primary }
                    Text { text: netState.isConnected ? netState.deviceModel : (appState.isRtl ? "وضعیت دستگاه" : "Device Telemetry"); color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 12; font.weight: Font.Bold; Layout.fillWidth: true; elide: Text.ElideRight }
                    Text { text: netState.daemonBattery >= 0 ? (netState.daemonBattery + "%") : "--%"; color: "#6EE7B7"; font.family: "Consolas"; font.pixelSize: 13; font.weight: Font.Bold }
                }
                Rectangle {
                    Layout.fillWidth: true; Layout.preferredHeight: 7; radius: 4; color: Qt.rgba(1, 1, 1, 0.12); clip: true
                    Rectangle {
                        anchors.left: parent.left; anchors.top: parent.top; anchors.bottom: parent.bottom
                        width: parent.width * Math.max(0.05, Math.min(1.0, (netState.daemonBattery >= 0 ? netState.daemonBattery : 0) / 100.0))
                        radius: 4
                        gradient: Gradient { orientation: Gradient.Horizontal; GradientStop { position: 0.0; color: root.theme.primary } GradientStop { position: 1.0; color: root.theme.secondary } }
                    }
                }
                RowLayout {
                    Layout.fillWidth: true; spacing: 10
                    Text { text: "Temp: " + netState.daemonTempC.toFixed(1) + "°C"; color: root.theme.textSecondary; font.family: "Consolas"; font.pixelSize: 10; Layout.fillWidth: true }
                    Text { text: appState.fps + " FPS  •  " + appState.ramUsageMb.toFixed(0) + " MB"; color: root.theme.primary; font.family: "Consolas"; font.pixelSize: 10 }
                }
            }

            ColumnLayout {
                visible: wHost.wId === "media_mini"
                anchors.fill: parent; anchors.margins: 12; spacing: 8
                RowLayout {
                    Layout.fillWidth: true; spacing: 8
                    Rectangle {
                        Layout.preferredWidth: 36; Layout.preferredHeight: 36; radius: 12; clip: true
                        gradient: Gradient { orientation: Gradient.Horizontal; GradientStop { position: 0.0; color: root.theme.primary } GradientStop { position: 1.0; color: root.theme.secondary } }
                        Image { visible: audioState.hasCover; anchors.fill: parent; source: "image://sfwall/audiocover?v=" + audioState.coverRevision; fillMode: Image.PreserveAspectCrop; smooth: true }
                        LuminaIcon { visible: !audioState.hasCover; anchors.centerIn: parent; name: "audio"; width: 17; height: 17; color: "#FFFFFF" }
                    }
                    ColumnLayout {
                        Layout.fillWidth: true; spacing: 1
                        Text { text: audioState.isPlaying ? audioState.currentTitle : syncState.mediaTitle; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 12; font.weight: Font.Bold; Layout.fillWidth: true; elide: Text.ElideRight }
                        Text { text: audioState.isPlaying ? audioState.currentArtist : syncState.mediaArtist; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 10; Layout.fillWidth: true; elide: Text.ElideRight }
                    }
                }
                RowLayout {
                    Layout.alignment: Qt.AlignHCenter; spacing: 10
                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "prev"; onClicked: { if (audioState.isPlaying || audioState.isPaused) audioState.playPrev(); else syncState.sendMediaAction("PREV"); } }
                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; active: audioState.isPlaying || syncState.mediaPlaying; iconName: (audioState.isPlaying || syncState.mediaPlaying) ? "pause" : "play"; onClicked: { if (audioState.isPlaying || audioState.isPaused) audioState.togglePlayPause(); else syncState.sendMediaAction("PLAY_PAUSE"); } }
                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "next"; onClicked: { if (audioState.isPlaying || audioState.isPaused) audioState.playNext(); else syncState.sendMediaAction("NEXT"); } }
                }
            }

            ColumnLayout {
                visible: wHost.wId === "quick_note"
                anchors.fill: parent; anchors.margins: 12; spacing: 6
                RowLayout {
                    Layout.fillWidth: true; spacing: 6
                    LuminaIcon { name: "note"; width: 15; height: 15; color: root.theme.primary }
                    Text { text: appState.isRtl ? "یادداشت سریع" : "Quick Note"; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 12; font.weight: Font.Bold }
                }
                TextArea {
                    Layout.fillWidth: true; Layout.fillHeight: true
                    text: dexState.quickNoteText
                    color: "#F1F5F9"; font.family: root.theme.fontFamily; font.pixelSize: 11; wrapMode: TextArea.Wrap
                    background: Rectangle { radius: 10; color: Qt.rgba(0, 0, 0, 0.22) }
                    onTextChanged: if (text !== dexState.quickNoteText) dexState.quickNoteText = text
                }
            }

            ColumnLayout {
                visible: wHost.wId === "pomo_widget"
                anchors.fill: parent; anchors.margins: 12; spacing: 6
                RowLayout {
                    Layout.fillWidth: true
                    LuminaIcon { name: "clock"; width: 16; height: 16; color: root.theme.primary }
                    Text { text: appState.isRtl ? "تایمر تمرکز" : "Pomodoro"; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 12; font.weight: Font.Bold; Layout.fillWidth: true }
                    Text { text: dexState.pomodoroText; color: root.theme.primary; font.family: "Consolas"; font.pixelSize: 18; font.weight: Font.Bold }
                }
                RowLayout {
                    Layout.fillWidth: true; spacing: 6
                    LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: dexState.pomodoroRunning; text: dexState.pomodoroRunning ? (appState.isRtl ? "مکث" : "Pause") : (appState.isRtl ? "شروع" : "Start"); onClicked: dexState.togglePomodoro() }
                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "refresh"; onClicked: dexState.resetPomodoro() }
                }
            }

            ColumnLayout {
                visible: wHost.wId === "quick_toggles"
                anchors.fill: parent; anchors.margins: 10; spacing: 6
                GridLayout {
                    Layout.fillWidth: true; Layout.fillHeight: true; columns: 2; columnSpacing: 6; rowSpacing: 6
                    LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: syncState.phoneWifiOn; text: "Wi-Fi"; onClicked: syncState.togglePhoneWifi() }
                    LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: syncState.phoneDndOn; text: "DND"; onClicked: syncState.togglePhoneDnd() }
                    LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: netState.phonePanelOff; text: appState.isRtl ? "صفحه" : "Screen"; onClicked: dexState.togglePhoneScreenFromDex() }
                    LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; text: appState.isRtl ? "کلیپ" : "Clip"; onClicked: syncState.pullPhoneClipboard() }
                }
            }

            ColumnLayout {
                visible: wHost.wId === "clip_card"
                anchors.fill: parent; anchors.margins: 12; spacing: 6
                RowLayout {
                    Layout.fillWidth: true
                    LuminaIcon { name: "clipPull"; width: 15; height: 15; color: root.theme.primary }
                    Text { text: appState.isRtl ? "کلیپ‌بورد دوطرفه" : "Clipboard"; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 12; font.weight: Font.Bold; Layout.fillWidth: true }
                }
                Text { Layout.fillWidth: true; Layout.fillHeight: true; wrapMode: Text.Wrap; elide: Text.ElideRight; text: syncState.clipboardPreview.length > 0 ? syncState.clipboardPreview : (appState.isRtl ? "خالی" : "Empty"); color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 10 }
            }

            ColumnLayout {
                visible: wHost.wId === "daily_quote"
                anchors.fill: parent; anchors.margins: 14; spacing: 4
                Text { Layout.fillWidth: true; wrapMode: Text.Wrap; horizontalAlignment: Text.AlignHCenter; text: appState.isRtl ? "«شب تاریک و بیم موج و گردابی چنین هایل / کجا دانند حال ما سبکباران ساحل‌ها»" : "“Simplicity is the ultimate sophistication.”"; color: "#F8FAFC"; font.family: root.theme.fontFamily; font.pixelSize: 11; font.weight: Font.Medium }
                Text { Layout.fillWidth: true; horizontalAlignment: Text.AlignHCenter; text: appState.isRtl ? "— حافظ شیرازی" : "— SyncFrame Focus"; color: root.theme.primary; font.family: root.theme.fontFamily; font.pixelSize: 9; font.weight: Font.Bold }
            }

            ColumnLayout {
                visible: wHost.wKind === "plugin"
                anchors.fill: parent; anchors.margins: 12; spacing: 6
                RowLayout {
                    Layout.fillWidth: true; spacing: 6
                    LuminaIcon { name: "widgets"; width: 15; height: 15; color: root.theme.primary }
                    Text { text: modelData.title; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 12; font.weight: Font.Bold; Layout.fillWidth: true; elide: Text.ElideRight }
                }
                ColumnLayout {
                    Layout.fillWidth: true; Layout.fillHeight: true; spacing: 4
                    Repeater {
                        model: modelData.items ? modelData.items : []
                        delegate: LuminaButton {
                            required property var modelData
                            Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true
                            text: modelData.label
                            onClicked: dexState.openPluginUrl(modelData.url)
                        }
                    }
                }
            }

            ColumnLayout {
                visible: wHost.wKind === "phone"
                anchors.fill: parent; anchors.margins: 10; spacing: 6
                RowLayout {
                    Layout.fillWidth: true; spacing: 6
                    LuminaIcon { name: "widgets"; width: 14; height: 14; color: root.theme.primary }
                    Text { text: modelData.title; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 11; font.weight: Font.Bold; Layout.fillWidth: true; elide: Text.ElideRight }
                }
                Rectangle {
                    id: phoneWBox
                    Layout.fillWidth: true; Layout.fillHeight: true; radius: 12; color: Qt.rgba(0, 0, 0, 0.26); clip: true
                    Image {
                        anchors.fill: parent; anchors.margins: 4
                        source: modelData.previewKey ? ("image://sfwall/wprev_" + modelData.previewKey + "?v=" + dexState.widgetPreviewRevision) : ""
                        fillMode: Image.PreserveAspectFit; smooth: true
                    }
                    MouseArea {
                        anchors.fill: parent
                        acceptedButtons: Qt.LeftButton
                        cursorShape: Qt.PointingHandCursor
                        onClicked: function(m) {
                            if (phoneWBox.width > 4 && phoneWBox.height > 4) {
                                dexState.tapPhoneWidget(wHost.wId, m.x / phoneWBox.width, m.y / phoneWBox.height);
                            }
                        }
                    }
                }
            }
        }
    }
}
