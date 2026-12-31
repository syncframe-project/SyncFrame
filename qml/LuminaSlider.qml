import QtQuick

Item {
    id: root
    required property var theme
    required property var motion
    property real from: 0.0
    property real to: 1.0
    property real value: 0.0
    signal moved(real newValue)

    // CRITICAL RTL FIX: Numeric slider ALWAYS runs 0% (left) -> 100% (right) even in Persian RTL!
    LayoutMirroring.enabled: false
    LayoutMirroring.childrenInherit: true

    implicitHeight: 28
    implicitWidth: 240

    readonly property real normVal: (to > from) ? Math.max(0.0, Math.min(1.0, (value - from) / (to - from))) : 0.0

    Rectangle {
        id: track
        anchors.verticalCenter: parent.verticalCenter
        anchors.left: parent.left
        anchors.right: parent.right
        anchors.leftMargin: 8
        anchors.rightMargin: 8
        height: 6
        radius: 3
        color: Qt.rgba(1, 1, 1, 0.14)

        Rectangle {
            anchors.left: parent.left
            anchors.top: parent.top
            anchors.bottom: parent.bottom
            width: Math.max(6, parent.width * root.normVal)
            radius: 3
            gradient: Gradient {
                orientation: Gradient.Horizontal
                GradientStop { position: 0.0; color: root.theme.primary }
                GradientStop { position: 1.0; color: root.theme.secondary }
            }
        }
    }

    Rectangle {
        id: thumb
        width: 18; height: 18; radius: 9
        anchors.verticalCenter: parent.verticalCenter
        x: track.x + root.normVal * track.width - width * 0.5
        color: "#FFFFFF"
        border.width: 2
        border.color: root.theme.primary

        transform: Scale {
            origin.x: thumb.width * 0.5; origin.y: thumb.height * 0.5
            xScale: slMa.pressed ? 1.24 : (slMa.containsMouse ? 1.12 : 1.0)
            yScale: slMa.pressed ? 1.24 : (slMa.containsMouse ? 1.12 : 1.0)
            Behavior on xScale { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.buttonSpring; damping: root.motion.buttonDamping } }
            Behavior on yScale { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.buttonSpring; damping: root.motion.buttonDamping } }
        }
    }

    MouseArea {
        id: slMa
        anchors.fill: parent
        hoverEnabled: true
        cursorShape: Qt.PointingHandCursor
        function updateFromX(mx) {
            if (track.width <= 1) return;
            var ratio = Math.max(0.0, Math.min(1.0, (mx - track.x) / track.width));
            var v = root.from + ratio * (root.to - root.from);
            root.moved(v);
        }
        onPressed: function(mouse) { updateFromX(mouse.x); }
        onPositionChanged: function(mouse) { if (pressed) updateFromX(mouse.x); }
    }
}
