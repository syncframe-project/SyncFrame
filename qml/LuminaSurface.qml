import QtQuick

Item {
    id: root

    required property Item backdropTarget
    required property var theme
    property real radius: theme.cornerCard
    property color tintColor: theme.surfaceTint
    property color accentColor: theme.primary
    property real blurRadius: theme.blurStrength
    property real refractStrength: theme.refractStrength
    property bool liveBackdrop: true

    property point mappedOrigin: Qt.point(0, 0)

    function syncBackdropRect() {
        if (!backdropTarget || !visible) return;
        mappedOrigin = root.mapToItem(backdropTarget, 0, 0);
    }

    onXChanged: syncBackdropRect()
    onYChanged: syncBackdropRect()
    onWidthChanged: syncBackdropRect()
    onHeightChanged: syncBackdropRect()
    onVisibleChanged: if (visible) Qt.callLater(syncBackdropRect)
    Component.onCompleted: Qt.callLater(syncBackdropRect)

    Connections {
        target: backdropTarget
        function onWidthChanged() { root.syncBackdropRect(); }
        function onHeightChanged() { root.syncBackdropRect(); }
    }

    ShaderEffectSource {
        id: sampledBackdrop
        sourceItem: root.backdropTarget
        sourceRect: Qt.rect(root.mappedOrigin.x, root.mappedOrigin.y, Math.max(2, root.width), Math.max(2, root.height))
        live: root.liveBackdrop && root.visible && root.theme.isLiquidGlass
        smooth: true
        hideSource: false
        visible: false
    }

    ShaderEffect {
        id: glassEffect
        anchors.fill: parent

        property variant backdropTex: sampledBackdrop
        property real uWidth: Math.max(2, root.width)
        property real uHeight: Math.max(2, root.height)
        property real uRadius: root.radius
        property color uTintColor: root.tintColor
        property color uAccentColor: root.accentColor
        property real uBlurRadius: root.blurRadius
        property real uRefractStrength: root.refractStrength
        property real uGlassMode: root.theme.isLiquidGlass ? 1.0 : 0.0
        property real uPad: 0.0

        Behavior on uTintColor { ColorAnimation { duration: appState.reduceMotion ? 1 : 240; easing.type: Easing.OutCubic } }
        Behavior on uAccentColor { ColorAnimation { duration: appState.reduceMotion ? 1 : 240; easing.type: Easing.OutCubic } }
        Behavior on uGlassMode { NumberAnimation { duration: appState.reduceMotion ? 1 : 240; easing.type: Easing.OutCubic } }
        Behavior on uRadius { NumberAnimation { duration: appState.reduceMotion ? 1 : 220; easing.type: Easing.OutCubic } }

        fragmentShader: "qrc:/shaders/liquid_glass.frag.qsb"
    }
}
