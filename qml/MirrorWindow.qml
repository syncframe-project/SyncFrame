import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import QtQuick.Window
import SyncFrame.Video 2.0

Window {
    id: win
    property bool isLandscape: mirrorState.isLandscapeStream || ((mirrorState.rotationQuarterTurns % 2) === 1)
    property bool pinOnTop: false
    property bool showPersianPop: false
    property bool showCalibration: false

    width: isLandscape ? 880 : 444
    height: isLandscape ? 516 : 800
    minimumWidth: 320; minimumHeight: 360
    visible: true
    color: "transparent"
    title: (netState.deviceModel !== "-" ? netState.deviceModel : "Android") + " — SyncFrame Mirror"
    flags: Qt.Window | Qt.FramelessWindowHint | Qt.WindowMinimizeButtonHint | (pinOnTop ? Qt.WindowStaysOnTopHint : 0)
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
    Connections {
        target: netState
        function onDaemonChanged() { win.ensureMirrorStarted(); }
        function onStateChanged()  { win.ensureMirrorStarted(); }
    }
    onPinOnTopChanged: { if (visible) Qt.callLater(function() { appState.registerGlassWindow(win, true, true); }); }
    onClosing: { mirrorState.stopMirror(); closedRequested(); }

    LuminaTheme { id: lumina }
    LuminaMotion { id: luminaMotion }

    // Unified Toolbar Model (used cleanly in BOTH Portrait Side Dock AND Landscape Bottom Dock!)
    property var dockButtons: [
        { id: "launcher", ico: "home",     tipFa: "بازگشت به صفحه اصلی",              tipEn: "Back to Launcher",            act: false, danger: true },
        { id: "minWin",   ico: "minimize", tipFa: "مینیمایز در تسکبار",               tipEn: "Minimize to Taskbar",         act: false, danger: false },
        { id: "screen",   ico: "power",    tipFa: "خاموش/روشن صفحه گوشی",              tipEn: "Phone Screen Off / On",       act: netState.phonePanelOff, danger: false },
        { id: "back",     ico: "back",     tipFa: "بازگشت (Back)",                    tipEn: "Back",                        act: false, danger: false },
        { id: "home",     ico: "mirror",   tipFa: "خانه گوشی",                        tipEn: "Phone Home",                  act: false, danger: false },
        { id: "recents",  ico: "recents",  tipFa: "برنامه‌های اخیر",                  tipEn: "Recent Apps",                 act: false, danger: false },
        { id: "volUp",    ico: "volUp",    tipFa: "افزایش صدا",                       tipEn: "Volume Up",                   act: false, danger: false },
        { id: "volDn",    ico: "volDown",  tipFa: "کاهش صدا",                         tipEn: "Volume Down",                 act: false, danger: false },
        { id: "rotate",   ico: "rotate",   tipFa: "چرخش دستی صفحه",                   tipEn: "Manual Rotate",               act: false, danger: false },
        { id: "persian",  ico: "keyboard", tipFa: "کیبورد فیزیکی فارسی (ISIRI • گ پ)", tipEn: "Hardware Persian ISIRI-9147", act: mirrorState.persianKeyboardMode, danger: false },
        { id: "magic",    ico: "magic",    tipFa: "Magic Input",                      tipEn: "Magic Input",                 act: mirrorState.magicInputActive, danger: false },
        { id: "laser",    ico: "laser",    tipFa: "نشانگر لیزری",                     tipEn: "Laser Pointer",               act: mirrorState.laserActive, danger: false },
        { id: "pin",      ico: "pin",      tipFa: "پین روی پنجره‌ها",                 tipEn: "Always on Top",               act: win.pinOnTop, danger: false }
    ]

    function triggerDockAction(id) {
        if (id === "launcher") { mirrorState.stopMirror(); win.close(); }
        else if (id === "minWin") win.showMinimized();
        else if (id === "volUp") mirrorState.sendKey(24);
        else if (id === "volDn") mirrorState.sendKey(25);
        else if (id === "screen") mirrorState.togglePhonePanelOff();
        else if (id === "back") mirrorState.sendKey(4);
        else if (id === "home") mirrorState.sendKey(3);
        else if (id === "recents") mirrorState.sendKey(187);
        else if (id === "rotate") mirrorState.rotateDisplay();
        else if (id === "persian") { mirrorState.persianKeyboardMode = !mirrorState.persianKeyboardMode; videoCanvas.forceActiveFocus(); }
        else if (id === "magic") { mirrorState.toggleMagicInput(); if (mirrorState.magicInputActive) win.showCalibration = true; }
        else if (id === "laser") mirrorState.laserActive = !mirrorState.laserActive;
        else if (id === "pin") win.pinOnTop = !win.pinOnTop;
    }

    // Dynamic GridLayout: 2 columns in Portrait (Phone | Side Dock), 1 column in Landscape (Phone over Bottom Dock)!
    GridLayout {
        anchors.fill: parent
        columns: win.isLandscape ? 1 : 2
        columnSpacing: 8
        rowSpacing: 8

        // PHONE SCREEN CONTAINER
        AcrylicShell {
            id: phoneShell
            Layout.fillWidth: true
            Layout.fillHeight: true
            theme: lumina
            cornerRadius: 18

            ColumnLayout {
                anchors.fill: parent
                spacing: 0

                Item {
                    Layout.fillWidth: true; Layout.preferredHeight: 30
                    MouseArea { anchors.fill: parent; onPressed: win.startSystemMove() }
                    RowLayout {
                        anchors.fill: parent; anchors.leftMargin: 12; anchors.rightMargin: 10; spacing: 6
                        Rectangle { width: 7; height: 7; radius: 4; color: mirrorState.isStreaming ? "#10B981" : "#F59E0B" }
                        Text {
                            LayoutMirroring.enabled: false
                            text: (netState.deviceModel !== "-" ? netState.deviceModel : "Android") + "  •  " + mirrorState.streamFps + " FPS"
                            color: "#E2E8F0"; font.family: "Consolas"; font.pixelSize: 10; font.weight: Font.Bold
                            Layout.fillWidth: true; elide: Text.ElideRight
                        }
                        Rectangle {
                            visible: mirrorState.persianKeyboardMode
                            implicitWidth: kbTag.implicitWidth + 10; implicitHeight: 16; radius: 8
                            color: lumina.primaryContainer
                            Text { id: kbTag; anchors.centerIn: parent; text: "FA ISIRI"; color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 9; font.weight: Font.Bold }
                        }
                        Text { LayoutMirroring.enabled: false; text: mirrorState.decoderBackend; color: lumina.primary; font.family: "Consolas"; font.pixelSize: 9 }
                    }
                }

                Rectangle {
                    id: videoCanvas
                    Layout.fillWidth: true; Layout.fillHeight: true; Layout.margins: 4; Layout.topMargin: 0
                    radius: 14; color: "#030407"; clip: true
                    focus: true

                    Keys.onPressed: function(event) {
                        if (mirrorState.handlePhysicalKeyPress(event.key, event.modifiers, event.text)) event.accepted = true;
                    }

                    MirrorVideoItem {
                        id: mirrorItem
                        channelId: "mirror"
                        anchors.fill: parent
                        rotation: mirrorState.rotationQuarterTurns * 90
                        Behavior on rotation { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.jellySpring; damping: luminaMotion.jellyDamping } }
                    }

                    ColumnLayout {
                        anchors.centerIn: parent; width: parent.width - 40; spacing: 10
                        visible: !mirrorItem.hasFrame
                        LuminaIcon { Layout.alignment: Qt.AlignHCenter; name: "mirror"; width: 40; height: 40; color: lumina.primary }
                        Text { Layout.fillWidth: true; horizontalAlignment: Text.AlignHCenter; wrapMode: Text.Wrap; text: mirrorState.mirrorStatus; color: "#CBD5E1"; font.family: lumina.fontFamily; font.pixelSize: 11 }
                        LuminaButton {
                            visible: !netState.isConnected || !netState.daemonRunning
                            Layout.alignment: Qt.AlignHCenter; theme: lumina; motion: luminaMotion; active: true
                            text: appState.isRtl ? "اتصال گوشی" : "Connect Phone"
                            onClicked: win.openConnectRequested(win.x + 60, win.y + 40)
                        }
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
                        onPositionChanged: function(mouse) {
                            if (mirrorState.laserActive && width > 0 && height > 0) mirrorState.updateLaserPointer(mouse.x / width, mouse.y / height);
                            if (pressed && (mouse.buttons & Qt.LeftButton)) mirrorState.handlePointerEvent(2, mouse.x, mouse.y, width, height);
                        }
                        onReleased: function(mouse) { if (mouse.button === Qt.LeftButton) mirrorState.handlePointerEvent(1, mouse.x, mouse.y, width, height); }
                        onCanceled: mirrorState.handlePointerEvent(1, mouseX, mouseY, width, height)
                        onWheel: function(wheel) { mirrorState.handleWheelScroll(wheel.x, wheel.y, width, height, wheel.angleDelta.y); }
                    }

                    Item {
                        anchors.fill: parent; visible: mirrorState.laserActive
                        Repeater {
                            model: 4
                            delegate: Rectangle {
                                required property int index
                                property real sz: 16 - index * 3
                                width: sz; height: sz; radius: sz * 0.5
                                x: mirrorState.laserNormX * parent.width - sz * 0.5
                                y: mirrorState.laserNormY * parent.height - sz * 0.5
                                color: index === 0 ? "#FF2E63" : Qt.rgba(1.0, 0.18, 0.39, 0.45 - index * 0.10)
                                Behavior on x { SpringAnimation { spring: 9.0 - index * 1.8; damping: 0.42 } }
                                Behavior on y { SpringAnimation { spring: 9.0 - index * 1.8; damping: 0.42 } }
                            }
                        }
                    }

                    Rectangle {
                        anchors.fill: parent; visible: win.showCalibration; color: Qt.rgba(0.02, 0.03, 0.06, 0.80)
                        ColumnLayout {
                            anchors.centerIn: parent; width: parent.width - 32; spacing: 8
                            Text { Layout.fillWidth: true; horizontalAlignment: Text.AlignHCenter; text: appState.isRtl ? "کالیبراسیون Magic Input (UDP 53555)" : "Magic Input Calibration (UDP 53555)"; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 12; font.weight: Font.Bold }
                            RowLayout {
                                Layout.alignment: Qt.AlignHCenter; spacing: 8
                                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; active: true; text: appState.isRtl ? "کالیبره ۱:۱" : "Calibrate 1:1"; onClicked: { mirrorState.applyFourPointCalibration(0,0,1,0,1,1,0,1); win.showCalibration = false; } }
                                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "close"; onClicked: win.showCalibration = false }
                            }
                        }
                    }
                }
            }

            LuminaToastBanner { theme: lumina; bottomOffset: 14 }
            MouseArea { z: 200; anchors.right: parent.right; anchors.bottom: parent.bottom; width: 16; height: 16; cursorShape: Qt.SizeFDiagCursor; onPressed: win.startSystemResize(Qt.RightEdge | Qt.BottomEdge) }
        }

        // ADAPTIVE DOCK: Vertical Side Dock in Portrait | Horizontal Bottom Dock in Landscape (NEVER clips!)
        AcrylicShell {
            Layout.fillWidth: win.isLandscape
            Layout.fillHeight: !win.isLandscape
            Layout.preferredWidth: win.isLandscape ? -1 : 46
            Layout.preferredHeight: win.isLandscape ? 46 : -1
            theme: lumina
            cornerRadius: 23

            Flow {
                anchors.centerIn: parent
                flow: win.isLandscape ? Flow.LeftToRight : Flow.TopToBottom
                spacing: win.isLandscape ? 8 : 5

                Repeater {
                    model: win.dockButtons
                    delegate: Rectangle {
                        required property var modelData
                        width: 34; height: 34; radius: 17
                        color: modelData.danger
                            ? (tbMa.containsMouse ? "#DC2626" : Qt.rgba(0.86, 0.15, 0.15, 0.25))
                            : (modelData.act ? lumina.primaryContainer : (tbMa.containsMouse ? Qt.rgba(1, 1, 1, 0.14) : "transparent"))
                        border.width: modelData.act ? 1 : 0
                        border.color: lumina.primary

                        transform: Scale {
                            origin.x: 17; origin.y: 17
                            xScale: tbMa.pressed ? 0.86 : (tbMa.containsMouse ? 1.08 : 1.0)
                            yScale: tbMa.pressed ? 0.86 : (tbMa.containsMouse ? 1.08 : 1.0)
                            Behavior on xScale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.buttonSpring; damping: luminaMotion.buttonDamping } }
                            Behavior on yScale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.buttonSpring; damping: luminaMotion.buttonDamping } }
                        }

                        LuminaIcon { anchors.centerIn: parent; name: modelData.ico; width: 16; height: 16; color: (modelData.act || modelData.danger) ? "#FFFFFF" : "#CBD5E1" }
                        LuminaToolTip { theme: lumina; visible: tbMa.containsMouse; text: appState.isRtl ? modelData.tipFa : modelData.tipEn }
                        MouseArea { id: tbMa; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: win.triggerDockAction(modelData.id) }
                    }
                }
            }
        }
    }
}
