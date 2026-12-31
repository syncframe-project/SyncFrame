import QtQuick

Rectangle {
    id: root
    required property var theme
    property int cornerRadius: theme.isLiquidGlass ? 18 : 28

    radius: cornerRadius
    clip: true

    // Frosty Glass: ultra-subtle tint (4%..18% alpha) so Win11 Acrylic blur shines vividly like Win11 Taskbar!
    // Material 3 Expressive: 100% OPAQUE M3 tonal surface (#131218 tinted by Monet primary) with expressive 28px squircle!
    color: theme.isLiquidGlass
        ? Qt.rgba(0.045, 0.058, 0.095, 0.04 + theme.blurLevel * 0.14)
        : theme.m3Surface

    border.width: 1
    border.color: theme.isLiquidGlass
        ? Qt.rgba(1.0, 1.0, 1.0, 0.20)
        : theme.m3OutlineVariant

    Behavior on radius { NumberAnimation { duration: appState.reduceMotion ? 1 : 220; easing.type: Easing.OutCubic } }
    Behavior on color { ColorAnimation { duration: appState.reduceMotion ? 1 : 220; easing.type: Easing.OutCubic } }
    Behavior on border.color { ColorAnimation { duration: appState.reduceMotion ? 1 : 220; easing.type: Easing.OutCubic } }

    // Frosted Glass ONLY: subtle luminous top glass rim (hidden in Material 3!)
    Rectangle {
        visible: root.theme.isLiquidGlass
        anchors.top: parent.top; anchors.left: parent.left; anchors.right: parent.right
        height: 46
        gradient: Gradient {
            GradientStop { position: 0.0; color: Qt.rgba(1.0, 1.0, 1.0, 0.07) }
            GradientStop { position: 1.0; color: "transparent" }
        }
    }

    // Frosty Glass ONLY: chromatic Monet top edge sheen
    Rectangle {
        visible: root.theme.isLiquidGlass
        anchors.top: parent.top; anchors.left: parent.left; anchors.right: parent.right
        height: 2; opacity: 0.65
        gradient: Gradient {
            orientation: Gradient.Horizontal
            GradientStop { position: 0.0; color: "transparent" }
            GradientStop { position: 0.25; color: root.theme.primary }
            GradientStop { position: 0.75; color: root.theme.secondary }
            GradientStop { position: 1.0; color: "transparent" }
        }
    }
}
