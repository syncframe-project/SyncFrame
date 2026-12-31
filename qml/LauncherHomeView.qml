import QtQuick
import QtQuick.Layouts

Item {
    id: root
    required property Item backdropTarget
    required property var sharedBackdrop
    required property var theme
    required property var motion
    property bool active: true

    signal enterDexRequested()
    signal openSheetRequested(string sheetName)

    visible: opacity > 0.015
    opacity: active ? 1.0 : 0.0

    property real viewScale: active ? 1.0 : 0.94
    Behavior on opacity { NumberAnimation { duration: root.motion.opticalFadeMs; easing.type: Easing.OutCubic } }
    Behavior on viewScale { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.jellySpring; damping: root.motion.jellyDamping; mass: root.motion.jellyMass } }

    transform: Scale {
        origin.x: root.width * 0.5; origin.y: root.height * 0.5
        xScale: root.viewScale; yScale: root.viewScale
    }

    // Centered Frosted Glass Command Hub Card (Start Screen!)
    Item {
        id: centerPanel
        anchors.centerIn: parent
        width: Math.min(parent.width - 64, 780)
        height: Math.min(parent.height - 140, mainCol.implicitHeight + 40)

        LuminaSurface {
            anchors.fill: parent
            backdropTarget: root.backdropTarget
            sharedBackdrop: root.sharedBackdrop
            theme: root.theme
            radius: root.theme.isLiquidGlass ? 24 : 28
            accentColor: root.theme.primary
        }

        ColumnLayout {
            id: mainCol
            anchors.fill: parent
            anchors.margins: 20
            spacing: 16

            // Header: Brand + Live Phone/Daemon Status + Quick Controls
            RowLayout {
                Layout.fillWidth: true
                spacing: 12

                Rectangle {
                    Layout.preferredWidth: 44; Layout.preferredHeight: 44; radius: 14
                    gradient: Gradient {
                        orientation: Gradient.Horizontal
                        GradientStop { position: 0.0; color: root.theme.primary }
                        GradientStop { position: 1.0; color: root.theme.secondary }
                    }
                    Text { anchors.centerIn: parent; text: "◈"; color: "#FFFFFF"; font.pixelSize: 22; font.weight: Font.Bold }
                }

                ColumnLayout {
                    spacing: 2; Layout.fillWidth: true
                    Text {
                        text: appState.isRtl ? "خوش آمدی به SyncFrame 2.0" : "Welcome to SyncFrame 2.0"
                        color: root.theme.textPrimary; font.family: root.theme.fontFamily; font.pixelSize: 18; font.weight: Font.Bold
                    }
                    Text {
                        text: netState.isConnected
                            ? (appState.isRtl
                                ? ("متصل به " + netState.deviceModel + (netState.daemonRunning ? " • دیمن UID 2000 فعال" : " • آماده اجرای دیمن"))
                                : ("Connected to " + netState.deviceModel + (netState.daemonRunning ? " • Daemon UID 2000 LIVE" : " • Ready for Daemon")))
                            : (appState.isRtl
                                ? "هسته بومی C++20 + Qt 6 GPU • بدون adb.exe و بدون scrcpy.exe"
                                : "Native C++20 + Qt 6 GPU Core • Zero adb.exe & scrcpy.exe")
                        color: netState.isConnected ? "#6EE7B7" : root.theme.textSecondary
                        font.family: root.theme.fontFamily; font.pixelSize: 12
                    }
                }

                LuminaButton {
                    theme: root.theme; motion: root.motion; compact: true; iconGlyph: "◈"
                    text: appState.isLiquidGlass ? (appState.isRtl ? "شیشه مات" : "Frosty Glass") : "Material 3"
                    active: true
                    onClicked: appState.toggleDesignMode()
                }
                LuminaButton {
                    theme: root.theme; motion: root.motion; compact: true
                    text: appState.isRtl ? "فارسی" : "EN"
                    onClicked: appState.toggleLanguage()
                }
            }

            // Quick Mode Grid (2x4 Interactive Cards with Staggered Reveal!)
            GridLayout {
                Layout.fillWidth: true
                columns: 2
                columnSpacing: 12
                rowSpacing: 12

                Repeater {
                    model: [
                        { id: "dex",       icon: "⊞", faTitle: "ورود به محیط دسکتاپ DeX",      enTitle: "Enter DeX Desktop Workspace",
                          faSub: "پس‌زمینه کریستال 4K، داینامیک بار و آیکون‌های دسکتاپ", enSub: "4K Crystal GPU backdrop, Dynamic Bar & desktop icons", badge: "LIVE", ready: true, primary: true },
                        { id: "connect",   icon: "◎", faTitle: "اتصال بومی گوشی و دیمن (فاز ۲)", enTitle: "Native USB/Wi-Fi & Daemon (P2)",
                          faSub: "اتصال مستقیم WinUSB، فعال‌سازی بی‌سیم، دیمن و تایپ فارسی", enSub: "Direct WinUSB, 1-Click Wi-Fi 5555, Daemon UID 2000 & Persian", badge: "P1+P2", ready: true, primary: false },
                        { id: "wallpaper", icon: "✦", faTitle: "استودیوی والپیپر کریستال 4K",   enTitle: "4K Crystal Wallpaper Studio",
                          faSub: "انتخاب والپیپر، ایمپورت عکس سفارشی و رنگ دوتایی Monet", enSub: "Built-in .sfwall packs, custom image import & Monet tones", badge: "LIVE", ready: true, primary: false },
                        { id: "settings",  icon: "⚙", faTitle: "تنظیمات زبان، گرافیک و رم",     enTitle: "Settings, Language & Graphics",
                          faSub: "حالت بالا / متعادل متغیر / کم‌مصرف و زبان طراحی", enSub: "High / Adaptive Balanced / Low modes & Design System", badge: "LIVE", ready: true, primary: false },
                        { id: "mirror",    icon: "▣", faTitle: "آینه‌سازی GPU و Magic Input",   enTitle: "GPU Mirror & Magic Input",
                          faSub: "دیکد سخت‌افزاری FFmpeg بدون scrcpy.exe + لیزر ارائه", enSub: "Zero-copy FFmpeg D3D11VA decode + Laser Pointer", badge: "P3", ready: false, primary: false },
                        { id: "audio",     icon: "♫", faTitle: "استودیوی صوتی WASAPI و وب‌کم",  enTitle: "WASAPI Audio & Virtual Webcam",
                          faSub: "پخش بیت‌پرفکت FLAC روی DAC، لایریکس دوزبانه و وب‌کم", enSub: "Bit-perfect FLAC DAC output, dual lyrics & webcam", badge: "P4-P6", ready: false, primary: false }
                    ]

                    delegate: StaggeredReveal {
                        required property var modelData
                        required property int index
                        motion: root.motion
                        active: root.active
                        orderIndex: index + 1
                        Layout.fillWidth: true
                        Layout.preferredHeight: 84

                        Rectangle {
                            id: modeCard
                            anchors.fill: parent
                            radius: root.theme.isLiquidGlass ? 16 : 20
                            color: modelData.primary
                                ? (cardMa.containsMouse ? Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.36) : root.theme.primaryContainer)
                                : (cardMa.containsMouse ? Qt.rgba(1, 1, 1, 0.12) : Qt.rgba(1, 1, 1, modelData.ready ? 0.06 : 0.03))
                            border.width: 1
                            border.color: modelData.primary || cardMa.containsMouse
                                ? Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.72)
                                : Qt.rgba(1, 1, 1, modelData.ready ? 0.14 : 0.06)

                            Behavior on color { ColorAnimation { duration: root.motion.opticalColorMs } }
                            Behavior on border.color { ColorAnimation { duration: root.motion.opticalColorMs } }

                            transform: Scale {
                                origin.x: modeCard.width * 0.5; origin.y: modeCard.height * 0.5
                                xScale: cardMa.pressed ? 0.96 : (cardMa.containsMouse ? 1.02 : 1.0)
                                yScale: cardMa.pressed ? 0.94 : (cardMa.containsMouse ? 1.02 : 1.0)
                                Behavior on xScale { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.buttonSpring; damping: root.motion.buttonDamping } }
                                Behavior on yScale { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.buttonSpring; damping: root.motion.buttonDamping } }
                            }

                            RowLayout {
                                anchors.fill: parent; anchors.margins: 12; spacing: 12

                                Rectangle {
                                    Layout.preferredWidth: 42; Layout.preferredHeight: 42; radius: 13
                                    color: modelData.primary ? Qt.rgba(1, 1, 1, 0.18) : Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, modelData.ready ? 0.18 : 0.08)
                                    Text { anchors.centerIn: parent; text: modelData.icon; color: modelData.ready ? "#FFFFFF" : root.theme.textSecondary; font.pixelSize: 18 }
                                }

                                ColumnLayout {
                                    spacing: 3; Layout.fillWidth: true
                                    RowLayout {
                                        Layout.fillWidth: true
                                        Text {
                                            text: appState.isRtl ? modelData.faTitle : modelData.enTitle
                                            color: modelData.ready ? "#FFFFFF" : root.theme.textSecondary
                                            font.family: root.theme.fontFamily; font.pixelSize: 13; font.weight: Font.Bold
                                            Layout.fillWidth: true; elide: Text.ElideRight
                                        }
                                        Rectangle {
                                            implicitWidth: Math.max(38, bdgTxt.implicitWidth + 12); implicitHeight: 19; radius: 10
                                            color: modelData.ready ? Qt.rgba(0.06, 0.72, 0.50, 0.30) : Qt.rgba(1, 1, 1, 0.08)
                                            Text { id: bdgTxt; anchors.centerIn: parent; text: modelData.ready ? (appState.isRtl ? "فعال" : modelData.badge) : modelData.badge; color: modelData.ready ? "#6EE7B7" : root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 10; font.weight: Font.Bold }
                                        }
                                    }
                                    Text {
                                        text: appState.isRtl ? modelData.faSub : modelData.enSub
                                        color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 11
                                        Layout.fillWidth: true; elide: Text.ElideRight
                                    }
                                }
                            }

                            MouseArea {
                                id: cardMa; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor
                                onClicked: {
                                    if (modelData.id === "dex") root.enterDexRequested();
                                    else if (modelData.ready) root.openSheetRequested(modelData.id);
                                    else appState.showToast(appState.isRtl
                                        ? ("بخش «" + modelData.faTitle + "» طبق نقشه راه در " + modelData.badge + " فعال می‌شود.")
                                        : (modelData.enTitle + " unlocks in " + modelData.badge + " of the Roadmap."));
                                }
                            }
                        }
                    }
                }
            }

            // Bottom Compact Status & Graphics Mode Strip
            RowLayout {
                Layout.fillWidth: true
                spacing: 10
                Text {
                    LayoutMirroring.enabled: false
                    text: appState.fps + " FPS  •  " + appState.ramUsageMb.toFixed(1) + " MB  •  " + appState.graphicsMode + "  •  " + appState.rhiBackend
                    color: root.theme.textSecondary; font.family: "Consolas"; font.pixelSize: 11
                    Layout.fillWidth: true
                }
                Text {
                    text: appState.isRtl ? "فاز ۲: دیمن اختصاصی گوشی آماده اجراست" : "Phase 2: Custom Android Daemon Ready"
                    color: root.theme.primary; font.family: root.theme.fontFamily; font.pixelSize: 11; font.weight: Font.Medium
                }
            }
        }
    }
}
