import QtQuick
import QtQuick.Layouts
import QtQuick.Window

Window {
    id: win
    width: 1360; height: 780
    visibility: Window.Maximized
    visible: true
    color: "#000000"
    title: "SyncFrame 2.0 — DeX Workspace"
    flags: Qt.Window | Qt.FramelessWindowHint

    property string openSheet: ""
    property bool showCompanionPrompt: false
    signal closedRequested()
    signal openSettingsRequested(int tabIdx, int screenX, int screenY)
    signal openMirrorRequested()
    signal openSyncHubRequested()

    Component.onCompleted: {
        appState.registerGlassWindow(win, false);
        appState.ensureDexWallpapersLoaded();
        if (!netState.companionInstalled && !netState.companionOnline) {
            Qt.callLater(function() { win.showCompanionPrompt = true; });
        }
    }
    Connections {
        target: netState
        function onStateChanged() {
            if (netState.companionInstalled || netState.companionOnline) {
                win.showCompanionPrompt = false;
            }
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

        // Top Window Controls
        LuminaSurface {
            anchors.top: parent.top; anchors.right: parent.right; anchors.margins: 16
            width: ctrlRow.implicitWidth + 16; height: 32; radius: 16
            backdropTarget: wallpaperCanvas; sharedBackdrop: sharedGlassBackdrop; theme: lumina
            Row {
                id: ctrlRow; anchors.centerIn: parent; spacing: 4
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; text: "—"; onClicked: win.showMinimized() }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; text: "✕"; onClicked: win.close() }
            }
        }

        // Desktop App Icons Column (Includes Settings App Icon on DeX Desktop!)
        Column {
            anchors.left: parent.left; anchors.leftMargin: 22; anchors.top: parent.top; anchors.topMargin: 22; spacing: 14
            Repeater {
                model: [
                    { id: "settings",  icon: "⚙", fa: "تنظیمات",    en: "Settings"   },
                    { id: "mirror",    icon: "▣", fa: "حالت آینه",  en: "Mirror"     },
                    { id: "synchub",   icon: "⇄", fa: "حالت سینک",  en: "Sync Hub"   },
                    { id: "wallpaper", icon: "✦", fa: "والپیپر 4K", en: "Wallpapers" },
                    { id: "exit",      icon: "⌂", fa: "خروج به منو", en: "Launcher"  }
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
                            anchors.horizontalCenter: parent.horizontalCenter; width: 52; height: 52; radius: 16
                            color: diMa.containsMouse ? Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.34) : Qt.rgba(0.08, 0.09, 0.14, 0.72)
                            border.width: 1; border.color: diMa.containsMouse ? lumina.primary : Qt.rgba(1, 1, 1, 0.18)
                            Text { anchors.centerIn: parent; text: modelData.icon; color: "#FFFFFF"; font.pixelSize: 22 }
                        }
                        Text { anchors.horizontalCenter: parent.horizontalCenter; text: appState.isRtl ? modelData.fa : modelData.en; color: "#F8FAFC"; font.family: lumina.fontFamily; font.pixelSize: 11; font.weight: Font.Medium }
                    }
                    MouseArea {
                        id: diMa; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor
                        onClicked: {
                            if (modelData.id === "exit") win.close();
                            else if (modelData.id === "mirror") win.openMirrorRequested();
                            else if (modelData.id === "synchub") win.openSyncHubRequested();
                            else if (modelData.id === "settings") {
                                var pt = dIcon.mapToItem(rootLayout, dIcon.width * 0.5, dIcon.height);
                                win.openSettingsRequested(0, win.x + pt.x, win.y + pt.y);
                            } else win.openSheet = (win.openSheet === "wallpaper") ? "" : "wallpaper";
                        }
                    }
                }
            }
        }

        // Wallpaper Studio Morphing directly out of Dynamic Bar
        WallpaperStudioSheet {
            anchorMode: "bottom"
            x: (rootLayout.width - width) * 0.5
            y: Math.max(24, rootLayout.height - height - 86)
            backdropTarget: wallpaperCanvas; sharedBackdrop: sharedGlassBackdrop; theme: lumina; motion: luminaMotion
            open: win.openSheet === "wallpaper"
            onCloseRequested: win.openSheet = ""
        }

        // Missing Companion App Frosted Glass Popup (with 1-Click Install!)
        Item {
            id: compPopupBackdrop
            anchors.fill: parent
            z: 60
            visible: opacity > 0.015
            opacity: win.showCompanionPrompt ? 1.0 : 0.0
            Behavior on opacity { NumberAnimation { duration: luminaMotion.opticalFadeMs; easing.type: Easing.OutCubic } }

            Rectangle { anchors.fill: parent; color: Qt.rgba(0, 0, 0, 0.52) }
            MouseArea { anchors.fill: parent; onClicked: win.showCompanionPrompt = false }

            Item {
                id: compPopupCard
                anchors.centerIn: parent
                width: 456
                height: compPopCol.implicitHeight + 40

                property real popScale: win.showCompanionPrompt ? 1.0 : 0.86
                Behavior on popScale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.jellySpring; damping: luminaMotion.jellyDamping; mass: 0.65 } }
                transform: Scale { origin.x: compPopupCard.width * 0.5; origin.y: compPopupCard.height * 0.5; xScale: compPopupCard.popScale; yScale: compPopupCard.popScale }

                LuminaSurface {
                    anchors.fill: parent
                    backdropTarget: wallpaperCanvas; sharedBackdrop: sharedGlassBackdrop; theme: lumina
                    radius: 22; accentColor: lumina.primary
                }

                ColumnLayout {
                    id: compPopCol
                    anchors.fill: parent; anchors.margins: 20; spacing: 14

                    RowLayout {
                        Layout.fillWidth: true; spacing: 10
                        Rectangle {
                            Layout.preferredWidth: 42; Layout.preferredHeight: 42; radius: 13
                            gradient: Gradient { orientation: Gradient.Horizontal; GradientStop { position: 0.0; color: lumina.primary } GradientStop { position: 1.0; color: lumina.secondary } }
                            Text { anchors.centerIn: parent; text: "◈"; color: "#FFFFFF"; font.pixelSize: 20; font.weight: Font.Bold }
                        }
                        ColumnLayout {
                            Layout.fillWidth: true; spacing: 2
                            Text {
                                text: appState.isRtl ? "نصب اپلیکیشن همراه SyncFrame Link 2.0" : "Install SyncFrame Link 2.0 App"
                                color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 15; font.weight: Font.Bold
                            }
                            Text {
                                text: appState.isRtl ? "برای دسترسی کامل به همه امکانات DeX و SyncFrame" : "Unlock all DeX, Webcam, File & Notification features"
                                color: lumina.primary; font.family: lumina.fontFamily; font.pixelSize: 11
                            }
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
                            text: netState.installingCompanion
                                ? (appState.isRtl ? "در حال نصب روی گوشی..." : "Installing on phone...")
                                : (netState.isConnected
                                    ? (appState.isRtl ? "نصب خودکار اپ روی گوشی" : "Install App on Phone")
                                    : (appState.isRtl ? "اتصال گوشی و نصب اپ" : "Connect Phone & Install"))
                            onClicked: {
                                if (netState.isConnected) {
                                    netState.installCompanionApk();
                                } else {
                                    win.showCompanionPrompt = false;
                                    win.openSettingsRequested(2, win.x + rootLayout.width * 0.5, win.y + 80);
                                }
                            }
                        }
                        LuminaButton {
                            theme: lumina; motion: luminaMotion
                            text: appState.isRtl ? "بعداً" : "Later"
                            onClicked: win.showCompanionPrompt = false
                        }
                    }
                }
            }
        }

        // Floating Bottom Dynamic Bar
        DynamicBar {
            id: dynamicBar
            anchors.horizontalCenter: parent.horizontalCenter; anchors.bottom: parent.bottom; anchors.bottomMargin: 18
            backdropTarget: wallpaperCanvas; sharedBackdrop: sharedGlassBackdrop; theme: lumina; motion: luminaMotion
            activeSheet: win.openSheet
            onToggleSheet: function(name) {
                if (name === "connect") win.openSettingsRequested(2, win.x + rootLayout.width * 0.5, win.y + 80);
                else if (name === "settings") win.openSettingsRequested(0, win.x + rootLayout.width * 0.5, win.y + 80);
                else win.openSheet = (win.openSheet === name) ? "" : name;
            }
            onReturnHomeRequested: win.close()
        }
    }
}
