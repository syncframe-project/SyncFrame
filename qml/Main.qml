import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import QtQuick.Window

Window {
    id: win
    width: 476; height: 644
    minimumWidth: 448; minimumHeight: 600
    maximumWidth: 540; maximumHeight: 720
    visible: true
    color: "transparent"
    title: "SyncFrame 2.0"
    flags: Qt.Window | Qt.FramelessWindowHint

    property bool uiReady: false
    property var activeDexWin: null
    property var activeMirrorWin: null
    property var activeSyncWin: null
    property var activeWebcamWin: null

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

    function openSettingsFromItem(tabIdx, anchorItem) {
        if (anchorItem) {
            var pt = anchorItem.mapToItem(rootItem, anchorItem.width * 0.5, anchorItem.height);
            settingsWin.openAtTab(tabIdx, win.x + pt.x, win.y + pt.y);
        } else {
            settingsWin.openAtTab(tabIdx, win.x + win.width * 0.5, win.y + 60);
        }
    }

    function launchDexWindow() {
        if (!activeDexWin) {
            activeDexWin = dexComp.createObject(null);
            activeDexWin.closedRequested.connect(function() {
                var w = activeDexWin; activeDexWin = null;
                if (w) w.destroy();
                win.show(); win.raise(); win.requestActivate();
            });
            activeDexWin.openSettingsRequested.connect(function(t, sx, sy) { settingsWin.openAtTab(t, sx, sy); });
            activeDexWin.openMirrorRequested.connect(function() { launchMirrorWindow(false); });
            activeDexWin.openSyncHubRequested.connect(function() { launchSyncWindow(false); });
        }
        activeDexWin.show();
        activeDexWin.raise();
        activeDexWin.requestActivate();
        win.hide();
    }

    function launchMirrorWindow(hideLauncher) {
        if (!activeMirrorWin) {
            activeMirrorWin = mirrorComp.createObject(null);
            activeMirrorWin.closedRequested.connect(function() {
                var w = activeMirrorWin; activeMirrorWin = null;
                if (w) w.destroy();
                if (!activeDexWin) { win.show(); win.raise(); win.requestActivate(); }
            });
            activeMirrorWin.openConnectRequested.connect(function(sx, sy) { settingsWin.openAtTab(2, sx, sy); });
        }
        activeMirrorWin.show();
        activeMirrorWin.raise();
        activeMirrorWin.requestActivate();
        if (hideLauncher !== false) win.hide();
    }

    function launchSyncWindow(hideLauncher) {
        if (!activeSyncWin) {
            activeSyncWin = syncComp.createObject(null);
            activeSyncWin.closedRequested.connect(function() {
                var w = activeSyncWin; activeSyncWin = null;
                if (w) w.destroy();
                if (!activeDexWin) { win.show(); win.raise(); win.requestActivate(); }
            });
            activeSyncWin.openConnectRequested.connect(function(sx, sy) { settingsWin.openAtTab(2, sx, sy); });
        }
        activeSyncWin.show();
        activeSyncWin.raise();
        activeSyncWin.requestActivate();
        if (hideLauncher !== false) win.hide();
    }

    function launchWebcamWindow() {
        if (!activeWebcamWin) {
            activeWebcamWin = webcamComp.createObject(null);
            activeWebcamWin.closedRequested.connect(function() {
                var w = activeWebcamWin; activeWebcamWin = null;
                if (w) w.destroy();
                if (!activeDexWin) { win.show(); win.raise(); win.requestActivate(); }
            });
        }
        activeWebcamWin.show();
        activeWebcamWin.raise();
        activeWebcamWin.requestActivate();
        win.hide();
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

    // Independent Compact Floating Acrylic / M3 Shell
    AcrylicShell {
        id: rootItem
        anchors.fill: parent
        theme: lumina
        LayoutMirroring.enabled: appState.isRtl
        LayoutMirroring.childrenInherit: true

        ColumnLayout {
            anchors.fill: parent
            anchors.margins: 16
            spacing: 11

            // TOP BAR: Official SyncFrame Logo + Brand + Version + Language + Theme + Settings + Min/Close
            Item {
                Layout.fillWidth: true; Layout.preferredHeight: 36
                MouseArea { anchors.fill: parent; onPressed: win.startSystemMove() }

                RowLayout {
                    anchors.fill: parent; spacing: 6

                    Image {
                        Layout.preferredWidth: 32; Layout.preferredHeight: 32
                        source: "qrc:/icons/logo.png"
                        fillMode: Image.PreserveAspectFit
                        smooth: true; mipmap: true
                    }

                    Row {
                        spacing: 6; Layout.fillWidth: true
                        Text { text: "SyncFrame"; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 16; font.weight: Font.Bold; anchors.verticalCenter: parent.verticalCenter }
                        Rectangle {
                            implicitWidth: vTxt.implicitWidth + 10; implicitHeight: 18; radius: 9
                            color: lumina.primaryContainer; anchors.verticalCenter: parent.verticalCenter
                            Text { id: vTxt; anchors.centerIn: parent; text: "2.0.8"; color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 10; font.weight: Font.Bold }
                        }
                    }

                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 38; text: appState.isRtl ? "FA" : "EN"; onClicked: appState.toggleLanguage() }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: appState.isLiquidGlass ? "glass" : "m3"; active: appState.isLiquidGlass; onClicked: appState.toggleDesignMode() }
                    LuminaButton { id: gearBtn; theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "settings"; onClicked: win.openSettingsFromItem(0, gearBtn) }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "minimize"; onClicked: win.showMinimized() }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "close"; danger: true; onClicked: appState.quitApplication() }
                }
            }

            // ROW 1: Connection Strip (IP/Port + Connect/Daemon + Disconnect Button + Guide!)
            StaggeredReveal {
                motion: luminaMotion; active: win.uiReady; orderIndex: 1
                Layout.fillWidth: true; Layout.preferredHeight: 84

                Rectangle {
                    anchors.fill: parent
                    radius: lumina.isLiquidGlass ? 15 : 20
                    color: lumina.isLiquidGlass ? Qt.rgba(0, 0, 0, 0.24) : lumina.m3SurfaceContainer
                    border.width: 1
                    border.color: netState.isConnected ? Qt.rgba(0.06, 0.72, 0.50, 0.65) : (lumina.isLiquidGlass ? Qt.rgba(1, 1, 1, 0.14) : lumina.m3OutlineVariant)

                    ColumnLayout {
                        anchors.fill: parent; anchors.margins: 9; spacing: 6

                        RowLayout {
                            Layout.fillWidth: true; spacing: 6
                            Rectangle { width: 8; height: 8; radius: 4; color: netState.daemonRunning ? "#10B981" : (netState.isConnected ? "#38BDF8" : "#F59E0B") }
                            Text {
                                text: netState.isConnected
                                    ? (netState.deviceModel + (netState.daemonBattery >= 0 ? (" • " + netState.daemonBattery + "%") : "") + (netState.companionOnline ? " • App" : ""))
                                    : (appState.isRtl ? "اتصال بومی (آی‌پی یا کابل USB)" : "Native Connect (IP or USB)")
                                color: netState.isConnected ? "#6EE7B7" : "#E2E8F0"
                                font.family: lumina.fontFamily; font.pixelSize: 11; font.weight: Font.Bold
                                Layout.fillWidth: true; elide: Text.ElideRight
                            }
                            LuminaButton {
                                visible: netState.isConnected
                                theme: lumina; motion: luminaMotion; compact: true; danger: true; minWidthOverride: 56
                                iconName: "disconnect"
                                text: appState.isRtl ? "قطع" : "Disconnect"
                                onClicked: netState.disconnectDevice()
                            }
                            LuminaButton { id: guideBtn; theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 52; text: appState.isRtl ? "راهنما" : "Guide"; onClicked: win.openSettingsFromItem(2, guideBtn) }
                        }

                        RowLayout {
                            Layout.fillWidth: true; spacing: 5
                            TextField {
                                id: quickIp; Layout.fillWidth: true; LayoutMirroring.enabled: false
                                placeholderText: "192.168.1.99"
                                color: "#FFFFFF"; placeholderTextColor: "#7F8BA3"; font.family: "Consolas"; font.pixelSize: 11
                                background: Rectangle { radius: 9; color: Qt.rgba(0,0,0,0.34); border.width: 1; border.color: quickIp.activeFocus ? lumina.primary : Qt.rgba(1,1,1,0.14) }
                            }
                            TextField {
                                id: quickPort; Layout.preferredWidth: 56; LayoutMirroring.enabled: false; text: "5555"
                                color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 11
                                background: Rectangle { radius: 9; color: Qt.rgba(0,0,0,0.34); border.width: 1; border.color: Qt.rgba(1,1,1,0.14) }
                            }
                            LuminaButton {
                                visible: netState.isConnected && netState.isUsbActive
                                theme: lumina; motion: luminaMotion; compact: true; active: true
                                text: "Wi-Fi"; onClicked: netState.enableWirelessFromUsb()
                            }
                            LuminaButton {
                                id: connBtn; theme: lumina; motion: luminaMotion; compact: true; active: !netState.isConnected || !netState.daemonRunning
                                text: !netState.isConnected ? (appState.isRtl ? "اتصال" : "Connect")
                                    : (!netState.daemonRunning ? (appState.isRtl ? "دیمن" : "Daemon") : (appState.isRtl ? "مدیریت" : "Manage"))
                                onClicked: {
                                    if (!netState.isConnected) {
                                        if (quickIp.text.trim().length > 0) { var p = parseInt(quickPort.text); netState.connectWireless(quickIp.text, isNaN(p) ? 5555 : p); }
                                        else if (netState.usbDevices.length > 0) netState.connectUsb("");
                                        else win.openSettingsFromItem(2, connBtn);
                                    } else if (!netState.daemonRunning) {
                                        netState.deployAndStartDaemon();
                                    } else {
                                        win.openSettingsFromItem(2, connBtn);
                                    }
                                }
                            }
                        }
                    }
                }
            }

            // Graphics Mode Strip (High / Balanced / Low)
            SlidingPillToggle {
                Layout.fillWidth: true; implicitHeight: 32
                theme: lumina; motion: luminaMotion
                options: appState.isRtl ? ["بالا", "متعادل", "کم‌مصرف"] : ["High", "Balanced", "Low"]
                selectedIndex: appState.graphicsModeIndex
                onSelected: function(idx) { appState.setGraphicsModeByIndex(idx); }
            }

            // ROW 2: Full-Width Featured DeX Card (Custom Vector `dex` Icon!)
            StaggeredReveal {
                motion: luminaMotion; active: win.uiReady; orderIndex: 2
                Layout.fillWidth: true; Layout.preferredHeight: 92
                LuminaCardButton {
                    anchors.fill: parent; theme: lumina; motion: luminaMotion
                    iconName: "dex"; featured: true; ready: true
                    titleText: appState.isRtl ? "محیط دسکتاپ DeX" : "DeX Workspace"
                    subText: appState.isRtl ? "پنجره تمام‌صفحه، کریستال 4K و داینامیک بار" : "Fullscreen desktop, 4K Crystal & Dynamic Bar"
                    badgeText: "LIVE"
                    onClicked: win.launchDexWindow()
                }
            }

            // ROW 3: Mirror + Webcam (Custom Vector Icons!)
            RowLayout {
                Layout.fillWidth: true; Layout.preferredHeight: 96; spacing: 10
                StaggeredReveal {
                    motion: luminaMotion; active: win.uiReady; orderIndex: 3
                    Layout.fillWidth: true; Layout.fillHeight: true
                    LuminaCardButton {
                        anchors.fill: parent; theme: lumina; motion: luminaMotion
                        iconName: "mirror"; ready: true; featured: false
                        titleText: appState.isRtl ? "آینه" : "Mirror"
                        subText: appState.isRtl ? "H.265/AV1 + نوار کناری" : "H.265/AV1 + Side Dock"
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

            // ROW 4: Sync Hub + Audio Studio (Custom Vector Icons!)
            RowLayout {
                Layout.fillWidth: true; Layout.preferredHeight: 96; spacing: 10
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
                        iconName: "audio"; ready: false; featured: false
                        titleText: appState.isRtl ? "صوتی" : "Audio"
                        subText: appState.isRtl ? "WASAPI + لایریکس" : "WASAPI + Lyrics"
                        badgeText: "P6"
                        onClicked: appState.showToast(appState.isRtl ? "استودیوی صوتی WASAPI در فاز ۶ فعال می‌شود." : "WASAPI Audio Studio unlocks in Phase 6.")
                    }
                }
            }

            Item { Layout.fillHeight: true }

            // FOOTER: GitHub + Live Compact RAM + Pro Debug Button
            RowLayout {
                Layout.fillWidth: true; spacing: 8
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconName: "github"; text: "GitHub"; onClicked: netState.openGitHubRepository() }
                Item { Layout.fillWidth: true }
                Text { LayoutMirroring.enabled: false; text: appState.ramUsageMb.toFixed(0) + " MB  •  " + appState.rhiBackend; color: lumina.textSecondary; font.family: "Consolas"; font.pixelSize: 10 }
                LuminaButton { id: dbgBtn; theme: lumina; motion: luminaMotion; compact: true; iconName: "debug"; text: appState.isRtl ? "دیباگ" : "Debug"; onClicked: win.openSettingsFromItem(3, dbgBtn) }
            }
        }

        // Elastic Status Toast Pill inside Launcher
        Rectangle {
            anchors.horizontalCenter: parent.horizontalCenter; anchors.bottom: parent.bottom; anchors.bottomMargin: 54
            width: Math.min(parent.width - 28, toastTxt.implicitWidth + 24); height: 32; radius: 16
            color: Qt.rgba(0.05, 0.06, 0.10, 0.92); border.width: 1; border.color: lumina.primary
            visible: opacity > 0.02; opacity: appState.statusToast.length > 0 ? 1.0 : 0.0
            Behavior on opacity { NumberAnimation { duration: 160 } }
            Text { id: toastTxt; anchors.centerIn: parent; width: parent.width - 16; horizontalAlignment: Text.AlignHCenter; elide: Text.ElideRight; text: appState.statusToast; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 11 }
        }
    }

    // INDEPENDENT TOP-LEVEL WINDOW FACTORIES (createObject(null) -> ZERO parenting bugs, ZERO crash on win.hide()!)
    SettingsWindow { id: settingsWin }
    Component { id: dexComp;    DexWindow {} }
    Component { id: mirrorComp; MirrorWindow {} }
    Component { id: syncComp;   SyncHubWindow {} }
    Component { id: webcamComp; WebcamWindow {} }
}
