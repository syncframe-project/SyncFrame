import QtQuick
import QtQuick.Controls
import QtQuick.Layouts

Item {
    id: root
    required property Item backdropTarget
    required property var sharedBackdrop
    required property var theme
    required property var motion

    LayoutMirroring.enabled: false
    LayoutMirroring.childrenInherit: true

    Repeater {
        model: dexState.activeDesktopWidgets
        delegate: Item {
            id: wHost
            required property var modelData
            property string wId: modelData.id
            property string wKind: modelData.kind

            width: wId === "neon_clock" ? 336 : (wId === "jalali_cal" ? 290 : 284)
            height: wId === "neon_clock" ? 162 : (wId === "jalali_cal" ? 246 : (wId === "quick_note" ? 154 : (wId === "telemetry" ? 128 : 112)))

            x: Math.max(110, Math.min(root.width - width - 18, modelData.nx * root.width))
            y: Math.max(16, Math.min(root.height - height - 86, modelData.ny * root.height))

            onXChanged: wSurface.syncBackdropRect()
            onYChanged: wSurface.syncBackdropRect()

            LuminaSurface {
                id: wSurface
                anchors.fill: parent
                backdropTarget: root.backdropTarget
                sharedBackdrop: root.sharedBackdrop
                theme: root.theme
                radius: root.theme.isLiquidGlass ? 20 : 26
                accentColor: root.theme.primary
            }

            // Drag handle (whole card background)
            MouseArea {
                id: dragMa
                anchors.fill: parent
                hoverEnabled: true
                drag.target: wHost
                drag.minimumX: 100
                drag.maximumX: Math.max(100, root.width - wHost.width - 14)
                drag.minimumY: 14
                drag.maximumY: Math.max(14, root.height - wHost.height - 84)
                onReleased: {
                    if (root.width > 10 && root.height > 10) {
                        dexState.moveDesktopWidget(wHost.wId, wHost.x / root.width, wHost.y / root.height);
                    }
                }
            }

            // Hover Remove Badge (Top-Right)
            Rectangle {
                z: 20
                anchors.top: parent.top; anchors.right: parent.right; anchors.margins: 8
                width: 22; height: 22; radius: 11
                color: rmMa.containsMouse ? "#DC2626" : Qt.rgba(0, 0, 0, 0.45)
                opacity: (dragMa.containsMouse || rmMa.containsMouse) ? 1.0 : 0.0
                Behavior on opacity { NumberAnimation { duration: 140 } }
                LuminaIcon { anchors.centerIn: parent; name: "close"; width: 11; height: 11; color: "#FFFFFF" }
                MouseArea { id: rmMa; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: dexState.removeDesktopWidget(wHost.wId) }
            }

            // WIDGET 1: BESPOKE NEON DIGITAL CLOCK
            DexNeonClockWidget {
                visible: wHost.wId === "neon_clock"
                anchors.fill: parent
                theme: root.theme; motion: root.motion
            }

            // WIDGET 2: DUAL JALALI / GREGORIAN CALENDAR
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

            // WIDGET 3: DEVICE TELEMETRY (Phone Battery + Thermal + PC RAM/FPS)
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

            // WIDGET 4: DESKTOP MEDIA PLAYER (Always LTR!)
            ColumnLayout {
                visible: wHost.wId === "media_mini"
                anchors.fill: parent; anchors.margins: 12; spacing: 8
                RowLayout {
                    Layout.fillWidth: true; spacing: 8
                    Rectangle {
                        Layout.preferredWidth: 34; Layout.preferredHeight: 34; radius: 12
                        gradient: Gradient { orientation: Gradient.Horizontal; GradientStop { position: 0.0; color: root.theme.primary } GradientStop { position: 1.0; color: root.theme.secondary } }
                        LuminaIcon { anchors.centerIn: parent; name: "audio"; width: 17; height: 17; color: "#FFFFFF" }
                    }
                    ColumnLayout {
                        Layout.fillWidth: true; spacing: 1
                        Text { text: syncState.mediaTitle; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 12; font.weight: Font.Bold; Layout.fillWidth: true; elide: Text.ElideRight }
                        Text { visible: syncState.mediaArtist.length > 0; text: syncState.mediaArtist; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 10; Layout.fillWidth: true; elide: Text.ElideRight }
                    }
                }
                RowLayout {
                    Layout.alignment: Qt.AlignHCenter; spacing: 10
                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "prev"; onClicked: syncState.sendMediaAction("PREV") }
                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; active: syncState.mediaPlaying; iconName: syncState.mediaPlaying ? "pause" : "play"; onClicked: syncState.sendMediaAction("PLAY_PAUSE") }
                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "next"; onClicked: syncState.sendMediaAction("NEXT") }
                }
            }

            // WIDGET 5: PERSISTENT QUICK STICKY NOTE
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

            // WIDGET 6: REAL ANDROID PHONE WIDGET BRIDGE CARD
            ColumnLayout {
                visible: wHost.wKind === "phone"
                anchors.fill: parent; anchors.margins: 12; spacing: 6
                RowLayout {
                    Layout.fillWidth: true; spacing: 8
                    LuminaIcon { name: "widgets"; width: 16; height: 16; color: root.theme.primary }
                    Text { text: modelData.title; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 12; font.weight: Font.Bold; Layout.fillWidth: true; elide: Text.ElideRight }
                }
                Text {
                    Layout.fillWidth: true; Layout.fillHeight: true; wrapMode: Text.Wrap
                    text: appState.isRtl ? "ویجت متصل به گوشی اندروید (SyncFrame Link 2.0)" : "Hosted Android Phone Widget (SyncFrame Link 2.0)"
                    color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 10
                }
            }
        }
    }
}
