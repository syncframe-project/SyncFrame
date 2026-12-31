import QtQuick
import QtQuick.Layouts

Item {
    id: root

    required property Item backdropTarget
    required property var theme
    required property var motion
    property string activeSheet: ""
    signal toggleSheet(string name)

    implicitHeight: 54
    implicitWidth: Math.min(parent ? parent.width - 36 : 980, barRow.implicitWidth + 28)

    Behavior on implicitWidth {
        enabled: !root.motion.reduced
        SpringAnimation { spring: root.motion.jellySpring; damping: root.motion.jellyDamping; mass: 0.62 }
    }

    LuminaSurface {
        anchors.fill: parent
        backdropTarget: root.backdropTarget
        theme: root.theme
        radius: root.theme.isLiquidGlass ? 27 : 20
        accentColor: root.theme.primary
    }

    RowLayout {
        id: barRow
        anchors.fill: parent
        anchors.leftMargin: 14
        anchors.rightMargin: 14
        spacing: 8

        // Live Monet dual-tone orb indicator with gentle breathing pulse
        Rectangle {
            Layout.preferredWidth: 12
            Layout.preferredHeight: 12
            radius: 6
            gradient: Gradient {
                orientation: Gradient.Horizontal
                GradientStop { position: 0.0; color: appState.primaryColor }
                GradientStop { position: 1.0; color: appState.secondaryColor }
            }
            SequentialAnimation on scale {
                running: appState.lightMotion && !appState.reduceMotion
                loops: Animation.Infinite
                NumberAnimation { from: 0.92; to: 1.12; duration: 1400; easing.type: Easing.InOutSine }
                NumberAnimation { from: 1.12; to: 0.92; duration: 1400; easing.type: Easing.InOutSine }
            }
        }

        // Hardware Telemetry Pill (FPS | RAM | GPU RHI)
        Rectangle {
            Layout.preferredHeight: 30
            Layout.preferredWidth: telemetryTxt.implicitWidth + 18
            radius: 15
            color: Qt.rgba(0, 0, 0, 0.34)
            border.width: 1
            border.color: Qt.rgba(1, 1, 1, 0.10)

            Text {
                id: telemetryTxt
                anchors.centerIn: parent
                text: appState.fps + " FPS  •  " + appState.ramUsageMb.toFixed(1) + " MB  •  " + appState.rhiBackend
                color: root.theme.textSecondary
                font.family: "Consolas"
                font.pixelSize: 11
                font.weight: Font.Medium
            }
        }

        Rectangle {
            Layout.preferredWidth: 1
            Layout.preferredHeight: 22
            color: Qt.rgba(1, 1, 1, 0.14)
        }

        LuminaButton {
            theme: root.theme
            motion: root.motion
            compact: true
            iconGlyph: "✦"
            text: appState.isRtl ? "استودیوی والپیپر" : "Wallpaper Studio"
            active: root.activeSheet === "wallpaper"
            onClicked: root.toggleSheet("wallpaper")
        }

        LuminaButton {
            theme: root.theme
            motion: root.motion
            compact: true
            iconGlyph: "◈"
            text: appState.isLiquidGlass
                ? (appState.isRtl ? "شیشه مایع" : "Liquid Glass")
                : "Material 3"
            active: true
            onClicked: appState.toggleDesignMode()
        }

        LuminaButton {
            theme: root.theme
            motion: root.motion
            compact: true
            text: appState.isRtl ? "FA" : "EN"
            onClicked: appState.toggleLanguage()
        }

        LuminaButton {
            theme: root.theme
            motion: root.motion
            compact: true
            iconGlyph: "⚙"
            text: appState.isRtl ? "تنظیمات" : "Settings"
            active: root.activeSheet === "settings"
            onClicked: root.toggleSheet("settings")
        }
    }
}
