import QtQuick

Item {
    id: root

    required property Item backdropTarget
    required property var theme
    required property var motion
    property bool open: false
    property real targetWidth: 440
    property real targetHeight: 480

    default property alias sheetContent: contentHolder.data

    width: targetWidth
    height: targetHeight
    visible: opacity > 0.015
    opacity: open ? 1.0 : 0.0

    // Bottom-center anchor so the sheet grows organically OUT of the Dynamic Bar / Taskbar!
    property real morphScaleX: open ? 1.0 : 0.72
    property real morphScaleY: open ? 1.0 : 0.36
    property real morphTranslateY: open ? 0.0 : 46.0
    property real dynamicBlur: open ? theme.blurStrength : 0.0

    Behavior on opacity {
        NumberAnimation { duration: root.motion.opticalFadeMs; easing.type: Easing.OutCubic }
    }
    Behavior on morphScaleX {
        enabled: !root.motion.reduced
        SpringAnimation { spring: root.motion.jellySpring; damping: root.motion.jellyDamping; mass: root.motion.jellyMass }
    }
    Behavior on morphScaleY {
        enabled: !root.motion.reduced
        SpringAnimation { spring: root.motion.jellySpring; damping: root.motion.jellyDamping; mass: root.motion.jellyMass }
    }
    Behavior on morphTranslateY {
        enabled: !root.motion.reduced
        SpringAnimation { spring: root.motion.jellySpring; damping: root.motion.jellyDamping; mass: root.motion.jellyMass }
    }
    Behavior on dynamicBlur {
        NumberAnimation { duration: root.motion.opticalFadeMs; easing.type: Easing.OutCubic }
    }

    transform: [
        Scale {
            origin.x: root.width * 0.5
            origin.y: root.height
            xScale: root.morphScaleX
            yScale: root.morphScaleY
        },
        Translate {
            y: root.morphTranslateY
        }
    ]

    LuminaSurface {
        id: surfaceBg
        anchors.fill: parent
        backdropTarget: root.backdropTarget
        theme: root.theme
        radius: root.theme.cornerCard
        accentColor: root.theme.primary
        blurRadius: root.dynamicBlur
    }

    Item {
        id: contentHolder
        anchors.fill: parent
        anchors.margins: 15
    }
}
