import QtQuick
import QtQuick.Layouts
import QtQuick.Window

Window {
    id: win
    width: 1360; height: 780; minimumWidth: 960; minimumHeight: 580
    visible: true; color: "#000000"
    title: "SyncFrame 2.0 — Lumina Frame (Phase 2)"
    flags: Qt.Window | Qt.FramelessWindowHint | Qt.WindowMinimizeButtonHint | Qt.WindowMaximizeButtonHint

    // Starts on sleek Launcher Home screen; user clicks "DeX" to enter DeX Desktop Workspace!
    property string activeView: "launcher"
    property string openSheet: ""
    property bool uiReady: false

    Component.onCompleted: Qt.callLater(function() { win.uiReady = true; })
    function toggleSheet(name) { openSheet = (openSheet === name) ? "" : name; }

    LuminaTheme { id: lumina }
    LuminaMotion { id: luminaMotion }

    Item {
        id: rootLayout
        anchors.fill: parent
        LayoutMirroring.enabled: appState.isRtl
        LayoutMirroring.childrenInherit: true

        CrystalWallpaperCanvas { id: wallpaperCanvas; anchors.fill: parent }

        // SINGLE Shared Dual-Pass Gaussian Blur Pipeline at 1/4 resolution
        readonly property int blurW: Math.max(64, Math.round(rootLayout.width * 0.25))
        readonly property int blurH: Math.max(36, Math.round(rootLayout.height * 0.25))

        function refreshFrostedBackdrop() {
            if (!appState.isLiquidGlass) return;
            rawGlassBackdrop.scheduleUpdate();
            Qt.callLater(function() {
                blurHSrc.scheduleUpdate();
                Qt.callLater(function() {
                    sharedGlassBackdrop.scheduleUpdate();
                });
            });
        }

        ShaderEffectSource {
            id: rawGlassBackdrop
            sourceItem: wallpaperCanvas; hideSource: false; visible: false; smooth: true
            live: appState.isLiquidGlass && appState.graphicsMode === "High"
            textureSize: Qt.size(rootLayout.blurW, rootLayout.blurH)
        }
        ShaderEffect {
            id: blurPassH
            width: rootLayout.blurW; height: rootLayout.blurH
            property var srcTex: rawGlassBackdrop
            property real uPad0: 0.0
            property vector2d uTexelStep: Qt.vector2d(2.35 / Math.max(64, rootLayout.blurW), 0.0)
            fragmentShader: "qrc:/shaders/backdrop_blur.frag.qsb"
        }
        ShaderEffectSource {
            id: blurHSrc
            sourceItem: blurPassH; hideSource: true; visible: false; smooth: true
            live: appState.isLiquidGlass && appState.graphicsMode === "High"
            textureSize: Qt.size(rootLayout.blurW, rootLayout.blurH)
        }
        ShaderEffect {
            id: blurPassV
            width: rootLayout.blurW; height: rootLayout.blurH
            property var srcTex: blurHSrc
            property real uPad0: 0.0
            property vector2d uTexelStep: Qt.vector2d(0.0, 2.35 / Math.max(36, rootLayout.blurH))
            fragmentShader: "qrc:/shaders/backdrop_blur.frag.qsb"
        }
        ShaderEffectSource {
            id: sharedGlassBackdrop
            sourceItem: blurPassV; hideSource: true; visible: false; smooth: true
            live: appState.isLiquidGlass && appState.graphicsMode === "High"
            textureSize: Qt.size(rootLayout.blurW, rootLayout.blurH)
        }

        // Balanced mode refreshes blurred backdrop cleanly at ~20Hz calm pace (variable adaptive!)
        Timer {
            interval: 48; repeat: true
            running: appState.isLiquidGlass && appState.graphicsMode === "Balanced"
            onTriggered: rootLayout.refreshFrostedBackdrop()
        }
        Connections {
            target: appState
            function onWallpaperChanged() { Qt.callLater(rootLayout.refreshFrostedBackdrop); }
            function onPaletteChanged()   { Qt.callLater(rootLayout.refreshFrostedBackdrop); }
            function onDesignModeChanged(){ Qt.callLater(rootLayout.refreshFrostedBackdrop); }
            function onControlsChanged()  { Qt.callLater(rootLayout.refreshFrostedBackdrop); }
        }
        Component.onCompleted: Qt.callLater(rootLayout.refreshFrostedBackdrop)

        // Click empty backdrop to close any open morph sheet
        MouseArea { anchors.fill: parent; enabled: win.openSheet.length > 0; onClicked: win.openSheet = "" }

        // Frameless Top Titlebar
        Item {
            id: titleBar
            anchors.top: parent.top; anchors.left: parent.left; anchors.right: parent.right; height: 46
            opacity: win.uiReady ? 1.0 : 0.0
            transform: Translate {
                y: win.uiReady ? 0.0 : -14.0
                Behavior on y { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.jellySpring; damping: luminaMotion.jellyDamping } }
            }
            Behavior on opacity { NumberAnimation { duration: luminaMotion.opticalFadeMs } }

            MouseArea {
                anchors.fill: parent
                onPressed: win.startSystemMove()
                onDoubleClicked: { if (win.visibility === Window.Maximized) win.showNormal(); else win.showMaximized(); }
            }

            LuminaSurface {
                anchors.verticalCenter: parent.verticalCenter; anchors.left: parent.left; anchors.leftMargin: 16
                width: brandRow.implicitWidth + 24; height: 32; radius: 16
                backdropTarget: wallpaperCanvas; sharedBackdrop: sharedGlassBackdrop; theme: lumina
                Row {
                    id: brandRow; anchors.centerIn: parent; spacing: 8
                    Rectangle { width: 8; height: 8; radius: 4; color: netState.daemonRunning ? "#10B981" : (netState.isConnected ? "#38BDF8" : lumina.primary); anchors.verticalCenter: parent.verticalCenter }
                    Text { text: "SyncFrame 2.0"; color: lumina.textPrimary; font.family: lumina.fontFamily; font.pixelSize: 13; font.weight: Font.Bold; anchors.verticalCenter: parent.verticalCenter }
                    Text { text: "•"; color: lumina.textSecondary; font.pixelSize: 11; anchors.verticalCenter: parent.verticalCenter }
                    Text {
                        text: win.activeView === "launcher"
                            ? (appState.isRtl ? "منوی اصلی — فاز ۲" : "Launcher Home — Phase 2")
                            : (appState.isRtl ? "فضای کار DeX — فاز ۲" : "DeX Workspace — Phase 2")
                        color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 11; anchors.verticalCenter: parent.verticalCenter
                    }
                }
            }

            LuminaSurface {
                anchors.verticalCenter: parent.verticalCenter; anchors.right: parent.right; anchors.rightMargin: 16
                width: ctrlRow.implicitWidth + 14; height: 32; radius: 16
                backdropTarget: wallpaperCanvas; sharedBackdrop: sharedGlassBackdrop; theme: lumina
                Row {
                    id: ctrlRow; anchors.centerIn: parent; spacing: 4
                    Repeater {
                        model: [ { action: "min", danger: false }, { action: "max", danger: false }, { action: "cls", danger: true } ]
                        delegate: Rectangle {
                            required property var modelData
                            width: 30; height: 24; radius: 12
                            color: cMa.containsMouse ? (modelData.danger ? "#DC2626" : Qt.rgba(1, 1, 1, 0.16)) : "transparent"
                            Behavior on color { ColorAnimation { duration: 140 } }
                            transform: Scale {
                                origin.x: 15; origin.y: 12
                                xScale: cMa.pressed ? 0.86 : 1.0; yScale: cMa.pressed ? 0.86 : 1.0
                                Behavior on xScale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.buttonSpring; damping: luminaMotion.buttonDamping } }
                                Behavior on yScale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.buttonSpring; damping: luminaMotion.buttonDamping } }
                            }
                            Rectangle { visible: modelData.action === "min"; anchors.centerIn: parent; width: 10; height: 2; radius: 1; color: "#F1F5F9" }
                            Rectangle { visible: modelData.action === "max"; anchors.centerIn: parent; width: 10; height: 10; radius: 2; color: "transparent"; border.width: 1; border.color: "#F1F5F9" }
                            Text { visible: modelData.action === "cls"; anchors.centerIn: parent; text: "✕"; color: "#F1F5F9"; font.pixelSize: 12 }
                            MouseArea {
                                id: cMa; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor
                                onClicked: { if (modelData.action === "min") win.showMinimized(); else if (modelData.action === "max") { if (win.visibility === Window.Maximized) win.showNormal(); else win.showMaximized(); } else Qt.quit(); }
                            }
                        }
                    }
                }
            }
        }

        // =================================================================
        // VIEW 1: STARTUP LAUNCHER HOME (Opens first when launching SyncFrame.exe!)
        // =================================================================
        LauncherHomeView {
            anchors.fill: parent
            anchors.topMargin: titleBar.height
            backdropTarget: wallpaperCanvas
            sharedBackdrop: sharedGlassBackdrop
            theme: lumina
            motion: luminaMotion
            active: win.uiReady && win.activeView === "launcher" && win.openSheet.length === 0
            onEnterDexRequested: { win.openSheet = ""; win.activeView = "dex"; }
            onOpenSheetRequested: function(name) { win.openSheet = name; }
        }

        // =================================================================
        // VIEW 2: DeX DESKTOP WORKSPACE (Desktop App Icons incl. Settings + Floating Dynamic Bar)
        // =================================================================
        Item {
            id: dexLayer
            anchors.fill: parent
            anchors.topMargin: titleBar.height
            visible: opacity > 0.015
            opacity: win.activeView === "dex" ? 1.0 : 0.0
            Behavior on opacity { NumberAnimation { duration: luminaMotion.opticalFadeMs; easing.type: Easing.OutCubic } }

            // Desktop App Icons Column (Includes dedicated Settings App Icon directly on DeX Desktop!)
            Column {
                anchors.left: parent.left
                anchors.leftMargin: 22
                anchors.top: parent.top
                anchors.topMargin: 22
                spacing: 14

                Repeater {
                    model: [
                        { id: "settings",  icon: "⚙", fa: "تنظیمات",      en: "Settings"   },
                        { id: "connect",   icon: "◎", fa: "اتصال و دیمن", en: "Connect"    },
                        { id: "wallpaper", icon: "✦", fa: "والپیپر 4K",   en: "Wallpapers" },
                        { id: "home",      icon: "⌂", fa: "منوی اصلی",    en: "Launcher"   }
                    ]
                    delegate: StaggeredReveal {
                        required property var modelData
                        required property int index
                        motion: luminaMotion
                        active: win.activeView === "dex"
                        orderIndex: index + 1
                        width: 82; height: 84

                        Item {
                            id: deskIcon
                            anchors.fill: parent

                            transform: Scale {
                                origin.x: deskIcon.width * 0.5; origin.y: deskIcon.height * 0.5
                                xScale: diMa.pressed ? 0.90 : (diMa.containsMouse ? 1.06 : 1.0)
                                yScale: diMa.pressed ? 0.88 : (diMa.containsMouse ? 1.06 : 1.0)
                                Behavior on xScale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.buttonSpring; damping: luminaMotion.buttonDamping } }
                                Behavior on yScale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.buttonSpring; damping: luminaMotion.buttonDamping } }
                            }

                            Column {
                                anchors.centerIn: parent
                                spacing: 6

                                Rectangle {
                                    anchors.horizontalCenter: parent.horizontalCenter
                                    width: 52; height: 52
                                    radius: lumina.isLiquidGlass ? 16 : 18
                                    color: diMa.containsMouse
                                        ? Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.34)
                                        : Qt.rgba(0.08, 0.09, 0.14, 0.72)
                                    border.width: 1
                                    border.color: diMa.containsMouse
                                        ? Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.85)
                                        : Qt.rgba(1, 1, 1, 0.18)
                                    Behavior on color { ColorAnimation { duration: luminaMotion.opticalColorMs } }
                                    Behavior on border.color { ColorAnimation { duration: luminaMotion.opticalColorMs } }

                                    Text {
                                        anchors.centerIn: parent
                                        text: modelData.icon
                                        color: "#FFFFFF"
                                        font.pixelSize: 22
                                    }
                                }

                                Text {
                                    anchors.horizontalCenter: parent.horizontalCenter
                                    text: appState.isRtl ? modelData.fa : modelData.en
                                    color: "#F8FAFC"
                                    font.family: lumina.fontFamily
                                    font.pixelSize: 11
                                    font.weight: Font.Medium
                                }
                            }

                            MouseArea {
                                id: diMa; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor
                                onClicked: {
                                    if (modelData.id === "home") { win.openSheet = ""; win.activeView = "launcher"; }
                                    else win.toggleSheet(modelData.id);
                                }
                            }
                        }
                    }
                }
            }

            // Floating Bottom Dynamic Bar (inside DeX Workspace)
            DynamicBar {
                id: dynamicBar
                anchors.horizontalCenter: parent.horizontalCenter
                anchors.bottom: parent.bottom
                anchors.bottomMargin: 18
                backdropTarget: wallpaperCanvas
                sharedBackdrop: sharedGlassBackdrop
                theme: lumina
                motion: luminaMotion
                activeSheet: win.openSheet
                transform: Translate {
                    y: win.activeView === "dex" ? 0.0 : 34.0
                    Behavior on y { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.jellySpring; damping: luminaMotion.jellyDamping } }
                }
                onToggleSheet: function(name) { win.toggleSheet(name); }
                onReturnHomeRequested: { win.openSheet = ""; win.activeView = "launcher"; }
            }
        }

        // =================================================================
        // GLOBAL MORPHING SHEETS (Accessible from BOTH Launcher Home & DeX!)
        // =================================================================
        ConnectionHubSheet {
            anchors.horizontalCenter: parent.horizontalCenter
            anchors.bottom: parent.bottom
            anchors.bottomMargin: win.activeView === "dex" ? 86 : 36
            backdropTarget: wallpaperCanvas; sharedBackdrop: sharedGlassBackdrop; theme: lumina; motion: luminaMotion
            open: win.openSheet === "connect"; onCloseRequested: win.openSheet = ""
        }
        WallpaperStudioSheet {
            anchors.horizontalCenter: parent.horizontalCenter
            anchors.bottom: parent.bottom
            anchors.bottomMargin: win.activeView === "dex" ? 86 : 36
            backdropTarget: wallpaperCanvas; sharedBackdrop: sharedGlassBackdrop; theme: lumina; motion: luminaMotion
            open: win.openSheet === "wallpaper"; onCloseRequested: win.openSheet = ""
        }
        SettingsSheet {
            anchors.horizontalCenter: parent.horizontalCenter
            anchors.bottom: parent.bottom
            anchors.bottomMargin: win.activeView === "dex" ? 86 : 36
            backdropTarget: wallpaperCanvas; sharedBackdrop: sharedGlassBackdrop; theme: lumina; motion: luminaMotion
            open: win.openSheet === "settings"; onCloseRequested: win.openSheet = ""
        }

        // Elastic Kinetic Status Toast Pill
        LuminaSurface {
            id: toastPill
            anchors.horizontalCenter: parent.horizontalCenter; anchors.top: titleBar.bottom; anchors.topMargin: 10
            width: toastTxt.implicitWidth + 32; height: 36; radius: 18
            backdropTarget: wallpaperCanvas; sharedBackdrop: sharedGlassBackdrop; theme: lumina
            visible: opacity > 0.015; opacity: appState.statusToast.length > 0 ? 1.0 : 0.0
            transform: [
                Scale {
                    origin.x: toastPill.width * 0.5; origin.y: 0
                    xScale: appState.statusToast.length > 0 ? 1.0 : 0.86; yScale: appState.statusToast.length > 0 ? 1.0 : 0.72
                    Behavior on xScale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.jellySpring; damping: luminaMotion.jellyDamping } }
                    Behavior on yScale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.jellySpring; damping: luminaMotion.jellyDamping } }
                },
                Translate { y: appState.statusToast.length > 0 ? 0.0 : -16.0; Behavior on y { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.jellySpring; damping: luminaMotion.jellyDamping } } }
            ]
            Behavior on opacity { NumberAnimation { duration: luminaMotion.opticalFadeMs } }
            Text { id: toastTxt; anchors.centerIn: parent; text: appState.statusToast; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 12; font.weight: Font.Medium }
        }

        // Frameless Edge Resize Handles
        MouseArea { anchors.right: parent.right; anchors.bottom: parent.bottom; width: 14; height: 14; cursorShape: Qt.SizeFDiagCursor; onPressed: win.startSystemResize(Qt.RightEdge | Qt.BottomEdge) }
        MouseArea { anchors.left: parent.left; anchors.bottom: parent.bottom; width: 14; height: 14; cursorShape: Qt.SizeBDiagCursor; onPressed: win.startSystemResize(Qt.LeftEdge | Qt.BottomEdge) }
    }
}
