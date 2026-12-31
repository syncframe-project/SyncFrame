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

    // Well-proportioned full architectural home container (clean 22px breathing margin!)
    Item {
        id: homeFrame
        anchors.fill: parent
        anchors.leftMargin: 28
        anchors.rightMargin: 28
        anchors.topMargin: 10
        anchors.bottomMargin: 22

        LuminaSurface {
            anchors.fill: parent
            backdropTarget: root.backdropTarget
            sharedBackdrop: root.sharedBackdrop
            theme: root.theme
            radius: root.theme.isLiquidGlass ? 24 : 28
            accentColor: root.theme.primary
        }

        ColumnLayout {
            anchors.fill: parent
            anchors.margins: 22
            spacing: 14

            // TOP HEADER: ONLY App Name & Version + Language + Settings Gear right beside it!
            RowLayout {
                Layout.fillWidth: true
                spacing: 10

                Rectangle {
                    Layout.preferredWidth: 38; Layout.preferredHeight: 38; radius: 12
                    gradient: Gradient {
                        orientation: Gradient.Horizontal
                        GradientStop { position: 0.0; color: root.theme.primary }
                        GradientStop { position: 1.0; color: root.theme.secondary }
                    }
                    Text { anchors.centerIn: parent; text: "◈"; color: "#FFFFFF"; font.pixelSize: 19; font.weight: Font.Bold }
                }

                Row {
                    spacing: 10
                    Layout.fillWidth: true
                    Text {
                        text: "SyncFrame 2.0"
                        color: root.theme.textPrimary
                        font.family: root.theme.fontFamily
                        font.pixelSize: 19; font.weight: Font.Bold
                        anchors.verticalCenter: parent.verticalCenter
                    }
                    Rectangle {
                        implicitWidth: verTxt.implicitWidth + 14; implicitHeight: 22; radius: 11
                        color: root.theme.primaryContainer
                        anchors.verticalCenter: parent.verticalCenter
                        Text { id: verTxt; anchors.centerIn: parent; text: "v2.0.3"; color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 11; font.weight: Font.Bold }
                    }
                }

                LuminaButton {
                    theme: root.theme; motion: root.motion; compact: true; iconGlyph: "✦"
                    text: appState.isRtl ? "والپیپر" : "Wallpaper"
                    onClicked: root.openWallpaperStudio()
                }
                LuminaButton {
                    theme: root.theme; motion: root.motion; compact: true; iconGlyph: "◈"
                    text: appState.isLiquidGlass ? (appState.isRtl ? "شیشه مات" : "Frosty") : "M3"
                    active: true
                    onClicked: appState.toggleDesignMode()
                }
                LuminaButton {
                    theme: root.theme; motion: root.motion; compact: true
                    text: appState.isRtl ? "فارسی" : "EN"
                    onClicked: appState.toggleLanguage()
                }
                // Dedicated Settings Gear Icon right beside Language!
                LuminaButton {
                    theme: root.theme; motion: root.motion; compact: true
                    iconGlyph: "⚙"
                    text: ""
                    onClicked: root.openSettingsTab(0)
                }
            }

            // ROW 1: Direct Connection Bar (IP/Port + Quick Connect + First-Time Guide -> Settings Connection Tab)
            StaggeredReveal {
                motion: root.motion; active: root.active; orderIndex: 1
                Layout.fillWidth: true; Layout.preferredHeight: 68

                Rectangle {
                    anchors.fill: parent
                    radius: root.theme.isLiquidGlass ? 16 : 20
                    color: Qt.rgba(0, 0, 0, 0.30)
                    border.width: 1
                    border.color: netState.isConnected
                        ? Qt.rgba(0.06, 0.72, 0.50, 0.65)
                        : Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.32)

                    RowLayout {
                        anchors.fill: parent
                        anchors.leftMargin: 14; anchors.rightMargin: 14
                        spacing: 10

                        // Status Dot + Label
                        Rectangle {
                            Layout.preferredWidth: 10; Layout.preferredHeight: 10; radius: 5
                            color: netState.daemonRunning ? "#10B981" : (netState.isConnected ? "#38BDF8" : "#F59E0B")
                        }
                        ColumnLayout {
                            spacing: 1
                            Layout.preferredWidth: 175
                            Text {
                                text: netState.isConnected
                                    ? netState.deviceModel
                                    : (appState.isRtl ? "اتصال به گوشی" : "Connect Phone")
                                color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 12; font.weight: Font.Bold
                                elide: Text.ElideRight; Layout.fillWidth: true
                            }
                            Text {
                                text: netState.daemonRunning
                                    ? (appState.isRtl ? ("دیمن فعال • " + netState.daemonBattery + "%") : ("Daemon LIVE • " + netState.daemonBattery + "%"))
                                    : (netState.isConnected
                                        ? (appState.isRtl ? "متصل — آماده اجرای دیمن" : "Connected — Start Daemon")
                                        : (appState.isRtl ? "آی‌پی را بزن یا راهنما را باز کن" : "Enter IP or open Guide"))
                                color: netState.daemonRunning ? "#6EE7B7" : root.theme.textSecondary
                                font.family: root.theme.fontFamily; font.pixelSize: 10
                                elide: Text.ElideRight; Layout.fillWidth: true
                            }
                        }

                        TextField {
                            id: quickIp
                            Layout.fillWidth: true; LayoutMirroring.enabled: false
                            placeholderText: appState.isRtl ? "آی‌پی گوشی (مثلاً 192.168.1.99)" : "Phone IP (e.g. 192.168.1.99)"
                            color: "#FFFFFF"; placeholderTextColor: "#7F8BA3"; font.family: "Consolas"; font.pixelSize: 12
                            background: Rectangle { radius: 11; color: Qt.rgba(0, 0, 0, 0.36); border.width: 1; border.color: quickIp.activeFocus ? root.theme.primary : Qt.rgba(1, 1, 1, 0.14) }
                        }
                        TextField {
                            id: quickPort
                            Layout.preferredWidth: 70; LayoutMirroring.enabled: false
                            text: "5555"; placeholderText: "Port"
                            color: "#FFFFFF"; placeholderTextColor: "#7F8BA3"; font.family: "Consolas"; font.pixelSize: 12
                            background: Rectangle { radius: 11; color: Qt.rgba(0, 0, 0, 0.36); border.width: 1; border.color: quickPort.activeFocus ? root.theme.primary : Qt.rgba(1, 1, 1, 0.14) }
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
                            text: appState.isRtl ? "راهنمای اتصال" : "Setup Guide"
                            onClicked: root.openSettingsTab(2)
                        }
                    }
                }
            }

            // ROW 2: Full-Width Flagship DeX Workspace Card
            StaggeredReveal {
                motion: root.motion; active: root.active; orderIndex: 2
                Layout.fillWidth: true; Layout.fillHeight: true; Layout.minimumHeight: 112

                LuminaCardButton {
                    anchors.fill: parent
                    theme: root.theme; motion: root.motion
                    iconGlyph: "⊞"
                    featured: true; ready: true
                    titleText: appState.isRtl ? "محیط دسکتاپ DeX" : "DeX Desktop Workspace"
                    subText: appState.isRtl
                        ? "پس‌زمینه کریستال 4K، داینامیک بار شناور، آیکون تنظیمات و اجرای پنجره‌ای اپ‌های اندروید"
                        : "4K Crystal GPU backdrop, floating Dynamic Bar, Desktop Settings & multi-window Android apps"
                    badgeText: appState.isRtl ? "فعال" : "LIVE"
                    onClicked: root.enterDexRequested()
                }
            }

            // ROW 3: Mirror Mode (LIVE Phase 3!) + Webcam Mode (Phase 4)
            RowLayout {
                Layout.fillWidth: true; Layout.fillHeight: true; Layout.minimumHeight: 102
                spacing: 14

                StaggeredReveal {
                    motion: root.motion; active: root.active; orderIndex: 3
                    Layout.fillWidth: true; Layout.fillHeight: true

                    LuminaCardButton {
                        anchors.fill: parent
                        theme: root.theme; motion: root.motion
                        iconGlyph: "▣"; ready: true; featured: false
                        titleText: appState.isRtl ? "حالت آینه (Mirror)" : "Mirror Mode (GPU)"
                        subText: appState.isRtl
                            ? "دیکد سخت‌افزاری FFmpeg بدون scrcpy.exe + Magic Input و لیزر ۱۲۰ هرتز"
                            : "Zero-scrcpy FFmpeg D3D11VA live screen + Magic Input & 120Hz Laser"
                        badgeText: appState.isRtl ? "فاز ۳ فعال" : "P3 LIVE"
                        onClicked: root.enterMirrorRequested()
                    }
                }

                StaggeredReveal {
                    motion: root.motion; active: root.active; orderIndex: 4
                    Layout.fillWidth: true; Layout.fillHeight: true

                    LuminaCardButton {
                        anchors.fill: parent
                        theme: root.theme; motion: root.motion
                        iconGlyph: "◉"; ready: false; featured: false
                        titleText: appState.isRtl ? "حالت وب‌کم (Webcam)" : "Virtual Webcam"
                        subText: appState.isRtl
                            ? "دوربین گوشی به‌عنوان وب‌کم بومی ویندوز با نوار کنترل فوکوس، زوم و فلاش"
                            : "Phone camera as native Windows virtual webcam with lens/zoom/torch bar"
                        badgeText: "Phase 4"
                        onClicked: appState.showToast(appState.isRtl ? "حالت وب‌کم در فاز ۴ نقشه راه فعال می‌شود." : "Virtual Webcam unlocks in Phase 4.")
                    }
                }
            }

            // ROW 4: Sync Mode (Phase 4) + Audio Mode (Phase 6)
            RowLayout {
                Layout.fillWidth: true; Layout.fillHeight: true; Layout.minimumHeight: 102
                spacing: 14

                StaggeredReveal {
                    motion: root.motion; active: root.active; orderIndex: 5
                    Layout.fillWidth: true; Layout.fillHeight: true

                    LuminaCardButton {
                        anchors.fill: parent
                        theme: root.theme; motion: root.motion
                        iconGlyph: "⇄"; ready: false; featured: false
                        titleText: appState.isRtl ? "حالت سینک (Sync Hub)" : "Sync Hub & Continuity"
                        subText: appState.isRtl
                            ? "فایل‌اکسپلورر STP/3، سینی SuperHub، کلیپ‌بورد آنی، کد OTP و اعلان‌ها"
                            : "STP/3 File Explorer, SuperHub tray, Clipboard, OTP detector & Notifications"
                        badgeText: "Phase 4"
                        onClicked: appState.showToast(appState.isRtl ? "حالت سینک و Continuity در فاز ۴ فعال می‌شود." : "Sync Hub unlocks in Phase 4.")
                    }
                }

                StaggeredReveal {
                    motion: root.motion; active: root.active; orderIndex: 6
                    Layout.fillWidth: true; Layout.fillHeight: true

                    LuminaCardButton {
                        anchors.fill: parent
                        theme: root.theme; motion: root.motion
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

            // FOOTER: GitHub Link + Live Telemetry + Debug Icon Button!
            RowLayout {
                Layout.fillWidth: true
                spacing: 10

                LuminaButton {
                    theme: root.theme; motion: root.motion; compact: true; iconGlyph: "↗"
                    text: "GitHub"
                    onClicked: netState.openGitHubRepository()
                }

                Item { Layout.fillWidth: true }

                Text {
                    LayoutMirroring.enabled: false
                    text: appState.fps + " FPS  •  " + appState.ramUsageMb.toFixed(1) + " MB  •  " + appState.graphicsMode
                    color: root.theme.textSecondary; font.family: "Consolas"; font.pixelSize: 11
                }

                LuminaButton {
                    theme: root.theme; motion: root.motion; compact: true; iconGlyph: ">_"
                    text: appState.isRtl ? "دیباگ" : "Debug"
                    onClicked: root.openSettingsTab(3)
                }
            }
        }
    }
}
