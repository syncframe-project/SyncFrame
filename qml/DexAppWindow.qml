import QtQuick
import QtQuick.Layouts
import SyncFrame.Video 2.0

Item {
    id: root
    required property Item backdropTarget
    required property Item sharedBackdrop
    required property var theme
    required property var motion

    property string appPkg: ""
    property string appLabel: ""
    property string appIconUrl: ""
    property int slotIndex: 0
    property string videoChannelId: "dex_app_0"
    property bool isMinimized: false
    property bool isFocusedWindow: dexState.activeWindowPkg === appPkg
    property bool maximized: false

    visible: appPkg.length > 0 && !isMinimized
    z: isFocusedWindow ? 28 : 24

    property real normW: Math.min(980, Math.max(760, (parent ? parent.width : 1280) * 0.68))
    property real normH: Math.min(640, Math.max(500, (parent ? parent.height : 800) * 0.72))
    property real normX: 140 + (slotIndex * 48)
    property real normY: 34 + (slotIndex * 28)

    x: maximized ? 14 : normX
    y: maximized ? 14 : normY
    width: maximized ? Math.max(480, (parent ? parent.width : 1280) - 28) : normW
    height: maximized ? Math.max(360, (parent ? parent.height : 800) - 96) : normH

    function clampNormBounds() {
        if (!parent) return;
        var maxX = Math.max(12, parent.width - normW - 12);
        var maxY = Math.max(12, parent.height - normH - 84);
        normX = Math.max(12, Math.min(maxX, normX));
        normY = Math.max(12, Math.min(maxY, normY));
    }

    function snapHalf(leftSide) {
        if (!parent) return;
        maximized = false;
        var halfW = Math.max(460, Math.floor((parent.width - 36) * 0.5));
        var fullH = Math.max(400, parent.height - 96);
        normW = halfW; normH = fullH;
        normX = leftSide ? 14 : (halfW + 22);
        normY = 14;
        clampNormBounds();
    }

    Component.onCompleted: clampNormBounds()
    onXChanged: shellSurf.syncBackdropRect()
    onYChanged: shellSurf.syncBackdropRect()
    onWidthChanged: { shellSurf.syncBackdropRect(); if (visible) resizeSyncTimer.restart(); }
    onHeightChanged: { shellSurf.syncBackdropRect(); if (visible) resizeSyncTimer.restart(); }

    Timer {
        id: resizeSyncTimer
        interval: 420; repeat: false
        onTriggered: {
            if (root.visible && videoArea.width > 200 && videoArea.height > 200) {
                dexState.resizeDexSlotDisplay(root.slotIndex, Math.round(videoArea.width), Math.round(videoArea.height));
            }
        }
    }

    LuminaSurface {
        id: shellSurf
        anchors.fill: parent
        backdropTarget: root.backdropTarget
        sharedBackdrop: root.sharedBackdrop
        theme: root.theme
        radius: root.theme.isLiquidGlass ? 16 : 20

        ColumnLayout {
            anchors.fill: parent; spacing: 0

            Item {
                id: titleBar
                Layout.fillWidth: true; Layout.preferredHeight: 36

                MouseArea {
                    anchors.fill: parent
                    property real pressGlobalX: 0
                    property real pressGlobalY: 0
                    property real origNormX: 0
                    property real origNormY: 0
                    onPressed: function(m) {
                        dexState.focusDexWindow(root.appPkg);
                        var pt = titleBar.mapToItem(root.parent, m.x, m.y);
                        pressGlobalX = pt.x; pressGlobalY = pt.y;
                        origNormX = root.normX; origNormY = root.normY;
                    }
                    onPositionChanged: function(m) {
                        if (!pressed || !root.parent) return;
                        var pt = titleBar.mapToItem(root.parent, m.x, m.y);
                        var dx = pt.x - pressGlobalX;
                        var dy = pt.y - pressGlobalY;
                        if (root.maximized && (Math.abs(dx) > 10 || Math.abs(dy) > 10)) {
                            root.maximized = false;
                            root.normX = pt.x - root.normW * 0.5;
                            root.normY = Math.max(12, pt.y - 18);
                            origNormX = root.normX; origNormY = root.normY;
                            pressGlobalX = pt.x; pressGlobalY = pt.y;
                            root.clampNormBounds();
                            return;
                        }
                        if (!root.maximized) {
                            root.normX = origNormX + dx;
                            root.normY = origNormY + dy;
                            root.clampNormBounds();
                        }
                    }
                    onDoubleClicked: { root.maximized = !root.maximized; root.clampNormBounds(); }
                }

                RowLayout {
                    anchors.fill: parent; anchors.leftMargin: 10; anchors.rightMargin: 8; spacing: 6
                    Image { visible: root.appIconUrl.length > 0; Layout.preferredWidth: 18; Layout.preferredHeight: 18; source: root.appIconUrl; fillMode: Image.PreserveAspectFit; smooth: true }
                    LuminaIcon { visible: root.appIconUrl.length === 0; name: "apps"; width: 16; height: 16; color: root.theme.primary }
                    Text { text: root.appLabel; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 12; font.weight: Font.Bold; Layout.fillWidth: true; elide: Text.ElideRight }

                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; minWidthOverride: 34; text: "◧"; tipText: appState.isRtl ? "چسباندن نیمه چپ (۵۰/۵۰)" : "Snap Left 50%"; onClicked: root.snapHalf(true) }
                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; minWidthOverride: 34; text: "◨"; tipText: appState.isRtl ? "چسباندن نیمه راست (۵۰/۵۰)" : "Snap Right 50%"; onClicked: root.snapHalf(false) }
                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "back"; tipText: appState.isRtl ? "بازگشت اندروید" : "Android Back"; onClicked: mirrorState.sendKey(4) }
                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "minimize"; tipText: appState.isRtl ? "مینیمایز" : "Minimize"; onClicked: dexState.minimizeDexWindow(root.appPkg) }
                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "maximize"; tipText: appState.isRtl ? "تمام‌صفحه" : "Maximize"; onClicked: { root.maximized = !root.maximized; root.clampNormBounds(); } }
                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "close"; danger: true; tipText: appState.isRtl ? "بستن برنامه" : "Close App"; onClicked: dexState.closeDexWindow(root.appPkg) }
                }
            }

            Rectangle {
                id: videoArea
                Layout.fillWidth: true; Layout.fillHeight: true
                Layout.margins: 6; Layout.topMargin: 0
                radius: 12; color: "#030407"; clip: true
                focus: root.isFocusedWindow

                Keys.onPressed: function(event) {
                    if (mirrorState.handlePhysicalKeyPress(event.key, event.modifiers, event.text)) event.accepted = true;
                }

                MirrorVideoItem {
                    id: dexVid
                    channelId: root.videoChannelId
                    anchors.fill: parent
                }

                Text {
                    anchors.centerIn: parent; visible: !dexVid.hasFrame
                    text: appState.isRtl ? "در حال اتصال به نمایشگر مجازی ایزوله #" + (root.slotIndex + 1) + "..." : "Connecting isolated virtual display #" + (root.slotIndex + 1) + "..."
                    color: "#94A3B8"; font.family: root.theme.fontFamily; font.pixelSize: 11
                }

                MouseArea {
                    anchors.fill: parent; hoverEnabled: true
                    acceptedButtons: Qt.LeftButton | Qt.RightButton
                    onPressed: function(m) {
                        dexState.focusDexWindow(root.appPkg);
                        videoArea.forceActiveFocus();
                        mirrorState.setUhidFocus(true);
                        if (m.button === Qt.RightButton) { mirrorState.sendKey(4); return; }
                        mirrorState.handleDexSlotPointer(root.slotIndex, 0, m.x, m.y, width, height);
                    }
                    onPositionChanged: function(m) {
                        if (pressed && (m.buttons & Qt.LeftButton)) mirrorState.handleDexSlotPointer(root.slotIndex, 2, m.x, m.y, width, height);
                    }
                    onReleased: function(m) {
                        if (m.button === Qt.LeftButton) mirrorState.handleDexSlotPointer(root.slotIndex, 1, m.x, m.y, width, height);
                    }
                    onWheel: function(w) { mirrorState.handleDexSlotScroll(root.slotIndex, w.x, w.y, width, height, w.angleDelta.y); }
                }
            }
        }

        Rectangle {
            id: resizeGrip
            visible: !root.maximized
            anchors.right: parent.right; anchors.bottom: parent.bottom; anchors.margins: 4
            width: 16; height: 16; radius: 6; color: Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.42)
            MouseArea {
                anchors.fill: parent; cursorShape: Qt.SizeFDiagCursor
                property real gx: 0; property real gy: 0; property real sw: 0; property real sh: 0
                onPressed: function(m) {
                    var pt = resizeGrip.mapToItem(root.parent, m.x, m.y);
                    gx = pt.x; gy = pt.y; sw = root.normW; sh = root.normH;
                }
                onPositionChanged: function(m) {
                    if (!pressed || !root.parent) return;
                    var pt = resizeGrip.mapToItem(root.parent, m.x, m.y);
                    root.normW = Math.max(460, Math.min(root.parent.width - 28, sw + (pt.x - gx)));
                    root.normH = Math.max(340, Math.min(root.parent.height - 96, sh + (pt.y - gy)));
                    root.clampNormBounds();
                }
            }
        }
    }
}
