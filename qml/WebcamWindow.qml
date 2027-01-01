import QtQuick
import QtQuick.Layouts
import QtQuick.Window
import SyncFrame.Video 2.0

Window {
    id: win
    width: 784; height: 492
    minimumWidth: 660; minimumHeight: 380
    visible: true
    color: "transparent"
    title: "SyncFrame 2.0 — Camera2 Webcam"
    flags: Qt.Window | Qt.FramelessWindowHint
    transientParent: null

    signal closedRequested()

    Component.onCompleted: {
        appState.registerGlassWindow(win, true, true);
        if (netState.isConnected && !webcamState.webcamActive) {
            Qt.callLater(function() { webcamState.startWebcam(); });
        }
    }
    onClosing: { webcamState.stopWebcam(); closedRequested(); }

    LuminaTheme { id: lumina }
    LuminaMotion { id: luminaMotion }

    AcrylicShell {
        anchors.fill: parent
        theme: lumina
        cornerRadius: webcamState.cleanFeedMode ? 0 : 18
        LayoutMirroring.enabled: false
        LayoutMirroring.childrenInherit: true

        ColumnLayout {
            anchors.fill: parent; spacing: 0

            // Slim Draggable Top Bar (Single Home button + Minimize — no duplicate Close!)
            Item {
                visible: !webcamState.cleanFeedMode
                Layout.fillWidth: true; Layout.preferredHeight: 36
                MouseArea { anchors.fill: parent; onPressed: win.startSystemMove() }
                RowLayout {
                    anchors.fill: parent; anchors.leftMargin: 10; anchors.rightMargin: 10; spacing: 8
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "home"; tipText: appState.isRtl ? "بازگشت به صفحه اصلی" : "Back to Launcher"; onClicked: win.close() }
                    LuminaIcon { name: "webcam"; width: 16; height: 16; color: lumina.primary }
                    Text { text: appState.isRtl ? "وب‌کم واقعی Camera2 (720p / 1080p)" : "Real Camera2 Raw Sensor Webcam"; color: "#E2E8F0"; font.family: lumina.fontFamily; font.pixelSize: 12; font.weight: Font.Bold; Layout.fillWidth: true }
                    Text { text: webcamState.webcamFps + " FPS"; color: "#6EE7B7"; font.family: "Consolas"; font.pixelSize: 11; font.weight: Font.Bold }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "minimize"; tipText: appState.isRtl ? "مینیمایز در تسکبار" : "Minimize"; onClicked: win.showMinimized() }
                }
            }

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

            // Compact Bottom Control Bar (100% fits cleanly inside 660px..784px width — zero overflow!)
            RowLayout {
                visible: !webcamState.cleanFeedMode
                Layout.fillWidth: true; Layout.margins: 8; Layout.topMargin: 2; spacing: 5
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 56; active: webcamState.webcamActive; text: webcamState.webcamActive ? (appState.isRtl ? "توقف" : "Stop") : (appState.isRtl ? "شروع" : "Start"); onClicked: { if (webcamState.webcamActive) webcamState.stopWebcam(); else webcamState.startWebcam(); } }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 62; text: webcamState.frontLens ? (appState.isRtl ? "جلو" : "Front") : (appState.isRtl ? "عقب" : "Rear"); tipText: appState.isRtl ? "تعویض لنز جلو و عقب" : "Switch Lens"; onClicked: webcamState.switchLens() }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 54; active: webcamState.torchOn; text: appState.isRtl ? "فلاش" : "Torch"; tipText: appState.isRtl ? "چراغ‌قوه دوربین عقب" : "Toggle Rear Torch"; onClicked: webcamState.toggleTorch() }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 50; active: webcamState.mirrorFlip; text: appState.isRtl ? "آینه" : "Flip"; onClicked: webcamState.toggleMirrorFlip() }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "rotate"; tipText: appState.isRtl ? "چرخش ۹۰ درجه" : "Rotate 90°"; onClicked: webcamState.rotateCamera() }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 88; text: webcamState.resolutionLabel; tipText: appState.isRtl ? "تغییر کیفیت 720p / 1080p" : "Toggle 720p / 1080p"; onClicked: webcamState.cycleResolution() }
                Text { text: webcamState.zoomFactor.toFixed(1) + "x"; color: lumina.primary; font.family: "Consolas"; font.pixelSize: 10 }
                LuminaSlider { Layout.fillWidth: true; Layout.minimumWidth: 72; theme: lumina; motion: luminaMotion; from: 1.0; to: 4.0; value: webcamState.zoomFactor; onMoved: function(v) { webcamState.zoomFactor = v; } }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 74; active: webcamState.cleanFeedMode; text: "OBS Clean"; tipText: appState.isRtl ? "خروجی تمیز برای OBS و Meet" : "Clean Feed for OBS/Meet"; onClicked: webcamState.cleanFeedMode = true }
            }
        }
        LuminaToastBanner { theme: lumina; bottomOffset: 54 }
        WindowResizeEdges { visible: !webcamState.cleanFeedMode; targetWindow: win }
    }
}
