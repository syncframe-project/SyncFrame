import QtQuick

Item {
    id: root
    required property var theme
    property int cornerRadius: theme.isLiquidGlass ? 18 : 26

    ShaderEffect {
        visible: root.theme.isLiquidGlass
        anchors.fill: parent
        property real uWidth: Math.max(2, root.width)
        property real uHeight: Math.max(2, root.height)
        property real uRadius: root.cornerRadius
        property color uPrimaryColor: root.theme.primary
        property color uSecondaryColor: root.theme.secondary
        property real uBlurLevel: root.theme.blurLevel
        property real uPad1: 0.0
        property real uPad2: 0.0
        property real uPad3: 0.0
        fragmentShader: "qrc:/shaders/frosty_shell.frag.qsb"
    }

    Rectangle {
        visible: !root.theme.isLiquidGlass
        anchors.fill: parent
        radius: root.cornerRadius
        color: root.theme.m3Surface
        border.width: 1
        border.color: root.theme.m3OutlineVariant
        Behavior on color { ColorAnimation { duration: appState.reduceMotion ? 1 : 200; easing.type: Easing.OutCubic } }
        Behavior on border.color { ColorAnimation { duration: appState.reduceMotion ? 1 : 200; easing.type: Easing.OutCubic } }
    }
}
