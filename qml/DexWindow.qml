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

    property string openSheet: ""
    property bool showCompanionPrompt: false
    signal closedRequested()
    signal toggleSettingsRequested(int tabIdx, int screenX, int screenY)
    signal openMirrorRequested()
    signal openSyncHubRequested()

    Component.onCompleted: {
        appState.registerGlassWindow(win, false, false);
        appState.ensureDexWallpapersLoaded();
        if (!netState.companionInstalled && !netState.companionOnline) {
            Qt.callLater(function() { win.showCompanionPrompt = true; });
        }
    }
    Connections {
        target: netState
        function onStateChanged() {
            if (netState.companionInstalled || netState.companionOnline) win.showCompanionPrompt = false;
        }
    }
    onClosing: {
        appState.releaseDexWallpapers();
        closedRequested();
    }

    LuminaTheme { id: lumina }
    LuminaMotion { id: luminaMotion }

    Item {
        id: rootLayout
        anchors.fill: parent
        LayoutMirroring.enabled: appState.isRtl
        LayoutMirroring.childrenInherit: true

        CrystalWallpaperCanvas { id: wallpaperCanvas; anchors.fill: parent }

        readonly property int blurW: Math.max(64, Math.round(rootLayout.width * 0.25))
        readonly property int blurH: Math.max(36, Math.round(rootLayout.height * 0.25))
        function refreshFrostedBackdrop() {
            if (!appState.isLiquidGlass) return;
            rawGlassBackdrop.scheduleUpdate();
            Qt.callLater(function() { blurHSrc.scheduleUpdate(); Qt.callLater(function() { sharedGlassBackdrop.scheduleUpdate(); }); });
        }
        ShaderEffectSource { id: rawGlassBackdrop; sourceItem: wallpaperCanvas; hideSource: false; visible: false; smooth: true; live: appState.isLiquidGlass && appState.graphicsMode === "High"; textureSize: Qt.size(rootLayout.blurW, rootLayout.blurH) }
        ShaderEffect { id: blurPassH; width: rootLayout.blurW; height: rootLayout.blurH; property var srcTex: rawGlassBackdrop; property real uPad0: 0.0; property vector2d uTexelStep: Qt.vector2d((0.65 + appState.glassBlurLevel * 2.4) / Math.max(64, rootLayout.blurW), 0.0); fragmentShader: "qrc:/shaders/backdrop_blur.frag.qsb" }
        ShaderEffectSource { id: blurHSrc; sourceItem: blurPassH; hideSource: true; visible: false; smooth: true; live: appState.isLiquidGlass && appState.graphicsMode === "High"; textureSize: Qt.size(rootLayout.blurW, rootLayout.blurH) }
        ShaderEffect { id: blurPassV; width: rootLayout.blurW; height: rootLayout.blurH; property var srcTex: blurHSrc; property real uPad0: 0.0; property vector2d uTexelStep: Qt.vector2d(0.0, (0.65 + appState.glassBlurLevel * 2.4) / Math.max(36, rootLayout.blurH)); fragmentShader: "qrc:/shaders/backdrop_blur.frag.qsb" }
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

        MouseArea { anchors.fill: parent; enabled: win.openSheet.length > 0; onClicked: win.openSheet = "" }

        Column {
            anchors.left: parent.left; anchors.leftMargin: 24; anchors.top: parent.top; anchors.topMargin: 24; spacing: 14
            Repeater {
                model: [
                    { id: "settings",  icon: "settings",  fa: "تنظیمات",    en: "Settings"   },
                    { id: "mirror",    icon: "mirror",    fa: "حالت آینه",  en: "Mirror"     },
                    { id: "synchub",   icon: "sync",      fa: "حالت سینک",  en: "Sync Hub"   },
                    { id: "wallpaper", icon: "wallpaper", fa: "والپیپر 4K", en: "Wallpapers" }
                ]
                delegate: Item {
                    id: dIcon; required property var modelData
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
                    LuminaToolTip { theme: lumina; visible: diMa.containsMouse; text: appState.isRtl ? modelData.fa : modelData.en }
                    MouseArea {
                        id: diMa; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor
                        onClicked: {
                            if (modelData.id === "mirror") win.openMirrorRequested();
                            else if (modelData.id === "synchub") win.openSyncHubRequested();
                            else if (modelData.id === "settings") {
                                if (win.openSheet === "settings" && dexSettingsSheet.currentTab === 0) win.openSheet = "";
                                else { dexSettingsSheet.selectTab(0); win.openSheet = "settings"; }
                            } else win.openSheet = (win.openSheet === "wallpaper") ? "" : "wallpaper";
                        }
                    }
                }
            }
        }

        WallpaperStudioSheet {
            anchorMode: "bottom"
            x: (rootLayout.width - width) * 0.5
            y: Math.max(24, rootLayout.height - height - 86)
            backdropTarget: wallpaperCanvas; sharedBackdrop: sharedGlassBackdrop; theme: lumina; motion: luminaMotion
            open: win.openSheet === "wallpaper"
            onCloseRequested: win.openSheet = ""
        }

        DexSettingsSheet {
            id: dexSettingsSheet
            anchorMode: "bottom"
            x: (rootLayout.width - width) * 0.5
            y: Math.max(24, rootLayout.height - height - 86)
            backdropTarget: wallpaperCanvas; sharedBackdrop: sharedGlassBackdrop; theme: lumina; motion: luminaMotion
            open: win.openSheet === "settings"
            onCloseRequested: win.openSheet = ""
        }

        Item {
            anchors.fill: parent; z: 60
            visible: opacity > 0.015; opacity: win.showCompanionPrompt ? 1.0 : 0.0
            Behavior on opacity { NumberAnimation { duration: luminaMotion.opticalFadeMs; easing.type: Easing.OutCubic } }
            Rectangle { anchors.fill: parent; color: Qt.rgba(0, 0, 0, 0.52) }
            MouseArea { anchors.fill: parent; onClicked: win.showCompanionPrompt = false }
            Item {
                id: compPopupCard; anchors.centerIn: parent; width: 456; height: compPopCol.implicitHeight + 40
                property real popScale: win.showCompanionPrompt ? 1.0 : 0.86
                Behavior on popScale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.jellySpring; damping: luminaMotion.jellyDamping; mass: 0.65 } }
                transform: Scale { origin.x: compPopupCard.width * 0.5; origin.y: compPopupCard.height * 0.5; xScale: compPopupCard.popScale; yScale: compPopupCard.popScale }
                LuminaSurface { anchors.fill: parent; backdropTarget: wallpaperCanvas; sharedBackdrop: sharedGlassBackdrop; theme: lumina; radius: 22; accentColor: lumina.primary }
                ColumnLayout {
                    id: compPopCol; anchors.fill: parent; anchors.margins: 20; spacing: 14
                    RowLayout {
                        Layout.fillWidth: true; spacing: 10
                        Image { Layout.preferredWidth: 42; Layout.preferredHeight: 42; source: "qrc:/icons/logo.png"; fillMode: Image.PreserveAspectFit; smooth: true; mipmap: true }
                        ColumnLayout {
                            Layout.fillWidth: true; spacing: 2
                            Text { text: appState.isRtl ? "نصب اپلیکیشن همراه SyncFrame Link 2.0" : "Install SyncFrame Link 2.0 App"; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 15; font.weight: Font.Bold }
                            Text { text: appState.isRtl ? "برای دسترسی کامل به همه امکانات DeX و SyncFrame" : "Unlock all DeX, Webcam, File & Notification features"; color: lumina.primary; font.family: lumina.fontFamily; font.pixelSize: 11 }
                        }
                    }
                    Text {
                        Layout.fillWidth: true; wrapMode: Text.Wrap
                        text: appState.isRtl
                            ? "اپلیکیشن SyncFrame Link 2.0 روی گوشی شناسایی نشد. با نصب این اپ، وب‌کم واقعی Camera2، فایل‌اکسپلورر فوری با Drag & Drop، اعلان‌های زنده، کد OTP، کنترل مدیا و ویجت‌های گوشی بدون هیچ تاخیری در اختیار تو قرار می‌گیرد."
                            : "SyncFrame Link 2.0 was not detected on your phone. Installing it unlocks raw Camera2 webcam, instant drag-and-drop files, live notifications & OTP, media controls, and phone widgets."
                        color: "#E2E8F0"; font.family: lumina.fontFamily; font.pixelSize: 12
                    }
                    RowLayout {
                        Layout.fillWidth: true; spacing: 8
                        LuminaButton {
                            Layout.fillWidth: true; theme: lumina; motion: luminaMotion; active: true
                            text: netState.installingCompanion ? (appState.isRtl ? "در حال نصب روی گوشی..." : "Installing...") : (netState.isConnected ? (appState.isRtl ? "نصب خودکار اپ روی گوشی" : "Install App on Phone") : (appState.isRtl ? "اتصال گوشی و نصب اپ" : "Connect Phone & Install"))
                            onClicked: {
                                if (netState.isConnected) netState.installCompanionApk();
                                else { win.showCompanionPrompt = false; win.toggleSettingsRequested(2, win.x + rootLayout.width * 0.5, win.y + 80); }
                            }
                        }
                        LuminaButton { theme: lumina; motion: luminaMotion; text: appState.isRtl ? "بعداً" : "Later"; onClicked: win.showCompanionPrompt = false }
                    }
                }
            }
        }

        DynamicBar {
            id: dynamicBar
            anchors.horizontalCenter: parent.horizontalCenter; anchors.bottom: parent.bottom; anchors.bottomMargin: 18
            backdropTarget: wallpaperCanvas; sharedBackdrop: sharedGlassBackdrop; theme: lumina; motion: luminaMotion
            activeSheet: win.openSheet
            onToggleSheet: function(name) {
                if (name === "connect") {
                    if (win.openSheet === "settings" && dexSettingsSheet.currentTab === 2) win.openSheet = "";
                    else { dexSettingsSheet.selectTab(2); win.openSheet = "settings"; }
                } else if (name === "settings") {
                    if (win.openSheet === "settings" && dexSettingsSheet.currentTab === 0) win.openSheet = "";
                    else { dexSettingsSheet.selectTab(0); win.openSheet = "settings"; }
                } else {
                    win.openSheet = (win.openSheet === name) ? "" : name;
                }
            }
            onReturnHomeRequested: win.close()
        }

        Item {
            LayoutMirroring.enabled: false
            LayoutMirroring.childrenInherit: true
            anchors.right: parent.right
            anchors.bottom: parent.bottom
            anchors.margins: 18
            width: exitPill.width
            height: exitPill.height

            LuminaSurface {
                id: exitPill
                width: exitRow.implicitWidth + 16
                height: 44
                radius: 22
                backdropTarget: wallpaperCanvas
                sharedBackdrop: sharedGlassBackdrop
                theme: lumina

                Row {
                    id: exitRow
                    anchors.centerIn: parent
                    spacing: 6
                    LuminaButton {
                        theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "minimize"
                        tipText: appState.isRtl ? "کوچک کردن DeX" : "Minimize DeX"
                        onClicked: win.showMinimized()
                    }
                    LuminaButton {
                        theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; danger: true; iconName: "exit"
                        tipText: appState.isRtl ? "خروج از DeX" : "Exit DeX"
                        onClicked: win.close()
                    }
                }
            }
        }

        LuminaToastBanner { theme: lumina; bottomOffset: 84 }
    }
}
