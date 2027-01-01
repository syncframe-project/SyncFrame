import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import QtQuick.Window

Window {
    id: win
    width: 540; height: 590
    minimumWidth: 480; minimumHeight: 520
    visible: false
    color: "transparent"
    title: "SyncFrame 1.0 — Settings"
    flags: Qt.Window | Qt.FramelessWindowHint

    property int currentTab: 0
    property bool animatedOpen: false

    Timer {
        id: hideAfterAnimTimer
        interval: luminaMotion.reduced ? 5 : 190
        repeat: false
        onTriggered: { if (!win.animatedOpen) win.hide(); }
    }

    function closeAnimated() {
        animatedOpen = false;
        hideAfterAnimTimer.restart();
    }

    function toggleAtTab(tabIdx, anchorScreenX, anchorScreenY) {
        var idx = Math.max(0, Math.min(4, tabIdx));
        if (win.visible && win.animatedOpen && win.currentTab === idx) {
            closeAnimated();
            return;
        }
        openAtTab(idx, anchorScreenX, anchorScreenY);
    }

    function openAtTab(tabIdx, anchorScreenX, anchorScreenY) {
        hideAfterAnimTimer.stop();
        var idx = Math.max(0, Math.min(4, tabIdx));
        currentTab = idx;
        settingsPager.setCurrentIndex(idx);
        if (anchorScreenX !== undefined && anchorScreenY !== undefined && anchorScreenX > 0) {
            var sx = Math.max(24, Math.min(Screen.desktopAvailableWidth - width - 24, anchorScreenX - width * 0.5));
            var sy = Math.max(24, Math.min(Screen.desktopAvailableHeight - height - 24, anchorScreenY + 14));
            win.x = sx;
            win.y = sy;
        }
        animatedOpen = false;
        win.show();
        win.raise();
        win.requestActivate();
        appState.registerGlassWindow(win, true, false);
        Qt.callLater(function() { win.animatedOpen = true; });
        if (idx === 3) netState.startDiscovery();
    }

    onVisibleChanged: {
        if (visible) {
            appState.registerGlassWindow(win, true, false);
            if (currentTab === 3) netState.startDiscovery();
        }
    }

    LuminaTheme { id: lumina }
    LuminaMotion { id: luminaMotion }

    Connections {
        target: netState
        function onStateChanged() {
            if (netState.detectedWifiIp.length > 0 && setIpField.text.trim().length === 0) {
                setIpField.text = netState.detectedWifiIp;
                setPortField.text = "5555";
            }
        }
    }

    AcrylicShell {
        id: shell
        anchors.fill: parent
        theme: lumina
        opacity: win.animatedOpen ? 1.0 : 0.0
        property real animScale: win.animatedOpen ? 1.0 : 0.90
        Behavior on opacity { NumberAnimation { duration: luminaMotion.opticalFadeMs; easing.type: Easing.OutCubic } }
        Behavior on animScale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.jellySpring; damping: luminaMotion.jellyDamping; mass: 0.65 } }
        transform: Scale { origin.x: shell.width * 0.5; origin.y: 0; xScale: shell.animScale; yScale: shell.animScale }
        LayoutMirroring.enabled: appState.isRtl
        LayoutMirroring.childrenInherit: true

        ColumnLayout {
            anchors.fill: parent
            anchors.margins: 16
            spacing: 12

            // Draggable Header
            Item {
                Layout.fillWidth: true; Layout.preferredHeight: 34
                MouseArea { anchors.fill: parent; onPressed: win.startSystemMove() }
                RowLayout {
                    anchors.fill: parent; spacing: 8
                    Image { Layout.preferredWidth: 24; Layout.preferredHeight: 24; source: "qrc:/icons/logo.png"; fillMode: Image.PreserveAspectFit; smooth: true }
                    Text {
                        text: appState.isRtl ? "تنظیمات یکپارچه SyncFrame 1.0" : "SyncFrame 1.0 Settings"
                        color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 14; font.weight: Font.Bold
                        Layout.fillWidth: true
                    }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "close"; danger: true; onClicked: win.closeAnimated() }
                }
            }

            // 4-Tab Elastic Sliding Pill Bar
            SlidingPillToggle {
                Layout.fillWidth: true
                theme: lumina; motion: luminaMotion
                options: appState.isRtl
                    ? ["ظاهر", "گرافیک", "مجیک موس و ورودی", "اتصال", "دیباگ"]
                    : ["Theme", "Graphics", "Magic & Input", "Connect", "Debug"]
                selectedIndex: win.currentTab
                onSelected: function(idx) {
                    win.currentTab = idx;
                    settingsPager.setCurrentIndex(idx);
                    if (idx === 2) netState.startDiscovery();
                }
            }

            // Smooth SwipeView (locked during slider drags!)
            SwipeView {
                id: settingsPager
                Layout.fillWidth: true; Layout.fillHeight: true; clip: true
                interactive: !lightSliderInSettings.dragging && !blurSliderInSettings.dragging && !magicSensSlider.dragging && !dexDpiSlider.dragging
                onCurrentIndexChanged: {
                    if (win.currentTab !== currentIndex) {
                        win.currentTab = currentIndex;
                        if (currentIndex === 3) netState.startDiscovery();
                    }
                }

                // TAB 0: APPEARANCE & LANGUAGE
                Flickable {
                    contentHeight: t0Col.implicitHeight; clip: true
                    ColumnLayout {
                        id: t0Col; width: parent.width; spacing: 14
                        ColumnLayout {
                            Layout.fillWidth: true; spacing: 6
                            Text { text: appState.isRtl ? "زبان طراحی (Lumina Frame 1.0)" : "Design Language"; color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 12 }
                            SlidingPillToggle {
                                Layout.fillWidth: true; theme: lumina; motion: luminaMotion
                                options: [ appState.isRtl ? "فراستی گلس (Frosty Glass)" : "Frosty Glass", "Material 3 Expressive" ]
                                selectedIndex: appState.isLiquidGlass ? 0 : 1
                                onSelected: function(idx) { appState.designMode = (idx === 0) ? "FrostyGlass" : "Material3"; }
                            }
                        }
                        ColumnLayout {
                            visible: appState.isLiquidGlass
                            Layout.fillWidth: true; spacing: 6
                            RowLayout {
                                Layout.fillWidth: true
                                Text { text: appState.isRtl ? "میزان بلر فراستی گلس (کل برنامه و اپ)" : "Global Frosty Glass Blur Level"; color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 12; Layout.fillWidth: true }
                                Text { LayoutMirroring.enabled: false; text: Math.round(appState.glassBlurLevel * 100) + "%"; color: lumina.primary; font.family: "Consolas"; font.pixelSize: 12; font.weight: Font.Bold }
                            }
                            LuminaSlider {
                                id: blurSliderInSettings
                                Layout.fillWidth: true; theme: lumina; motion: luminaMotion
                                from: 0.0; to: 1.0; value: appState.glassBlurLevel
                                onMoved: function(v) { appState.glassBlurLevel = v; }
                            }
                        }
                        ColumnLayout {
                            Layout.fillWidth: true; spacing: 6
                            Text { text: appState.isRtl ? "زبان و جهت رابط کاربری" : "Language & Direction"; color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 12 }
                            SlidingPillToggle {
                                Layout.fillWidth: true; theme: lumina; motion: luminaMotion
                                options: ["فارسی (راست‌به‌چپ)", "English (LTR)"]
                                selectedIndex: appState.isRtl ? 0 : 1
                                onSelected: function(idx) { appState.language = (idx === 0) ? "FA" : "EN"; }
                            }
                        }
                        ColumnLayout {
                            Layout.fillWidth: true; spacing: 8
                            RowLayout {
                                Layout.fillWidth: true
                                Text { text: appState.isRtl ? "پالت رنگی دوتایی Monet" : "Global Monet Palette"; color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 12; Layout.fillWidth: true }
                                Text { LayoutMirroring.enabled: false; text: appState.primaryHex + " / " + appState.secondaryHex; color: lumina.primary; font.family: "Consolas"; font.pixelSize: 11 }
                            }
                            RowLayout {
                                Layout.fillWidth: true; spacing: 8
                                Repeater {
                                    model: [ { p: "#F72585", s: "#7209B7" }, { p: "#00D4FF", s: "#C026D3" }, { p: "#F59E0B", s: "#E11D48" }, { p: "#10B981", s: "#2563EB" }, { p: "#8B5CF6", s: "#FB7185" }, { p: "#EF4444", s: "#4F46E5" } ]
                                    delegate: Rectangle {
                                        required property var modelData
                                        Layout.fillWidth: true; Layout.preferredHeight: 32; radius: 16
                                        border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.30)
                                        gradient: Gradient { orientation: Gradient.Horizontal; GradientStop { position: 0.0; color: modelData.p } GradientStop { position: 1.0; color: modelData.s } }
                                        MouseArea { anchors.fill: parent; cursorShape: Qt.PointingHandCursor; onClicked: appState.applyMonetSeed(modelData.p, modelData.s) }
                                    }
                                }
                            }
                        }
                    }
                }

                // TAB 1: GRAPHICS & MOTION
                Flickable {
                    contentHeight: t1Col.implicitHeight; clip: true
                    ColumnLayout {
                        id: t1Col; width: parent.width; spacing: 14
                        ColumnLayout {
                            Layout.fillWidth: true; spacing: 6
                            Text { text: appState.isRtl ? "حالت گرافیکی و مصرف انرژی" : "Graphics & Power Profile"; color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 12 }
                            SlidingPillToggle {
                                Layout.fillWidth: true; theme: lumina; motion: luminaMotion
                                options: appState.isRtl ? ["بالا (حداکثر Hz)", "متعادل (متغیر)", "کم‌مصرف (Low)"] : ["High (Max Hz)", "Balanced (Adaptive)", "Low (Power Save)"]
                                selectedIndex: appState.graphicsModeIndex
                                onSelected: function(idx) { appState.setGraphicsModeByIndex(idx); }
                            }
                            Text {
                                text: appState.graphicsMode === "High"
                                    ? (appState.isRtl ? "حداکثر رفرش‌ریت مانیتور (144Hz) + تمام انیمیشن‌های ژله‌ای" : "Max monitor refresh rate + all 120Hz+ jelly animations")
                                    : (appState.graphicsMode === "Balanced"
                                        ? (appState.isRtl ? "فریم متغیر هوشمند با حفظ تمام انیمیشن‌ها و مصرف انرژی کمتر" : "Adaptive variable FPS keeping ALL Lumina Motion 2.0 animations")
                                        : (appState.isRtl ? "کاهش حرکت برای کمترین مصرف باتری و GPU" : "Reduce Motion for minimum power"))
                                color: lumina.primary; font.family: lumina.fontFamily; font.pixelSize: 11; wrapMode: Text.Wrap; Layout.fillWidth: true
                            }
                        }
                        RowLayout {
                            Layout.fillWidth: true; spacing: 8
                            LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; active: appState.lightMotion; text: appState.isRtl ? "چرخش ۳۶۰° نور DeX" : "DeX 360° Light Orbit"; onClicked: appState.lightMotion = !appState.lightMotion }
                            LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; active: appState.floorReflection; text: appState.isRtl ? "انعکاس آینه‌ای کف" : "Mirrored Floor"; onClicked: appState.floorReflection = !appState.floorReflection }
                        }
                        GridLayout {
                            Layout.fillWidth: true; columns: 2; columnSpacing: 8; rowSpacing: 8
                            LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; active: appState.preferH265; text: appState.preferH265 ? (appState.isRtl ? "کدک ویدیو: H.265" : "Codec: H.265 HEVC") : "Codec: H.264 AVC"; onClicked: appState.preferH265 = !appState.preferH265 }
                            LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; active: appState.isJalaliCalendar; text: appState.isJalaliCalendar ? (appState.isRtl ? "تقویم DeX: شمسی" : "DeX Cal: Jalali") : (appState.isRtl ? "تقویم DeX: میلادی" : "DeX Cal: Gregorian"); onClicked: appState.dexCalendarMode = appState.isJalaliCalendar ? "Gregorian" : "Jalali" }
                        }
                        ColumnLayout {
                            Layout.fillWidth: true; spacing: 6
                            RowLayout {
                                Layout.fillWidth: true
                                Text { text: appState.isRtl ? "شدت نور کریستال DeX" : "DeX Crystal Light Intensity"; color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 12; Layout.fillWidth: true }
                                Text { LayoutMirroring.enabled: false; text: Math.round(appState.lightIntensity * 100) + "%"; color: lumina.primary; font.family: "Consolas"; font.pixelSize: 12; font.weight: Font.Bold }
                            }
                            LuminaSlider { id: lightSliderInSettings; Layout.fillWidth: true; theme: lumina; motion: luminaMotion; from: 0.0; to: 1.5; value: appState.lightIntensity; onMoved: function(v) { appState.lightIntensity = v; } }
                        }
                        ColumnLayout {
                            Layout.fillWidth: true; spacing: 6
                            RowLayout {
                                Layout.fillWidth: true
                                Text { text: appState.isRtl ? "مقیاس DPI پیش‌فرض اپ‌های DeX" : "Default DeX App DPI"; color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 12; Layout.fillWidth: true }
                                Text { LayoutMirroring.enabled: false; text: appState.dexAppDpi + " dpi"; color: lumina.primary; font.family: "Consolas"; font.pixelSize: 12; font.weight: Font.Bold }
                            }
                            LuminaSlider { id: dexDpiSlider; Layout.fillWidth: true; theme: lumina; motion: luminaMotion; from: 130; to: 180; value: appState.dexAppDpi; onMoved: function(v) { appState.dexAppDpi = Math.round(v); } }
                        }
                    }
                }

                // TAB 2: MAGIC MOUSE, INPUT & CONTINUITY (Clean 2-Column Organized Grid!)
                Flickable {
                    contentHeight: tMagicCol.implicitHeight + 12; clip: true
                    ColumnLayout {
                        id: tMagicCol; width: parent.width; spacing: 12
                        Text { text: appState.isRtl ? "تنظیمات مجیک موس و ارائه (Magic Mouse)" : "Magic Mouse & Presenter"; color: lumina.primary; font.family: lumina.fontFamily; font.pixelSize: 12; font.weight: Font.Bold }
                        GridLayout {
                            Layout.fillWidth: true; columns: 2; columnSpacing: 8; rowSpacing: 8
                            LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; active: appState.magicInputEnabled; text: appState.isRtl ? "فعال‌سازی مجیک موس" : "Enable Magic Mouse"; onClicked: appState.magicInputEnabled = !appState.magicInputEnabled }
                            LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; active: appState.magicVolSlides; text: appState.isRtl ? "اسلاید با کلید ولوم" : "Volume-Key Slides"; onClicked: appState.magicVolSlides = !appState.magicVolSlides }
                        }
                        ColumnLayout {
                            Layout.fillWidth: true; spacing: 4
                            RowLayout {
                                Layout.fillWidth: true
                                Text { text: appState.isRtl ? "حساسیت موس و ایرماوس" : "Magic Mouse Sensitivity"; color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 11; Layout.fillWidth: true }
                                Text { LayoutMirroring.enabled: false; text: appState.magicSensitivity.toFixed(2) + "x"; color: lumina.primary; font.family: "Consolas"; font.pixelSize: 11; font.weight: Font.Bold }
                            }
                            LuminaSlider { id: magicSensSlider; Layout.fillWidth: true; theme: lumina; motion: luminaMotion; from: 0.3; to: 3.0; value: appState.magicSensitivity; onMoved: function(v) { appState.magicSensitivity = v; } }
                        }
                        Text { text: appState.isRtl ? "رفتار آینه، کلیپ‌بورد و اعلان‌ها" : "Mirror, Clipboard & Notifications"; color: lumina.primary; font.family: lumina.fontFamily; font.pixelSize: 12; font.weight: Font.Bold }
                        GridLayout {
                            Layout.fillWidth: true; columns: 2; columnSpacing: 8; rowSpacing: 8
                            LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; active: appState.autoScreenOffOnMirror; text: appState.isRtl ? "خاموشی خودکار صفحه (آینه)" : "Auto Screen-Off (Mirror)"; onClicked: appState.autoScreenOffOnMirror = !appState.autoScreenOffOnMirror }
                            LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; active: appState.autoSyncClipboard; text: appState.isRtl ? "سینک خودکار کلیپ‌بورد" : "Auto Clipboard Sync"; onClicked: appState.autoSyncClipboard = !appState.autoSyncClipboard }
                            LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; active: appState.forwardNotifsToWindows; text: appState.isRtl ? "اعلان گوشی در ویندوز" : "Windows Notif Center"; onClicked: appState.forwardNotifsToWindows = !appState.forwardNotifsToWindows }
                            LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; active: appState.sensitiveClipboardGuard; text: appState.isRtl ? "حذف خودکار OTP (۶۰s)" : "OTP 60s Auto-Clear"; onClicked: { appState.sensitiveClipboardGuard = !appState.sensitiveClipboardGuard; appState.otpAutoClear60s = appState.sensitiveClipboardGuard; } }
                            LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; active: appState.mediaHotkeysEnabled; text: appState.isRtl ? "میان‌برهای سراسری مدیا" : "Global Media Hotkeys"; onClicked: appState.mediaHotkeysEnabled = !appState.mediaHotkeysEnabled }
                            LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; text: appState.isRtl ? "راهنمای شروع اولیه" : "Onboarding Wizard"; onClicked: appState.onboardingCompleted = false }
                        }
                    }
                }

                // TAB 2: CONNECTION & ANDROID DAEMON (Zero adb.exe + Android 17 Fixed!)
                Flickable {
                    contentHeight: t2Col.implicitHeight; clip: true; boundsBehavior: Flickable.StopAtBounds
                    ColumnLayout {
                        id: t2Col; width: parent.width; spacing: 9

                        Rectangle {
                            Layout.fillWidth: true; Layout.preferredHeight: gTxt.implicitHeight + 14; radius: 11
                            color: Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.14)
                            border.width: 1; border.color: Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.34)
                            Text {
                                id: gTxt; anchors.fill: parent; anchors.margins: 7
                                text: appState.isRtl
                                    ? "۱) کابل USB را بزن و «اتصال USB» را بزن (روی گوشی Allow بزن). ۲) با ۱ کلیک «بی‌سیم ۵۵۵۵» بزن تا خودکار روی Wi-Fi برود و کابل را جدا کن. ۳) «نصب و اجرای دیمن» را بزن تا ویدیوی H.265/AV1، تایپ فارسی و خاموش‌کردن صفحه فعال شوند."
                                    : "1) Plug USB -> Connect USB (tap Allow). 2) Click Wi-Fi 5555 for automatic wireless switch. 3) Click Deploy & Start Daemon for H.265/AV1 video, Persian typing & Panel-Off."
                                color: "#E2E8F0"; font.family: lumina.fontFamily; font.pixelSize: 10; wrapMode: Text.Wrap
                            }
                        }

                        RowLayout {
                            Layout.fillWidth: true; spacing: 8
                            Rectangle {
                                Layout.fillWidth: true; Layout.preferredHeight: 132; radius: 13
                                color: Qt.rgba(0, 0, 0, 0.30); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)
                                ColumnLayout {
                                    anchors.fill: parent; anchors.margins: 8; spacing: 5
                                    RowLayout {
                                        Layout.fillWidth: true
                                        Text { text: appState.isRtl ? ("دستگاه‌ها (" + (netState.usbDevices.length + netState.discoveredDevices.length) + ")") : ("Devices (" + (netState.usbDevices.length + netState.discoveredDevices.length) + ")"); color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 11; font.weight: Font.Bold; Layout.fillWidth: true }
                                        LuminaButton { theme: lumina; motion: luminaMotion; compact: true; text: appState.isRtl ? "اسکن" : "Rescan"; onClicked: netState.clearAndRescanDiscovery() }
                                    }
                                    Flickable {
                                        Layout.fillWidth: true; Layout.fillHeight: true; contentHeight: dCol.implicitHeight; clip: true
                                        ColumnLayout {
                                            id: dCol; width: parent.width; spacing: 4
                                            Repeater {
                                                model: netState.usbDevices
                                                delegate: Rectangle {
                                                    required property var modelData
                                                    Layout.fillWidth: true; Layout.preferredHeight: 34; radius: 9
                                                    color: Qt.rgba(0.06, 0.72, 0.50, 0.16); border.width: 1; border.color: Qt.rgba(0.06, 0.72, 0.50, 0.45)
                                                    RowLayout {
                                                        anchors.fill: parent; anchors.leftMargin: 8; anchors.rightMargin: 6
                                                        Text { LayoutMirroring.enabled: false; text: "[USB] " + modelData.serial; color: "#A7F3D0"; font.family: "Consolas"; font.pixelSize: 10; Layout.fillWidth: true; elide: Text.ElideRight }
                                                        LuminaButton { theme: lumina; motion: luminaMotion; compact: true; active: true; text: appState.isRtl ? "اتصال USB" : "USB"; onClicked: netState.connectUsb(modelData.devicePath) }
                                                    }
                                                }
                                            }
                                            Repeater {
                                                model: netState.discoveredDevices
                                                delegate: Rectangle {
                                                    required property var modelData
                                                    Layout.fillWidth: true; Layout.preferredHeight: 34; radius: 9
                                                    color: Qt.rgba(1, 1, 1, 0.06); border.width: 1; border.color: Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.35)
                                                    RowLayout {
                                                        anchors.fill: parent; anchors.leftMargin: 8; anchors.rightMargin: 6
                                                        Text { LayoutMirroring.enabled: false; text: (modelData.isPairing ? "[PAIR] " : "[WIFI] ") + modelData.ip + ":" + modelData.port; color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 10; Layout.fillWidth: true; elide: Text.ElideRight }
                                                        LuminaButton { theme: lumina; motion: luminaMotion; compact: true; text: appState.isRtl ? "اتصال" : "Connect"; onClicked: { setIpField.text = modelData.ip; setPortField.text = String(modelData.port); netState.connectWireless(modelData.ip, modelData.port); } }
                                                    }
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                            Rectangle {
                                Layout.preferredWidth: 118; Layout.preferredHeight: 132; radius: 13
                                color: Qt.rgba(0, 0, 0, 0.34); border.width: 1; border.color: netState.isConnected ? "#10B981" : Qt.rgba(1, 1, 1, 0.12)
                                ColumnLayout {
                                    anchors.fill: parent; anchors.margins: 6; spacing: 4
                                    Rectangle {
                                        Layout.alignment: Qt.AlignHCenter; Layout.preferredWidth: 78; Layout.preferredHeight: 78; radius: 9
                                        color: netState.isConnected ? Qt.rgba(0.06, 0.72, 0.50, 0.20) : "#FFFFFF"; clip: true
                                        Image { anchors.fill: parent; anchors.margins: 3; visible: !netState.isConnected; source: "image://sfwall/qr?v=" + netState.qrRevision; fillMode: Image.PreserveAspectFit; smooth: false }
                                        Text { anchors.centerIn: parent; visible: netState.isConnected; text: "✓"; color: "#34D399"; font.pixelSize: 36; font.weight: Font.Bold }
                                    }
                                    Text { Layout.fillWidth: true; horizontalAlignment: Text.AlignHCenter; LayoutMirroring.enabled: false; text: netState.isConnected ? ("SAS " + netState.e2eSasCode) : ("PIN " + netState.qrPairingCode); color: netState.isConnected ? "#6EE7B7" : lumina.primary; font.family: "Consolas"; font.pixelSize: 10; font.weight: Font.Bold }
                                }
                            }
                        }

                        RowLayout {
                            Layout.fillWidth: true; spacing: 6
                            TextField { id: setIpField; Layout.fillWidth: true; LayoutMirroring.enabled: false; placeholderText: "192.168.1.99"; color: "#FFFFFF"; placeholderTextColor: "#7F8BA3"; font.family: "Consolas"; font.pixelSize: 11; background: Rectangle { radius: 10; color: Qt.rgba(0,0,0,0.38); border.width: 1; border.color: Qt.rgba(1,1,1,0.14) } }
                            TextField { id: setPortField; Layout.preferredWidth: 64; LayoutMirroring.enabled: false; text: "5555"; color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 11; background: Rectangle { radius: 10; color: Qt.rgba(0,0,0,0.38); border.width: 1; border.color: Qt.rgba(1,1,1,0.14) } }
                            LuminaButton { visible: netState.isConnected && netState.isUsbActive; theme: lumina; motion: luminaMotion; compact: true; active: true; text: appState.isRtl ? "بی‌سیم ۵۵۵۵" : "Wi-Fi 5555"; onClicked: netState.enableWirelessFromUsb() }
                            LuminaButton {
                                theme: lumina; motion: luminaMotion; compact: true; active: !netState.isConnected
                                text: netState.isConnected ? (appState.isRtl ? "قطع" : "Disconnect") : (appState.isRtl ? "اتصال" : "Connect")
                                onClicked: { if (netState.isConnected) netState.disconnectDevice(); else { var p = parseInt(setPortField.text); netState.connectWireless(setIpField.text, isNaN(p) ? 0 : p); } }
                            }
                        }

                        // SyncFrame Link 2.0 Companion App Card (Auto-Install + 1-Click Install!)
                        Rectangle {
                            Layout.fillWidth: true; Layout.preferredHeight: compCol.implicitHeight + 16; radius: 13
                            color: Qt.rgba(0, 0, 0, 0.34); border.width: 1
                            border.color: netState.companionOnline ? "#10B981" : (netState.companionInstalled ? "#38BDF8" : Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.45))
                            ColumnLayout {
                                id: compCol; anchors.fill: parent; anchors.margins: 8; spacing: 6
                                RowLayout {
                                    Layout.fillWidth: true
                                    Text {
                                        text: appState.isRtl ? "اپلیکیشن همراه گوشی (SyncFrame Link 2.0)" : "Companion App (SyncFrame Link 2.0)"
                                        color: netState.companionOnline ? "#6EE7B7" : lumina.primary
                                        font.family: lumina.fontFamily; font.pixelSize: 11; font.weight: Font.Bold; Layout.fillWidth: true
                                    }
                                    Text {
                                        LayoutMirroring.enabled: false
                                        text: netState.installingCompanion
                                            ? "Installing..."
                                            : (netState.companionOnline ? "ONLINE" : (netState.companionInstalled ? "Installed" : "Not Installed"))
                                        color: netState.companionOnline ? "#6EE7B7" : (netState.companionInstalled ? "#93C5FD" : "#FCD34D")
                                        font.family: "Consolas"; font.pixelSize: 10; font.weight: Font.Bold
                                    }
                                }
                                RowLayout {
                                    Layout.fillWidth: true; spacing: 6
                                    LuminaButton {
                                        Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true
                                        active: !netState.companionInstalled || netState.installingCompanion
                                        text: netState.installingCompanion
                                            ? (appState.isRtl ? "در حال نصب روی گوشی..." : "Installing APK...")
                                            : (netState.companionInstalled
                                                ? (appState.isRtl ? "آپدیت / نصب مجدد اپ" : "Reinstall / Update APK")
                                                : (appState.isRtl ? "نصب اپ روی گوشی (۱ کلیک)" : "Install App on Phone"))
                                        onClicked: netState.installCompanionApk()
                                    }
                                    LuminaButton {
                                        visible: netState.companionInstalled && !netState.companionOnline
                                        theme: lumina; motion: luminaMotion; compact: true
                                        text: appState.isRtl ? "باز کردن اپ" : "Launch"
                                        onClicked: netState.launchCompanionApp()
                                    }
                                    LuminaButton {
                                        theme: lumina; motion: luminaMotion; compact: true
                                        active: appState.autoConnectLastDevice
                                        text: appState.isRtl ? (appState.autoConnectLastDevice ? "اتصال خودکار: روشن" : "اتصال خودکار: خاموش")
                                                             : (appState.autoConnectLastDevice ? "Auto-Connect: ON" : "Auto-Connect: OFF")
                                        onClicked: appState.autoConnectLastDevice = !appState.autoConnectLastDevice
                                    }
                                    LuminaButton {
                                        theme: lumina; motion: luminaMotion; compact: true
                                        active: netState.autoInstallCompanion
                                        text: appState.isRtl ? (netState.autoInstallCompanion ? "نصب خودکار اپ: روشن" : "نصب خودکار اپ: خاموش")
                                                             : (netState.autoInstallCompanion ? "Auto-Install: ON" : "Auto-Install: OFF")
                                        onClicked: netState.autoInstallCompanion = !netState.autoInstallCompanion
                                    }
                                }
                            }
                        }

                        Rectangle {
                            Layout.fillWidth: true; Layout.preferredHeight: dActCol.implicitHeight + 16; radius: 13
                            color: Qt.rgba(0, 0, 0, 0.34); border.width: 1; border.color: netState.daemonRunning ? "#10B981" : Qt.rgba(1, 1, 1, 0.12)
                            ColumnLayout {
                                id: dActCol; anchors.fill: parent; anchors.margins: 8; spacing: 6
                                RowLayout {
                                    Layout.fillWidth: true
                                    Text { text: appState.isRtl ? "دیمن اندروید (H.265/AV1 • UID 2000)" : "Android Daemon (H.265/AV1 • UID 2000)"; color: netState.daemonRunning ? "#6EE7B7" : lumina.primary; font.family: lumina.fontFamily; font.pixelSize: 11; font.weight: Font.Bold; Layout.fillWidth: true }
                                    Text { LayoutMirroring.enabled: false; text: netState.daemonRunning ? ("UID " + netState.daemonUid + " | " + netState.daemonBattery + "% | " + netState.daemonTempC.toFixed(1) + "C") : "Stopped"; color: netState.daemonRunning ? "#6EE7B7" : lumina.textSecondary; font.family: "Consolas"; font.pixelSize: 10 }
                                }
                                RowLayout {
                                    Layout.fillWidth: true; spacing: 6
                                    LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; active: !netState.daemonRunning; text: netState.daemonRunning ? (appState.isRtl ? "توقف دیمن" : "Stop Daemon") : (appState.isRtl ? "نصب و اجرای دیمن" : "Deploy & Start"); onClicked: { if (netState.daemonRunning) netState.stopDaemon(); else netState.deployAndStartDaemon(); } }
                                    LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; text: appState.isRtl ? "تست فارسی" : "Test Persian"; onClicked: netState.testPersianInjection("سلام SyncFrame 2.0 — گ پ ژ چ و نیم‌فاصله!") }
                                    LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; active: netState.phonePanelOff; text: netState.phonePanelOff ? (appState.isRtl ? "صفحه روشن" : "Panel ON") : (appState.isRtl ? "خاموش صفحه" : "Panel OFF"); onClicked: netState.togglePhoneScreenOff() }
                                }
                            }
                        }
                    }
                }

                // TAB 3: DEBUG & DIAGNOSTICS
                Flickable {
                    contentHeight: t3Col.implicitHeight; clip: true; boundsBehavior: Flickable.StopAtBounds
                    ColumnLayout {
                        id: t3Col; width: parent.width; spacing: 10
                        Rectangle {
                            Layout.fillWidth: true; Layout.preferredHeight: dBox.implicitHeight + 20; radius: 13
                            color: Qt.rgba(0, 0, 0, 0.36); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.12)
                            ColumnLayout {
                                id: dBox; anchors.fill: parent; anchors.margins: 10; spacing: 4
                                LayoutMirroring.enabled: false; LayoutMirroring.childrenInherit: true
                                Text { text: "SyncFrame 1.0.0 — Phase 4.5-A Multi-Window GPU Core"; color: lumina.primary; font.family: "Consolas"; font.pixelSize: 11; font.weight: Font.Bold }
                                Text { text: "GPU Backend : " + appState.rhiBackend + " | Mode: " + appState.graphicsMode + " | " + appState.fps + " FPS"; color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 10 }
                                Text { text: "Process RAM : " + appState.ramUsageMb.toFixed(1) + " MB (Lazy DeX Assets)"; color: "#6EE7B7"; font.family: "Consolas"; font.pixelSize: 10 }
                                Text { text: "Phone       : " + netState.deviceModel + " | " + netState.deviceAndroid + " | " + netState.deviceSoc; color: lumina.textSecondary; font.family: "Consolas"; font.pixelSize: 10; elide: Text.ElideRight; Layout.fillWidth: true }
                                Text { text: "Daemon      : " + (netState.daemonRunning ? ("LIVE UID " + netState.daemonUid + " | " + netState.daemonCodecs) : "Stopped"); color: netState.daemonRunning ? "#6EE7B7" : "#FCD34D"; font.family: "Consolas"; font.pixelSize: 10; elide: Text.ElideRight; Layout.fillWidth: true }
                                Text { text: "Video Core  : " + mirrorState.decoderBackend + " | Mirror FPS: " + mirrorState.streamFps; color: lumina.textSecondary; font.family: "Consolas"; font.pixelSize: 10 }
                                Text { text: "Security    : ADB FP " + netState.adbKeyFingerprint + " | E2E SAS " + netState.e2eSasCode; color: lumina.textSecondary; font.family: "Consolas"; font.pixelSize: 10 }
                            }
                        }
                        RowLayout {
                            Layout.fillWidth: true; spacing: 6
                            TextField {
                                id: customCmdField; Layout.fillWidth: true; LayoutMirroring.enabled: false
                                placeholderText: "adb shell cmd (e.g. dumpsys display | head -n 20)"
                                color: "#FFFFFF"; placeholderTextColor: "#7F8BA3"; font.family: "Consolas"; font.pixelSize: 10
                                background: Rectangle { radius: 9; color: Qt.rgba(0,0,0,0.38); border.width: 1; border.color: Qt.rgba(1,1,1,0.14) }
                                onAccepted: { netState.runShellTest(customCmdField.text); }
                            }
                            LuminaButton { theme: lumina; motion: luminaMotion; compact: true; active: true; text: appState.isRtl ? "اجرا" : "Run"; onClicked: netState.runShellTest(customCmdField.text) }
                        }
                        RowLayout {
                            Layout.fillWidth: true; spacing: 5
                            LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; text: "Daemon HELLO"; onClicked: netState.testDaemonPing() }
                            LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; text: "App Probe"; onClicked: netState.probeCompanionApp() }
                            LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; text: appState.isRtl ? "پاک کردن" : "Clear"; onClicked: netState.clearDiagLog() }
                            LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; active: true; text: appState.isRtl ? "گزارش امن" : "Bug Report"; onClicked: releaseState.exportMaskedBugReport(netState.fullDiagnosticsText) }
                            LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; text: releaseState.updateAvailable ? (appState.isRtl ? "نصب آپدیت" : "Install") : (appState.isRtl ? "آپدیت" : "Updates"); onClicked: { if (releaseState.updateAvailable) releaseState.downloadAndInstallUpdate(); else releaseState.checkForUpdates(); } }
                            LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; text: (appState.isRtl ? "پاک کش " : "Cache ") + releaseState.cacheSizeMb.toFixed(1) + "MB"; onClicked: releaseState.clearAppCache() }
                        }
                        Rectangle {
                            Layout.fillWidth: true; Layout.preferredHeight: 175
                            radius: 11; color: Qt.rgba(0, 0, 0, 0.42); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)
                            Flickable {
                                anchors.fill: parent; anchors.margins: 8; contentHeight: outTxt.implicitHeight; clip: true
                                ScrollBar.vertical: ScrollBar { policy: ScrollBar.AsNeeded }
                                Text { id: outTxt; width: parent.width; LayoutMirroring.enabled: false; horizontalAlignment: Text.AlignLeft; text: netState.fullDiagnosticsText; color: "#93C5FD"; font.family: "Consolas"; font.pixelSize: 10; wrapMode: Text.Wrap }
                            }
                        }
                    }
                }
            }
        }
        LuminaToastBanner { theme: lumina }
    }
}
