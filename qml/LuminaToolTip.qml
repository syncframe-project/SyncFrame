import QtQuick
import QtQuick.Controls

ToolTip {
    id: root
    required property var theme
    delay: 240
    timeout: 3200
    padding: 0
    leftPadding: 11
    rightPadding: 11
    topPadding: 6
    bottomPadding: 6

    enter: Transition {
        ParallelAnimation {
            NumberAnimation { property: "opacity"; from: 0.0; to: 1.0; duration: 130; easing.type: Easing.OutCubic }
            NumberAnimation { property: "scale"; from: 0.90; to: 1.0; duration: 150; easing.type: Easing.OutBack }
        }
    }
    exit: Transition {
        NumberAnimation { property: "opacity"; from: 1.0; to: 0.0; duration: 100 }
    }

    contentItem: Text {
        text: root.text
        color: "#F8FAFC"
        font.family: root.theme.fontFamily
        font.pixelSize: 11
        font.weight: Font.Medium
    }

    background: Rectangle {
        radius: root.theme.isLiquidGlass ? 11 : 14
        color: root.theme.isLiquidGlass
            ? Qt.rgba(0.06, 0.075, 0.12, 0.92)
            : root.theme.m3SurfaceContainerHigh
        border.width: 1
        border.color: root.theme.isLiquidGlass
            ? Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.55)
            : root.theme.m3OutlineVariant
    }
}
