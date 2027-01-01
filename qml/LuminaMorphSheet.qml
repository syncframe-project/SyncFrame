import QtQuick
Item {
    id: root
    required property Item backdropTarget
    required property var sharedBackdrop
    required property var theme
    required property var motion
    property bool open: false
    property string anchorMode: "bottom" // "bottom" | "topCorner"
    property real targetWidth: 480
    property real targetHeight: 500
    default property alias sheetContent: contentHolder.data

    width: targetWidth; height: targetHeight
    visible: opacity > 0.015
    opacity: open ? 1.0 : 0.0

    property real morphScaleX: open ? 1.0 : (anchorMode === "topCorner" ? 0.56 : 0.72)
    property real morphScaleY: open ? 1.0 : (anchorMode === "topCorner" ? 0.42 : 0.36)
    property real morphTranslateY: open ? 0.0 : (anchorMode === "topCorner" ? -28.0 : 46.0)
    property real dynamicBlur: open ? theme.blurStrength : 0.0

    onMorphTranslateYChanged: if (visible) surfaceBg.syncBackdropRect()
    onMorphScaleYChanged: if (visible) surfaceBg.syncBackdropRect()

    Behavior on opacity { NumberAnimation { duration: root.motion.opticalFadeMs; easing.type: Easing.OutCubic } }
    Behavior on morphScaleX { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.jellySpring; damping: root.motion.jellyDamping; mass: root.motion.jellyMass } }
    Behavior on morphScaleY { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.jellySpring; damping: root.motion.jellyDamping; mass: root.motion.jellyMass } }
    Behavior on morphTranslateY { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.jellySpring; damping: root.motion.jellyDamping; mass: root.motion.jellyMass } }
    Behavior on dynamicBlur { NumberAnimation { duration: root.motion.opticalFadeMs; easing.type: Easing.OutCubic } }

    transform: [
        Scale {
            origin.x: root.anchorMode === "topCorner"
                ? (appState.isRtl ? 28.0 : Math.max(28.0, root.width - 28.0))
                : (root.width * 0.5)
            origin.y: root.anchorMode === "topCorner" ? 0.0 : root.height
            xScale: root.morphScaleX
            yScale: root.morphScaleY
        },
        Translate { y: root.morphTranslateY }
    ]

    LuminaSurface {
        id: surfaceBg
        anchors.fill: parent
        backdropTarget: root.backdropTarget; sharedBackdrop: root.sharedBackdrop; theme: root.theme
        radius: root.theme.cornerCard; accentColor: root.theme.primary; blurRadius: root.dynamicBlur
    }
    Item { id: contentHolder; anchors.fill: parent; anchors.margins: 16 }
}
