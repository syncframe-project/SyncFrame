import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import SyncFrame.Video 2.0

Item {
    id: root
    required property Item backdropTarget
    required property var sharedBackdrop
    required property var theme
    required property var motion
    property bool active: false
    signal exitMirrorRequested()
    signal openConnectSettings()

    property bool showCalibration: false
    property bool showPersianBar: false

    visible: opacity > 0.015
    opacity: active ? 1.0 : 0.0
    Behavior on opacity { NumberAnimation { duration: root.motion.opticalFadeMs; easing.type: Easing.OutCubic } }

    onActiveChanged: {
        if (active && netState.isConnected && netState.daemonRunning && !mirrorState.isStreaming) {
            mirrorState.startMirror();
        } else if (!active && mirrorState.isStreaming) {
            mirrorState.stopMirror();
        }
    }

    // Center GPU Phone Frame with Smooth Orientation Morph!
    Item {
        id: phoneStage
        anchors.fill: parent
        anchors.margins: 24
        anchors.bottomMargin: 82

        Rectangle {
            id: phoneBezel
            anchors.centerIn: parent
            property bool isLandscape: (mirrorState.rotationQuarterTurns % 2) === 1
            width: isLandscape ? Math.min(parent.width - 140, 860) : Math.min(parent.width - 180, 410)
            height: isLandscape ? Math.min(parent.height - 20, 440) : Math.min(parent.height - 10, 740)
            radius: 26
            color: "#05070C"
            border.width: 2
            border.color: mirrorState.isStreaming
                ? Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.72)
                : Qt.rgba(1, 1, 1, 0.16)
            clip: true

            Behavior on width { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.jellySpring; damping: root.motion.jellyDamping; mass: 0.75 } }
            Behavior on height { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.jellySpring; damping: root.motion.jellyDamping; mass: 0.75 } }

            // Native Direct3D 11 QSGSimpleTextureNode Video Surface (Zero scrcpy.exe!)
            MirrorVideoItem {
                id: videoItem
                anchors.fill: parent
                anchors.margins: 4
                rotation: mirrorState.rotationQuarterTurns * 90
                Behavior on rotation { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.jellySpring; damping: root.motion.jellyDamping } }
            }

            // Placeholder before stream starts
            ColumnLayout {
                anchors.centerIn: parent
                width: parent.width - 48
                spacing: 12
                visible: !videoItem.hasFrame

                Text {
                    Layout.alignment: Qt.AlignHCenter
                    text: "▣"
                    color: root.theme.primary; font.pixelSize: 44
                }
                Text {
                    Layout.fillWidth: true; horizontalAlignment: Text.AlignHCenter
                    text: appState.isRtl ? "آینه‌سازی بومی GPU (بدون scrcpy.exe)" : "Native GPU Mirror (Zero scrcpy.exe)"
                    color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 15; font.weight: Font.Bold
                }
                Text {
                    Layout.fillWidth: true; horizontalAlignment: Text.AlignHCenter; wrapMode: Text.Wrap
                    text: mirrorState.mirrorStatus
                    color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 11
                }
                RowLayout {
                    Layout.alignment: Qt.AlignHCenter; spacing: 8
                    LuminaButton {
                        theme: root.theme; motion: root.motion; active: true
                        text: mirrorState.isStreaming
                            ? (appState.isRtl ? "توقف استریم" : "Stop Stream")
                            : (appState.isRtl ? "شروع آینه‌سازی GPU" : "Start GPU Mirror")
                        onClicked: {
                            if (mirrorState.isStreaming) mirrorState.stopMirror();
                            else if (!netState.isConnected || !netState.daemonRunning) root.openConnectSettings();
                            else mirrorState.startMirror();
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

            // Direct Mouse-to-Touch + Wheel Scroll + Right-Click Back + Laser Pointer Tracking!
            MouseArea {
                anchors.fill: parent
                hoverEnabled: true
                acceptedButtons: Qt.LeftButton | Qt.RightButton | Qt.MiddleButton
                onPressed: function(mouse) {
                    if (mouse.button === Qt.RightButton) { mirrorState.sendKey(4); return; } // Android BACK
                    if (mouse.button === Qt.MiddleButton) { mirrorState.sendKey(3); return; } // Android HOME
                    mirrorState.handlePointerEvent(0, mouse.x, mouse.y, width, height); // ACTION_DOWN
                }
                onPositionChanged: function(mouse) {
                    if (mirrorState.laserActive && width > 0 && height > 0) {
                        mirrorState.updateLaserPointer(mouse.x / width, mouse.y / height);
                    }
                    if (pressed && (mouse.buttons & Qt.LeftButton)) {
                        mirrorState.handlePointerEvent(2, mouse.x, mouse.y, width, height); // ACTION_MOVE
                    }
                }
                onReleased: function(mouse) {
                    if (mouse.button === Qt.LeftButton) {
                        mirrorState.handlePointerEvent(1, mouse.x, mouse.y, width, height); // ACTION_UP
                    }
                }
                onWheel: function(wheel) {
                    mirrorState.handleWheelScroll(wheel.x, wheel.y, width, height, wheel.angleDelta.y);
                }
            }

            // Exclusive Feature: 120Hz Glowing Laser Pointer Overlay with Fluid Trail!
            Item {
                anchors.fill: parent
                visible: mirrorState.laserActive

                Repeater {
                    model: 4
                    delegate: Rectangle {
                        required property int index
                        property real sz: 18 - index * 3
                        width: sz; height: sz; radius: sz * 0.5
                        x: mirrorState.laserNormX * parent.width - sz * 0.5
                        y: mirrorState.laserNormY * parent.height - sz * 0.5
                        color: index === 0 ? "#FF2E63" : Qt.rgba(1.0, 0.18, 0.39, 0.45 - index * 0.10)
                        Behavior on x { SpringAnimation { spring: 9.0 - index * 1.8; damping: 0.42 } }
                        Behavior on y { SpringAnimation { spring: 9.0 - index * 1.8; damping: 0.42 } }
                    }
                }
            }

            // Exclusive Feature: Magic Input 4-Point Homography Calibration Overlay
            Rectangle {
                anchors.fill: parent
                visible: root.showCalibration
                color: Qt.rgba(0.02, 0.03, 0.06, 0.78)

                ColumnLayout {
                    anchors.centerIn: parent; width: parent.width - 40; spacing: 10
                    Text { Layout.fillWidth: true; horizontalAlignment: Text.AlignHCenter; text: appState.isRtl ? "کالیبراسیون ۴ نقطه Magic Input (Homography)" : "Magic Input 4-Point Homography Calibration"; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 13; font.weight: Font.Bold }
                    Text { Layout.fillWidth: true; horizontalAlignment: Text.AlignHCenter; wrapMode: Text.Wrap; text: appState.isRtl ? "پورت MagicUDP روی 53555 فعال می‌شود تا گوشی مثل تاچ‌پد/قلم دقیق عمل کند." : "Binds MagicUDP port 53555 so phone touch maps cleanly via 3x3 perspective homography."; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 11 }
                    RowLayout {
                        Layout.alignment: Qt.AlignHCenter; spacing: 8
                        LuminaButton {
                            theme: root.theme; motion: root.motion; compact: true; active: true
                            text: appState.isRtl ? "کالیبراسیون خودکار ۱:۱" : "Calibrate 1:1"
                            onClicked: { mirrorState.applyFourPointCalibration(0.0, 0.0, 1.0, 0.0, 1.0, 1.0, 0.0, 1.0); root.showCalibration = false; }
                        }
                        LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: appState.isRtl ? "بستن" : "Close"; onClicked: root.showCalibration = false }
                    }
                }
            }
        }

        // Floating Persian Quick-Type Bar (Injects گ پ ژ چ directly via Phase 2 Daemon!)
        LuminaSurface {
            visible: root.showPersianBar
            anchors.horizontalCenter: parent.horizontalCenter
            anchors.top: parent.top
            width: 380; height: 46; radius: 23
            backdropTarget: root.backdropTarget; sharedBackdrop: root.sharedBackdrop; theme: root.theme
            RowLayout {
                anchors.fill: parent; anchors.leftMargin: 12; anchors.rightMargin: 8; spacing: 6
                TextField {
                    id: faInput; Layout.fillWidth: true
                    placeholderText: appState.isRtl ? "متن فارسی بنویس و Enter بزن (گ پ ژ چ)..." : "Type Persian / Unicode & press Enter..."
                    color: "#FFFFFF"; placeholderTextColor: "#94A3B8"; font.family: root.theme.fontFamily; font.pixelSize: 12
                    background: Rectangle { color: "transparent" }
                    onAccepted: { mirrorState.sendPersianText(faInput.text); faInput.text = ""; }
                }
                LuminaButton { theme: root.theme; motion: root.motion; compact: true; active: true; text: appState.isRtl ? "ارسال" : "Send"; onClicked: { mirrorState.sendPersianText(faInput.text); faInput.text = ""; } }
            }
        }
    }

    // Floating Magnetic MirrorDock (Bottom Center!)
    LuminaSurface {
        anchors.horizontalCenter: parent.horizontalCenter
        anchors.bottom: parent.bottom
        anchors.bottomMargin: 16
        width: Math.min(parent.width - 36, dockRow.implicitWidth + 28)
        height: 54; radius: 27
        backdropTarget: root.backdropTarget; sharedBackdrop: root.sharedBackdrop; theme: root.theme

        RowLayout {
            id: dockRow
            anchors.fill: parent; anchors.leftMargin: 14; anchors.rightMargin: 14; spacing: 6

            LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconGlyph: "⌂"; text: appState.isRtl ? "خانه" : "Home"; onClicked: root.exitMirrorRequested() }
            Rectangle { Layout.preferredWidth: 1; Layout.preferredHeight: 20; color: Qt.rgba(1, 1, 1, 0.14) }

            LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: "◁"; onClicked: mirrorState.sendKey(4) }   // Back
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: "○"; onClicked: mirrorState.sendKey(3) }   // Home
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: "▢"; onClicked: mirrorState.sendKey(187) } // Recents
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: "↻"; onClicked: mirrorState.rotateDisplay() }
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: "−"; onClicked: mirrorState.sendKey(25) }  // Vol-
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: "+"; onClicked: mirrorState.sendKey(24) }  // Vol+

            LuminaButton { theme: root.theme; motion: root.motion; compact: true; active: netState.phonePanelOff; text: appState.isRtl ? "صفحه" : "Panel"; onClicked: mirrorState.togglePhonePanelOff() }
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; active: root.showPersianBar; text: appState.isRtl ? "تایپ فارسی" : "Persian"; onClicked: root.showPersianBar = !root.showPersianBar }
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; active: mirrorState.magicInputActive; text: "Magic"; onClicked: { mirrorState.toggleMagicInput(); if (mirrorState.magicInputActive) root.showCalibration = true; } }
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; active: mirrorState.laserActive; text: appState.isRtl ? "لیزر" : "Laser"; onClicked: mirrorState.laserActive = !mirrorState.laserActive }

            Rectangle {
                Layout.preferredHeight: 28; Layout.preferredWidth: stTxt.implicitWidth + 16; radius: 14
                color: Qt.rgba(0, 0, 0, 0.36)
                Text { id: stTxt; anchors.centerIn: parent; LayoutMirroring.enabled: false; text: mirrorState.streamFps + " FPS"; color: "#6EE7B7"; font.family: "Consolas"; font.pixelSize: 11 }
            }
        }
    }
}
