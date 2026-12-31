import QtQuick

Item {
    id: root
    clip: true

    property real phase: 0.65

    NumberAnimation on phase {
        from: 0.0
        to: Math.PI * 2.0
        duration: 15000
        loops: Animation.Infinite
        running: appState.lightMotion
    }

    // Offscreen texture sources matched 1:1 to viewport PreserveAspectCrop
    Image {
        id: albedoImg
        anchors.fill: parent
        source: "image://sfwall/albedo?v=" + appState.wallpaperRevision
        fillMode: Image.PreserveAspectCrop
        smooth: true
        mipmap: true
        cache: false
        visible: false
    }

    Image {
        id: normalImg
        anchors.fill: parent
        source: "image://sfwall/normal?v=" + appState.wallpaperRevision
        fillMode: Image.PreserveAspectCrop
        smooth: true
        mipmap: true
        cache: false
        visible: false
    }

    Image {
        id: maskImg
        anchors.fill: parent
        source: "image://sfwall/mask?v=" + appState.wallpaperRevision
        fillMode: Image.PreserveAspectCrop
        smooth: true
        mipmap: true
        cache: false
        visible: false
    }

    ShaderEffectSource {
        id: albedoSrc
        sourceItem: albedoImg
        hideSource: true
        live: true
        smooth: true
        mipmap: true
    }

    ShaderEffectSource {
        id: normalSrc
        sourceItem: normalImg
        hideSource: true
        live: true
        smooth: true
        mipmap: true
    }

    ShaderEffectSource {
        id: maskSrc
        sourceItem: maskImg
        hideSource: true
        live: true
        smooth: true
        mipmap: true
    }

    // Pure pitch-black obsidian backdrop
    Rectangle {
        anchors.fill: parent
        color: "#000000"
    }

    ShaderEffect {
        id: crystalShader
        anchors.fill: parent

        property variant albedoTex: albedoSrc
        property variant normalTex: normalSrc
        property variant maskTex: maskSrc

        property real uPhase: root.phase
        property real uIntensity: appState.lightIntensity
        property real uIsSmooth: appState.isSmoothGlass ? 1.0 : 0.0
        property color uPrimaryColor: appState.primaryColor
        property color uSecondaryColor: appState.secondaryColor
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
