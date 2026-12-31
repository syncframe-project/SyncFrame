import QtQuick
import QtQuick.Layouts

Item {
    id: root

    required property Item backdropTarget
    required property var theme
    signal openSheet(string name)

    width: 248
    height: deckCol.implicitHeight + 28

    LuminaSurface {
        anchors.fill: parent
        backdropTarget: root.backdropTarget
        theme: root.theme
        radius: root.theme.cornerCard
        accentColor: root.theme.primary
    }

    ColumnLayout {
        id: deckCol
        anchors.fill: parent
        anchors.margins: 14
        spacing: 8

        RowLayout {
            Layout.fillWidth: true
            Text {
                text: appState.isRtl ? "مرکز فرمان SyncFrame 2.0" : "SyncFrame 2.0 Deck"
                color: root.theme.textPrimary
                font.family: root.theme.fontFamily
                font.pixelSize: 13
                font.weight: Font.Bold
                Layout.fillWidth: true
            }
            Rectangle {
                implicitWidth: badgeTxt.implicitWidth + 12
                implicitHeight: 20
                radius: 10
                color: root.theme.primaryContainer
                Text {
                    id: badgeTxt
                    anchors.centerIn: parent
                    text: appState.isRtl ? "فاز ۰" : "Phase 0"
                    color: "#FFFFFF"
                    font.family: root.theme.fontFamily
                    font.pixelSize: 10
                    font.weight: Font.Bold
                }
            }
        }

        Repeater {
            model: [
                { id: "wallpaper", icon: "✦", fa: "استودیوی کریستال 4K", en: "4K Crystal Studio",  phase: "P0", ready: true  },
                { id: "dex",       icon: "⊞", fa: "دسکتاپ DeX و ویجت‌ها", en: "DeX & Widgets",      phase: "P5", ready: false },
                { id: "mirror",    icon: "📱", fa: "آینه و Magic Input",  en: "Mirror & Magic",     phase: "P3", ready: false },
                { id: "audio",     icon: "♫", fa: "استودیوی صوتی WASAPI", en: "WASAPI Audio",       phase: "P6", ready: false },
                { id: "webcam",    icon: "◉", fa: "وب‌کم مجازی گوشی",    en: "Virtual Webcam",     phase: "P4", ready: false },
                { id: "sync",      icon: "⇄", fa: "سینک، فایل و کلیپ‌بورد", en: "Sync Hub & STP/3", phase: "P4", ready: false },
                { id: "settings",  icon: "⚙", fa: "طراحی و عیب‌یابی",    en: "Design & Telemetry", phase: "P0", ready: true  }
            ]

            delegate: Rectangle {
                required property var modelData
                Layout.fillWidth: true
                Layout.preferredHeight: 36
                radius: root.theme.isLiquidGlass ? 13 : 11
                color: itemMa.containsMouse
                    ? Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.22)
                    : Qt.rgba(1, 1, 1, modelData.ready ? 0.06 : 0.025)
                border.width: 1
                border.color: modelData.ready
                    ? Qt.rgba(1, 1, 1, 0.14)
                    : Qt.rgba(1, 1, 1, 0.05)

                scale: itemMa.pressed ? 0.96 : 1.0
                Behavior on scale { SpringAnimation { spring: 7.0; damping: 0.45 } }

                RowLayout {
                    anchors.fill: parent
                    anchors.leftMargin: 10
                    anchors.rightMargin: 10
                    spacing: 8

                    Text {
                        text: modelData.icon
                        color: modelData.ready ? root.theme.primary : root.theme.textSecondary
                        font.pixelSize: 13
                    }
                    Text {
                        text: appState.isRtl ? modelData.fa : modelData.en
                        color: modelData.ready ? root.theme.textPrimary : root.theme.textSecondary
                        font.family: root.theme.fontFamily
                        font.pixelSize: 11.5
                        font.weight: modelData.ready ? Font.DemiBold : Font.Normal
                        Layout.fillWidth: true
                        elide: Text.ElideRight
                    }
                    Rectangle {
                        implicitWidth: 28
                        implicitHeight: 18
                        radius: 9
                        color: modelData.ready
                            ? Qt.rgba(0.06, 0.72, 0.50, 0.28)
                            : Qt.rgba(1, 1, 1, 0.08)
                        Text {
                            anchors.centerIn: parent
                            text: modelData.ready ? (appState.isRtl ? "فعال" : "LIVE") : modelData.phase
                            color: modelData.ready ? "#6EE7B7" : root.theme.textSecondary
                            font.pixelSize: 9.5
                            font.weight: Font.Bold
                        }
                    }
                }

                MouseArea {
                    id: itemMa
                    anchors.fill: parent
                    hoverEnabled: true
                    cursorShape: Qt.PointingHandCursor
                    onClicked: {
                        if (modelData.ready) {
                            root.openSheet(modelData.id);
                        } else {
                            appState.showToast(appState.isRtl
                                ? ("ماژول «" + modelData.fa + "» طبق نقشه راه در " + modelData.phase + " پیاده‌سازی می‌شود.")
                                : (modelData.en + " is scheduled in " + modelData.phase + " of the Roadmap."));
                        }
                    }
                }
            }
        }
    }
}
