import QtQuick
Item {
    id: root
    clip: true
    property real phase: 0.65
    property color animPrimary: appState.primaryColor
    property color animSecondary: appState.secondaryColor

    Behavior on animPrimary { ColorAnimation { duration: appState.reduceMotion ? 1 : 420; easing.type: Easing.OutCubic } }
    Behavior on animSecondary { ColorAnimation { duration: appState.reduceMotion ? 1 : 420; easing.type: Easing.OutCubic } }

    // High: Full native refresh rate (e.g. 144Hz) uncapped
    NumberAnimation on phase {
        from: 0.0; to: Math.PI * 2.0; duration: 15000; loops: Animation.Infinite
        running: appState.lightMotion && appState.graphicsMode === "High"
    }

    // Balanced (Variable Adaptive FPS): calm ~30Hz idle orbit -> ramps smoothly to full refresh ONLY during interactive animations!
    Timer {
        interval: 32; repeat: true
        running: appState.lightMotion && appState.graphicsMode === "Balanced"
        onTriggered: { var n = root.phase + 0.0134; if (n >= Math.PI * 2.0) n -= Math.PI * 2.0; root.phase = n; }
    }

    function refreshStaticTextures() {
        if (width < 4 || height < 4) return;
        albedoSrc.scheduleUpdate(); normalSrc.scheduleUpdate(); maskSrc.scheduleUpdate();
    }
    onWidthChanged: Qt.callLater(refreshStaticTextures)
    onHeightChanged: Qt.callLater(refreshStaticTextures)

    Image { id: albedoImg; anchors.fill: parent; source: "image://sfwall/albedo?v=" + appState.wallpaperRevision; fillMode: Image.PreserveAspectCrop; smooth: true; cache: false; onStatusChanged: if (status === Image.Ready) albedoSrc.scheduleUpdate() }
    Image { id: normalImg; anchors.fill: parent; source: "image://sfwall/normal?v=" + appState.wallpaperRevision; fillMode: Image.PreserveAspectCrop; smooth: true; cache: false; onStatusChanged: if (status === Image.Ready) normalSrc.scheduleUpdate() }
    Image { id: maskImg;   anchors.fill: parent; source: "image://sfwall/mask?v="   + appState.wallpaperRevision; fillMode: Image.PreserveAspectCrop; smooth: true; cache: false; onStatusChanged: if (status === Image.Ready) maskSrc.scheduleUpdate() }

    ShaderEffectSource { id: albedoSrc; sourceItem: albedoImg; hideSource: true; live: false; smooth: true; textureSize: Qt.size(Math.max(2, Math.min(1920, Math.round(root.width))), Math.max(2, Math.min(1080, Math.round(root.height)))) }
    ShaderEffectSource { id: normalSrc; sourceItem: normalImg; hideSource: true; live: false; smooth: true; textureSize: Qt.size(Math.max(2, Math.min(960, Math.round(root.width * 0.65))), Math.max(2, Math.min(540, Math.round(root.height * 0.65)))) }
    ShaderEffectSource { id: maskSrc;   sourceItem: maskImg;   hideSource: true; live: false; smooth: true; textureSize: Qt.size(Math.max(2, Math.min(960, Math.round(root.width * 0.65))), Math.max(2, Math.min(540, Math.round(root.height * 0.65)))) }

    Rectangle { anchors.fill: parent; color: "#000000" }
    ShaderEffect {
        anchors.fill: parent
        property var albedoTex: albedoSrc
        property var normalTex: normalSrc
        property var maskTex: maskSrc
        property real uPhase: root.phase
        property real uIntensity: appState.lightIntensity
        property real uIsSmooth: appState.isSmoothGlass ? 1.0 : 0.0
        property color uPrimaryColor: root.animPrimary
        property color uSecondaryColor: root.animSecondary
        property real uContactY: appState.contactY
        property real uHasFloor: appState.hasFloor ? 1.0 : 0.0
        property real uFloorEnabled: appState.floorReflection ? 1.0 : 0.0
        property real uHasCrystal: appState.hasCrystalMaps ? 1.0 : 0.0
        property real uDimOpacity: appState.wallpaperDim
        property real uPad1: 0.0
        property real uPad2: 0.0
        property real uPad3: 0.0
        fragmentShader: "qrc:/shaders/crystal_monet.frag.qsb"
    }
}
