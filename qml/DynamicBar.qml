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

    implicitHeight: 54
    implicitWidth: Math.min(parent ? parent.width - 36 : 1080, barRow.implicitWidth + 28)
    Behavior on implicitWidth { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.jellySpring; damping: root.motion.jellyDamping; mass: 0.62 } }

    LuminaSurface {
        anchors.fill: parent
        backdropTarget: root.backdropTarget; sharedBackdrop: root.sharedBackdrop; theme: root.theme
        radius: root.theme.isLiquidGlass ? 27 : 20; accentColor: root.theme.primary
    }

    RowLayout {
        id: barRow
        anchors.fill: parent; anchors.leftMargin: 14; anchors.rightMargin: 14; spacing: 8

        Rectangle {
            Layout.preferredWidth: 12; Layout.preferredHeight: 12; radius: 6
            gradient: Gradient { orientation: Gradient.Horizontal; GradientStop { position: 0.0; color: appState.primaryColor } GradientStop { position: 1.0; color: appState.secondaryColor } }
            SequentialAnimation on scale {
                running: appState.lightMotion && appState.graphicsMode === "High"
                loops: Animation.Infinite
                NumberAnimation { from: 0.92; to: 1.12; duration: 1400; easing.type: Easing.InOutSine }
                NumberAnimation { from: 1.12; to: 0.92; duration: 1400; easing.type: Easing.InOutSine }
            }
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

        LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconGlyph: netState.isConnected ? "●" : "◎"; text: appState.isRtl ? "اتصال گوشی" : "Connect"; active: root.activeSheet === "connect" || netState.isConnected; onClicked: root.toggleSheet("connect") }
        LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconGlyph: "✦"; text: appState.isRtl ? "والپیپر" : "Wallpaper"; active: root.activeSheet === "wallpaper"; onClicked: root.toggleSheet("wallpaper") }
        LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconGlyph: "◈"; text: appState.isLiquidGlass ? (appState.isRtl ? "شیشه مایع" : "Liquid Glass") : "Material 3"; active: true; onClicked: appState.toggleDesignMode() }
        LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: appState.isRtl ? "فارسی" : "EN"; onClicked: appState.toggleLanguage() }
        LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconGlyph: "⚙"; text: appState.isRtl ? "تنظیمات" : "Settings"; active: root.activeSheet === "settings"; onClicked: root.toggleSheet("settings") }
    }
}
