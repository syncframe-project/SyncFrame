import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import QtQuick.Window
import SyncFrame.Video 2.0

Window {
    id: win
    property bool isLandscape: mirrorState.isLandscapeStream || ((mirrorState.rotationQuarterTurns % 2) === 1)
    property bool dockHorizontal: isLandscape || (mirrorState.dockEdge === 1 || mirrorState.dockEdge === 3)
    property bool pinOnTop: false
    property bool fullScreenMode: false

    width: isLandscape ? 890 : 456
    height: isLandscape ? 530 : 816
    minimumWidth: 340; minimumHeight: 420
    visible: true
    color: "transparent"
    title: (netState.deviceModel !== "-" ? netState.deviceModel : "Android") + " — SyncFrame Mirror"
    flags: Qt.Window | Qt.FramelessWindowHint | (pinOnTop ? Qt.WindowStaysOnTopHint : 0)
    transientParent: null

    signal closedRequested()
    signal openConnectRequested(int screenX, int screenY)

    function ensureMirrorStarted() {
        if (netState.isConnected && netState.daemonRunning && !mirrorState.isStreaming) {
            mirrorState.startMirror("mirror");
        }
    }

    Component.onCompleted: {
        appState.registerGlassWindow(win, true, true);
        ensureMirrorStarted();
        videoCanvas.forceActiveFocus();
    }
    onActiveChanged: mirrorState.setUhidFocus(active)
    Connections {
        target: netState
        function onDaemonChanged() { win.ensureMirrorStarted(); }
        function onStateChanged()  { win.ensureMirrorStarted(); }
    }
    onPinOnTopChanged: { if (visible) Qt.callLater(function() { appState.registerGlassWindow(win, true, true); }); }
    onClosing: { mirrorState.setUhidFocus(false); mirrorState.stopMirror(true); closedRequested(); }

    LuminaTheme { id: lumina }
    LuminaMotion { id: luminaMotion }

    property var dockButtons: [
        { id: "launcher", ico: "home",       tipFa: "بازگشت به لانچر اصلی",          tipEn: "Back to Launcher",         act: false, danger: true },
        { id: "notifs",   ico: "bell",       tipFa: "پنل اعلان‌های گوشی (F5)",        tipEn: "Phone Notifications (F5)", act: false, danger: false },
        { id: "qset",     ico: "quick",      tipFa: "تنظیمات سریع گوشی (F6)",         tipEn: "Phone Quick Settings (F6)",act: false, danger: false },
        { id: "screen",   ico: "power",      tipFa: "خاموش/روشن صفحه گوشی",          tipEn: "Phone Screen Off / On",    act: netState.phonePanelOff, danger: false },
        { id: "back",     ico: "back",       tipFa: "بازگشت (Esc)",                   tipEn: "Back (Esc)",               act: false, danger: false },
        { id: "home",     ico: "mirror",     tipFa: "صفحه اصلی گوشی",                tipEn: "Phone Home",               act: false, danger: false },
        { id: "recents",  ico: "recents",    tipFa: "برنامه‌های اخیر",                tipEn: "Recent Apps",              act: false, danger: false },
        { id: "rotate",   ico: "rotate",     tipFa: "چرخش صفحه",                     tipEn: "Rotate Display",           act: false, danger: false },
        { id: "persian",  ico: "keyboard",   tipFa: "کیبورد فیزیکی فارسی (ISIRI)",    tipEn: "Persian ISIRI-9147",       act: mirrorState.persianKeyboardMode, danger: false },
        { id: "clip",     ico: "clipPush",   tipFa: "ارسال کلیپ‌بورد به گوشی",       tipEn: "Push Clipboard",           act: false, danger: false },
        { id: "shot",     ico: "screenshot", tipFa: "اسکرین‌شات فوری به کلیپ‌بورد",  tipEn: "Screenshot to Clipboard",  act: false, danger: false },
        { id: "rec",      ico: "laser",      tipFa: "ضبط ویدیو روی سیستم",           tipEn: "Record Video",             act: mirrorState.isRecording, danger: false },
        { id: "edge",     ico: "sync",       tipFa: "تغییر محل نوار ابزار",           tipEn: "Cycle Dock Position",      act: false, danger: false },
        { id: "full",     ico: "maximize",   tipFa: "تمام‌صفحه (Alt+F)",              tipEn: "Fullscreen (Alt+F)",       act: win.fullScreenMode, danger: false },
        { id: "pin",      ico: "pin",        tipFa: "سنجاق روی همه پنجره‌ها",         tipEn: "Always on Top",            act: win.pinOnTop, danger: false }
    ]

    function triggerDockAction(id) {
        if (id === "launcher") { mirrorState.stopMirror(true); win.close(); }
        else if (id === "notifs") mirrorState.expandPhoneNotifications();
        else if (id === "qset") mirrorState.expandPhoneQuickSettings();
        else if (id === "screen") mirrorState.togglePhonePanelOff();
        else if (id === "back") mirrorState.sendKey(4);
        else if (id === "home") mirrorState.sendKey(3);
        else if (id === "recents") mirrorState.sendKey(187);
        else if (id === "rotate") mirrorState.rotateDisplay();
        else if (id === "persian") { mirrorState.persianKeyboardMode = !mirrorState.persianKeyboardMode; videoCanvas.forceActiveFocus(); }
        else if (id === "clip") syncState.pushPcClipboardToPhone();
        else if (id === "shot") mirrorState.takeScreenshot();
        else if (id === "rec") mirrorState.toggleRecording();
        else if (id === "edge") mirrorState.cycleDockEdge();
        else if (id === "full") {
            win.fullScreenMode = !win.fullScreenMode;
            if (win.fullScreenMode) win.showFullScreen(); else win.showNormal();
        }
        else if (id === "pin") win.pinOnTop = !win.pinOnTop;
    }

    GridLayout {
        anchors.fill: parent
        columns: win.dockHorizontal ? 1 : 2
        columnSpacing: 6; rowSpacing: 6
        layoutDirection: (!win.dockHorizontal && mirrorState.dockEdge === 2) ? Qt.RightToLeft : Qt.LeftToRight

        AcrylicShell {
            id: phoneShell
            Layout.row: (win.dockHorizontal && mirrorState.dockEdge === 3) ? 1 : 0
            Layout.fillWidth: true; Layout.fillHeight: true
            theme: lumina; cornerRadius: 18

            ColumnLayout {
                anchors.fill: parent; spacing: 0

                Item {
                    Layout.fillWidth: true; Layout.preferredHeight: 30
                    MouseArea { anchors.fill: parent; onPressed: win.startSystemMove() }
                    RowLayout {
                        anchors.fill: parent; anchors.leftMargin: 12; anchors.rightMargin: 8; spacing: 6
                        Rectangle { width: 7; height: 7; radius: 4; color: mirrorState.isStreaming ? "#10B981" : "#F59E0B" }
                        Text { LayoutMirroring.enabled: false; text: (netState.deviceModel !== "-" ? netState.deviceModel : "Android") + "  •  " + mirrorState.streamFps + " FPS"; color: "#E2E8F0"; font.family: "Consolas"; font.pixelSize: 10; font.weight: Font.Bold; Layout.fillWidth: true; elide: Text.ElideRight }
                        Rectangle { visible: mirrorState.persianKeyboardMode; implicitWidth: kbTag.implicitWidth + 10; implicitHeight: 16; radius: 8; color: lumina.primaryContainer; Text { id: kbTag; anchors.centerIn: parent; text: "FA ISIRI"; color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 9; font.weight: Font.Bold } }
                        Text { LayoutMirroring.enabled: false; text: mirrorState.decoderBackend; color: lumina.primary; font.family: "Consolas"; font.pixelSize: 9 }
                        LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "minimize"; tipText: appState.isRtl ? "کوچک کردن" : "Minimize"; onClicked: win.showMinimized() }
                    }
                }

                Rectangle {
                    id: videoCanvas
                    Layout.fillWidth: true; Layout.fillHeight: true; Layout.margins: 4; Layout.topMargin: 0
                    radius: 14; color: "#030407"; clip: true; focus: true

                    Keys.onPressed: function(event) {
                        if (event.key === Qt.Key_F5) { mirrorState.expandPhoneNotifications(); event.accepted = true; return; }
                        if (event.key === Qt.Key_F6) { mirrorState.expandPhoneQuickSettings(); event.accepted = true; return; }
                        if (mirrorState.handlePhysicalKeyPress(event.key, event.modifiers, event.text)) event.accepted = true;
                    }

                    MirrorVideoItem {
                        id: mirrorItem; channelId: "mirror"; anchors.fill: parent
                        rotation: mirrorState.rotationQuarterTurns * 90
                        Behavior on rotation { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.jellySpring; damping: luminaMotion.jellyDamping } }
                    }

                    ColumnLayout {
                        anchors.centerIn: parent; width: parent.width - 40; spacing: 10
                        visible: !mirrorItem.hasFrame
                        LuminaIcon { Layout.alignment: Qt.AlignHCenter; name: "mirror"; width: 40; height: 40; color: lumina.primary }
                        Text { Layout.fillWidth: true; horizontalAlignment: Text.AlignHCenter; wrapMode: Text.Wrap; text: mirrorState.mirrorStatus; color: "#CBD5E1"; font.family: lumina.fontFamily; font.pixelSize: 11 }
                        LuminaButton { visible: !netState.isConnected || !netState.daemonRunning; Layout.alignment: Qt.AlignHCenter; theme: lumina; motion: luminaMotion; active: true; text: appState.isRtl ? "اتصال گوشی" : "Connect Phone"; onClicked: win.openConnectRequested(win.x + 60, win.y + 40) }
                    }

                    MouseArea {
                        anchors.fill: parent; hoverEnabled: true
                        acceptedButtons: Qt.LeftButton | Qt.RightButton | Qt.MiddleButton
                        onPressed: function(mouse) {
                            videoCanvas.forceActiveFocus();
                            if (mouse.button === Qt.RightButton) { mirrorState.sendKey(4); return; }
                            if (mouse.button === Qt.MiddleButton) { mirrorState.sendKey(3); return; }
                            mirrorState.handlePointerEvent(0, mouse.x, mouse.y, width, height);
                        }
                        onPositionChanged: function(mouse) { if (pressed && (mouse.buttons & Qt.LeftButton)) mirrorState.handlePointerEvent(2, mouse.x, mouse.y, width, height); }
                        onReleased: function(mouse) { if (mouse.button === Qt.LeftButton) mirrorState.handlePointerEvent(1, mouse.x, mouse.y, width, height); }
                        onCanceled: mirrorState.handlePointerEvent(1, mouseX, mouseY, width, height)
                        onWheel: function(wheel) { mirrorState.handleWheelScroll(wheel.x, wheel.y, width, height, wheel.angleDelta.y); }
                    }

                    DropArea {
                        id: mirrorDrop; anchors.fill: parent; z: 50
                        onEntered: function(d) { if (d.hasUrls) d.accept(Qt.CopyAction); }
                        onDropped: function(drop) {
                            if (drop.hasUrls) {
                                drop.accept(Qt.CopyAction);
                                var list = []; for (var i = 0; i < drop.urls.length; ++i) list.push(drop.urls[i].toString());
                                syncState.uploadDroppedUrls(list);
                            }
                        }
                    }
                    Rectangle {
                        anchors.fill: parent; radius: 14; z: 51; visible: mirrorDrop.containsDrag
                        color: Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.28); border.width: 2; border.color: lumina.primary
                        Text { anchors.centerIn: parent; text: appState.isRtl ? "رها کن تا مستقیم به گوشی ارسال شود!" : "Drop file(s) to push directly to phone!"; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 13; font.weight: Font.Bold }
                    }
                }
            }
            LuminaToastBanner { theme: lumina; bottomOffset: 14 }
            WindowResizeEdges { targetWindow: win }
        }

        AcrylicShell {
            Layout.row: (win.dockHorizontal && mirrorState.dockEdge === 3) ? 0 : (win.dockHorizontal ? 1 : 0)
            Layout.fillWidth: win.dockHorizontal
            Layout.fillHeight: !win.dockHorizontal
            Layout.preferredWidth: win.dockHorizontal ? -1 : 46
            Layout.preferredHeight: win.dockHorizontal ? 46 : -1
            theme: lumina; cornerRadius: 23

            ColumnLayout {
                visible: !win.dockHorizontal
                anchors.fill: parent; anchors.topMargin: 8; anchors.bottomMargin: 8; spacing: 3
                Repeater {
                    model: win.dockButtons
                    delegate: Rectangle {
                        required property var modelData
                        Layout.alignment: Qt.AlignHCenter
                        Layout.preferredWidth: 34; Layout.preferredHeight: 34; radius: 17
                        color: modelData.danger ? (vMa.containsMouse ? "#DC2626" : Qt.rgba(0.86, 0.15, 0.15, 0.26))
                                                : (modelData.act ? lumina.primaryContainer : (vMa.containsMouse ? Qt.rgba(1, 1, 1, 0.14) : "transparent"))
                        border.width: modelData.act ? 1 : 0; border.color: lumina.primary
                        LuminaIcon { anchors.centerIn: parent; name: modelData.ico; width: 16; height: 16; color: (modelData.act || modelData.danger) ? "#FFFFFF" : "#CBD5E1" }
                        LuminaToolTip { theme: lumina; visible: vMa.containsMouse; text: appState.isRtl ? modelData.tipFa : modelData.tipEn }
                        MouseArea { id: vMa; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: win.triggerDockAction(modelData.id) }
                    }
                }
            }

            RowLayout {
                visible: win.dockHorizontal
                anchors.centerIn: parent; spacing: 6
                Repeater {
                    model: win.dockButtons
                    delegate: Rectangle {
                        required property var modelData
                        Layout.preferredWidth: 34; Layout.preferredHeight: 34; radius: 17
                        color: modelData.danger ? (hMa.containsMouse ? "#DC2626" : Qt.rgba(0.86, 0.15, 0.15, 0.26))
                                                : (modelData.act ? lumina.primaryContainer : (hMa.containsMouse ? Qt.rgba(1, 1, 1, 0.14) : "transparent"))
                        border.width: modelData.act ? 1 : 0; border.color: lumina.primary
                        LuminaIcon { anchors.centerIn: parent; name: modelData.ico; width: 16; height: 16; color: (modelData.act || modelData.danger) ? "#FFFFFF" : "#CBD5E1" }
                        LuminaToolTip { theme: lumina; visible: hMa.containsMouse; text: appState.isRtl ? modelData.tipFa : modelData.tipEn }
                        MouseArea { id: hMa; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: win.triggerDockAction(modelData.id) }
                    }
                }
            }
        }
    }
}
