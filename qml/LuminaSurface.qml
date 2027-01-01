import QtQuick
Item {
    id: root
    required property Item backdropTarget
    required property var sharedBackdrop
    required property var theme
    property real radius: theme.cornerCard
    property color tintColor: theme.surfaceTint
    property color accentColor: theme.primary
    property real blurRadius: theme.blurStrength
    property real refractStrength: theme.refractStrength
    property rect uvRect: Qt.rect(0, 0, 1, 1)

    function syncBackdropRect() {
        if (!backdropTarget || !visible || backdropTarget.width < 2 || backdropTarget.height < 2) return;
        var pt = root.mapToItem(backdropTarget, 0, 0);
        uvRect = Qt.rect(pt.x / backdropTarget.width, pt.y / backdropTarget.height, Math.max(2, root.width) / backdropTarget.width, Math.max(2, root.height) / backdropTarget.height);
    }
    onXChanged: syncBackdropRect(); onYChanged: syncBackdropRect()
    onWidthChanged: syncBackdropRect(); onHeightChanged: syncBackdropRect()
    onVisibleChanged: if (visible) Qt.callLater(syncBackdropRect)
    Component.onCompleted: Qt.callLater(syncBackdropRect)
    Connections { target: backdropTarget; function onWidthChanged() { root.syncBackdropRect(); } function onHeightChanged() { root.syncBackdropRect(); } }

    ShaderEffect {
        anchors.fill: parent
        property var backdropTex: root.sharedBackdrop
        property real uWidth: Math.max(2, root.width)
        property real uHeight: Math.max(2, root.height)
        property real uRadius: root.radius
        property color uTintColor: root.tintColor
        property color uAccentColor: root.accentColor
        property vector4d uUvRect: Qt.vector4d(root.uvRect.x, root.uvRect.y, root.uvRect.width, root.uvRect.height)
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
