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

    property real normW: 640
    property real normH: 480
    property real normX: 140 + (slotIndex * 60)
    property real normY: 42 + (slotIndex * 34)

    x: maximized ? 16 : Math.max(12, Math.min((parent ? parent.width : 1280) - width - 12, normX))
    y: maximized ? 16 : Math.max(12, Math.min((parent ? parent.height : 800) - height - 80, normY))
    width: maximized ? Math.max(460, (parent ? parent.width : 1280) - 32) : normW
    height: maximized ? Math.max(360, (parent ? parent.height : 800) - 96) : normH

    function snapHalf(leftSide) {
        if (!parent) return;
        maximized = false;
        var halfW = Math.max(420, Math.floor((parent.width - 36) * 0.5));
        var fullH = Math.max(360, parent.height - 96);
        normW = halfW; normH = fullH;
        normX = leftSide ? 14 : (halfW + 22);
        normY = 14;
        resizeSyncTimer.restart();
    }

    onXChanged: shellSurf.syncBackdropRect()
    onYChanged: shellSurf.syncBackdropRect()
    onWidthChanged: { shellSurf.syncBackdropRect(); if (visible) resizeSyncTimer.restart(); }
    onHeightChanged: { shellSurf.syncBackdropRect(); if (visible) resizeSyncTimer.restart(); }

    Timer {
        id: resizeSyncTimer
        interval: 260; repeat: false
        onTriggered: {
            if (root.visible && videoArea.width > 120 && videoArea.height > 120) {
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
                Layout.fillWidth: true; Layout.preferredHeight: 36

                MouseArea {
                    anchors.fill: parent
                    property real startX: 0; property real startY: 0
                    onPressed: function(m) {
                        dexState.focusDexWindow(root.appPkg);
                        startX = m.x; startY = m.y;
                    }
                    onPositionChanged: function(m) {
                        if (pressed && !root.maximized) {
                            root.normX += (m.x - startX);
                            root.normY += (m.y - startY);
                        }
                    }
                    onDoubleClicked: root.maximized = !root.maximized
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
                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "maximize"; tipText: appState.isRtl ? "تمام‌صفحه" : "Maximize"; onClicked: root.maximized = !root.maximized }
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
            visible: !root.maximized
            anchors.right: parent.right; anchors.bottom: parent.bottom; anchors.margins: 4
            width: 16; height: 16; radius: 6; color: Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.35)
            MouseArea {
                anchors.fill: parent; cursorShape: Qt.SizeFDiagCursor
                property real sx: 0; property real sy: 0; property real sw: 0; property real sh: 0
                onPressed: function(m) { sx = m.x; sy = m.y; sw = root.normW; sh = root.normH; }
                onPositionChanged: function(m) {
                    if (pressed) {
                        root.normW = Math.max(420, Math.min(1440, sw + (m.x - sx)));
                        root.normH = Math.max(320, Math.min(960,  sh + (m.y - sy)));
                    }
                }
            }
        }
    }
}
