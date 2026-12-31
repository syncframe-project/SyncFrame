import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import QtQuick.Window

Window {
    id: win
    width: 472; height: 632
    minimumWidth: 440; minimumHeight: 590
    maximumWidth: 540; maximumHeight: 720
    visible: true
    color: "transparent"
    title: "SyncFrame 2.0"
    flags: Qt.Window | Qt.FramelessWindowHint

    property bool uiReady: false
    Component.onCompleted: Qt.callLater(function() { win.uiReady = true; })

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

    Connections {
        target: netState
        function onStateChanged() {
            if (netState.detectedWifiIp.length > 0 && quickIp.text.trim().length === 0) {
                quickIp.text = netState.detectedWifiIp;
                quickPort.text = "5555";
            }
        }
    }

    // Independent Compact Floating Acrylic Shell (exact v0.5.1 ergonomic footprint!)
    AcrylicShell {
        id: rootItem
        anchors.fill: parent
        theme: lumina
        cornerRadius: 18
        LayoutMirroring.enabled: appState.isRtl
        LayoutMirroring.childrenInherit: true

        ColumnLayout {
            anchors.fill: parent
            anchors.margins: 16
            spacing: 11

            // TOP BAR (Draggable): Logo + SyncFrame 2.0 + v2.0.5 + Language + Theme + Settings Gear + Min/Close
            Item {
                Layout.fillWidth: true; Layout.preferredHeight: 36
                MouseArea { anchors.fill: parent; onPressed: win.startSystemMove() }

                RowLayout {
                    anchors.fill: parent; spacing: 6

                    Rectangle {
                        Layout.preferredWidth: 32; Layout.preferredHeight: 32; radius: 10
                        gradient: Gradient { orientation: Gradient.Horizontal; GradientStop { position: 0.0; color: lumina.primary } GradientStop { position: 1.0; color: lumina.secondary } }
                        Text { anchors.centerIn: parent; text: "◈"; color: "#FFFFFF"; font.pixelSize: 16; font.weight: Font.Bold }
                    }

                    Row {
                        spacing: 6; Layout.fillWidth: true
                        Text { text: "SyncFrame"; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 16; font.weight: Font.Bold; anchors.verticalCenter: parent.verticalCenter }
                        Rectangle {
                            implicitWidth: vTxt.implicitWidth + 10; implicitHeight: 18; radius: 9
                            color: lumina.primaryContainer; anchors.verticalCenter: parent.verticalCenter
                            Text { id: vTxt; anchors.centerIn: parent; text: "2.0.6"; color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 10; font.weight: Font.Bold }
                        }
                    }

                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 38; text: appState.isRtl ? "FA" : "EN"; onClicked: appState.toggleLanguage() }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconGlyph: "◈"; active: appState.isLiquidGlass; onClicked: appState.toggleDesignMode() }
                    LuminaButton { id: gearBtn; theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconGlyph: "⚙"; onClicked: win.openSettingsFromItem(0, gearBtn) }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; text: "—"; onClicked: win.showMinimized() }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; text: "✕"; onClicked: Qt.quit() }
                }
            }

            // ROW 1: Compact Connection Strip (IP/Port + Connect/Daemon + Guide -> Tab 2!)
            StaggeredReveal {
                motion: luminaMotion; active: win.uiReady; orderIndex: 1
                Layout.fillWidth: true; Layout.preferredHeight: 82

                Rectangle {
                    anchors.fill: parent; radius: 14
                    color: Qt.rgba(0, 0, 0, 0.28); border.width: 1
                    border.color: netState.daemonRunning ? Qt.rgba(0.06, 0.72, 0.50, 0.60) : Qt.rgba(1, 1, 1, 0.12)

                    ColumnLayout {
                        anchors.fill: parent; anchors.margins: 9; spacing: 6

                        RowLayout {
                            Layout.fillWidth: true; spacing: 6
                            Rectangle { width: 8; height: 8; radius: 4; color: netState.daemonRunning ? "#10B981" : (netState.isConnected ? "#38BDF8" : "#F59E0B") }
                            Text {
                                text: netState.isConnected
                                    ? (netState.deviceModel + (netState.daemonRunning ? (" • " + netState.daemonBattery + "%") : ""))
                                    : (appState.isRtl ? "اتصال بومی (آی‌پی یا کابل USB)" : "Native Connect (IP or USB)")
                                color: netState.daemonRunning ? "#6EE7B7" : "#E2E8F0"
                                font.family: lumina.fontFamily; font.pixelSize: 11; font.weight: Font.Bold
                                Layout.fillWidth: true; elide: Text.ElideRight
                            }
                            LuminaButton { id: guideBtn; theme: lumina; motion: luminaMotion; compact: true; text: appState.isRtl ? "راهنما" : "Guide"; onClicked: win.openSettingsFromItem(2, guideBtn) }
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

            // Compact Graphics Mode Strip (High / Balanced / Low)
            SlidingPillToggle {
                Layout.fillWidth: true; implicitHeight: 32
                theme: lumina; motion: luminaMotion
                options: appState.isRtl ? ["بالا", "متعادل", "کم‌مصرف"] : ["High", "Balanced", "Low"]
                selectedIndex: appState.graphicsModeIndex
                onSelected: function(idx) { appState.setGraphicsModeByIndex(idx); }
            }

            // ROW 2: Full-Width Featured DeX Card (Opens Fullscreen DeX Window lazily!)
            StaggeredReveal {
                motion: luminaMotion; active: win.uiReady; orderIndex: 2
                Layout.fillWidth: true; Layout.preferredHeight: 92
                LuminaCardButton {
                    anchors.fill: parent; theme: lumina; motion: luminaMotion
                    iconGlyph: "⊞"; featured: true; ready: true
                    titleText: appState.isRtl ? "محیط دسکتاپ DeX" : "DeX Workspace"
                    subText: appState.isRtl ? "پنجره تمام‌صفحه، کریستال 4K و داینامیک بار" : "Fullscreen desktop, 4K Crystal & Dynamic Bar"
                    badgeText: "LIVE"
                    onClicked: { win.hide(); dexLoader.active = true; }
                }
            }

            // ROW 3: Mirror (Compact Phone Window + Side Dock) + Webcam (Compact 16:9 Window)
            RowLayout {
                Layout.fillWidth: true; Layout.preferredHeight: 96; spacing: 10
                StaggeredReveal {
                    motion: luminaMotion; active: win.uiReady; orderIndex: 3
                    Layout.fillWidth: true; Layout.fillHeight: true
                    LuminaCardButton {
                        anchors.fill: parent; theme: lumina; motion: luminaMotion
                        iconGlyph: "▣"; ready: true; featured: false
                        titleText: appState.isRtl ? "آینه" : "Mirror"
                        subText: appState.isRtl ? "H.265/AV1 + نوار کناری" : "H.265/AV1 + Side Dock"
                        badgeText: "LIVE"
                        onClicked: { win.hide(); mirrorLoader.active = true; }
                    }
                }
                StaggeredReveal {
                    motion: luminaMotion; active: win.uiReady; orderIndex: 4
                    Layout.fillWidth: true; Layout.fillHeight: true
                    LuminaCardButton {
                        anchors.fill: parent; theme: lumina; motion: luminaMotion
                        iconGlyph: "◉"; ready: true; featured: false
                        titleText: appState.isRtl ? "وب‌کم" : "Webcam"
                        subText: appState.isRtl ? "پنجره دوربین + OBS" : "Camera window + OBS"
                        badgeText: "4.5"
                        onClicked: { win.hide(); webcamLoader.active = true; }
                    }
                }
            }

            // ROW 4: Sync Hub (Compact Drag & Drop Window) + Audio Studio (Phase 6)
            RowLayout {
                Layout.fillWidth: true; Layout.preferredHeight: 96; spacing: 10
                StaggeredReveal {
                    motion: luminaMotion; active: win.uiReady; orderIndex: 5
                    Layout.fillWidth: true; Layout.fillHeight: true
                    LuminaCardButton {
                        anchors.fill: parent; theme: lumina; motion: luminaMotion
                        iconGlyph: "⇄"; ready: true; featured: false
                        titleText: appState.isRtl ? "سینک" : "Sync Hub"
                        subText: appState.isRtl ? "فایل، SuperHub، OTP" : "Files, SuperHub, OTP"
                        badgeText: "LIVE"
                        onClicked: { win.hide(); syncLoader.active = true; }
                    }
                }
                StaggeredReveal {
                    motion: luminaMotion; active: win.uiReady; orderIndex: 6
                    Layout.fillWidth: true; Layout.fillHeight: true
                    LuminaCardButton {
                        anchors.fill: parent; theme: lumina; motion: luminaMotion
                        iconGlyph: "♫"; ready: false; featured: false
                        titleText: appState.isRtl ? "صوتی" : "Audio"
                        subText: appState.isRtl ? "WASAPI + لایریکس" : "WASAPI + Lyrics"
                        badgeText: "P6"
                        onClicked: appState.showToast(appState.isRtl ? "استودیوی صوتی WASAPI در فاز ۶ فعال می‌شود." : "WASAPI Audio Studio unlocks in Phase 6.")
                    }
                }
            }

            Item { Layout.fillHeight: true }

            // FOOTER: GitHub + Live Compact RAM + Debug Button (Anchored directly to Debug Button -> Tab 3!)
            RowLayout {
                Layout.fillWidth: true; spacing: 8
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconGlyph: "↗"; text: "GitHub"; onClicked: netState.openGitHubRepository() }
                Item { Layout.fillWidth: true }
                Text { LayoutMirroring.enabled: false; text: appState.ramUsageMb.toFixed(0) + " MB  •  " + appState.rhiBackend; color: lumina.textSecondary; font.family: "Consolas"; font.pixelSize: 10 }
                LuminaButton { id: dbgBtn; theme: lumina; motion: luminaMotion; compact: true; iconGlyph: ">_"; text: appState.isRtl ? "دیباگ" : "Debug"; onClicked: win.openSettingsFromItem(3, dbgBtn) }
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

    // =====================================================================
    // INDEPENDENT LAZY-LOADED WINDOWS (Zero wasted RAM until opened!)
    // =====================================================================
    SettingsWindow { id: settingsWin }

    Loader {
        id: dexLoader; active: false
        source: "DexWindow.qml"
        onLoaded: {
            item.closedRequested.connect(function() { dexLoader.active = false; win.show(); win.raise(); });
            item.openSettingsRequested.connect(function(t, sx, sy) { settingsWin.openAtTab(t, sx, sy); });
            item.openMirrorRequested.connect(function() { mirrorLoader.active = true; });
            item.openSyncHubRequested.connect(function() { syncLoader.active = true; });
        }
    }

    Loader {
        id: mirrorLoader; active: false
        source: "MirrorWindow.qml"
        onLoaded: {
            item.closedRequested.connect(function() { mirrorLoader.active = false; win.show(); win.raise(); });
            item.openConnectRequested.connect(function(sx, sy) { settingsWin.openAtTab(2, sx, sy); });
        }
    }

    Loader {
        id: syncLoader; active: false
        source: "SyncHubWindow.qml"
        onLoaded: {
            item.closedRequested.connect(function() { syncLoader.active = false; win.show(); win.raise(); });
            item.openConnectRequested.connect(function(sx, sy) { settingsWin.openAtTab(2, sx, sy); });
        }
    }

    Loader {
        id: webcamLoader; active: false
        source: "WebcamWindow.qml"
        onLoaded: {
            item.closedRequested.connect(function() { webcamLoader.active = false; win.show(); win.raise(); });
        }
    }
}
