import QtQuick

Rectangle {
    id: root
    required property var theme
    property int cornerRadius: 16

    radius: cornerRadius
    clip: true

    // In Frosty Glass mode: semi-transparent obsidian tint so real Win11 Acrylic blur shines through cleanly!
    // In Material 3 Expressive mode: rich opaque tonal container tinted by Monet primary!
    color: theme.isLiquidGlass
        ? Qt.rgba(0.055, 0.065, 0.100, 0.72)
        : Qt.tint(Qt.rgba(0.092, 0.096, 0.125, 0.98), Qt.rgba(theme.primary.r, theme.primary.g, theme.primary.b, 0.10))

    border.width: 1
    border.color: theme.isLiquidGlass
        ? Qt.rgba(1.0, 1.0, 1.0, 0.14)
        : Qt.rgba(theme.primary.r, theme.primary.g, theme.primary.b, 0.34)

    Behavior on color { ColorAnimation { duration: appState.reduceMotion ? 1 : 220; easing.type: Easing.OutCubic } }
    Behavior on border.color { ColorAnimation { duration: appState.reduceMotion ? 1 : 220; easing.type: Easing.OutCubic } }

    // Subtle top Monet ambient glow bar
    Rectangle {
        anchors.top: parent.top
        anchors.left: parent.left
        anchors.right: parent.right
        height: 2
        opacity: 0.45
        gradient: Gradient {
            orientation: Gradient.Horizontal
            GradientStop { position: 0.0; color: "transparent" }
            GradientStop { position: 0.35; color: root.theme.primary }
            GradientStop { position: 0.65; color: root.theme.secondary }
            GradientStop { position: 1.0; color: "transparent" }
        }
    }
}
