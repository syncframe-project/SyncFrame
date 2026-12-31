import QtQuick
import QtQuick.Layouts

Item {
    id: root
    required property var theme
    required property var motion
    property string iconGlyph: ""
    property string titleText: ""
    property string subText: ""
    property string badgeText: ""
    property bool ready: true
    property bool featured: false
    signal clicked()

    property real hoverAmount: cardMa.containsMouse ? 1.0 : 0.0
    property real pressAmount: cardMa.pressed ? 1.0 : 0.0
    property real activeAmount: featured ? 1.0 : 0.0
    property real rippleProgress: 0.0
    property real clickU: 0.5
    property real clickV: 0.5

    Behavior on hoverAmount { NumberAnimation { duration: root.motion.reduced ? 1 : 190; easing.type: Easing.OutCubic } }
    Behavior on pressAmount { NumberAnimation { duration: root.motion.reduced ? 1 : 110; easing.type: Easing.OutCubic } }
    NumberAnimation { id: ripAnim; target: root; property: "rippleProgress"; from: 0.0; to: 1.0; duration: root.motion.reduced ? 1 : 480; easing.type: Easing.OutCubic }

    transform: Scale {
        origin.x: root.width * 0.5; origin.y: root.height * 0.5
        xScale: cardMa.pressed ? 0.96 : (cardMa.containsMouse ? 1.018 : 1.0)
        yScale: cardMa.pressed ? 0.94 : (cardMa.containsMouse ? 1.018 : 1.0)
        Behavior on xScale { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.buttonSpring; damping: root.motion.buttonDamping; mass: 0.58 } }
        Behavior on yScale { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.buttonSpring; damping: root.motion.buttonDamping; mass: 0.55 } }
    }

    ShaderEffect {
        anchors.fill: parent
        property real uWidth: Math.max(2, root.width)
        property real uHeight: Math.max(2, root.height)
        property real uRadius: root.theme.isLiquidGlass ? 18.0 : 22.0
        property color uPrimaryColor: root.theme.primary
        property color uSecondaryColor: root.theme.secondary
        property vector4d uMouseInfo: Qt.vector4d(
            root.width > 0 ? Math.max(0.0, Math.min(1.0, cardMa.mouseX / root.width)) : 0.5,
            root.height > 0 ? Math.max(0.0, Math.min(1.0, cardMa.mouseY / root.height)) : 0.5,
            root.hoverAmount, root.pressAmount)
        property vector4d uRippleInfo: Qt.vector4d(root.clickU, root.clickV, root.rippleProgress, root.activeAmount)
        property real uIsGlass: root.theme.isLiquidGlass ? 1.0 : 0.0
        property real uPad1: 0.0
        property real uPad2: 0.0
        property real uPad3: 0.0
        fragmentShader: "qrc:/shaders/lumina_pill.frag.qsb"
    }

    RowLayout {
        anchors.fill: parent
        anchors.margins: 16
        spacing: 14

        Rectangle {
            Layout.preferredWidth: root.featured ? 52 : 44
            Layout.preferredHeight: root.featured ? 52 : 44
            radius: root.theme.isLiquidGlass ? 15 : 17
            color: root.featured
                ? Qt.rgba(1, 1, 1, 0.20)
                : Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, root.ready ? 0.22 : 0.09)
            Text {
                anchors.centerIn: parent
                text: root.iconGlyph
                color: root.ready ? "#FFFFFF" : root.theme.textSecondary
                font.pixelSize: root.featured ? 24 : 20
            }
        }

        ColumnLayout {
            Layout.fillWidth: true
            spacing: 4
            RowLayout {
                Layout.fillWidth: true
                spacing: 8
                Text {
                    text: root.titleText
                    color: root.ready ? "#FFFFFF" : root.theme.textSecondary
                    font.family: root.theme.fontFamily
                    font.pixelSize: root.featured ? 16 : 14
                    font.weight: Font.Bold
                    Layout.fillWidth: true
                    elide: Text.ElideRight
                }
                Rectangle {
                    visible: root.badgeText.length > 0
                    implicitWidth: Math.max(40, bTxt.implicitWidth + 14)
                    implicitHeight: 20
                    radius: 10
                    color: root.ready ? Qt.rgba(0.06, 0.72, 0.50, 0.30) : Qt.rgba(1, 1, 1, 0.09)
                    Text {
                        id: bTxt; anchors.centerIn: parent
                        text: root.badgeText
                        color: root.ready ? "#6EE7B7" : root.theme.textSecondary
                        font.family: root.theme.fontFamily
                        font.pixelSize: 10; font.weight: Font.Bold
                    }
                }
            }
            Text {
                text: root.subText
                color: root.theme.textSecondary
                font.family: root.theme.fontFamily
                font.pixelSize: 11
                Layout.fillWidth: true
                elide: Text.ElideRight
            }
        }
    }

    MouseArea {
        id: cardMa
        anchors.fill: parent
        hoverEnabled: true
        cursorShape: Qt.PointingHandCursor
        onPressed: function(mouse) {
            root.clickU = root.width > 0 ? (mouse.x / root.width) : 0.5;
            root.clickV = root.height > 0 ? (mouse.y / root.height) : 0.5;
            ripAnim.restart();
        }
        onClicked: root.clicked()
    }
}
