import QtQuick
import QtQuick.Layouts
import SyncFrame.Video 2.0

Item {
    id: root
    required property Item backdropTarget
    required property var sharedBackdrop
    required property var theme
    required property var motion

    property string appPkg: dexState.activeWindowPkg
    property string appDisplayTitle: {
        if (!appPkg || appPkg.length === 0) return "Android App";
        var parts = appPkg.split(".");
        return parts.length > 0 ? parts[parts.length - 1] : appPkg;
    }
    property bool maximizedWin: false
    property real savedX: 150
    property real savedY: 42
    property real savedW: 760
    property real savedH: 520

    visible: appPkg.length > 0
    x: maximizedWin ? 20 : savedX
    y: maximizedWin ? 18 : savedY
    width: maximizedWin ? Math.max(540, parent.width - 40) : savedW
    height: maximizedWin ? Math.max(420, parent.height - 96) : savedH

    onXChanged: winSurface.syncBackdropRect()
    onYChanged: winSurface.syncBackdropRect()
    onWidthChanged: winSurface.syncBackdropRect()
    onHeightChanged: winSurface.syncBackdropRect()

    onMaximizedWinChanged: {
        if (visible) Qt.callLater(function() { dexState.resizeDexAppDisplay(Math.round(root.width), Math.round(root.height - 40)); });
    }
    onAppPkgChanged: {
        if (appPkg.length > 0) Qt.callLater(function() { dexState.resizeDexAppDisplay(Math.round(root.width), Math.round(root.height - 40)); });
    }

    LuminaSurface {
        id: winSurface
        anchors.fill: parent
        backdropTarget: root.backdropTarget
        sharedBackdrop: root.sharedBackdrop
        theme: root.theme
        radius: root.theme.isLiquidGlass ? 16 : 22
        accentColor: root.theme.primary
    }

    ColumnLayout {
        anchors.fill: parent; anchors.margins: 4; spacing: 0

        Item {
            Layout.fillWidth: true; Layout.preferredHeight: 36
            MouseArea {
                anchors.fill: parent
                enabled: !root.maximizedWin
                drag.target: root
                drag.minimumX: 10; drag.minimumY: 10
                drag.maximumX: Math.max(10, root.parent.width - root.width - 10)
                drag.maximumY: Math.max(10, root.parent.height - root.height - 84)
                onReleased: { root.savedX = root.x; root.savedY = root.y; }
                onDoubleClicked: root.maximizedWin = !root.maximizedWin
            }
            RowLayout {
                anchors.fill: parent; anchors.leftMargin: 12; anchors.rightMargin: 6; spacing: 8
                Rectangle { width: 8; height: 8; radius: 4; color: mirrorState.isStreaming ? "#10B981" : "#F59E0B" }
                Text { text: root.appDisplayTitle + "  •  " + Math.round(root.width) + "×" + Math.round(root.height - 40) + "  •  " + mirrorState.streamFps + " FPS"; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 12; font.weight: Font.Bold; Layout.fillWidth: true; elide: Text.ElideRight }
                LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "back"; tipText: "Back"; onClicked: mirrorState.sendKey(4) }
                LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "keyboard"; active: mirrorState.persianKeyboardMode; tipText: appState.isRtl ? "کیبورد فارسی ISIRI" : "Persian ISIRI"; onClicked: mirrorState.persianKeyboardMode = !mirrorState.persianKeyboardMode }
                LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "minimize"; tipText: appState.isRtl ? "مینیمایز" : "Minimize"; onClicked: dexState.toggleMinimizeDexWindow(root.appPkg) }
                LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "maximize"; tipText: appState.isRtl ? "تمام‌صفحه / عادی" : "Maximize"; onClicked: root.maximizedWin = !root.maximizedWin }
                LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "close"; danger: true; tipText: appState.isRtl ? "بستن پنجره" : "Close"; onClicked: dexState.closeDexWindow(root.appPkg) }
            }
        }

        Rectangle {
            id: appCanvas
            Layout.fillWidth: true; Layout.fillHeight: true; radius: 12; color: "#030407"; clip: true
            focus: root.visible

            Keys.onPressed: function(event) {
                if (mirrorState.handlePhysicalKeyPress(event.key, event.modifiers, event.text)) event.accepted = true;
            }

            MirrorVideoItem { id: dexVid; channelId: "dex_app"; anchors.fill: parent }

            MouseArea {
                anchors.fill: parent; hoverEnabled: true
                acceptedButtons: Qt.LeftButton | Qt.RightButton | Qt.MiddleButton
                onPressed: function(mouse) {
                    appCanvas.forceActiveFocus();
                    if (mouse.button === Qt.RightButton) { mirrorState.sendKey(4); return; }
                    if (mouse.button === Qt.MiddleButton) { mirrorState.sendKey(3); return; }
                    mirrorState.handlePointerEvent(0, mouse.x, mouse.y, width, height);
                }
                onPositionChanged: function(mouse) { if (pressed && (mouse.buttons & Qt.LeftButton)) mirrorState.handlePointerEvent(2, mouse.x, mouse.y, width, height); }
                onReleased: function(mouse) { if (mouse.button === Qt.LeftButton) mirrorState.handlePointerEvent(1, mouse.x, mouse.y, width, height); }
                onCanceled: mirrorState.handlePointerEvent(1, mouseX, mouseY, width, height)
                onWheel: function(wheel) { mirrorState.handleWheelScroll(wheel.x, wheel.y, width, height, wheel.angleDelta.y); }
            }
        }
    }

    MouseArea {
        visible: !root.maximizedWin
        anchors.right: parent.right; anchors.bottom: parent.bottom; width: 18; height: 18
        cursorShape: Qt.SizeFDiagCursor
        property real sX: 0; property real sY: 0; property real sW: 0; property real sH: 0
        onPressed: function(m) { sX = m.x; sY = m.y; sW = root.savedW; sH = root.savedH; }
        onPositionChanged: function(m) {
            if (!pressed) return;
            root.savedW = Math.max(420, Math.min(root.parent.width - root.x - 16, sW + (m.x - sX)));
            root.savedH = Math.max(360, Math.min(root.parent.height - root.y - 84, sH + (m.y - sY)));
        }
        onReleased: dexState.resizeDexAppDisplay(Math.round(root.savedW), Math.round(root.savedH - 40))
    }
}
