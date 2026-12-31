import QtQuick
import QtQuick.Layouts
import QtQuick.Window

Window {
    id: win
    width: 1360; height: 780; minimumWidth: 960; minimumHeight: 600
    visible: true; color: "#000000"
    title: "SyncFrame 2.0"
    flags: Qt.Window | Qt.FramelessWindowHint | Qt.WindowMinimizeButtonHint | Qt.WindowMaximizeButtonHint

    property string activeView: "launcher" // "launcher" | "dex" | "mirror"
    property string openSheet: ""
    property int settingsTab: 0
    property bool uiReady: false

    Component.onCompleted: Qt.callLater(function() { win.uiReady = true; })
    function toggleSheet(name) { openSheet = (openSheet === name) ? "" : name; }
    function openSettingsAt(tabIdx) {
        settingsTab = tabIdx;
        openSheet = "settings";
    }

    LuminaTheme { id: lumina }
    LuminaMotion { id: luminaMotion }

    Item {
        id: rootLayout
        anchors.fill: parent
        LayoutMirroring.enabled: appState.isRtl
        LayoutMirroring.childrenInherit: true

        CrystalWallpaperCanvas { id: wallpaperCanvas; anchors.fill: parent }

        // SINGLE Shared Dual-Pass Gaussian Blur Pipeline at 1/4 resolution (~48px creamy Frosty Glass)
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

        ShaderEffectSource { id: rawGlassBackdrop; sourceItem: wallpaperCanvas; hideSource: false; visible: false; smooth: true; live: appState.isLiquidGlass && appState.graphicsMode === "High"; textureSize: Qt.size(rootLayout.blurW, rootLayout.blurH) }
        ShaderEffect { id: blurPassH; width: rootLayout.blurW; height: rootLayout.blurH; property var srcTex: rawGlassBackdrop; property real uPad0: 0.0; property vector2d uTexelStep: Qt.vector2d(2.35 / Math.max(64, rootLayout.blurW), 0.0); fragmentShader: "qrc:/shaders/backdrop_blur.frag.qsb" }
        ShaderEffectSource { id: blurHSrc; sourceItem: blurPassH; hideSource: true; visible: false; smooth: true; live: appState.isLiquidGlass && appState.graphicsMode === "High"; textureSize: Qt.size(rootLayout.blurW, rootLayout.blurH) }
        ShaderEffect { id: blurPassV; width: rootLayout.blurW; height: rootLayout.blurH; property var srcTex: blurHSrc; property real uPad0: 0.0; property vector2d uTexelStep: Qt.vector2d(0.0, 2.35 / Math.max(36, rootLayout.blurH)); fragmentShader: "qrc:/shaders/backdrop_blur.frag.qsb" }
        ShaderEffectSource { id: sharedGlassBackdrop; sourceItem: blurPassV; hideSource: true; visible: false; smooth: true; live: appState.isLiquidGlass && appState.graphicsMode === "High"; textureSize: Qt.size(rootLayout.blurW, rootLayout.blurH) }

        Timer { interval: 48; repeat: true; running: appState.isLiquidGlass && appState.graphicsMode === "Balanced"; onTriggered: rootLayout.refreshFrostedBackdrop() }
        Connections {
            target: appState
            function onWallpaperChanged() { Qt.callLater(rootLayout.refreshFrostedBackdrop); }
            function onPaletteChanged()   { Qt.callLater(rootLayout.refreshFrostedBackdrop); }
            function onDesignModeChanged(){ Qt.callLater(rootLayout.refreshFrostedBackdrop); }
            function onControlsChanged()  { Qt.callLater(rootLayout.refreshFrostedBackdrop); }
        }
        Component.onCompleted: Qt.callLater(rootLayout.refreshFrostedBackdrop)

        // Click outside to smoothly retract any open sheet
        MouseArea { anchors.fill: parent; enabled: win.openSheet.length > 0; onClicked: win.openSheet = "" }

        // Frameless Top Titlebar (Fixed Brand Pill width so text NEVER clips in RTL!)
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
                width: brandRow.implicitWidth + 32; height: 32; radius: 16
                backdropTarget: wallpaperCanvas; sharedBackdrop: sharedGlassBackdrop; theme: lumina
                RowLayout {
                    id: brandRow; anchors.fill: parent; anchors.leftMargin: 14; anchors.rightMargin: 14; spacing: 8
                    Rectangle { Layout.preferredWidth: 8; Layout.preferredHeight: 8; radius: 4; color: netState.daemonRunning ? "#10B981" : (netState.isConnected ? "#38BDF8" : lumina.primary) }
                    Text { text: "SyncFrame 2.0"; color: lumina.textPrimary; font.family: lumina.fontFamily; font.pixelSize: 13; font.weight: Font.Bold }
                    Text { text: "•"; color: lumina.textSecondary; font.pixelSize: 11 }
                    Text { text: "v2.0.4"; color: lumina.textSecondary; font.family: "Consolas"; font.pixelSize: 11 }
                }
            }

            LuminaSurface {
                anchors.verticalCenter: parent.verticalCenter; anchors.right: parent.right; anchors.rightMargin: 16
                width: ctrlRow.implicitWidth + 16; height: 32; radius: 16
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

        // VIEW 1: REDESIGNED LAUNCHER HOME
        LauncherHomeView {
            anchors.fill: parent; anchors.topMargin: titleBar.height
            backdropTarget: wallpaperCanvas; sharedBackdrop: sharedGlassBackdrop; theme: lumina; motion: luminaMotion
            active: win.uiReady && win.activeView === "launcher" && win.openSheet.length === 0
            onEnterDexRequested: { win.openSheet = ""; win.activeView = "dex"; }
            onEnterMirrorRequested: { win.openSheet = ""; win.activeView = "mirror"; }
            onEnterWebcamRequested: { win.openSheet = ""; win.activeView = "webcam"; }
            onEnterSyncHubRequested: { win.openSheet = ""; win.activeView = "synchub"; }
            onOpenSettingsTab: function(idx) { win.openSettingsAt(idx); }
            onOpenWallpaperStudio: { win.openSheet = "wallpaper"; }
        }

        // VIEW 2: DeX DESKTOP WORKSPACE
        Item {
            id: dexLayer
            anchors.fill: parent; anchors.topMargin: titleBar.height
            visible: opacity > 0.015; opacity: win.activeView === "dex" ? 1.0 : 0.0
            Behavior on opacity { NumberAnimation { duration: luminaMotion.opticalFadeMs; easing.type: Easing.OutCubic } }

            Column {
                anchors.left: parent.left; anchors.leftMargin: 22; anchors.top: parent.top; anchors.topMargin: 22; spacing: 14
                Repeater {
                    model: [
                        { id: "settings",  icon: "⚙", fa: "تنظیمات",    en: "Settings"   },
                        { id: "mirror",    icon: "▣", fa: "حالت آینه",  en: "Mirror"     },
                        { id: "wallpaper", icon: "✦", fa: "والپیپر 4K", en: "Wallpapers" },
                        { id: "home",      icon: "⌂", fa: "منوی اصلی",  en: "Launcher"   }
                    ]
                    delegate: StaggeredReveal {
                        required property var modelData
                        required property int index
                        motion: luminaMotion; active: win.activeView === "dex"; orderIndex: index + 1
                        width: 82; height: 84
                        Item {
                            id: deskIcon; anchors.fill: parent
                            transform: Scale {
                                origin.x: deskIcon.width * 0.5; origin.y: deskIcon.height * 0.5
                                xScale: diMa.pressed ? 0.90 : (diMa.containsMouse ? 1.06 : 1.0)
                                yScale: diMa.pressed ? 0.88 : (diMa.containsMouse ? 1.06 : 1.0)
                                Behavior on xScale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.buttonSpring; damping: luminaMotion.buttonDamping } }
                                Behavior on yScale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.buttonSpring; damping: luminaMotion.buttonDamping } }
                            }
                            Column {
                                anchors.centerIn: parent; spacing: 6
                                Rectangle {
                                    anchors.horizontalCenter: parent.horizontalCenter; width: 52; height: 52; radius: lumina.isLiquidGlass ? 16 : 18
                                    color: diMa.containsMouse ? Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.34) : Qt.rgba(0.08, 0.09, 0.14, 0.72)
                                    border.width: 1; border.color: diMa.containsMouse ? Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.85) : Qt.rgba(1, 1, 1, 0.18)
                                    Behavior on color { ColorAnimation { duration: luminaMotion.opticalColorMs } }
                                    Text { anchors.centerIn: parent; text: modelData.icon; color: "#FFFFFF"; font.pixelSize: 22 }
                                }
                                Text { anchors.horizontalCenter: parent.horizontalCenter; text: appState.isRtl ? modelData.fa : modelData.en; color: "#F8FAFC"; font.family: lumina.fontFamily; font.pixelSize: 11; font.weight: Font.Medium }
                            }
                            MouseArea {
                                id: diMa; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor
                                onClicked: {
                                    if (modelData.id === "home") { win.openSheet = ""; win.activeView = "launcher"; }
                                    else if (modelData.id === "mirror") { win.openSheet = ""; win.activeView = "mirror"; }
                                    else if (modelData.id === "settings") win.openSettingsAt(0);
                                    else win.toggleSheet(modelData.id);
                                }
                            }
                        }
                    }
                }
            }

            DynamicBar {
                id: dynamicBar
                anchors.horizontalCenter: parent.horizontalCenter; anchors.bottom: parent.bottom; anchors.bottomMargin: 18
                backdropTarget: wallpaperCanvas; sharedBackdrop: sharedGlassBackdrop; theme: lumina; motion: luminaMotion
                activeSheet: win.openSheet
                transform: Translate {
                    y: win.activeView === "dex" ? 0.0 : 34.0
                    Behavior on y { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.jellySpring; damping: luminaMotion.jellyDamping } }
                }
                onToggleSheet: function(name) {
                    if (name === "connect") win.openSettingsAt(2);
                    else if (name === "settings") win.openSettingsAt(0);
                    else win.toggleSheet(name);
                }
                onReturnHomeRequested: { win.openSheet = ""; win.activeView = "launcher"; }
            }
        }

        // VIEW 3: PHASE 3 NATIVE GPU MIRROR MODE (Zero scrcpy.exe!)
        MirrorView {
            anchors.fill: parent; anchors.topMargin: titleBar.height
            backdropTarget: wallpaperCanvas; sharedBackdrop: sharedGlassBackdrop; theme: lumina; motion: luminaMotion
            active: win.activeView === "mirror"
            onExitMirrorRequested: { win.openSheet = ""; win.activeView = "launcher"; }
            onOpenConnectSettings: { win.openSettingsAt(2); }
        }

        // VIEW 4: PHASE 4 VIRTUAL WEBCAM MODE
        WebcamView {
            anchors.fill: parent; anchors.topMargin: titleBar.height
            backdropTarget: wallpaperCanvas; sharedBackdrop: sharedGlassBackdrop; theme: lumina; motion: luminaMotion
            active: win.activeView === "webcam"
            onExitWebcamRequested: { win.openSheet = ""; win.activeView = "launcher"; }
            onOpenConnectSettings: { win.openSettingsAt(2); }
        }

        // VIEW 5: PHASE 4 SYNC HUB & CONTINUITY SUITE
        SyncHubView {
            anchors.fill: parent; anchors.topMargin: titleBar.height
            backdropTarget: wallpaperCanvas; sharedBackdrop: sharedGlassBackdrop; theme: lumina; motion: luminaMotion
            active: win.activeView === "synchub"
            onExitSyncHubRequested: { win.openSheet = ""; win.activeView = "launcher"; }
            onOpenConnectSettings: { win.openSettingsAt(2); }
        }

        // UNIFIED SETTINGS SHEET — Anchored to Top Settings Button in Launcher Home, and Dynamic Bar in DeX!
        SettingsSheet {
            id: settingsSheet
            anchorMode: win.activeView === "launcher" ? "topCorner" : "bottom"
            currentTab: win.settingsTab
            onCurrentTabChanged: win.settingsTab = currentTab
            x: win.activeView === "launcher"
                ? (appState.isRtl ? 46 : Math.max(20, rootLayout.width - width - 46))
                : ((rootLayout.width - width) * 0.5)
            y: win.activeView === "launcher"
                ? (titleBar.height + 64)
                : Math.max(titleBar.height + 16, rootLayout.height - height - 86)
            backdropTarget: wallpaperCanvas; sharedBackdrop: sharedGlassBackdrop; theme: lumina; motion: luminaMotion
            open: win.openSheet === "settings"
            onCloseRequested: win.openSheet = ""
        }

        // WALLPAPER STUDIO SHEET
        WallpaperStudioSheet {
            anchorMode: win.activeView === "launcher" ? "topCorner" : "bottom"
            x: (rootLayout.width - width) * 0.5
            y: win.activeView === "launcher"
                ? (titleBar.height + 64)
                : Math.max(titleBar.height + 16, rootLayout.height - height - 86)
            backdropTarget: wallpaperCanvas; sharedBackdrop: sharedGlassBackdrop; theme: lumina; motion: luminaMotion
            open: win.openSheet === "wallpaper"
            onCloseRequested: win.openSheet = ""
        }

        // Elastic Status Toast Pill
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

        MouseArea { anchors.right: parent.right; anchors.bottom: parent.bottom; width: 14; height: 14; cursorShape: Qt.SizeFDiagCursor; onPressed: win.startSystemResize(Qt.RightEdge | Qt.BottomEdge) }
        MouseArea { anchors.left: parent.left; anchors.bottom: parent.bottom; width: 14; height: 14; cursorShape: Qt.SizeBDiagCursor; onPressed: win.startSystemResize(Qt.LeftEdge | Qt.BottomEdge) }
    }
}
