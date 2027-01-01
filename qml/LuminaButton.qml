import QtQuick
Item {
    id: root
    required property var theme
    required property var motion
    property string text: ""
    property string iconName: ""
    property string iconGlyph: ""
    property string tipText: ""
    property bool active: false
    property bool danger: false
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

    Behavior on hoverAmount { NumberAnimation { duration: root.motion.reduced ? 1 : 170; easing.type: Easing.OutCubic } }
    Behavior on pressAmount { NumberAnimation { duration: root.motion.reduced ? 1 : 100; easing.type: Easing.OutCubic } }
    Behavior on activeAmount { NumberAnimation { duration: root.motion.opticalColorMs; easing.type: Easing.OutCubic } }
    NumberAnimation { id: rippleAnim; target: root; property: "rippleProgress"; from: 0.0; to: 1.0; duration: root.motion.reduced ? 1 : 440; easing.type: Easing.OutCubic }

    transform: Scale {
        origin.x: root.width * 0.5; origin.y: root.height * 0.5
        xScale: ma.pressed ? (root.theme.isLiquidGlass ? 0.93 : 0.91) : (ma.containsMouse ? 1.035 : 1.0)
        yScale: ma.pressed ? (root.theme.isLiquidGlass ? 0.89 : 0.91) : (ma.containsMouse ? 1.035 : 1.0)
        Behavior on xScale { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.buttonSpring; damping: root.motion.buttonDamping; mass: 0.56 } }
        Behavior on yScale { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.buttonSpring; damping: root.motion.buttonDamping; mass: 0.54 } }
    }

    // MODE A: FROSTY / LIQUID GLASS (GPU Optical Capsule SDF Shader + Caustic Rim + Liquid Ripple!)
    ShaderEffect {
        visible: root.theme.isLiquidGlass && !root.danger
        anchors.fill: parent
        property real uWidth: Math.max(2, root.width)
        property real uHeight: Math.max(2, root.height)
        property real uRadius: ma.pressed ? root.height * 0.38 : root.height * 0.5
        property color uPrimaryColor: root.theme.primary
        property color uSecondaryColor: root.theme.secondary
        property vector4d uMouseInfo: Qt.vector4d(
            root.width > 0 ? Math.max(0.0, Math.min(1.0, ma.mouseX / root.width)) : 0.5,
            root.height > 0 ? Math.max(0.0, Math.min(1.0, ma.mouseY / root.height)) : 0.5,
            root.hoverAmount, root.pressAmount)
        property vector4d uRippleInfo: Qt.vector4d(root.clickU, root.clickV, root.rippleProgress, root.activeAmount)
        property real uIsGlass: 1.0
        property real uPad1: 0.0; property real uPad2: 0.0; property real uPad3: 0.0
        Behavior on uRadius { NumberAnimation { duration: root.motion.reduced ? 1 : 140; easing.type: Easing.OutCubic } }
        fragmentShader: "qrc:/shaders/lumina_pill.frag.qsb"
    }

    // MODE B: MATERIAL 3 EXPRESSIVE (Tonal Solid Surface + Expressive Shape Morph: Squircle <-> Full Pill on Press/Active!)
    Rectangle {
        visible: !root.theme.isLiquidGlass || root.danger
        anchors.fill: parent
        radius: root.danger
            ? height * 0.5
            : (ma.pressed ? 8 : (root.active ? height * 0.5 : 12))
        color: root.danger
            ? (ma.containsMouse ? "#DC2626" : Qt.rgba(0.86, 0.15, 0.15, 0.32))
            : (root.active
                ? (ma.containsMouse ? Qt.lighter(root.theme.primary, 1.08) : root.theme.primary)
                : (ma.containsMouse ? root.theme.m3SurfaceContainerHigh : root.theme.m3SurfaceContainer))
        border.width: (root.active || root.danger) ? 0 : 1
        border.color: root.theme.m3OutlineVariant
        Behavior on radius { NumberAnimation { duration: root.motion.reduced ? 1 : 180; easing.type: Easing.OutBack } }
        Behavior on color { ColorAnimation { duration: root.motion.opticalColorMs } }
    }

    Row {
        id: labelRow
        anchors.centerIn: parent
        spacing: (root.iconName.length > 0 || root.iconGlyph.length > 0) && root.text.length > 0 ? 6 : 0

        LuminaIcon {
            visible: root.iconName.length > 0
            name: root.iconName
            width: root.compact ? 14 : 16
            height: root.compact ? 14 : 16
            color: (root.active || root.danger) ? "#FFFFFF" : root.theme.primary
            anchors.verticalCenter: parent.verticalCenter
        }
        Text {
            visible: root.iconName.length === 0 && root.iconGlyph.length > 0
            text: root.iconGlyph
            color: (root.active || root.danger) ? "#FFFFFF" : root.theme.primary
            font.pixelSize: root.compact ? 12 : 13
            anchors.verticalCenter: parent.verticalCenter
        }
        Text {
            visible: root.text.length > 0
            text: root.text
            color: (root.active || root.danger) ? "#FFFFFF" : root.theme.textPrimary
            font.family: root.theme.fontFamily
            font.pixelSize: root.compact ? 11 : 12
            font.weight: root.active ? Font.DemiBold : Font.Medium
            anchors.verticalCenter: parent.verticalCenter
        }
    }

    LuminaToolTip {
        theme: root.theme
        visible: root.tipText.length > 0 && ma.containsMouse
        text: root.tipText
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
