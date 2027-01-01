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
    height: isLandscape ? 468 : 810
    minimumWidth: 320; minimumHeight: 340
    visible: true
    color: "transparent"
    title: netState.deviceModel + " — SyncFrame Mirror"
    flags: Qt.Window | Qt.FramelessWindowHint | (pinOnTop ? Qt.WindowStaysOnTopHint : 0)

    signal closedRequested()
    signal openConnectRequested(int screenX, int screenY)

    Component.onCompleted: {
        appState.registerGlassWindow(win, true, true);
        if (netState.isConnected && netState.daemonRunning) {
            mirrorState.startMirror("mirror");
        }
        videoCanvas.forceActiveFocus();
    }
    onPinOnTopChanged: { if (visible) Qt.callLater(function() { appState.registerGlassWindow(win, true, true); }); }
    onClosing: { mirrorState.stopMirror(); closedRequested(); }

    LuminaTheme { id: lumina }
    LuminaMotion { id: luminaMotion }

    RowLayout {
        anchors.fill: parent
        spacing: 8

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
                        Text {
                            LayoutMirroring.enabled: false
                            text: mirrorState.decoderBackend
                            color: lumina.primary; font.family: "Consolas"; font.pixelSize: 9
                        }
                    }
                }

                Rectangle {
                    id: videoCanvas
                    Layout.fillWidth: true
                    Layout.fillHeight: true
                    Layout.margins: 4
                    Layout.topMargin: 0
                    radius: 14
                    color: "#030407"
                    clip: true
                    focus: true

                    Keys.onPressed: function(event) {
                        if (win.showPersianPop && faField.activeFocus) return;
                        if (mirrorState.handlePhysicalKeyPress(event.key, event.modifiers, event.text)) {
                            event.accepted = true;
                        }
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
                        LuminaIcon { Layout.alignment: Qt.AlignHCenter; name: "mirror"; width: 42; height: 42; color: lumina.primary }
                        Text { Layout.fillWidth: true; horizontalAlignment: Text.AlignHCenter; wrapMode: Text.Wrap; text: mirrorState.mirrorStatus; color: "#CBD5E1"; font.family: lumina.fontFamily; font.pixelSize: 11 }
                        LuminaButton {
                            Layout.alignment: Qt.AlignHCenter; theme: lumina; motion: luminaMotion; active: true
                            text: (!netState.isConnected || !netState.daemonRunning)
                                ? (appState.isRtl ? "اتصال و اجرای دیمن" : "Connect & Start Daemon")
                                : (appState.isRtl ? "شروع آینه H.265/AV1" : "Start H.265/AV1 Mirror")
                            onClicked: {
                                if (!netState.isConnected || !netState.daemonRunning) win.openConnectRequested(win.x + 60, win.y + 40);
                                else mirrorState.startMirror("mirror");
                            }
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
                        visible: win.showPersianPop
                        anchors.left: parent.left; anchors.right: parent.right; anchors.bottom: parent.bottom; anchors.margins: 8
                        height: 40; radius: 20; color: Qt.rgba(0.05, 0.06, 0.10, 0.90); border.width: 1; border.color: lumina.primary
                        RowLayout {
                            anchors.fill: parent; anchors.leftMargin: 10; anchors.rightMargin: 6; spacing: 6
                            TextField {
                                id: faField; Layout.fillWidth: true
                                placeholderText: appState.isRtl ? "متن فارسی/انگلیسی + Enter..." : "Type text & Enter..."
                                color: "#FFFFFF"; placeholderTextColor: "#94A3B8"; font.family: lumina.fontFamily; font.pixelSize: 11
                                background: Rectangle { color: "transparent" }
                                onAccepted: { mirrorState.sendPersianText(faField.text); faField.text = ""; videoCanvas.forceActiveFocus(); }
                            }
                            LuminaButton { theme: lumina; motion: luminaMotion; compact: true; active: true; text: "↵"; onClicked: { mirrorState.sendPersianText(faField.text); faField.text = ""; videoCanvas.forceActiveFocus(); } }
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

        AcrylicShell {
            Layout.preferredWidth: 46
            Layout.fillHeight: true
            theme: lumina
            cornerRadius: 23

            ColumnLayout {
                anchors.fill: parent
                anchors.topMargin: 10; anchors.bottomMargin: 10; anchors.leftMargin: 4; anchors.rightMargin: 4
                spacing: 6

                Repeater {
                    model: [
                        { id: "launcher", ico: "home",     tipFa: "بازگشت به خانه",                   tipEn: "Back to Home",                act: false },
                        { id: "volUp",    ico: "volUp",    tipFa: "افزایش صدا",                       tipEn: "Volume Up",                   act: false },
                        { id: "volDn",    ico: "volDown",  tipFa: "کاهش صدا",                         tipEn: "Volume Down",                 act: false },
                        { id: "screen",   ico: "power",    tipFa: "خاموش/روشن صفحه گوشی",              tipEn: "Phone Screen Off / On",       act: netState.phonePanelOff },
                        { id: "back",     ico: "back",     tipFa: "بازگشت (Back)",                    tipEn: "Back",                        act: false },
                        { id: "home",     ico: "mirror",   tipFa: "خانه گوشی",                        tipEn: "Phone Home",                  act: false },
                        { id: "recents",  ico: "recents",  tipFa: "برنامه‌های اخیر",                  tipEn: "Recent Apps",                 act: false },
                        { id: "rotate",   ico: "rotate",   tipFa: "چرخش دستی صفحه",                   tipEn: "Manual Rotate",               act: false },
                        { id: "persian",  ico: "keyboard", tipFa: "کیبورد فیزیکی فارسی (ISIRI • گ پ)", tipEn: "Hardware Persian ISIRI-9147", act: mirrorState.persianKeyboardMode },
                        { id: "magic",    ico: "magic",    tipFa: "Magic Input",                      tipEn: "Magic Input",                 act: mirrorState.magicInputActive },
                        { id: "laser",    ico: "laser",    tipFa: "نشانگر لیزری",                     tipEn: "Laser Pointer",               act: mirrorState.laserActive },
                        { id: "pin",      ico: "pin",      tipFa: "پین روی پنجره‌ها",                 tipEn: "Always on Top",               act: win.pinOnTop }
                    ]
                    delegate: Rectangle {
                        id: tbBtn
                        required property var modelData
                        Layout.alignment: Qt.AlignHCenter
                        Layout.preferredWidth: 36; Layout.preferredHeight: 36; radius: 18
                        color: modelData.act ? lumina.primaryContainer : (tbMa.containsMouse ? Qt.rgba(1, 1, 1, 0.14) : "transparent")
                        border.width: modelData.act ? 1 : 0
                        border.color: lumina.primary

                        transform: Scale {
                            origin.x: 18; origin.y: 18
                            xScale: tbMa.pressed ? 0.86 : (tbMa.containsMouse ? 1.08 : 1.0)
                            yScale: tbMa.pressed ? 0.86 : (tbMa.containsMouse ? 1.08 : 1.0)
                            Behavior on xScale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.buttonSpring; damping: luminaMotion.buttonDamping } }
                            Behavior on yScale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.buttonSpring; damping: luminaMotion.buttonDamping } }
                        }

                        LuminaIcon { anchors.centerIn: parent; name: modelData.ico; width: 17; height: 17; color: modelData.act ? "#FFFFFF" : "#CBD5E1" }
                        LuminaToolTip { theme: lumina; visible: tbMa.containsMouse; text: appState.isRtl ? modelData.tipFa : modelData.tipEn }
                        MouseArea {
                            id: tbMa; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor
                            onClicked: {
                                var id = modelData.id;
                                if (id === "launcher") { mirrorState.stopMirror(); win.close(); }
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
                        }
                    }
                }

                Item { Layout.fillHeight: true }

                Rectangle {
                    Layout.alignment: Qt.AlignHCenter; Layout.preferredWidth: 36; Layout.preferredHeight: 36; radius: 18
                    color: clMa.containsMouse ? "#DC2626" : Qt.rgba(0.86, 0.15, 0.15, 0.25)
                    LuminaIcon { anchors.centerIn: parent; name: "close"; width: 16; height: 16; color: "#FFFFFF" }
                    LuminaToolTip { theme: lumina; visible: clMa.containsMouse; text: appState.isRtl ? "بستن آینه" : "Close Mirror" }
                    MouseArea { id: clMa; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: { mirrorState.stopMirror(); win.close(); } }
                }
            }
        }
    }
}
