import QtQuick
import QtQuick.Layouts
import SyncFrame.Video 2.0

Item {
    id: root
    required property Item backdropTarget
    required property var sharedBackdrop
    required property var theme
    required property var motion
    property bool active: false
    signal exitWebcamRequested()
    signal openConnectSettings()

    visible: opacity > 0.015
    opacity: active ? 1.0 : 0.0
    Behavior on opacity { NumberAnimation { duration: root.motion.opticalFadeMs; easing.type: Easing.OutCubic } }

    onActiveChanged: {
        if (!active && webcamState.webcamActive) webcamState.stopWebcam();
    }

    // Center 16:9 Live Camera Canvas
    Item {
        anchors.fill: parent
        anchors.margins: webcamState.cleanFeedMode ? 0 : 28
        anchors.bottomMargin: webcamState.cleanFeedMode ? 0 : 94

        Rectangle {
            id: camFrame
            anchors.centerIn: parent
            width: webcamState.cleanFeedMode ? parent.width : Math.min(parent.width, parent.height * 1.777)
            height: webcamState.cleanFeedMode ? parent.height : Math.min(parent.height, width / 1.777)
            radius: webcamState.cleanFeedMode ? 0 : 22
            color: "#05070C"
            border.width: webcamState.cleanFeedMode ? 0 : 2
            border.color: webcamState.webcamActive
                ? Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.72)
                : Qt.rgba(1, 1, 1, 0.16)
            clip: true

            MirrorVideoItem {
                id: camVideo
                anchors.fill: parent
                scale: webcamState.zoomFactor
                rotation: webcamState.rotationDeg
                transform: Scale {
                    origin.x: camVideo.width * 0.5; origin.y: camVideo.height * 0.5
                    xScale: webcamState.mirrorFlip ? -1.0 : 1.0
                }
                Behavior on scale { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.jellySpring; damping: root.motion.jellyDamping } }
                Behavior on rotation { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.jellySpring; damping: root.motion.jellyDamping } }
            }

            // Placeholder before feed starts
            ColumnLayout {
                anchors.centerIn: parent
                width: Math.min(parent.width - 48, 420)
                spacing: 12
                visible: !camVideo.hasFrame

                Text { Layout.alignment: Qt.AlignHCenter; text: "◉"; color: root.theme.primary; font.pixelSize: 44 }
                Text {
                    Layout.fillWidth: true; horizontalAlignment: Text.AlignHCenter
                    text: appState.isRtl ? "وب‌کم حرفه‌ای گوشی — فاز ۴" : "Phone Virtual Webcam — Phase 4"
                    color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 16; font.weight: Font.Bold
                }
                Text {
                    Layout.fillWidth: true; horizontalAlignment: Text.AlignHCenter; wrapMode: Text.Wrap
                    text: webcamState.statusText
                    color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 11
                }
                RowLayout {
                    Layout.alignment: Qt.AlignHCenter; spacing: 8
                    LuminaButton {
                        theme: root.theme; motion: root.motion; active: true
                        text: webcamState.webcamActive
                            ? (appState.isRtl ? "توقف وب‌کم" : "Stop Webcam")
                            : (appState.isRtl ? "شروع خروجی دوربین گوشی" : "Start Phone Webcam")
                        onClicked: {
                            if (webcamState.webcamActive) webcamState.stopWebcam();
                            else if (!netState.isConnected || !netState.daemonRunning) root.openConnectSettings();
                            else webcamState.startWebcam();
                        }
                    }
                    LuminaButton {
                        visible: !netState.isConnected || !netState.daemonRunning
                        theme: root.theme; motion: root.motion
                        text: appState.isRtl ? "اتصال و دیمن" : "Connect & Daemon"
                        onClicked: root.openConnectSettings()
                    }
                }
            }

            // Click clean feed to exit Clean Feed mode
            MouseArea {
                anchors.fill: parent
                enabled: webcamState.cleanFeedMode
                onClicked: webcamState.cleanFeedMode = false
            }
        }
    }

    // Floating Frosted WebcamControlBar (Bottom Center)
    LuminaSurface {
        visible: !webcamState.cleanFeedMode
        anchors.horizontalCenter: parent.horizontalCenter
        anchors.bottom: parent.bottom
        anchors.bottomMargin: 18
        width: Math.min(parent.width - 36, camBarRow.implicitWidth + 28)
        height: 58; radius: 29
        backdropTarget: root.backdropTarget; sharedBackdrop: root.sharedBackdrop; theme: root.theme

        RowLayout {
            id: camBarRow
            anchors.fill: parent; anchors.leftMargin: 14; anchors.rightMargin: 14; spacing: 7

            LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconGlyph: "⌂"; text: appState.isRtl ? "خانه" : "Home"; onClicked: root.exitWebcamRequested() }
            Rectangle { Layout.preferredWidth: 1; Layout.preferredHeight: 22; color: Qt.rgba(1, 1, 1, 0.14) }

            LuminaButton { theme: root.theme; motion: root.motion; compact: true; active: webcamState.webcamActive; text: webcamState.webcamActive ? (appState.isRtl ? "توقف" : "Stop") : (appState.isRtl ? "شروع" : "Start"); onClicked: { if (webcamState.webcamActive) webcamState.stopWebcam(); else webcamState.startWebcam(); } }
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: webcamState.frontLens ? (appState.isRtl ? "لنز جلو" : "Front") : (appState.isRtl ? "لنز عقب" : "Rear"); onClicked: webcamState.switchLens() }
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; active: webcamState.torchOn; text: appState.isRtl ? "فلاش" : "Torch"; onClicked: webcamState.toggleTorch() }
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; active: webcamState.mirrorFlip; text: appState.isRtl ? "آینه" : "Flip"; onClicked: webcamState.toggleMirrorFlip() }
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: "↻"; onClicked: webcamState.rotateCamera() }
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: webcamState.resolutionLabel; onClicked: webcamState.cycleResolution() }

            // Zoom Slider (1.0x - 4.0x)
            Row {
                spacing: 4
                Text { text: webcamState.zoomFactor.toFixed(1) + "x"; color: root.theme.primary; font.family: "Consolas"; font.pixelSize: 11; anchors.verticalCenter: parent.verticalCenter }
                LuminaSlider { width: 96; theme: root.theme; motion: root.motion; from: 1.0; to: 4.0; value: webcamState.zoomFactor; onMoved: function(v) { webcamState.zoomFactor = v; } }
            }

            LuminaButton { theme: root.theme; motion: root.motion; compact: true; active: webcamState.cleanFeedMode; text: appState.isRtl ? "خروجی OBS/Meet" : "OBS Clean Feed"; onClicked: webcamState.cleanFeedMode = !webcamState.cleanFeedMode }
        }
    }
}
