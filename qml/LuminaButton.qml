import QtQuick

Item {
    id: root

    required property var theme
    required property var motion
    property string text: ""
    property string iconGlyph: ""
    property bool active: false
    property bool compact: false
    signal clicked()

    implicitHeight: compact ? 32 : 38
    implicitWidth: Math.max(compact ? 64 : 88, labelRow.implicitWidth + (compact ? 22 : 28))

    property real targetScaleX: ma.pressed ? 0.94 : (ma.containsMouse ? 1.03 : 1.0)
    property real targetScaleY: ma.pressed ? 0.90 : (ma.containsMouse ? 1.03 : 1.0)

    transform: Scale {
        id: jellyScale
        origin.x: root.width * 0.5
        origin.y: root.height * 0.5
        xScale: root.targetScaleX
        yScale: root.targetScaleY

        Behavior on xScale {
            enabled: !root.motion.reduced
            SpringAnimation { spring: root.motion.buttonSpring; damping: root.motion.buttonDamping; mass: 0.58 }
        }
        Behavior on yScale {
            enabled: !root.motion.reduced
            SpringAnimation { spring: root.motion.buttonSpring; damping: root.motion.buttonDamping; mass: 0.55 }
        }
    }

    Rectangle {
        id: pillBg
        anchors.fill: parent
        clip: true
        // Expressive shape morph on press: slightly softer pill in Liquid Glass, rounder in Material 3
        radius: root.theme.isLiquidGlass
            ? (ma.pressed ? height * 0.38 : height * 0.5)
            : (ma.pressed ? height * 0.48 : 13)
        color: root.active
            ? root.theme.primaryContainer
            : (ma.containsMouse ? Qt.rgba(1, 1, 1, 0.12) : Qt.rgba(1, 1, 1, 0.06))
        border.width: root.active ? 1.35 : 1.0
        border.color: root.active
            ? Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.88)
            : (ma.containsMouse ? Qt.rgba(1, 1, 1, 0.30) : Qt.rgba(1, 1, 1, 0.12))

        Behavior on radius { NumberAnimation { duration: root.motion.reduced ? 1 : 150; easing.type: Easing.OutCubic } }
        Behavior on color { ColorAnimation { duration: root.motion.opticalColorMs } }
        Behavior on border.color { ColorAnimation { duration: root.motion.opticalColorMs } }

        // Cursor-tracking optical Reveal Highlight (Fluent + Apple Liquid Glass shine)
        Rectangle {
            id: revealGlow
            width: Math.max(root.width, root.height) * 1.15
            height: width
            radius: width * 0.5
            x: ma.mouseX - width * 0.5
            y: ma.mouseY - height * 0.5
            opacity: ma.containsMouse ? (ma.pressed ? 0.36 : 0.22) : 0.0
            color: root.active ? "#FFFFFF" : root.theme.primary
            Behavior on opacity { NumberAnimation { duration: root.motion.reduced ? 1 : 160 } }
        }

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
