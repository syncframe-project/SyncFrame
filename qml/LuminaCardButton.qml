import QtQuick
import QtQuick.Layouts

Item {
    id: root
    required property var theme
    required property var motion
    property string iconName: "dex"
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
        xScale: cardMa.pressed ? (root.theme.isLiquidGlass ? 0.96 : 0.94) : (cardMa.containsMouse ? 1.02 : 1.0)
        yScale: cardMa.pressed ? (root.theme.isLiquidGlass ? 0.94 : 0.94) : (cardMa.containsMouse ? 1.02 : 1.0)
        Behavior on xScale { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.buttonSpring; damping: root.motion.buttonDamping; mass: 0.58 } }
        Behavior on yScale { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.buttonSpring; damping: root.motion.buttonDamping; mass: 0.55 } }
    }

    // FROSTY GLASS CARD SHADER
    ShaderEffect {
        visible: root.theme.isLiquidGlass
        anchors.fill: parent
        property real uWidth: Math.max(2, root.width)
        property real uHeight: Math.max(2, root.height)
        property real uRadius: 18.0
        property color uPrimaryColor: root.theme.primary
        property color uSecondaryColor: root.theme.secondary
        property vector4d uMouseInfo: Qt.vector4d(
            root.width > 0 ? Math.max(0.0, Math.min(1.0, cardMa.mouseX / root.width)) : 0.5,
            root.height > 0 ? Math.max(0.0, Math.min(1.0, cardMa.mouseY / root.height)) : 0.5,
            root.hoverAmount, root.pressAmount)
        property vector4d uRippleInfo: Qt.vector4d(root.clickU, root.clickV, root.rippleProgress, root.activeAmount)
        property real uIsGlass: 1.0
        property real uPad1: 0.0; property real uPad2: 0.0; property real uPad3: 0.0
        fragmentShader: "qrc:/shaders/lumina_pill.frag.qsb"
    }

    // MATERIAL 3 EXPRESSIVE TONAL CARD (Opaque squircle that morphs corner radius on press!)
    Rectangle {
        visible: !root.theme.isLiquidGlass
        anchors.fill: parent
        radius: cardMa.pressed ? 16 : 26
        color: root.featured
            ? (cardMa.containsMouse ? Qt.lighter(root.theme.m3PrimaryContainer, 1.12) : root.theme.m3PrimaryContainer)
            : (cardMa.containsMouse ? root.theme.m3SurfaceContainerHigh : root.theme.m3SurfaceContainer)
        border.width: 1
        border.color: root.featured ? root.theme.primary : root.theme.m3OutlineVariant
        Behavior on radius { NumberAnimation { duration: root.motion.reduced ? 1 : 180; easing.type: Easing.OutBack } }
        Behavior on color { ColorAnimation { duration: root.motion.opticalColorMs } }
    }

    RowLayout {
        anchors.fill: parent
        anchors.margins: 14
        spacing: 12

        // Bespoke Vector Icon Badge
        Rectangle {
            Layout.preferredWidth: root.featured ? 48 : 42
            Layout.preferredHeight: root.featured ? 48 : 42
            radius: root.theme.isLiquidGlass ? 14 : (cardMa.pressed ? 12 : 18)
            color: root.featured
                ? (root.theme.isLiquidGlass ? Qt.rgba(1, 1, 1, 0.20) : root.theme.primary)
                : Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, root.ready ? 0.22 : 0.10)
            Behavior on radius { NumberAnimation { duration: 180 } }

            LuminaIcon {
                anchors.centerIn: parent
                name: root.iconName
                width: root.featured ? 24 : 20
                height: root.featured ? 24 : 20
                color: root.ready ? "#FFFFFF" : root.theme.textSecondary
            }
        }

        ColumnLayout {
            Layout.fillWidth: true
            spacing: 3
            RowLayout {
                Layout.fillWidth: true; spacing: 6
                Text {
                    text: root.titleText
                    color: root.ready ? "#FFFFFF" : root.theme.textSecondary
                    font.family: root.theme.fontFamily
                    font.pixelSize: root.featured ? 15 : 13
                    font.weight: Font.Bold
                    Layout.fillWidth: true; elide: Text.ElideRight
                }
                Rectangle {
                    visible: root.badgeText.length > 0
                    implicitWidth: Math.max(36, bTxt.implicitWidth + 12)
                    implicitHeight: 19; radius: 10
                    color: root.ready ? Qt.rgba(0.06, 0.72, 0.50, 0.30) : Qt.rgba(1, 1, 1, 0.09)
                    Text { id: bTxt; anchors.centerIn: parent; text: root.badgeText; color: root.ready ? "#6EE7B7" : root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 10; font.weight: Font.Bold }
                }
            }
            Text {
                text: root.subText
                color: root.theme.textSecondary
                font.family: root.theme.fontFamily
                font.pixelSize: 11
                Layout.fillWidth: true; elide: Text.ElideRight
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
