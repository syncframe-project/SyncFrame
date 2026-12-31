import QtQuick

Rectangle {
    id: root
    required property var theme
    property int cornerRadius: 18

    radius: cornerRadius
    clip: true

    // Frosty Glass: translucent dark obsidian layer letting real Win11 Acrylic blur shine cleanly through!
    // Material 3 Expressive: 100% OPAQUE (alpha = 1.0) rich tonal surface — zero background bleed!
    color: theme.isLiquidGlass
        ? Qt.rgba(0.045, 0.055, 0.088, 0.18 + theme.blurLevel * 0.24)
        : Qt.tint(Qt.rgba(0.090, 0.095, 0.125, 1.0), Qt.rgba(theme.primary.r, theme.primary.g, theme.primary.b, 0.10))

    border.width: 1
    border.color: theme.isLiquidGlass
        ? Qt.rgba(1.0, 1.0, 1.0, 0.18)
        : Qt.rgba(theme.primary.r, theme.primary.g, theme.primary.b, 0.36)

    Behavior on color { ColorAnimation { duration: appState.reduceMotion ? 1 : 220; easing.type: Easing.OutCubic } }
    Behavior on border.color { ColorAnimation { duration: appState.reduceMotion ? 1 : 220; easing.type: Easing.OutCubic } }

    // Luminous top glass sheen (matches DeX Frosty Glass rim!)
    Rectangle {
        visible: root.theme.isLiquidGlass
        anchors.top: parent.top; anchors.left: parent.left; anchors.right: parent.right
        height: 44
        gradient: Gradient {
            GradientStop { position: 0.0; color: Qt.rgba(1.0, 1.0, 1.0, 0.06) }
            GradientStop { position: 1.0; color: "transparent" }
        }
    }

    // Subtle Monet chromatic accent edge along top border
    Rectangle {
        anchors.top: parent.top; anchors.left: parent.left; anchors.right: parent.right
        height: 2; opacity: 0.55
        gradient: Gradient {
            orientation: Gradient.Horizontal
            GradientStop { position: 0.0; color: "transparent" }
            GradientStop { position: 0.30; color: root.theme.primary }
            GradientStop { position: 0.70; color: root.theme.secondary }
            GradientStop { position: 1.0; color: "transparent" }
        }
    }
}
