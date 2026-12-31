import QtQuick
Item {
    id: root
    required property var theme
    required property var motion
    property string text: ""
    property string iconGlyph: ""
    property bool active: false
    property bool compact: false
    property bool iconOnly: false
    property int minWidthOverride: 0
    signal clicked()

    implicitHeight: compact ? 32 : 38
    implicitWidth: iconOnly
        ? implicitHeight
        : (minWidthOverride > 0
            ? Math.max(minWidthOverride, labelRow.implicitWidth + 18)
            : Math.max(compact ? 52 : 84, labelRow.implicitWidth + (compact ? 20 : 28)))

    property real hoverAmount: ma.containsMouse ? 1.0 : 0.0
    property real pressAmount: ma.pressed ? 1.0 : 0.0
    property real activeAmount: root.active ? 1.0 : 0.0
    property real rippleProgress: 0.0
    property real clickU: 0.5
    property real clickV: 0.5

    Behavior on hoverAmount { NumberAnimation { duration: root.motion.reduced ? 1 : 180; easing.type: Easing.OutCubic } }
    Behavior on pressAmount { NumberAnimation { duration: root.motion.reduced ? 1 : 110; easing.type: Easing.OutCubic } }
    Behavior on activeAmount { NumberAnimation { duration: root.motion.opticalColorMs; easing.type: Easing.OutCubic } }
    NumberAnimation { id: rippleAnim; target: root; property: "rippleProgress"; from: 0.0; to: 1.0; duration: root.motion.reduced ? 1 : 460; easing.type: Easing.OutCubic }

    transform: Scale {
        origin.x: root.width * 0.5; origin.y: root.height * 0.5
        xScale: ma.pressed ? 0.92 : (ma.containsMouse ? 1.04 : 1.0)
        yScale: ma.pressed ? 0.88 : (ma.containsMouse ? 1.04 : 1.0)
        Behavior on xScale { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.buttonSpring; damping: root.motion.buttonDamping; mass: 0.58 } }
        Behavior on yScale { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.buttonSpring; damping: root.motion.buttonDamping; mass: 0.55 } }
    }

    ShaderEffect {
        anchors.fill: parent
        property real uWidth: Math.max(2, root.width)
        property real uHeight: Math.max(2, root.height)
        property real uRadius: root.theme.isLiquidGlass ? (ma.pressed ? root.height * 0.40 : root.height * 0.5) : (ma.pressed ? root.height * 0.48 : 13.0)
        property color uPrimaryColor: root.theme.primary
        property color uSecondaryColor: root.theme.secondary
        property vector4d uMouseInfo: Qt.vector4d(
            root.width > 0 ? Math.max(0.0, Math.min(1.0, ma.mouseX / root.width)) : 0.5,
            root.height > 0 ? Math.max(0.0, Math.min(1.0, ma.mouseY / root.height)) : 0.5,
            root.hoverAmount, root.pressAmount)
        property vector4d uRippleInfo: Qt.vector4d(root.clickU, root.clickV, root.rippleProgress, root.activeAmount)
        property real uIsGlass: root.theme.isLiquidGlass ? 1.0 : 0.0
        property real uPad1: 0.0
        property real uPad2: 0.0
        property real uPad3: 0.0
        Behavior on uRadius { NumberAnimation { duration: root.motion.reduced ? 1 : 150; easing.type: Easing.OutCubic } }
        fragmentShader: "qrc:/shaders/lumina_pill.frag.qsb"
    }

    Row {
        id: labelRow
        anchors.centerIn: parent
        spacing: root.iconGlyph.length > 0 && root.text.length > 0 ? 5 : 0
        Text { visible: root.iconGlyph.length > 0; text: root.iconGlyph; color: root.active ? "#FFFFFF" : root.theme.primary; font.pixelSize: root.compact ? 12 : 13; anchors.verticalCenter: parent.verticalCenter }
        Text { visible: root.text.length > 0; text: root.text; color: root.active ? "#FFFFFF" : root.theme.textPrimary; font.family: root.theme.fontFamily; font.pixelSize: root.compact ? 11 : 12; font.weight: root.active ? Font.DemiBold : Font.Medium; anchors.verticalCenter: parent.verticalCenter }
    }

    MouseArea {
        id: ma
        anchors.fill: parent
        hoverEnabled: true
        cursorShape: Qt.PointingHandCursor
        onPressed: function(mouse) { root.clickU = root.width > 0 ? (mouse.x / root.width) : 0.5; root.clickV = root.height > 0 ? (mouse.y / root.height) : 0.5; rippleAnim.restart(); }
        onClicked: root.clicked()
    }
}
