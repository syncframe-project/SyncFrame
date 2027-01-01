import QtQuick
import QtQuick.Layouts
import QtQuick.Window

Window {
    id: win
    width: Screen.width
    height: Screen.height
    visibility: Window.FullScreen
    visible: true
    color: "#000000"
    title: "SyncFrame 2.0 — DeX Workspace"
    flags: Qt.Window | Qt.FramelessWindowHint
    transientParent: null

    property string openSheet: "" // "" | "apps" | "widgets" | "wallpaper" | "settings" | "quick" | "notifs" | "calendar"
    property bool showCompanionPrompt: false
    signal closedRequested()
    signal toggleSettingsRequested(int tabIdx, int screenX, int screenY)
    signal openMirrorRequested()
    signal openSyncHubRequested()
    signal openAudioStudioRequested()

    function toggleDexSheet(name) {
        openSheet = (openSheet === name) ? "" : name;
    }

    Component.onCompleted: {
        appState.registerGlassWindow(win, false, false);
        appState.ensureDexWallpapersLoaded();
        dexState.enterDexSession();
        if (!netState.companionInstalled && !netState.companionOnline) {
            Qt.callLater(function() { win.showCompanionPrompt = true; });
        }
        dexFocusHost.forceActiveFocus();
    }
    Connections {
        target: netState
        function onStateChanged() {
            if (netState.companionInstalled || netState.companionOnline) {
                win.showCompanionPrompt = false;
                dexState.refreshInstalledApps();
            }
        }
    }
    onClosing: {
        dexState.leaveDexSession();
        appState.releaseDexWallpapers();
        closedRequested();
    }

    LuminaTheme { id: lumina }
    LuminaMotion { id: luminaMotion }

    FileExplorerWindow { id: dexFileExplorer }

    // FIXED LTR ARCHITECTURAL LAYOUT (Icon/Taskbar/Widget positions NEVER jump when switching FA <-> EN!)
    Item {
        id: rootLayout
        anchors.fill: parent
        LayoutMirroring.enabled: false
        LayoutMirroring.childrenInherit: true

        // Spacebar triggers hardware Phone Screen Off / On when on DeX Desktop!
        Item {
            id: dexFocusHost
            anchors.fill: parent
            focus: win.openSheet.length === 0 && dexState.activeWindowPkg.length === 0
            Keys.onSpacePressed: function(event) {
                dexState.togglePhoneScreenFromDex();
                event.accepted = true;
            }
            Keys.onEscapePressed: function(event) {
                if (win.openSheet.length > 0) { win.openSheet = ""; event.accepted = true; }
            }
        }

        // 2-TIER REAL LAYERED BLUR PIPELINE:
        // Tier 1 (`sharedGlassBackdrop`): blurs wallpaperCanvas for widgets & app window frames
        // Tier 2 (`sheetGlassBackdrop`): blurs `desktopSceneLayer` (wallpaper + icons + widgets + open app windows!) for Dynamic Bar, Taskbar & ALL popup sheets!
        readonly property int blurW: Math.max(64, Math.round(rootLayout.width * 0.25))
        readonly property int blurH: Math.max(36, Math.round(rootLayout.height * 0.25))
        function refreshFrostedBackdrop() {
            if (!appState.isLiquidGlass) return;
            rawGlassBackdrop.scheduleUpdate();
            rawSceneBackdrop.scheduleUpdate();
            Qt.callLater(function() {
                blurHSrc.scheduleUpdate(); sceneBlurHSrc.scheduleUpdate();
                Qt.callLater(function() { sharedGlassBackdrop.scheduleUpdate(); sheetGlassBackdrop.scheduleUpdate(); });
            });
        }

        ShaderEffectSource { id: rawGlassBackdrop; sourceItem: wallpaperCanvas; hideSource: false; visible: false; smooth: true; live: appState.isLiquidGlass && appState.graphicsMode === "High"; textureSize: Qt.size(rootLayout.blurW, rootLayout.blurH) }
        ShaderEffect { id: blurPassH; width: rootLayout.blurW; height: rootLayout.blurH; property var srcTex: rawGlassBackdrop; property real uPad0: 0.0; property vector2d uTexelStep: Qt.vector2d((0.65 + appState.glassBlurLevel * 2.4) / Math.max(64, rootLayout.blurW), 0.0); fragmentShader: "qrc:/shaders/backdrop_blur.frag.qsb" }
        ShaderEffectSource { id: blurHSrc; sourceItem: blurPassH; hideSource: true; visible: false; smooth: true; live: appState.isLiquidGlass && appState.graphicsMode === "High"; textureSize: Qt.size(rootLayout.blurW, rootLayout.blurH) }
        ShaderEffect { id: blurPassV; width: rootLayout.blurW; height: rootLayout.blurH; property var srcTex: blurHSrc; property real uPad0: 0.0; property vector2d uTexelStep: Qt.vector2d(0.0, (0.65 + appState.glassBlurLevel * 2.4) / Math.max(36, rootLayout.blurH)); fragmentShader: "qrc:/shaders/backdrop_blur.frag.qsb" }
        ShaderEffectSource { id: sharedGlassBackdrop; sourceItem: blurPassV; hideSource: true; visible: false; smooth: true; live: appState.isLiquidGlass && appState.graphicsMode === "High"; textureSize: Qt.size(rootLayout.blurW, rootLayout.blurH) }

        ShaderEffectSource { id: rawSceneBackdrop; sourceItem: desktopSceneLayer; hideSource: false; visible: false; smooth: true; live: appState.isLiquidGlass && win.openSheet.length > 0; textureSize: Qt.size(rootLayout.blurW, rootLayout.blurH) }
        ShaderEffect { id: sceneBlurPassH; width: rootLayout.blurW; height: rootLayout.blurH; property var srcTex: rawSceneBackdrop; property real uPad0: 0.0; property vector2d uTexelStep: Qt.vector2d((0.85 + appState.glassBlurLevel * 2.6) / Math.max(64, rootLayout.blurW), 0.0); fragmentShader: "qrc:/shaders/backdrop_blur.frag.qsb" }
        ShaderEffectSource { id: sceneBlurHSrc; sourceItem: sceneBlurPassH; hideSource: true; visible: false; smooth: true; live: appState.isLiquidGlass && win.openSheet.length > 0; textureSize: Qt.size(rootLayout.blurW, rootLayout.blurH) }
        ShaderEffect { id: sceneBlurPassV; width: rootLayout.blurW; height: rootLayout.blurH; property var srcTex: sceneBlurHSrc; property real uPad0: 0.0; property vector2d uTexelStep: Qt.vector2d(0.0, (0.85 + appState.glassBlurLevel * 2.6) / Math.max(36, rootLayout.blurH)); fragmentShader: "qrc:/shaders/backdrop_blur.frag.qsb" }
        ShaderEffectSource { id: sheetGlassBackdrop; sourceItem: sceneBlurPassV; hideSource: true; visible: false; smooth: true; live: appState.isLiquidGlass && win.openSheet.length > 0; textureSize: Qt.size(rootLayout.blurW, rootLayout.blurH) }

        Timer { interval: 90; repeat: true; running: appState.isLiquidGlass && (appState.graphicsMode === "Balanced" || dexState.runningWindows.length > 0); onTriggered: rootLayout.refreshFrostedBackdrop() }
        Connections {
            target: appState
            function onWallpaperChanged() { Qt.callLater(rootLayout.refreshFrostedBackdrop); }
            function onPaletteChanged()   { Qt.callLater(rootLayout.refreshFrostedBackdrop); }
            function onDesignModeChanged(){ Qt.callLater(rootLayout.refreshFrostedBackdrop); }
            function onControlsChanged()  { Qt.callLater(rootLayout.refreshFrostedBackdrop); }
        }
        Component.onCompleted: Qt.callLater(rootLayout.refreshFrostedBackdrop)

        Item {
            id: desktopSceneLayer
            anchors.fill: parent

            CrystalWallpaperCanvas { id: wallpaperCanvas; anchors.fill: parent }

        // Click empty desktop to close open sheet & focus Spacebar shortcut
        MouseArea {
            anchors.fill: parent
            onClicked: {
                win.openSheet = "";
                dexWidgetsLayer.clearSelection();
                dexFocusHost.forceActiveFocus();
            }
        }

        // LEFT DESKTOP ICONS COLUMN: System Icons (Settings, Mirror, Sync) + User Pinned Android Apps!
        Grid {
            anchors.left: parent.left; anchors.leftMargin: 22; anchors.top: parent.top; anchors.topMargin: 22
            rows: Math.max(4, Math.floor((rootLayout.height - 130) / 94))
            flow: Grid.TopToBottom
            columnSpacing: 14; rowSpacing: 12

            Repeater {
                model: [
                    { id: "settings", icon: "settings", fa: "تنظیمات", en: "Settings" },
                    { id: "mirror",   icon: "mirror",   fa: "آینه",    en: "Mirror"   },
                    { id: "synchub",  icon: "sync",     fa: "سینک",    en: "Sync Hub" }
                ]
                delegate: Item {
                    required property var modelData
                    width: 82; height: 84
                    transform: Scale {
                        origin.x: 41; origin.y: 42
                        xScale: diMa.pressed ? 0.90 : (diMa.containsMouse ? 1.06 : 1.0)
                        yScale: diMa.pressed ? 0.88 : (diMa.containsMouse ? 1.06 : 1.0)
                        Behavior on xScale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.buttonSpring; damping: luminaMotion.buttonDamping } }
                        Behavior on yScale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.buttonSpring; damping: luminaMotion.buttonDamping } }
                    }
                    Column {
                        anchors.centerIn: parent; spacing: 6
                        Rectangle {
                            anchors.horizontalCenter: parent.horizontalCenter; width: 52; height: 52; radius: lumina.isLiquidGlass ? 16 : 20
                            color: diMa.containsMouse ? Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.34) : Qt.rgba(0.08, 0.09, 0.14, 0.72)
                            border.width: 1; border.color: diMa.containsMouse ? lumina.primary : Qt.rgba(1, 1, 1, 0.18)
                            LuminaIcon { anchors.centerIn: parent; name: modelData.icon; width: 24; height: 24; color: "#FFFFFF" }
                        }
                        Text { anchors.horizontalCenter: parent.horizontalCenter; text: appState.isRtl ? modelData.fa : modelData.en; color: "#F8FAFC"; font.family: lumina.fontFamily; font.pixelSize: 11; font.weight: Font.Medium }
                    }
                    MouseArea {
                        id: diMa; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor
                        onClicked: {
                            if (modelData.id === "mirror") win.openMirrorRequested();
                            else if (modelData.id === "synchub") win.openSyncHubRequested();
                            else { dexSettingsSheet.selectTab(0); win.toggleDexSheet("settings"); }
                        }
                    }
                }
            }

            // User-Pinned Android Apps on Desktop (Real App Icons!)
            Repeater {
                model: dexState.pinnedApps
                delegate: Item {
                    required property var modelData
                    width: 82; height: 84
                    transform: Scale {
                        origin.x: 41; origin.y: 42
                        xScale: paMa.pressed ? 0.90 : (paMa.containsMouse ? 1.06 : 1.0)
                        yScale: paMa.pressed ? 0.88 : (paMa.containsMouse ? 1.06 : 1.0)
                        Behavior on xScale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.buttonSpring; damping: luminaMotion.buttonDamping } }
                        Behavior on yScale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.buttonSpring; damping: luminaMotion.buttonDamping } }
                    }
                    Column {
                        anchors.centerIn: parent; spacing: 5
                        Rectangle {
                            anchors.horizontalCenter: parent.horizontalCenter; width: 52; height: 52; radius: lumina.isLiquidGlass ? 16 : 20
                            color: paMa.containsMouse ? Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.30) : Qt.rgba(0.08, 0.09, 0.14, 0.65)
                            border.width: 1; border.color: paMa.containsMouse ? lumina.primary : Qt.rgba(1, 1, 1, 0.16)
                            Image { visible: modelData.iconUrl.length > 0; anchors.fill: parent; anchors.margins: 7; source: modelData.iconUrl; fillMode: Image.PreserveAspectFit; smooth: true; mipmap: true }
                            LuminaIcon { visible: modelData.iconUrl.length === 0; anchors.centerIn: parent; name: "apps"; width: 22; height: 22; color: lumina.primary }
                        }
                        Text { width: 78; horizontalAlignment: Text.AlignHCenter; elide: Text.ElideRight; text: modelData.label; color: "#F8FAFC"; font.family: lumina.fontFamily; font.pixelSize: 10; font.weight: Font.Medium }
                    }
                    MouseArea {
                        id: paMa; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor
                        onClicked: dexState.launchAndroidApp(modelData.pkg, modelData.label, modelData.iconUrl)
                    }
                }
            }
        }

        // DRAGGABLE LUMINA & PHONE WIDGETS LAYER (Includes Signature Neon Digital Clock!)
        DexWidgetsLayer {
            id: dexWidgetsLayer
            anchors.fill: parent
            backdropTarget: wallpaperCanvas; sharedBackdrop: sharedGlassBackdrop; theme: lumina; motion: luminaMotion
        }

        // FLOATING MULTI-WINDOW ANDROID APP HOST INSIDE DeX (Up to 3 Simultaneous Isolated Apps!)
        Repeater {
            model: dexState.runningWindows
            delegate: DexAppWindow {
                required property var modelData
                backdropTarget: wallpaperCanvas; sharedBackdrop: sharedGlassBackdrop; theme: lumina; motion: luminaMotion
                appPkg: modelData.pkg
                appLabel: modelData.label
                appIconUrl: modelData.iconUrl
                slotIndex: modelData.slot !== undefined ? modelData.slot : 0
                videoChannelId: modelData.channelId !== undefined ? modelData.channelId : "dex_app_0"
                isMinimized: modelData.minimized === true
            }
        }

        } // end desktopSceneLayer

        // =====================================================================
        // ANCHOR-MORPHED DeX SHEETS (Real Tier-2 Blur over Wallpaper + Widgets + Apps!)
        // =====================================================================
        DexAppDrawerSheet {
            z: 40; anchorMode: "bottom"
            x: 18; y: Math.max(20, rootLayout.height - height - 80)
            backdropTarget: wallpaperCanvas; sharedBackdrop: sheetGlassBackdrop; theme: lumina; motion: luminaMotion
            open: win.openSheet === "apps"
            onCloseRequested: win.openSheet = ""
        }

        DexWidgetGallerySheet {
            z: 40; anchorMode: "bottom"
            x: 72; y: Math.max(20, rootLayout.height - height - 80)
            backdropTarget: wallpaperCanvas; sharedBackdrop: sheetGlassBackdrop; theme: lumina; motion: luminaMotion
            open: win.openSheet === "widgets"
            onCloseRequested: win.openSheet = ""
        }

        WallpaperStudioSheet {
            z: 40; anchorMode: "bottom"
            x: 132; y: Math.max(20, rootLayout.height - height - 80)
            backdropTarget: wallpaperCanvas; sharedBackdrop: sheetGlassBackdrop; theme: lumina; motion: luminaMotion
            open: win.openSheet === "wallpaper"
            onCloseRequested: win.openSheet = ""
        }

        DexSettingsSheet {
            id: dexSettingsSheet
            z: 40; anchorMode: "bottom"
            x: (rootLayout.width - width) * 0.5; y: Math.max(20, rootLayout.height - height - 80)
            backdropTarget: wallpaperCanvas; sharedBackdrop: sheetGlassBackdrop; theme: lumina; motion: luminaMotion
            open: win.openSheet === "settings"
            onCloseRequested: win.openSheet = ""
        }

        DexQuickSettingsSheet {
            z: 40; anchorMode: "bottom"
            x: Math.max(18, rootLayout.width - width - 18); y: Math.max(20, rootLayout.height - height - 80)
            backdropTarget: wallpaperCanvas; sharedBackdrop: sheetGlassBackdrop; theme: lumina; motion: luminaMotion
            open: win.openSheet === "quick"
            onCloseRequested: win.openSheet = ""
            onOpenFullSettingsRequested: { dexSettingsSheet.selectTab(0); win.openSheet = "settings"; }
        }

        DexNotificationsSheet {
            z: 40; anchorMode: "bottom"
            x: Math.max(18, rootLayout.width - width - 18); y: Math.max(20, rootLayout.height - height - 80)
            backdropTarget: wallpaperCanvas; sharedBackdrop: sheetGlassBackdrop; theme: lumina; motion: luminaMotion
            open: win.openSheet === "notifs"
            onCloseRequested: win.openSheet = ""
        }

        DexCalendarSheet {
            z: 40; anchorMode: "bottom"
            x: Math.max(18, rootLayout.width - width - 18); y: Math.max(20, rootLayout.height - height - 80)
            backdropTarget: wallpaperCanvas; sharedBackdrop: sheetGlassBackdrop; theme: lumina; motion: luminaMotion
            open: win.openSheet === "calendar"
            onCloseRequested: win.openSheet = ""
        }

        DexDynamicHubSheet {
            z: 42; anchorMode: "bottom"
            x: (rootLayout.width - width) * 0.5; y: Math.max(20, rootLayout.height - height - 80)
            backdropTarget: wallpaperCanvas; sharedBackdrop: sheetGlassBackdrop; theme: lumina; motion: luminaMotion
            open: win.openSheet === "dynamicHub"
            onCloseRequested: win.openSheet = ""
            onOpenAudioStudioRequested: win.openAudioStudioRequested()
            onOpenFilesRequested: dexFileExplorer.openExplorer()
        }

        // Missing Companion App Frosted Popup
        Item {
            anchors.fill: parent; z: 65
            visible: opacity > 0.015; opacity: win.showCompanionPrompt ? 1.0 : 0.0
            Behavior on opacity { NumberAnimation { duration: luminaMotion.opticalFadeMs; easing.type: Easing.OutCubic } }
            Rectangle { anchors.fill: parent; color: Qt.rgba(0, 0, 0, 0.52) }
            MouseArea { anchors.fill: parent; onClicked: win.showCompanionPrompt = false }
            Item {
                id: compPopupCard; anchors.centerIn: parent; width: 456; height: compPopCol.implicitHeight + 40
                property real popScale: win.showCompanionPrompt ? 1.0 : 0.86
                Behavior on popScale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.jellySpring; damping: luminaMotion.jellyDamping; mass: 0.65 } }
                transform: Scale { origin.x: compPopupCard.width * 0.5; origin.y: compPopupCard.height * 0.5; xScale: compPopupCard.popScale; yScale: compPopupCard.popScale }
                LuminaSurface { anchors.fill: parent; backdropTarget: wallpaperCanvas; sharedBackdrop: sheetGlassBackdrop; theme: lumina; radius: 22; accentColor: lumina.primary }
                ColumnLayout {
                    id: compPopCol; anchors.fill: parent; anchors.margins: 20; spacing: 14
                    RowLayout {
                        Layout.fillWidth: true; spacing: 10
                        Image { Layout.preferredWidth: 42; Layout.preferredHeight: 42; source: "qrc:/icons/logo.png"; fillMode: Image.PreserveAspectFit; smooth: true; mipmap: true }
                        ColumnLayout {
                            Layout.fillWidth: true; spacing: 2
                            Text { text: appState.isRtl ? "نصب اپلیکیشن همراه SyncFrame Link 2.0" : "Install SyncFrame Link 2.0 App"; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 15; font.weight: Font.Bold }
                            Text { text: appState.isRtl ? "برای لیست اپ‌ها، آیکون‌ها، ویجت‌ها و وب‌کم واقعی" : "Unlocks Apps, Real Icons, Widgets & Camera2 Webcam"; color: lumina.primary; font.family: lumina.fontFamily; font.pixelSize: 11 }
                        }
                    }
                    RowLayout {
                        Layout.fillWidth: true; spacing: 8
                        LuminaButton {
                            Layout.fillWidth: true; theme: lumina; motion: luminaMotion; active: true
                            text: netState.installingCompanion ? (appState.isRtl ? "در حال نصب..." : "Installing...") : (appState.isRtl ? "نصب اپ روی گوشی" : "Install App on Phone")
                            onClicked: {
                                if (netState.isConnected) netState.installCompanionApk();
                                else { win.showCompanionPrompt = false; dexSettingsSheet.selectTab(2); win.openSheet = "settings"; }
                            }
                        }
                        LuminaButton { theme: lumina; motion: luminaMotion; text: appState.isRtl ? "بعداً" : "Later"; onClicked: win.showCompanionPrompt = false }
                    }
                }
            }
        }

        // =====================================================================
        // PROFESSIONAL 3-CAPSULE DeX TASKBAR (Fixed LTR Layout — Exact User Spec!)
        // =====================================================================
        Item {
            id: dexTaskbar
            z: 50
            anchors.left: parent.left; anchors.right: parent.right; anchors.bottom: parent.bottom
            anchors.leftMargin: 16; anchors.rightMargin: 16; anchors.bottomMargin: 14
            height: 52

            // 1. LEFT CAPSULE: Apps | Widgets | Wallpapers | Files | Audio
            LuminaSurface {
                anchors.left: parent.left; anchors.verticalCenter: parent.verticalCenter
                width: leftCapRow.implicitWidth + 18; height: 48
                radius: lumina.isLiquidGlass ? 24 : 20
                backdropTarget: wallpaperCanvas; sharedBackdrop: sheetGlassBackdrop; theme: lumina

                Row {
                    id: leftCapRow; anchors.centerIn: parent; spacing: 6
                    LuminaButton {
                        theme: lumina; motion: luminaMotion; compact: true; active: win.openSheet === "apps"
                        iconName: "apps"; text: "Apps"
                        tipText: appState.isRtl ? "برنامه‌های گوشی (جستجو و پین)" : "Android Apps Drawer"
                        onClicked: win.toggleDexSheet("apps")
                    }
                    LuminaButton {
                        theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; active: win.openSheet === "widgets"
                        iconName: "widgets"
                        tipText: appState.isRtl ? "ویجت‌های Lumina و گوشی" : "Widgets Gallery"
                        onClicked: win.toggleDexSheet("widgets")
                    }
                    LuminaButton {
                        theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; active: win.openSheet === "wallpaper"
                        iconName: "wallpaper"
                        tipText: appState.isRtl ? "استودیوی والپیپر کریستالی 4K" : "4K Crystal Wallpapers"
                        onClicked: win.toggleDexSheet("wallpaper")
                    }
                    LuminaButton {
                        theme: lumina; motion: luminaMotion; compact: true; iconOnly: true
                        iconName: "files"
                        tipText: appState.isRtl ? "مدیریت فایل گوشی (Drag & Drop)" : "Phone Files (Drag & Drop)"
                        onClicked: dexFileExplorer.openExplorer()
                    }
                    LuminaButton {
                        theme: lumina; motion: luminaMotion; compact: true; iconOnly: true
                        iconName: "audio"
                        tipText: appState.isRtl ? "استودیوی صوتی Bit-Perfect (فاز ۶)" : "Bit-Perfect Audio Studio"
                        onClicked: win.openAudioStudioRequested()
                    }
                }
            }

            LuminaSurface {
                anchors.centerIn: parent
                width: Math.min(parent.width - 540, centerBarRow.implicitWidth + 28); height: 48
                radius: lumina.isLiquidGlass ? 24 : 20
                backdropTarget: wallpaperCanvas; sharedBackdrop: sheetGlassBackdrop; theme: lumina

                MouseArea {
                    anchors.fill: parent
                    cursorShape: Qt.PointingHandCursor
                    onClicked: win.toggleDexSheet("dynamicHub")
                }

                Row {
                    id: centerBarRow; anchors.centerIn: parent; spacing: 8
                    LuminaButton {
                        theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; active: win.openSheet === "dynamicHub"
                        iconName: "magic"; tipText: appState.isRtl ? "منوی مرکز فرمان (Dynamic Bar)" : "Open Dynamic Bar Hub"
                        onClicked: win.toggleDexSheet("dynamicHub")
                    }

                    // Live Status Dot + Device Battery
                    Row {
                        anchors.verticalCenter: parent.verticalCenter; spacing: 6
                        Rectangle { width: 8; height: 8; radius: 4; anchors.verticalCenter: parent.verticalCenter; color: netState.daemonRunning ? "#10B981" : (netState.isConnected ? "#38BDF8" : "#F59E0B") }
                        Text {
                            text: netState.isConnected ? (netState.daemonBattery >= 0 ? (netState.daemonBattery + "%") : "USB") : "Offline"
                            color: "#E2E8F0"; font.family: "Consolas"; font.pixelSize: 11; font.weight: Font.Bold
                            anchors.verticalCenter: parent.verticalCenter
                        }
                    }

                    Rectangle { width: 1; height: 20; anchors.verticalCenter: parent.verticalCenter; color: Qt.rgba(1, 1, 1, 0.16) }

                    // Dynamic Media Controls
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "prev"; tipText: "Previous"; onClicked: { if (audioState.isPlaying || audioState.isPaused || audioState.totalTrackCount > 0) audioState.playPrev(); else syncState.sendMediaAction("PREV"); } }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; active: audioState.isPlaying || syncState.mediaPlaying; iconName: (audioState.isPlaying || syncState.mediaPlaying) ? "pause" : "play"; tipText: "Play / Pause"; onClicked: { if (audioState.isPlaying || audioState.isPaused || audioState.totalTrackCount > 0) audioState.togglePlayPause(); else syncState.sendMediaAction("PLAY_PAUSE"); } }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "next"; tipText: "Next"; onClicked: { if (audioState.isPlaying || audioState.isPaused || audioState.totalTrackCount > 0) audioState.playNext(); else syncState.sendMediaAction("NEXT"); } }

                    Text {
                        visible: syncState.mediaTitle.length > 0 && dexState.runningWindows.length === 0
                        width: Math.min(150, implicitWidth)
                        elide: Text.ElideRight
                        text: syncState.mediaTitle
                        color: "#CBD5E1"; font.family: lumina.fontFamily; font.pixelSize: 11
                        anchors.verticalCenter: parent.verticalCenter
                    }

                    // Running DeX App Window Pills (Click to focus / minimize / restore!)
                    Repeater {
                        model: dexState.runningWindows
                        delegate: LuminaButton {
                            required property var modelData
                            theme: lumina; motion: luminaMotion; compact: true
                            active: dexState.activeWindowPkg === modelData.pkg && !modelData.minimized
                            text: modelData.label
                            tipText: modelData.label + (modelData.minimized ? " (Minimized)" : " (Active)")
                            onClicked: {
                                if (dexState.activeWindowPkg === modelData.pkg && !modelData.minimized) dexState.toggleMinimizeDexWindow(modelData.pkg);
                                else dexState.focusDexWindow(modelData.pkg);
                            }
                        }
                    }
                }
            }

            LuminaSurface {
                id: openAppsBubble
                visible: dexState.runningWindows.length > 0
                property bool hovered: openAppsMa.containsMouse
                anchors.verticalCenter: parent.verticalCenter
                anchors.left: parent.horizontalCenter
                anchors.leftMargin: 196
                width: hovered ? Math.max(48, bubbleRow.implicitWidth + 20) : 48
                height: 48
                radius: 24
                backdropTarget: wallpaperCanvas; sharedBackdrop: sheetGlassBackdrop; theme: lumina
                Behavior on width { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.jellySpring; damping: luminaMotion.jellyDamping } }
                onWidthChanged: openAppsBubble.syncBackdropRect()

                MouseArea { id: openAppsMa; anchors.fill: parent; hoverEnabled: true }

                Row {
                    id: bubbleRow
                    anchors.centerIn: parent; spacing: 6
                    Repeater {
                        model: dexState.runningWindows
                        delegate: Rectangle {
                            required property var modelData
                            required property int index
                            visible: openAppsBubble.hovered || index === (dexState.runningWindows.length - 1)
                            width: visible ? 34 : 0; height: 34; radius: 17
                            color: dexState.activeWindowPkg === modelData.pkg ? lumina.primaryContainer : Qt.rgba(1, 1, 1, 0.12)
                            border.width: dexState.activeWindowPkg === modelData.pkg ? 1 : 0; border.color: lumina.primary
                            Image { visible: modelData.iconUrl.length > 0; anchors.fill: parent; anchors.margins: 4; source: modelData.iconUrl; fillMode: Image.PreserveAspectFit; smooth: true }
                            LuminaIcon { visible: modelData.iconUrl.length === 0; anchors.centerIn: parent; name: "apps"; width: 16; height: 16; color: "#FFFFFF" }
                            LuminaToolTip { theme: lumina; visible: bAppMa.containsMouse; text: modelData.label + (appState.isRtl ? " (کلیک راست = بستن)" : " (Right-Click = Close)") }
                            MouseArea {
                                id: bAppMa; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor
                                acceptedButtons: Qt.LeftButton | Qt.RightButton
                                onClicked: function(m) {
                                    if (m.button === Qt.RightButton) dexState.closeDexWindow(modelData.pkg);
                                    else dexState.focusDexWindow(modelData.pkg);
                                }
                            }
                        }
                    }
                }

                Rectangle {
                    visible: !openAppsBubble.hovered && dexState.runningWindows.length > 1
                    anchors.top: parent.top; anchors.right: parent.right
                    width: 16; height: 16; radius: 8; color: lumina.primary
                    Text { anchors.centerIn: parent; text: String(dexState.runningWindows.length); color: "#FFFFFF"; font.pixelSize: 9; font.weight: Font.Bold }
                }
            }

            // 3. RIGHT CAPSULE: Screen Off/On (Space) | Quick Settings | Notifications | Clock & Date | Minimize | Exit
            LuminaSurface {
                anchors.right: parent.right; anchors.verticalCenter: parent.verticalCenter
                width: rightCapRow.implicitWidth + 18; height: 48
                radius: lumina.isLiquidGlass ? 24 : 20
                backdropTarget: wallpaperCanvas; sharedBackdrop: sheetGlassBackdrop; theme: lumina

                Row {
                    id: rightCapRow; anchors.centerIn: parent; spacing: 6

                    // Hardware Phone Screen Off/On (also Spacebar!)
                    LuminaButton {
                        theme: lumina; motion: luminaMotion; compact: true; iconOnly: true
                        active: netState.phonePanelOff; iconName: "power"
                        tipText: appState.isRtl ? "خاموش/روشن صفحه گوشی (کلید Space)" : "Phone Screen Off/On (Space)"
                        onClicked: dexState.togglePhoneScreenFromDex()
                    }

                    // Quick Settings Hub
                    LuminaButton {
                        theme: lumina; motion: luminaMotion; compact: true; iconOnly: true
                        active: win.openSheet === "quick"; iconName: "quick"
                        tipText: appState.isRtl ? "تنظیمات سریع (Quick Settings)" : "Quick Settings"
                        onClicked: win.toggleDexSheet("quick")
                    }

                    // Notifications with Live Badge
                    Item {
                        width: 32; height: 32; anchors.verticalCenter: parent.verticalCenter
                        LuminaButton {
                            anchors.fill: parent; theme: lumina; motion: luminaMotion; compact: true; iconOnly: true
                            active: win.openSheet === "notifs"; iconName: "bell"
                            tipText: appState.isRtl ? "اعلان‌های گوشی و کد OTP" : "Phone Notifications & OTP"
                            onClicked: win.toggleDexSheet("notifs")
                        }
                        Rectangle {
                            visible: syncState.notifications.length > 0
                            anchors.top: parent.top; anchors.right: parent.right
                            width: 14; height: 14; radius: 7; color: lumina.primary
                            Text { anchors.centerIn: parent; text: syncState.notifications.length > 9 ? "9+" : String(syncState.notifications.length); color: "#FFFFFF"; font.pixelSize: 8; font.weight: Font.Bold }
                        }
                    }

                    // Live Clock & Dual Date Pill (Click -> Dual Jalali/Gregorian Calendar!)
                    Rectangle {
                        width: clkCol.implicitWidth + 16; height: 34; radius: 17; anchors.verticalCenter: parent.verticalCenter
                        color: win.openSheet === "calendar" ? lumina.primaryContainer : (clkMa.containsMouse ? Qt.rgba(1, 1, 1, 0.12) : "transparent")
                        Column {
                            id: clkCol; anchors.centerIn: parent; spacing: 0
                            Text { anchors.horizontalCenter: parent.horizontalCenter; text: dexState.clockTimeText; color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 12; font.weight: Font.Bold }
                            Text { anchors.horizontalCenter: parent.horizontalCenter; text: appState.isJalaliCalendar ? dexState.jalaliShortDate : dexState.gregorianDate; color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 9 }
                        }
                        LuminaToolTip { theme: lumina; visible: clkMa.containsMouse; text: dexState.jalaliFullDate + "  •  " + dexState.gregorianDate }
                        MouseArea { id: clkMa; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: win.toggleDexSheet("calendar") }
                    }

                    Rectangle { width: 1; height: 20; anchors.verticalCenter: parent.verticalCenter; color: Qt.rgba(1, 1, 1, 0.16) }

                    // Minimize DeX
                    LuminaButton {
                        theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "minimize"
                        tipText: appState.isRtl ? "کوچک کردن DeX" : "Minimize DeX"
                        onClicked: win.showMinimized()
                    }
                    // Icon-Only Exit DeX
                    LuminaButton {
                        theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; danger: true; iconName: "exit"
                        tipText: appState.isRtl ? "خروج از DeX" : "Exit DeX"
                        onClicked: win.close()
                    }
                }
            }
        }

        LuminaToastBanner { theme: lumina; bottomOffset: 78 }
    }
}
