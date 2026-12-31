import QtQuick
Item {
    id: root
    required property var theme
    required property var motion
    property var options: []
    property int selectedIndex: 0
    signal selected(int index)

    readonly property int optCount: Math.max(2, options ? options.length : 2)
    readonly property int visualIndex: root.LayoutMirroring.enabled
        ? Math.max(0, Math.min(optCount - 1, (optCount - 1) - selectedIndex))
        : Math.max(0, Math.min(optCount - 1, selectedIndex))

    implicitHeight: 38
    implicitWidth: 340

    Rectangle {
        anchors.fill: parent
        radius: root.theme.isLiquidGlass ? height * 0.5 : 14
        color: Qt.rgba(0, 0, 0, 0.30)
        border.width: 1
        border.color: Qt.rgba(1, 1, 1, 0.12)
        Behavior on radius { NumberAnimation { duration: root.motion.opticalFadeMs } }

        Rectangle {
            readonly property real pad: 3
            readonly property real slotW: Math.max(10, (parent.width - pad * 2) / root.optCount)
            y: pad; height: parent.height - pad * 2; width: slotW
            x: pad + root.visualIndex * slotW
            radius: root.theme.isLiquidGlass ? height * 0.5 : 11
            color: root.theme.primaryContainer
            border.width: 2
            border.color: Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.85)
            Behavior on x { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.jellySpring; damping: root.motion.jellyDamping; mass: root.motion.jellyMass } }
            Behavior on radius { NumberAnimation { duration: root.motion.opticalFadeMs } }
            Behavior on color { ColorAnimation { duration: root.motion.opticalColorMs } }
            Behavior on border.color { ColorAnimation { duration: root.motion.opticalColorMs } }
        }

        Row {
            anchors.fill: parent
            Repeater {
                model: root.options
                delegate: Item {
                    required property var modelData
                    required property int index
                    width: parent.width / root.optCount
                    height: parent.height
                    Text {
                        anchors.centerIn: parent
                        text: modelData
                        color: root.selectedIndex === index ? "#FFFFFF" : root.theme.textSecondary
                        font.family: root.theme.fontFamily
                        font.pixelSize: 11
                        font.weight: root.selectedIndex === index ? Font.DemiBold : Font.Normal
                        Behavior on color { ColorAnimation { duration: root.motion.opticalColorMs } }
                    }
                    MouseArea { anchors.fill: parent; cursorShape: Qt.PointingHandCursor; onClicked: root.selected(index) }
                }
            }
        }
    }
}
