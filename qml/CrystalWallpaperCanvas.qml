import QtQuick

Item {
    id: root
    clip: true

    property real phase: 0.65
    property color animPrimary: appState.primaryColor
    property color animSecondary: appState.secondaryColor

    Behavior on animPrimary { ColorAnimation { duration: appState.reduceMotion ? 1 : 420; easing.type: Easing.OutCubic } }
    Behavior on animSecondary { ColorAnimation { duration: appState.reduceMotion ? 1 : 420; easing.type: Easing.OutCubic } }

    NumberAnimation on phase {
        from: 0.0
        to: Math.PI * 2.0
        duration: 15000
        loops: Animation.Infinite
        running: appState.lightMotion && !appState.reduceMotion
    }

    // Source images MUST remain visible:true while ShaderEffectSource.hideSource:true hides them cleanly on GPU!
    Image {
        id: albedoImg
        anchors.fill: parent
        source: "image://sfwall/albedo?v=" + appState.wallpaperRevision
        fillMode: Image.PreserveAspectCrop
        smooth: true
        mipmap: true
        cache: false
    }

    Image {
        id: normalImg
        anchors.fill: parent
        source: "image://sfwall/normal?v=" + appState.wallpaperRevision
        fillMode: Image.PreserveAspectCrop
        smooth: true
        mipmap: true
        cache: false
    }

    Image {
        id: maskImg
        anchors.fill: parent
        source: "image://sfwall/mask?v=" + appState.wallpaperRevision
        fillMode: Image.PreserveAspectCrop
        smooth: true
        mipmap: true
        cache: false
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
