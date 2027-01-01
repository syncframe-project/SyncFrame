import QtQuick
import QtQuick.Layouts
import QtQuick.Window
import SyncFrame.Video 2.0

Window {
    id: win
    property bool pinOnTop: false

    width: 840; height: 520
    minimumWidth: 720; minimumHeight: 420
    visible: true
    color: "transparent"
    title: "SyncFrame 2.0 — 4K Camera2 Webcam"
    flags: Qt.Window | Qt.FramelessWindowHint | (pinOnTop ? Qt.WindowStaysOnTopHint : 0)
    transientParent: null

    signal closedRequested()

    Component.onCompleted: {
        appState.registerGlassWindow(win, true, true);
        if (netState.isConnected && !webcamState.webcamActive) {
            Qt.callLater(function() { webcamState.startWebcam(); });
        }
    }
    onPinOnTopChanged: { if (visible) Qt.callLater(function() { appState.registerGlassWindow(win, true, true); }); }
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

            Item {
                visible: !webcamState.cleanFeedMode
                Layout.fillWidth: true; Layout.preferredHeight: 38
                MouseArea { anchors.fill: parent; onPressed: win.startSystemMove() }
                RowLayout {
                    anchors.fill: parent; anchors.leftMargin: 10; anchors.rightMargin: 10; spacing: 6
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "home"; tipText: appState.isRtl ? "بازگشت به لانچر" : "Back to Launcher"; onClicked: win.close() }
                    LuminaIcon { name: "webcam"; width: 16; height: 16; color: lumina.primary }
                    Text { text: appState.isRtl ? "وب‌کم واقعی 4K Camera2" : "4K Camera2 Raw Webcam"; color: "#E2E8F0"; font.family: lumina.fontFamily; font.pixelSize: 12; font.weight: Font.Bold; Layout.fillWidth: true }
                    Text { text: webcamState.webcamFps + " FPS"; color: "#6EE7B7"; font.family: "Consolas"; font.pixelSize: 11; font.weight: Font.Bold }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; active: webcamState.inStandby; text: webcamState.inStandby ? (appState.isRtl ? "بیدار کردن" : "Wake") : (appState.isRtl ? "حالت خواب" : "Standby"); tipText: appState.isRtl ? "خواباندن سنسور گوشی در بیکاری (صفر مصرف باتری)" : "Pause phone sensor (0% battery drain)"; onClicked: webcamState.toggleStandby() }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; active: webcamState.obsAutoEnabled; text: "OBS Auto"; tipText: appState.isRtl ? "روشن خودکار هنگام اجرای OBS و خواب خودکار پس از بستن OBS" : "Auto-Wake with OBS Studio"; onClicked: webcamState.obsAutoEnabled = !webcamState.obsAutoEnabled }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; active: win.pinOnTop; iconName: "pin"; tipText: appState.isRtl ? "سنجاق روی پنجره‌ها" : "Pin on Top"; onClicked: win.pinOnTop = !win.pinOnTop }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "minimize"; tipText: appState.isRtl ? "کوچک کردن" : "Minimize"; onClicked: win.showMinimized() }
                }
            }

            Rectangle {
                Layout.fillWidth: true; Layout.fillHeight: true
                Layout.margins: webcamState.cleanFeedMode ? 0 : 6
                radius: webcamState.cleanFeedMode ? 0 : 14
                color: "#030407"; clip: true

                MirrorVideoItem {
                    id: camItem; channelId: "webcam"; anchors.fill: parent
                    scale: webcamState.zoomFactor; rotation: webcamState.rotationDeg
                    transform: Scale { origin.x: camItem.width * 0.5; origin.y: camItem.height * 0.5; xScale: webcamState.mirrorFlip ? -1.0 : 1.0 }
                    Behavior on scale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.jellySpring; damping: luminaMotion.jellyDamping } }
                    Behavior on rotation { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.jellySpring; damping: luminaMotion.jellyDamping } }
                }

                ColumnLayout {
                    anchors.centerIn: parent; width: parent.width - 48; spacing: 10
                    visible: !camItem.hasFrame
                    LuminaIcon { Layout.alignment: Qt.AlignHCenter; name: "webcam"; width: 44; height: 44; color: lumina.primary }
                    Text { Layout.fillWidth: true; horizontalAlignment: Text.AlignHCenter; wrapMode: Text.Wrap; text: webcamState.statusText; color: "#CBD5E1"; font.family: lumina.fontFamily; font.pixelSize: 11 }
                    LuminaButton { Layout.alignment: Qt.AlignHCenter; theme: lumina; motion: luminaMotion; active: true; text: appState.isRtl ? "شروع دوربین واقعی 4K/1080p" : "Start Camera2 Feed"; onClicked: webcamState.startWebcam() }
                }

                MouseArea { anchors.fill: parent; enabled: webcamState.cleanFeedMode; onClicked: webcamState.cleanFeedMode = false }
            }

            RowLayout {
                visible: !webcamState.cleanFeedMode
                Layout.fillWidth: true; Layout.margins: 8; Layout.topMargin: 2; spacing: 5
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 54; text: webcamState.frontLens ? (appState.isRtl ? "جلو" : "Front") : (appState.isRtl ? "عقب" : "Rear"); tipText: appState.isRtl ? "تعویض لنز" : "Switch Lens"; onClicked: webcamState.switchLens() }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 62; active: webcamState.resolutionLabel === "4K UHD"; text: webcamState.resolutionLabel; tipText: appState.isRtl ? "تغییر کیفیت: 4K / 1080p / 720p" : "Cycle 4K / 1080p / 720p"; onClicked: webcamState.cycleResolution() }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 54; text: webcamState.targetFps + " FPS"; tipText: appState.isRtl ? "تغییر فریم‌ریت: 60 / 30 / 24 FPS" : "Cycle 60 / 30 / 24 FPS"; onClicked: webcamState.cycleFps() }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 48; active: webcamState.torchOn; text: appState.isRtl ? "فلاش" : "Torch"; onClicked: webcamState.toggleTorch() }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 44; active: webcamState.mirrorFlip; text: appState.isRtl ? "آینه" : "Flip"; onClicked: webcamState.toggleMirrorFlip() }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "rotate"; tipText: appState.isRtl ? "چرخش ۹۰°" : "Rotate 90°"; onClicked: webcamState.rotateCamera() }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "screenshot"; tipText: appState.isRtl ? "عکاسی فوری (PNG + کلیپ‌بورد)" : "1-Click Photo (PNG + Clipboard)"; onClicked: webcamState.capturePhoto() }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 56; danger: webcamState.isRecording; text: webcamState.isRecording ? "■ REC" : "● REC"; tipText: appState.isRtl ? "ضبط مستقیم ویدیو روی سیستم" : "Direct Video Recording"; onClicked: webcamState.toggleVideoRecording() }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "files"; tipText: appState.isRtl ? "پوشه عکس‌ها و فیلم‌ها" : "Open SyncFrameCamera Folder"; onClicked: webcamState.openCameraFolder() }
                Text { text: webcamState.zoomFactor.toFixed(1) + "x"; color: lumina.primary; font.family: "Consolas"; font.pixelSize: 10 }
                LuminaSlider { Layout.fillWidth: true; Layout.minimumWidth: 64; theme: lumina; motion: luminaMotion; from: 1.0; to: 4.0; value: webcamState.zoomFactor; onMoved: function(v) { webcamState.zoomFactor = v; } }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 64; active: webcamState.cleanFeedMode; text: "OBS Clean"; tipText: appState.isRtl ? "کپچر بدون حاشیه برای OBS" : "Borderless Clean Feed"; onClicked: webcamState.cleanFeedMode = true }
            }
        }
        LuminaToastBanner { theme: lumina; bottomOffset: 56 }
        WindowResizeEdges { visible: !webcamState.cleanFeedMode; targetWindow: win }
    }
}
