import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import QtQuick.Window

Window {
    id: win
    width: 446; height: 660
    minimumWidth: 420; minimumHeight: 620
    maximumWidth: 490; maximumHeight: 720
    visible: true
    color: "transparent"
    title: "SyncFrame 1.0"
    flags: Qt.Window | Qt.FramelessWindowHint

    property bool uiReady: false
    property var activeDexWin: null
    property var activeMirrorWin: null
    property var activeSyncWin: null
    property var activeWebcamWin: null
    property var activeAudioWin: null
    property var activeMagicWin: null

    Component.onCompleted: {
        if (appState.lastDeviceIp.length > 0) {
            quickIp.text = appState.lastDeviceIp;
            quickPort.text = String(appState.lastDevicePort);
        }
        Qt.callLater(function() { win.uiReady = true; });
    }
    onClosing: appState.quitApplication()

    LuminaTheme { id: lumina }
    LuminaMotion { id: luminaMotion }

    function toggleSettingsFromItem(tabIdx, anchorItem) {
        if (anchorItem) {
            var pt = anchorItem.mapToItem(rootItem, anchorItem.width * 0.5, anchorItem.height);
            settingsWin.toggleAtTab(tabIdx, win.x + pt.x, win.y + pt.y);
        } else {
            settingsWin.toggleAtTab(tabIdx, win.x + win.width * 0.5, win.y + 60);
        }
    }

    function launchDexWindow() {
        if (!activeDexWin) {
            activeDexWin = dexComp.createObject(win);
            activeDexWin.closedRequested.connect(function() {
                var w = activeDexWin; activeDexWin = null;
                if (w) Qt.callLater(w.destroy);
                win.show(); win.raise(); win.requestActivate();
            });
            activeDexWin.toggleSettingsRequested.connect(function(t, sx, sy) { settingsWin.toggleAtTab(t, sx, sy); });
            activeDexWin.openMirrorRequested.connect(function() { launchMirrorWindow(false); });
            activeDexWin.openSyncHubRequested.connect(function() { launchSyncWindow(false); });
            activeDexWin.openAudioStudioRequested.connect(function() { launchAudioWindow(false); });
        }
        activeDexWin.showFullScreen();
        activeDexWin.raise();
        activeDexWin.requestActivate();
        win.hide();
    }

    function launchMirrorWindow(hideLauncher) {
        if (!activeMirrorWin) {
            activeMirrorWin = mirrorComp.createObject(win);
            activeMirrorWin.closedRequested.connect(function() {
                var w = activeMirrorWin; activeMirrorWin = null;
                if (w) Qt.callLater(w.destroy);
                if (!activeDexWin) { win.show(); win.raise(); win.requestActivate(); }
            });
            activeMirrorWin.openConnectRequested.connect(function(sx, sy) { settingsWin.toggleAtTab(3, sx, sy); });
        }
        activeMirrorWin.show();
        activeMirrorWin.raise();
        activeMirrorWin.requestActivate();
        if (hideLauncher !== false) win.hide();
    }

    function launchSyncWindow(hideLauncher) {
        if (!activeSyncWin) {
            activeSyncWin = syncComp.createObject(win);
            activeSyncWin.closedRequested.connect(function() {
                var w = activeSyncWin; activeSyncWin = null;
                if (w) Qt.callLater(w.destroy);
                if (!activeDexWin) { win.show(); win.raise(); win.requestActivate(); }
            });
            activeSyncWin.openConnectRequested.connect(function(sx, sy) { settingsWin.toggleAtTab(3, sx, sy); });
        }
        activeSyncWin.show();
        activeSyncWin.raise();
        activeSyncWin.requestActivate();
        if (hideLauncher !== false) win.hide();
    }

    function launchWebcamWindow() {
        if (!activeWebcamWin) {
            activeWebcamWin = webcamComp.createObject(win);
            activeWebcamWin.closedRequested.connect(function() {
                var w = activeWebcamWin; activeWebcamWin = null;
                if (w) Qt.callLater(w.destroy);
                if (!activeDexWin) { win.show(); win.raise(); win.requestActivate(); }
            });
        }
        activeWebcamWin.show();
        activeWebcamWin.raise();
        activeWebcamWin.requestActivate();
        win.hide();
    }

    function launchMagicWindow(hideMain) {
        if (activeMagicWin) { activeMagicWin.showNormal(); activeMagicWin.raise(); activeMagicWin.requestActivate(); if (hideMain) win.hide(); return; }
        activeMagicWin = magicComp.createObject(null);
        activeMagicWin.closedRequested.connect(function() { activeMagicWin = null; win.showNormal(); win.raise(); win.requestActivate(); });
        activeMagicWin.show();
        if (hideMain) win.hide();
    }

    function launchAudioWindow(hideLauncher) {
        if (!activeAudioWin) {
            activeAudioWin = audioComp.createObject(win);
            activeAudioWin.closedRequested.connect(function() {
                var w = activeAudioWin; activeAudioWin = null;
                if (w) Qt.callLater(w.destroy);
                if (!activeDexWin) { win.show(); win.raise(); win.requestActivate(); }
            });
        }
        activeAudioWin.show();
        activeAudioWin.raise();
        activeAudioWin.requestActivate();
        if (hideLauncher !== false) win.hide();
    }

    Connections {
        target: netState
        function onStateChanged() {
            if (netState.activePhoneIp.length > 0 && quickIp.text.trim().length === 0) {
                quickIp.text = netState.activePhoneIp;
                quickPort.text = "5555";
            }
        }
    }

    AcrylicShell {
        id: rootItem
        anchors.fill: parent
        theme: lumina
        LayoutMirroring.enabled: appState.isRtl
        LayoutMirroring.childrenInherit: true

        ColumnLayout {
            anchors.fill: parent
            anchors.margins: 14
            spacing: 10

            Item {
                Layout.fillWidth: true; Layout.preferredHeight: 34
                MouseArea { anchors.fill: parent; onPressed: win.startSystemMove() }

                RowLayout {
                    anchors.fill: parent; spacing: 5

                    Image {
                        Layout.preferredWidth: 30; Layout.preferredHeight: 30
                        source: "qrc:/icons/logo.png"; fillMode: Image.PreserveAspectFit; smooth: true; mipmap: true
                    }

                    Row {
                        spacing: 6; Layout.fillWidth: true
                        Text { text: "SyncFrame"; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 15; font.weight: Font.Bold; anchors.verticalCenter: parent.verticalCenter }
                        Rectangle {
                            implicitWidth: vTxt.implicitWidth + 10; implicitHeight: 17; radius: 9
                            color: lumina.primaryContainer; anchors.verticalCenter: parent.verticalCenter
                            Text { id: vTxt; anchors.centerIn: parent; text: "1.0.0"; color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 9; font.weight: Font.Bold }
                        }
                    }

                    LuminaButton {
                        theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 34
                        text: appState.isRtl ? "FA" : "EN"
                        tipText: appState.isRtl ? "تغییر زبان به انگلیسی" : "Switch to Persian"
                        onClicked: appState.toggleLanguage()
                    }
                    LuminaButton {
                        theme: lumina; motion: luminaMotion; compact: true; iconOnly: true
                        iconName: appState.isLiquidGlass ? "glass" : "m3"
                        active: appState.isLiquidGlass
                        tipText: appState.isLiquidGlass ? (appState.isRtl ? "تغییر به Material 3" : "Switch to Material 3") : (appState.isRtl ? "تغییر به Frosty Glass" : "Switch to Frosty Glass")
                        onClicked: appState.toggleDesignMode()
                    }
                    LuminaButton {
                        id: gearBtn; theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "settings"
                        tipText: appState.isRtl ? "تنظیمات" : "Settings"
                        onClicked: win.toggleSettingsFromItem(0, gearBtn)
                    }
                    LuminaButton {
                        theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "minimize"
                        tipText: appState.isRtl ? "کوچک کردن" : "Minimize"
                        onClicked: win.showMinimized()
                    }
                    LuminaButton {
                        theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "close"; danger: true
                        tipText: appState.isRtl ? "بستن برنامه" : "Quit SyncFrame"
                        onClicked: appState.quitApplication()
                    }
                }
            }

            StaggeredReveal {
                motion: luminaMotion; active: win.uiReady; orderIndex: 1
                Layout.fillWidth: true; Layout.preferredHeight: 78

                Rectangle {
                    anchors.fill: parent
                    radius: lumina.isLiquidGlass ? 14 : 20
                    color: lumina.isLiquidGlass ? Qt.rgba(1, 1, 1, 0.05) : lumina.m3SurfaceContainer
                    border.width: 1
                    border.color: netState.isConnected ? Qt.rgba(0.06, 0.72, 0.50, 0.65) : (lumina.isLiquidGlass ? Qt.rgba(1, 1, 1, 0.14) : lumina.m3OutlineVariant)

                    ColumnLayout {
                        anchors.fill: parent; anchors.margins: 8; spacing: 6

                        RowLayout {
                            Layout.fillWidth: true; spacing: 6
                            Rectangle { width: 8; height: 8; radius: 4; color: netState.daemonRunning ? "#10B981" : (netState.isConnected ? "#38BDF8" : "#F59E0B") }
                            Text {
                                text: netState.isConnected
                                    ? (netState.deviceModel + (netState.daemonBattery >= 0 ? (" • " + netState.daemonBattery + "%") : "") + (netState.companionOnline ? " • App" : ""))
                                    : (appState.isRtl ? "اتصال بومی (IP یا USB)" : "Native Connect (IP / USB)")
                                color: netState.isConnected ? "#6EE7B7" : "#E2E8F0"
                                font.family: lumina.fontFamily; font.pixelSize: 11; font.weight: Font.Bold
                                Layout.fillWidth: true; elide: Text.ElideRight
                            }
                            LuminaButton {
                                visible: netState.isConnected
                                theme: lumina; motion: luminaMotion; compact: true; danger: true; minWidthOverride: 50
                                iconName: "disconnect"; text: appState.isRtl ? "قطع" : "Cut"
                                tipText: appState.isRtl ? "قطع اتصال گوشی" : "Disconnect phone"
                                onClicked: netState.disconnectDevice()
                            }
                            LuminaButton {
                                id: guideBtn; theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 48
                                text: appState.isRtl ? "راهنما" : "Guide"
                                tipText: appState.isRtl ? "راهنمای اتصال و نصب اپ" : "Connection & App setup"
                                onClicked: win.toggleSettingsFromItem(3, guideBtn)
                            }
                        }

                        RowLayout {
                            Layout.fillWidth: true; spacing: 5
                            TextField {
                                id: quickIp; Layout.fillWidth: true; LayoutMirroring.enabled: false
                                placeholderText: "192.168.1.99"
                                color: "#FFFFFF"; placeholderTextColor: "#7F8BA3"; font.family: "Consolas"; font.pixelSize: 11
                                background: Rectangle { radius: 9; color: Qt.rgba(0,0,0,0.32); border.width: 1; border.color: quickIp.activeFocus ? lumina.primary : Qt.rgba(1,1,1,0.14) }
                            }
                            TextField {
                                id: quickPort; Layout.preferredWidth: 52; LayoutMirroring.enabled: false; text: "5555"
                                color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 11
                                background: Rectangle { radius: 9; color: Qt.rgba(0,0,0,0.32); border.width: 1; border.color: Qt.rgba(1,1,1,0.14) }
                            }
                            LuminaButton {
                                visible: netState.isConnected && netState.isUsbActive
                                theme: lumina; motion: luminaMotion; compact: true; active: true
                                text: "Wi-Fi"; tipText: appState.isRtl ? "انتقال یک‌کلیکی به بی‌سیم" : "Switch USB to Wireless 5555"
                                onClicked: netState.enableWirelessFromUsb()
                            }
                            LuminaButton {
                                id: connBtn; theme: lumina; motion: luminaMotion; compact: true; active: !netState.isConnected || !netState.daemonRunning
                                text: !netState.isConnected ? (appState.isRtl ? "اتصال" : "Connect")
                                    : (!netState.daemonRunning ? (appState.isRtl ? "دیمن" : "Daemon") : (appState.isRtl ? "مدیریت" : "Manage"))
                                onClicked: {
                                    if (!netState.isConnected) {
                                        if (quickIp.text.trim().length > 0) { var p = parseInt(quickPort.text); netState.connectWireless(quickIp.text, isNaN(p) ? 5555 : p); }
                                        else if (netState.usbDevices.length > 0) netState.connectUsb("");
                                        else win.toggleSettingsFromItem(3, connBtn);
                                    } else if (!netState.daemonRunning) {
                                        netState.deployAndStartDaemon();
                                    } else {
                                        win.toggleSettingsFromItem(3, connBtn);
                                    }
                                }
                            }
                        }
                    }
                }
            }

            SlidingPillToggle {
                Layout.fillWidth: true; implicitHeight: 30
                theme: lumina; motion: luminaMotion
                options: appState.isRtl ? ["بالا", "متعادل", "کم‌مصرف"] : ["High", "Balanced", "Low"]
                selectedIndex: appState.graphicsModeIndex
                onSelected: function(idx) { appState.setGraphicsModeByIndex(idx); }
            }

            StaggeredReveal {
                motion: luminaMotion; active: win.uiReady; orderIndex: 2
                Layout.fillWidth: true; Layout.preferredHeight: 84
                LuminaCardButton {
                    anchors.fill: parent; theme: lumina; motion: luminaMotion
                    iconName: "dex"; featured: true; ready: true
                    titleText: appState.isRtl ? "محیط دسکتاپ DeX" : "DeX Workspace"
                    subText: appState.isRtl ? "دسکتاپ تمام‌صفحه کریستال 4K و داینامیک بار" : "Fullscreen 4K Crystal desktop & Dynamic Bar"
                    badgeText: "LIVE"
                    onClicked: win.launchDexWindow()
                }
            }

            RowLayout {
                Layout.fillWidth: true; Layout.preferredHeight: 80; spacing: 9
                StaggeredReveal {
                    motion: luminaMotion; active: win.uiReady; orderIndex: 3
                    Layout.fillWidth: true; Layout.fillHeight: true
                    LuminaCardButton {
                        anchors.fill: parent; theme: lumina; motion: luminaMotion
                        iconName: "mirror"; ready: true; featured: false
                        titleText: appState.isRtl ? "آینه" : "Mirror"
                        subText: appState.isRtl ? "H.265 + نوار کناری" : "H.265 + Side Dock"
                        badgeText: "LIVE"
                        onClicked: win.launchMirrorWindow(true)
                    }
                }
                StaggeredReveal {
                    motion: luminaMotion; active: win.uiReady; orderIndex: 4
                    Layout.fillWidth: true; Layout.fillHeight: true
                    LuminaCardButton {
                        anchors.fill: parent; theme: lumina; motion: luminaMotion
                        iconName: "webcam"; ready: true; featured: false
                        titleText: appState.isRtl ? "وب‌کم" : "Webcam"
                        subText: appState.isRtl ? "Camera2 + OBS" : "Camera2 + OBS"
                        badgeText: "LIVE"
                        onClicked: win.launchWebcamWindow()
                    }
                }
            }

            RowLayout {
                Layout.fillWidth: true; Layout.preferredHeight: 80; spacing: 9
                StaggeredReveal {
                    motion: luminaMotion; active: win.uiReady; orderIndex: 5
                    Layout.fillWidth: true; Layout.fillHeight: true
                    LuminaCardButton {
                        anchors.fill: parent; theme: lumina; motion: luminaMotion
                        iconName: "sync"; ready: true; featured: false
                        titleText: appState.isRtl ? "سینک" : "Sync Hub"
                        subText: appState.isRtl ? "فایل، مدیا، OTP" : "Files, Media, OTP"
                        badgeText: "LIVE"
                        onClicked: win.launchSyncWindow(true)
                    }
                }
                StaggeredReveal {
                    motion: luminaMotion; active: win.uiReady; orderIndex: 6
                    Layout.fillWidth: true; Layout.fillHeight: true
                    LuminaCardButton {
                        anchors.fill: parent; theme: lumina; motion: luminaMotion
                        iconName: "audio"; ready: true; featured: false
                        titleText: appState.isRtl ? "صوتی" : "Audio"
                        subText: appState.isRtl ? "WASAPI بیت‌پرفکت + لایریکس" : "Bit-Perfect WASAPI + Lyrics"
                        badgeText: "LIVE"
                        onClicked: win.launchAudioWindow(true)
                    }
                }
            }

            StaggeredReveal {
                motion: luminaMotion; active: win.uiReady; orderIndex: 7
                Layout.fillWidth: true; Layout.preferredHeight: 66
                LuminaCardButton {
                    anchors.fill: parent; theme: lumina; motion: luminaMotion
                    iconName: "magic"; ready: true; featured: false
                    titleText: appState.isRtl ? "مجیک موس و ارائه (Magic Mouse)" : "Magic Mouse & Presenter"
                    subText: appState.isRtl ? "تاچ‌پد، ایرماوس ژیروسکوپ، لیزر و اسلاید (UDP 53555)" : "Trackpad, Gyro Air Mouse, Laser & Slides (UDP 53555)"
                    badgeText: appState.magicInputEnabled ? "ON" : "OFF"
                    onClicked: win.launchMagicWindow(true)
                }
            }

            Item { Layout.fillHeight: true }

            RowLayout {
                Layout.fillWidth: true; spacing: 8
                LuminaButton {
                    theme: lumina; motion: luminaMotion; compact: true; iconName: "github"; text: "GitHub"
                    tipText: appState.isRtl ? "صفحه رسمی گیت‌هاب SyncFrame" : "Open SyncFrame GitHub"
                    onClicked: netState.openGitHubRepository()
                }
                Item { Layout.fillWidth: true }
                Text { LayoutMirroring.enabled: false; text: appState.ramUsageMb.toFixed(0) + " MB  •  " + appState.rhiBackend; color: lumina.textSecondary; font.family: "Consolas"; font.pixelSize: 10 }
                LuminaButton {
                    id: dbgBtn; theme: lumina; motion: luminaMotion; compact: true; iconName: "debug"
                    text: appState.isRtl ? "دیباگ" : "Debug"
                    tipText: appState.isRtl ? "کنسول دیباگ و گزارش خطاها" : "Diagnostics & ADB Shell Console"
                    onClicked: win.toggleSettingsFromItem(4, dbgBtn)
                }
            }
        }

        OnboardingSheet {
            id: onboardingWizard
            theme: lumina; motion: luminaMotion
            open: !appState.onboardingCompleted
        }

        LuminaToastBanner { theme: lumina; bottomOffset: 50 }
    }

    SettingsWindow { id: settingsWin }
    Component { id: dexComp;    DexWindow {} }
    Component { id: mirrorComp; MirrorWindow {} }
    Component { id: syncComp;   SyncHubWindow {} }
    Component { id: webcamComp; WebcamWindow {} }
    Component { id: audioComp;  AudioStudioWindow {} }
    Component { id: magicComp;  MagicMouseWindow {} }
}
