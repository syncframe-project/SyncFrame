import QtQuick
import QtQuick.Controls
import QtQuick.Layouts

Item {
    id: root
    required property Item backdropTarget
    required property var sharedBackdrop
    required property var theme
    required property var motion
    property bool active: true

    signal enterDexRequested()
    signal enterMirrorRequested()
    signal enterWebcamRequested()
    signal enterSyncHubRequested()
    signal openSettingsTab(int tabIndex)
    signal openWallpaperStudio()

    visible: opacity > 0.015
    opacity: active ? 1.0 : 0.0

    property real viewScale: active ? 1.0 : 0.96
    Behavior on opacity { NumberAnimation { duration: root.motion.opticalFadeMs; easing.type: Easing.OutCubic } }
    Behavior on viewScale { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.jellySpring; damping: root.motion.jellyDamping; mass: root.motion.jellyMass } }

    transform: Scale {
        origin.x: root.width * 0.5; origin.y: root.height * 0.5
        xScale: root.viewScale; yScale: root.viewScale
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

    // Balanced Golden-Ratio Centered Hub: looks crisp & proportionate at BOTH 1360x780 AND Maximized 1920x1080/4K!
    Item {
        id: homeFrame
        anchors.centerIn: parent
        width: Math.min(parent.width - 56, 940)
        height: Math.min(parent.height - 36, homeCol.implicitHeight + 40)

        LuminaSurface {
            anchors.fill: parent
            backdropTarget: root.backdropTarget
            sharedBackdrop: root.sharedBackdrop
            theme: root.theme
            radius: root.theme.isLiquidGlass ? 24 : 28
            accentColor: root.theme.primary
        }

        ColumnLayout {
            id: homeCol
            anchors.fill: parent
            anchors.margins: 20
            spacing: 12

            // TOP BAR: ONLY App Name & Version + Wallpaper + Theme + Language + Settings Gear
            RowLayout {
                Layout.fillWidth: true
                spacing: 8

                Rectangle {
                    Layout.preferredWidth: 34; Layout.preferredHeight: 34; radius: 11
                    gradient: Gradient {
                        orientation: Gradient.Horizontal
                        GradientStop { position: 0.0; color: root.theme.primary }
                        GradientStop { position: 1.0; color: root.theme.secondary }
                    }
                    Text { anchors.centerIn: parent; text: "◈"; color: "#FFFFFF"; font.pixelSize: 17; font.weight: Font.Bold }
                }

                Row {
                    spacing: 8
                    Layout.fillWidth: true
                    Text {
                        text: "SyncFrame 2.0"
                        color: root.theme.textPrimary; font.family: root.theme.fontFamily
                        font.pixelSize: 17; font.weight: Font.Bold; anchors.verticalCenter: parent.verticalCenter
                    }
                    Rectangle {
                        implicitWidth: verTxt.implicitWidth + 12; implicitHeight: 20; radius: 10
                        color: root.theme.primaryContainer; anchors.verticalCenter: parent.verticalCenter
                        Text { id: verTxt; anchors.centerIn: parent; text: "v2.0.4"; color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 10; font.weight: Font.Bold }
                    }
                }

                LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconGlyph: "✦"; text: appState.isRtl ? "والپیپر" : "Wallpaper"; onClicked: root.openWallpaperStudio() }
                LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconGlyph: "◈"; text: appState.isLiquidGlass ? (appState.isRtl ? "شیشه مات" : "Frosty") : "M3"; active: true; onClicked: appState.toggleDesignMode() }
                LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: appState.isRtl ? "فارسی" : "EN"; onClicked: appState.toggleLanguage() }
                LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconGlyph: "⚙"; text: ""; onClicked: root.openSettingsTab(0) }
            }

            // ROW 1: Compact Direct Connection Bar (IP/Port + Connect + 1-Click USB->Wi-Fi + Setup Guide)
            StaggeredReveal {
                motion: root.motion; active: root.active; orderIndex: 1
                Layout.fillWidth: true; Layout.preferredHeight: 58

                Rectangle {
                    anchors.fill: parent
                    radius: root.theme.isLiquidGlass ? 15 : 18
                    color: Qt.rgba(0, 0, 0, 0.30)
                    border.width: 1
                    border.color: netState.isConnected
                        ? Qt.rgba(0.06, 0.72, 0.50, 0.65)
                        : Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.32)

                    RowLayout {
                        anchors.fill: parent; anchors.leftMargin: 12; anchors.rightMargin: 12; spacing: 8

                        Rectangle {
                            Layout.preferredWidth: 9; Layout.preferredHeight: 9; radius: 5
                            color: netState.daemonRunning ? "#10B981" : (netState.isConnected ? "#38BDF8" : "#F59E0B")
                        }
                        ColumnLayout {
                            spacing: 1; Layout.preferredWidth: 162
                            Text {
                                text: netState.isConnected ? netState.deviceModel : (appState.isRtl ? "اتصال به گوشی" : "Connect Phone")
                                color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 12; font.weight: Font.Bold
                                elide: Text.ElideRight; Layout.fillWidth: true
                            }
                            Text {
                                text: netState.daemonRunning
                                    ? (appState.isRtl ? ("دیمن فعال • " + netState.daemonBattery + "%") : ("Daemon LIVE • " + netState.daemonBattery + "%"))
                                    : (netState.isConnected ? (appState.isRtl ? "متصل — اجرای دیمن" : "Connected — Start Daemon")
                                                            : (appState.isRtl ? "آی‌پی را بزن یا USB وصل کن" : "Enter IP or plug USB"))
                                color: netState.daemonRunning ? "#6EE7B7" : root.theme.textSecondary
                                font.family: root.theme.fontFamily; font.pixelSize: 10; elide: Text.ElideRight; Layout.fillWidth: true
                            }
                        }

                        TextField {
                            id: quickIp; Layout.fillWidth: true; LayoutMirroring.enabled: false
                            placeholderText: appState.isRtl ? "آی‌پی گوشی (مثلاً 192.168.1.99)" : "Phone IP (e.g. 192.168.1.99)"
                            color: "#FFFFFF"; placeholderTextColor: "#7F8BA3"; font.family: "Consolas"; font.pixelSize: 12
                            background: Rectangle { radius: 10; color: Qt.rgba(0, 0, 0, 0.36); border.width: 1; border.color: quickIp.activeFocus ? root.theme.primary : Qt.rgba(1, 1, 1, 0.14) }
                        }
                        TextField {
                            id: quickPort; Layout.preferredWidth: 66; LayoutMirroring.enabled: false
                            text: "5555"; placeholderText: "Port"
                            color: "#FFFFFF"; placeholderTextColor: "#7F8BA3"; font.family: "Consolas"; font.pixelSize: 12
                            background: Rectangle { radius: 10; color: Qt.rgba(0, 0, 0, 0.36); border.width: 1; border.color: quickPort.activeFocus ? root.theme.primary : Qt.rgba(1, 1, 1, 0.14) }
                        }

                        LuminaButton {
                            visible: netState.isConnected && netState.isUsbActive
                            theme: root.theme; motion: root.motion; compact: true; active: true
                            text: appState.isRtl ? "تبدیل به بی‌سیم" : "Switch Wi-Fi"
                            onClicked: netState.enableWirelessFromUsb()
                        }

                        LuminaButton {
                            theme: root.theme; motion: root.motion; compact: true; active: !netState.isConnected
                            text: netState.isConnected
                                ? (netState.daemonRunning ? (appState.isRtl ? "تنظیمات اتصال" : "Manage") : (appState.isRtl ? "اجرای دیمن" : "Start Daemon"))
                                : (appState.isRtl ? "اتصال" : "Connect")
                            onClicked: {
                                if (!netState.isConnected) {
                                    if (quickIp.text.trim().length > 0) {
                                        var p = parseInt(quickPort.text);
                                        netState.connectWireless(quickIp.text, isNaN(p) ? 5555 : p);
                                    } else if (netState.usbDevices.length > 0) {
                                        netState.connectUsb("");
                                    } else {
                                        root.openSettingsTab(2);
                                    }
                                } else if (!netState.daemonRunning) {
                                    netState.deployAndStartDaemon();
                                } else {
                                    root.openSettingsTab(2);
                                }
                            }
                        }

                        LuminaButton {
                            theme: root.theme; motion: root.motion; compact: true; iconGlyph: "?"
                            text: appState.isRtl ? "راهنما" : "Guide"
                            onClicked: root.openSettingsTab(2)
                        }
                    }
                }
            }

            // ROW 2: Full-Width DeX Workspace Card (Crisp compact 96px height!)
            StaggeredReveal {
                motion: root.motion; active: root.active; orderIndex: 2
                Layout.fillWidth: true; Layout.preferredHeight: 96

                LuminaCardButton {
                    anchors.fill: parent; theme: root.theme; motion: root.motion
                    iconGlyph: "⊞"; featured: true; ready: true
                    titleText: appState.isRtl ? "محیط دسکتاپ DeX" : "DeX Desktop Workspace"
                    subText: appState.isRtl
                        ? "پس‌زمینه کریستال 4K، داینامیک بار شناور، آیکون تنظیمات و اجرای پنجره‌ای اپ‌های اندروید"
                        : "4K Crystal GPU backdrop, floating Dynamic Bar, Desktop Settings & multi-window Android apps"
                    badgeText: appState.isRtl ? "فعال" : "LIVE"
                    onClicked: root.enterDexRequested()
                }
            }

            // ROW 3: Mirror Mode (LIVE P3) + Virtual Webcam (LIVE P4!) — Compact 88px height
            RowLayout {
                Layout.fillWidth: true; Layout.preferredHeight: 88; spacing: 12

                StaggeredReveal {
                    motion: root.motion; active: root.active; orderIndex: 3
                    Layout.fillWidth: true; Layout.fillHeight: true

                    LuminaCardButton {
                        anchors.fill: parent; theme: root.theme; motion: root.motion
                        iconGlyph: "▣"; ready: true; featured: false
                        titleText: appState.isRtl ? "حالت آینه (Mirror)" : "Mirror Mode (GPU)"
                        subText: appState.isRtl
                            ? "دیکد سخت‌افزاری FFmpeg بدون scrcpy.exe + Magic Input و لیزر ۱۲۰ هرتز"
                            : "Zero-scrcpy FFmpeg live screen + Magic Input & 120Hz Laser"
                        badgeText: appState.isRtl ? "فعال" : "LIVE"
                        onClicked: root.enterMirrorRequested()
                    }
                }

                StaggeredReveal {
                    motion: root.motion; active: root.active; orderIndex: 4
                    Layout.fillWidth: true; Layout.fillHeight: true

                    LuminaCardButton {
                        anchors.fill: parent; theme: root.theme; motion: root.motion
                        iconGlyph: "◉"; ready: true; featured: false
                        titleText: appState.isRtl ? "حالت وب‌کم (Webcam)" : "Virtual Webcam"
                        subText: appState.isRtl
                            ? "دوربین گوشی با نوار کنترل لنز، زوم، فلاش، چرخش و خروجی تمیز OBS/Meet"
                            : "Phone camera with lens, zoom, torch, rotation & Clean OBS/Meet feed"
                        badgeText: appState.isRtl ? "فاز ۴ فعال" : "P4 LIVE"
                        onClicked: root.enterWebcamRequested()
                    }
                }
            }

            // ROW 4: Sync Hub (LIVE P4!) + Audio Studio (Phase 6) — Compact 88px height
            RowLayout {
                Layout.fillWidth: true; Layout.preferredHeight: 88; spacing: 12

                StaggeredReveal {
                    motion: root.motion; active: root.active; orderIndex: 5
                    Layout.fillWidth: true; Layout.fillHeight: true

                    LuminaCardButton {
                        anchors.fill: parent; theme: root.theme; motion: root.motion
                        iconGlyph: "⇄"; ready: true; featured: false
                        titleText: appState.isRtl ? "حالت سینک (Sync Hub)" : "Sync Hub & Continuity"
                        subText: appState.isRtl
                            ? "فایل‌اکسپلورر بومی، سینی SuperHub، کلیپ‌بورد امن، کد OTP و اعلان‌ها"
                            : "Native File Explorer, SuperHub tray, Secure Clipboard, OTP & Notifications"
                        badgeText: appState.isRtl ? "فاز ۴ فعال" : "P4 LIVE"
                        onClicked: root.enterSyncHubRequested()
                    }
                }

                StaggeredReveal {
                    motion: root.motion; active: root.active; orderIndex: 6
                    Layout.fillWidth: true; Layout.fillHeight: true

                    LuminaCardButton {
                        anchors.fill: parent; theme: root.theme; motion: root.motion
                        iconGlyph: "♫"; ready: false; featured: false
                        titleText: appState.isRtl ? "حالت صوتی (Audio Studio)" : "Audiophile Audio Studio"
                        subText: appState.isRtl
                            ? "پخش بیت‌پرفکت WASAPI Exclusive روی DAC/IEM + لایریکس هم‌زمان دوزبانه"
                            : "Bit-perfect WASAPI Exclusive DAC/IEM playback + synced bilingual lyrics"
                        badgeText: "Phase 6"
                        onClicked: appState.showToast(appState.isRtl ? "استودیوی صوتی WASAPI در فاز ۶ فعال می‌شود." : "WASAPI Audio Studio unlocks in Phase 6.")
                    }
                }
            }

            // FOOTER: GitHub Link + Live Telemetry + Debug Button
            RowLayout {
                Layout.fillWidth: true; spacing: 10
                LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconGlyph: "↗"; text: "GitHub"; onClicked: netState.openGitHubRepository() }
                Item { Layout.fillWidth: true }
                Text {
                    LayoutMirroring.enabled: false
                    text: appState.fps + " FPS  •  " + appState.ramUsageMb.toFixed(1) + " MB  •  " + appState.graphicsMode
                    color: root.theme.textSecondary; font.family: "Consolas"; font.pixelSize: 11
                }
                LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconGlyph: ">_"; text: appState.isRtl ? "دیباگ" : "Debug"; onClicked: root.openSettingsTab(3) }
            }
        }
    }
}
