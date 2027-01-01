import QtQuick
import QtQuick.Layouts
import QtQuick.Window
import SyncFrame.Video 2.0

Window {
    id: win
    width: 720; height: 472
    minimumWidth: 520; minimumHeight: 340
    visible: true
    color: "transparent"
    title: "SyncFrame 2.0 — Camera2 Webcam"
    flags: Qt.Window | Qt.FramelessWindowHint

    signal closedRequested()

    Component.onCompleted: appState.registerGlassWindow(win, true, true)
    onClosing: { webcamState.stopWebcam(); closedRequested(); }

    LuminaTheme { id: lumina }
    LuminaMotion { id: luminaMotion }

    AcrylicShell {
        anchors.fill: parent
        theme: lumina
        cornerRadius: webcamState.cleanFeedMode ? 0 : 18
        LayoutMirroring.enabled: appState.isRtl
        LayoutMirroring.childrenInherit: true

        ColumnLayout {
            anchors.fill: parent; spacing: 0

            // Slim Draggable Top Bar
            Item {
                visible: !webcamState.cleanFeedMode
                Layout.fillWidth: true; Layout.preferredHeight: 34
                MouseArea { anchors.fill: parent; onPressed: win.startSystemMove() }
                RowLayout {
                    anchors.fill: parent; anchors.leftMargin: 10; anchors.rightMargin: 8; spacing: 6
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "home"; onClicked: win.close() }
                    LuminaIcon { name: "webcam"; width: 16; height: 16; color: lumina.primary }
                    Text { text: appState.isRtl ? "وب‌کم واقعی Camera2 (سنسور خام H.265)" : "Real Camera2 Raw Sensor Webcam (H.265)"; color: "#E2E8F0"; font.family: lumina.fontFamily; font.pixelSize: 11; font.weight: Font.Bold; Layout.fillWidth: true }
                    Text { LayoutMirroring.enabled: false; text: webcamState.webcamFps + " FPS"; color: "#6EE7B7"; font.family: "Consolas"; font.pixelSize: 10 }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "close"; danger: true; onClicked: win.close() }
                }
            }

            // 16:9 Live Camera2 Surface (`channelId: "webcam"`)
            Rectangle {
                Layout.fillWidth: true; Layout.fillHeight: true
                Layout.margins: webcamState.cleanFeedMode ? 0 : 6
                radius: webcamState.cleanFeedMode ? 0 : 14
                color: "#030407"; clip: true

                MirrorVideoItem {
                    id: camItem
                    channelId: "webcam"
                    anchors.fill: parent
                    scale: webcamState.zoomFactor
                    rotation: webcamState.rotationDeg
                    transform: Scale { origin.x: camItem.width * 0.5; origin.y: camItem.height * 0.5; xScale: webcamState.mirrorFlip ? -1.0 : 1.0 }
                    Behavior on scale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.jellySpring; damping: luminaMotion.jellyDamping } }
                    Behavior on rotation { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.jellySpring; damping: luminaMotion.jellyDamping } }
                }

                ColumnLayout {
                    anchors.centerIn: parent; width: parent.width - 48; spacing: 10
                    visible: !camItem.hasFrame
                    LuminaIcon { Layout.alignment: Qt.AlignHCenter; name: "webcam"; width: 44; height: 44; color: lumina.primary }
                    Text { Layout.fillWidth: true; horizontalAlignment: Text.AlignHCenter; wrapMode: Text.Wrap; text: webcamState.statusText; color: "#CBD5E1"; font.family: lumina.fontFamily; font.pixelSize: 11 }
                    LuminaButton { Layout.alignment: Qt.AlignHCenter; theme: lumina; motion: luminaMotion; active: true; text: appState.isRtl ? "شروع دوربین واقعی (Camera2)" : "Start Real Camera2 Feed"; onClicked: webcamState.startWebcam() }
                }

                MouseArea { anchors.fill: parent; enabled: webcamState.cleanFeedMode; onClicked: webcamState.cleanFeedMode = false }
            }

            // Slim Bottom Control Bar (Real Hardware Lens, Torch, Hardware Zoom, Resolution, OBS Clean!)
            RowLayout {
                visible: !webcamState.cleanFeedMode
                Layout.fillWidth: true; Layout.margins: 8; Layout.topMargin: 2; spacing: 6
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; active: webcamState.webcamActive; text: webcamState.webcamActive ? (appState.isRtl ? "توقف" : "Stop") : (appState.isRtl ? "شروع" : "Start"); onClicked: { if (webcamState.webcamActive) webcamState.stopWebcam(); else webcamState.startWebcam(); } }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; text: webcamState.frontLens ? (appState.isRtl ? "لنز جلو" : "Front") : (appState.isRtl ? "لنز عقب" : "Rear"); onClicked: webcamState.switchLens() }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; active: webcamState.torchOn; text: appState.isRtl ? "فلاش" : "Torch"; onClicked: webcamState.toggleTorch() }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; active: webcamState.mirrorFlip; text: appState.isRtl ? "آینه" : "Flip"; onClicked: webcamState.toggleMirrorFlip() }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "rotate"; onClicked: webcamState.rotateCamera() }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; text: webcamState.resolutionLabel; onClicked: webcamState.cycleResolution() }
                Text { LayoutMirroring.enabled: false; text: webcamState.zoomFactor.toFixed(1) + "x"; color: lumina.primary; font.family: "Consolas"; font.pixelSize: 11 }
                LuminaSlider { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; from: 1.0; to: 4.0; value: webcamState.zoomFactor; onMoved: function(v) { webcamState.zoomFactor = v; } }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; active: webcamState.cleanFeedMode; text: "OBS Clean"; onClicked: webcamState.cleanFeedMode = true }
            }
        }
        LuminaToastBanner { theme: lumina; bottomOffset: 54 }
        MouseArea { z: 200; anchors.right: parent.right; anchors.bottom: parent.bottom; width: 16; height: 16; cursorShape: Qt.SizeFDiagCursor; onPressed: win.startSystemResize(Qt.RightEdge | Qt.BottomEdge) }
    }
}
