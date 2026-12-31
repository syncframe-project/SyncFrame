import QtQuick

Item {
    id: root

    required property var theme
    required property var motion
    property string leftText: ""
    property string rightText: ""
    property int selectedIndex: 0
    signal selected(int index)

    implicitHeight: 38
    implicitWidth: 320

    Rectangle {
        anchors.fill: parent
        radius: root.theme.isLiquidGlass ? height * 0.5 : 14
        color: Qt.rgba(0, 0, 0, 0.30)
        border.width: 1
        border.color: Qt.rgba(1, 1, 1, 0.12)

        Behavior on radius { NumberAnimation { duration: root.motion.opticalFadeMs } }

        // Elastic sliding pill indicator
        Rectangle {
            id: pill
            readonly property real pad: 3
            readonly property real slotW: Math.max(10, (parent.width - pad * 2) * 0.5)
            y: pad
            height: parent.height - pad * 2
            width: slotW
            x: root.selectedIndex === 0 ? pad : (pad + slotW)
            radius: root.theme.isLiquidGlass ? height * 0.5 : 11
            color: root.theme.primaryContainer
            border.width: 1.3
            border.color: Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.85)

            Behavior on x {
                enabled: !root.motion.reduced
                SpringAnimation {
                    spring: root.motion.jellySpring
                    damping: root.motion.jellyDamping
                    mass: root.motion.jellyMass
                }
            }
            Behavior on radius { NumberAnimation { duration: root.motion.opticalFadeMs } }
            Behavior on color { ColorAnimation { duration: root.motion.opticalColorMs } }
            Behavior on border.color { ColorAnimation { duration: root.motion.opticalColorMs } }
        }

        Row {
            anchors.fill: parent
            Item {
                width: parent.width * 0.5
                height: parent.height
                Text {
                    anchors.centerIn: parent
                    text: root.leftText
                    color: root.selectedIndex === 0 ? "#FFFFFF" : root.theme.textSecondary
                    font.family: root.theme.fontFamily
                    font.pixelSize: 11.5
                    font.weight: root.selectedIndex === 0 ? Font.DemiBold : Font.Normal
                    Behavior on color { ColorAnimation { duration: root.motion.opticalColorMs } }
                }
                MouseArea {
                    anchors.fill: parent
                    cursorShape: Qt.PointingHandCursor
                    onClicked: root.selected(0)
                }
            }
            Item {
                width: parent.width * 0.5
                height: parent.height
                Text {
                    anchors.centerIn: parent
                    text: root.rightText
                    color: root.selectedIndex === 1 ? "#FFFFFF" : root.theme.textSecondary
                    font.family: root.theme.fontFamily
                    font.pixelSize: 11.5
                    font.weight: root.selectedIndex === 1 ? Font.DemiBold : Font.Normal
                    Behavior on color { ColorAnimation { duration: root.motion.opticalColorMs } }
                }
                MouseArea {
                    anchors.fill: parent
                    cursorShape: Qt.PointingHandCursor
                    onClicked: root.selected(1)
                }
            }
        }
    }
}
