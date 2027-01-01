import QtQuick

Rectangle {
    id: root
    required property var theme
    property int cornerRadius: theme.isLiquidGlass ? 16 : 26

    radius: cornerRadius
    clip: true

    color: theme.isLiquidGlass
        ? Qt.rgba(0.05, 0.065, 0.105, 0.02 + theme.blurLevel * 0.24)
        : theme.m3Surface

    border.width: 1
    border.color: theme.isLiquidGlass
        ? Qt.rgba(1.0, 1.0, 1.0, 0.16)
        : theme.m3OutlineVariant

    Behavior on radius { NumberAnimation { duration: appState.reduceMotion ? 1 : 200; easing.type: Easing.OutCubic } }
    Behavior on color { ColorAnimation { duration: appState.reduceMotion ? 1 : 200; easing.type: Easing.OutCubic } }
    Behavior on border.color { ColorAnimation { duration: appState.reduceMotion ? 1 : 200; easing.type: Easing.OutCubic } }

    Rectangle {
        visible: root.theme.isLiquidGlass
        anchors.top: parent.top; anchors.left: parent.left; anchors.right: parent.right
        height: 40
        gradient: Gradient {
            GradientStop { position: 0.0; color: Qt.rgba(1.0, 1.0, 1.0, 0.06) }
            GradientStop { position: 1.0; color: "transparent" }
        }
    }

    Rectangle {
        visible: root.theme.isLiquidGlass
        anchors.top: parent.top; anchors.left: parent.left; anchors.right: parent.right
        height: 2; opacity: 0.55
        gradient: Gradient {
            orientation: Gradient.Horizontal
            GradientStop { position: 0.0; color: "transparent" }
            GradientStop { position: 0.28; color: root.theme.primary }
            GradientStop { position: 0.72; color: root.theme.secondary }
            GradientStop { position: 1.0; color: "transparent" }
        }
    }
}
