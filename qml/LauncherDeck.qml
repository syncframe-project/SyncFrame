import QtQuick
import QtQuick.Layouts

Item {
    id: root

    required property Item backdropTarget
    required property var theme
    required property var motion
    property bool entered: false
    signal openSheet(string name)

    width: 252
    height: deckCol.implicitHeight + 28

    opacity: entered ? 1.0 : 0.0
    transform: Translate {
        x: root.entered ? 0.0 : (appState.isRtl ? 26.0 : -26.0)
        Behavior on x {
            enabled: !root.motion.reduced
            SpringAnimation { spring: root.motion.jellySpring; damping: root.motion.jellyDamping; mass: 0.72 }
        }
    }
    Behavior on opacity { NumberAnimation { duration: root.motion.opticalFadeMs; easing.type: Easing.OutCubic } }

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
        spacing: 7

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
                { id: "settings",  icon: "⚙", fa: "طراحی، انیمیشن و رم",  en: "Design & Telemetry", phase: "P0", ready: true  }
            ]

            delegate: StaggeredReveal {
                required property var modelData
                required property int index
                motion: root.motion
                active: root.entered
                orderIndex: index + 1
                Layout.fillWidth: true
                Layout.preferredHeight: 36

                Rectangle {
                    id: deckCard
                    anchors.fill: parent
                    clip: true
                    radius: root.theme.isLiquidGlass ? 13 : 11
                    color: itemMa.containsMouse
                        ? Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.22)
                        : Qt.rgba(1, 1, 1, modelData.ready ? 0.06 : 0.025)
                    border.width: 1
                    border.color: modelData.ready
                        ? (itemMa.containsMouse ? Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.65) : Qt.rgba(1, 1, 1, 0.14))
                        : Qt.rgba(1, 1, 1, 0.05)

                    Behavior on color { ColorAnimation { duration: root.motion.opticalColorMs } }
                    Behavior on border.color { ColorAnimation { duration: root.motion.opticalColorMs } }

                    transform: Scale {
                        origin.x: deckCard.width * 0.5
                        origin.y: deckCard.height * 0.5
                        xScale: itemMa.pressed ? 0.95 : (itemMa.containsMouse ? 1.02 : 1.0)
                        yScale: itemMa.pressed ? 0.92 : (itemMa.containsMouse ? 1.02 : 1.0)
                        Behavior on xScale { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.buttonSpring; damping: root.motion.buttonDamping } }
                        Behavior on yScale { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.buttonSpring; damping: root.motion.buttonDamping } }
                    }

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
}
