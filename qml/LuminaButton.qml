import QtQuick

Item {
    id: root

    required property var theme
    property string text: ""
    property string iconGlyph: ""
    property bool active: false
    property bool compact: false
    signal clicked()

    implicitHeight: compact ? 32 : 38
    implicitWidth: Math.max(compact ? 64 : 88, labelRow.implicitWidth + (compact ? 22 : 28))

    scale: ma.pressed ? 0.94 : (ma.containsMouse ? 1.03 : 1.0)
    Behavior on scale {
        SpringAnimation { spring: 6.5; damping: 0.42; mass: 0.6 }
    }

    Rectangle {
        anchors.fill: parent
        radius: root.theme.isLiquidGlass ? height / 2 : 13
        color: root.active
            ? root.theme.primaryContainer
            : (ma.containsMouse ? Qt.rgba(1, 1, 1, 0.12) : Qt.rgba(1, 1, 1, 0.06))
        border.width: root.active ? 1.3 : 1.0
        border.color: root.active
            ? Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.85)
            : (ma.containsMouse ? Qt.rgba(1, 1, 1, 0.28) : Qt.rgba(1, 1, 1, 0.12))

        Behavior on color { ColorAnimation { duration: 150 } }
        Behavior on border.color { ColorAnimation { duration: 150 } }

        Row {
            id: labelRow
            anchors.centerIn: parent
            spacing: root.iconGlyph.length > 0 && root.text.length > 0 ? 6 : 0

            Text {
                visible: root.iconGlyph.length > 0
                text: root.iconGlyph
                color: root.active ? "#FFFFFF" : root.theme.primary
                font.pixelSize: root.compact ? 12 : 13
                anchors.verticalCenter: parent.verticalCenter
            }

            Text {
                visible: root.text.length > 0
                text: root.text
                color: root.active ? "#FFFFFF" : root.theme.textPrimary
                font.family: root.theme.fontFamily
                font.pixelSize: root.compact ? 11.5 : 12.5
                font.weight: root.active ? Font.DemiBold : Font.Medium
                anchors.verticalCenter: parent.verticalCenter
            }
        }
    }

    MouseArea {
        id: ma
        anchors.fill: parent
        hoverEnabled: true
        cursorShape: Qt.PointingHandCursor
        onClicked: root.clicked()
    }
}
