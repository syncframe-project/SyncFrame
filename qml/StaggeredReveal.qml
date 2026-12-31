import QtQuick

Item {
    id: root

    required property var motion
    property bool active: true
    property int orderIndex: 0
    property real offsetY: 12

    default property alias content: inner.data

    implicitWidth: inner.implicitWidth
    implicitHeight: inner.implicitHeight

    property bool revealed: false

    Timer {
        id: delayTimer
        interval: Math.max(1, root.orderIndex * root.motion.staggerStepMs)
        repeat: false
        onTriggered: root.revealed = root.active
    }

    onActiveChanged: {
        if (active) {
            if (motion.reduced || orderIndex === 0) {
                delayTimer.stop();
                revealed = true;
            } else {
                revealed = false;
                delayTimer.restart();
            }
        } else {
            delayTimer.stop();
            revealed = false;
        }
    }

    Component.onCompleted: {
        if (active) {
            if (motion.reduced || orderIndex === 0) revealed = true;
            else delayTimer.start();
        }
    }

    Item {
        id: inner
        anchors.fill: parent
        opacity: root.revealed ? 1.0 : 0.0
        transform: Translate {
            y: root.revealed ? 0.0 : root.offsetY
            Behavior on y {
                enabled: !root.motion.reduced
                SpringAnimation { spring: root.motion.jellySpring; damping: root.motion.jellyDamping; mass: 0.65 }
            }
        }
        Behavior on opacity {
            NumberAnimation { duration: root.motion.opticalFadeMs; easing.type: Easing.OutCubic }
        }
    }
}
