import QtQuick
import QtQuick.Layouts

Item {
    id: root
    required property Item backdropTarget
    required property var sharedBackdrop
    required property var theme
    required property var motion
    property string activeSheet: ""
    signal toggleSheet(string name)
    signal returnHomeRequested()

    implicitHeight: 54
    implicitWidth: Math.min(parent ? parent.width - 36 : 1140, barRow.implicitWidth + 28)
    Behavior on implicitWidth { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.jellySpring; damping: root.motion.jellyDamping; mass: 0.62 } }

    LuminaSurface {
        anchors.fill: parent
        backdropTarget: root.backdropTarget; sharedBackdrop: root.sharedBackdrop; theme: root.theme
        radius: root.theme.isLiquidGlass ? 27 : 20; accentColor: root.theme.primary
    }

    RowLayout {
        id: barRow
        anchors.fill: parent; anchors.leftMargin: 14; anchors.rightMargin: 14; spacing: 7

        LuminaButton {
            theme: root.theme; motion: root.motion; compact: true; iconGlyph: "⌂"
            text: appState.isRtl ? "خانه" : "Home"
            onClicked: root.returnHomeRequested()
        }

        Rectangle {
            Layout.preferredHeight: 30
            Layout.preferredWidth: telemetryTxt.implicitWidth + 18
            radius: 15; color: Qt.rgba(0, 0, 0, 0.34); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)
            Text {
                id: telemetryTxt; anchors.centerIn: parent; LayoutMirroring.enabled: false
                text: appState.fps + " FPS  •  " + appState.ramUsageMb.toFixed(1) + " MB  •  " + appState.graphicsMode
                color: root.theme.textSecondary; font.family: "Consolas"; font.pixelSize: 11; font.weight: Font.Medium
            }
        }

        Rectangle { Layout.preferredWidth: 1; Layout.preferredHeight: 22; color: Qt.rgba(1, 1, 1, 0.14) }

        LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconGlyph: netState.daemonRunning ? "●" : "◎"; text: appState.isRtl ? "اتصال و دیمن" : "Connect"; active: root.activeSheet === "connect" || netState.isConnected; onClicked: root.toggleSheet("connect") }
        LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconGlyph: "✦"; text: appState.isRtl ? "والپیپر" : "Wallpaper"; active: root.activeSheet === "wallpaper"; onClicked: root.toggleSheet("wallpaper") }
        LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconGlyph: "◈"; text: appState.isLiquidGlass ? (appState.isRtl ? "فراستی گلس" : "Frosty Glass") : "Material 3"; active: true; onClicked: appState.toggleDesignMode() }
        LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: appState.isRtl ? "فارسی" : "EN"; onClicked: appState.toggleLanguage() }
        LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconGlyph: "⚙"; text: appState.isRtl ? "تنظیمات" : "Settings"; active: root.activeSheet === "settings"; onClicked: root.toggleSheet("settings") }
    }
}
