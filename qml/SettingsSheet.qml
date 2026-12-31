import QtQuick
import QtQuick.Controls
import QtQuick.Layouts

LuminaMorphSheet {
    id: root
    signal closeRequested()
    property int currentTab: 0

    targetWidth: 620
    targetHeight: Math.min(parent ? parent.height - 110 : 620, 560)

    onOpenChanged: {
        if (open && currentTab === 2) netState.startDiscovery();
    }
    onCurrentTabChanged: {
        if (open && currentTab === 2) netState.startDiscovery();
    }

    Connections {
        target: netState
        function onStateChanged() {
            if (netState.detectedWifiIp.length > 0 && setIpField.text.trim().length === 0) {
                setIpField.text = netState.detectedWifiIp;
                setPortField.text = "5555";
            }
        }
    }

    ColumnLayout {
        anchors.fill: parent
        spacing: 12

        // Header + Close
        RowLayout {
            Layout.fillWidth: true
            Text {
                text: appState.isRtl ? "تنظیمات یکپارچه SyncFrame 2.0" : "SyncFrame 2.0 Unified Settings"
                color: root.theme.textPrimary; font.family: root.theme.fontFamily; font.pixelSize: 15; font.weight: Font.Bold
                Layout.fillWidth: true
            }
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: "✕"; onClicked: root.closeRequested() }
        }

        // Elastic 4-Tab Sliding Pill Bar (Slides SwipeView smoothly!)
        SlidingPillToggle {
            Layout.fillWidth: true
            theme: root.theme; motion: root.motion
            options: appState.isRtl
                ? ["ظاهر و زبان", "گرافیک", "اتصال و دیمن", "دیباگ"]
                : ["Appearance", "Graphics", "Connect & Daemon", "Debug"]
            selectedIndex: root.currentTab
            onSelected: function(idx) { root.currentTab = idx; }
        }

        // Smooth Horizontal SwipeView Slider between all 4 Settings pages!
        SwipeView {
            id: settingsPager
            Layout.fillWidth: true
            Layout.fillHeight: true
            clip: true
            interactive: !lightSliderInSettings.dragging
            currentIndex: root.currentTab
            onCurrentIndexChanged: root.currentTab = currentIndex

            // ---------------- TAB 0: APPEARANCE & LANGUAGE ----------------
            Flickable {
                contentHeight: tab0Col.implicitHeight; clip: true
                ColumnLayout {
                    id: tab0Col; width: parent.width; spacing: 14

                    ColumnLayout {
                        Layout.fillWidth: true; spacing: 6
                        Text { text: appState.isRtl ? "زبان طراحی (Lumina Frame 2.0)" : "Design Language (Lumina Frame 2.0)"; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 12 }
                        SlidingPillToggle {
                            Layout.fillWidth: true; theme: root.theme; motion: root.motion
                            options: [ appState.isRtl ? "شیشه مات (Frosty Glass)" : "Frosty Glass (GPU)", "Material 3 Expressive" ]
                            selectedIndex: appState.isLiquidGlass ? 0 : 1
                            onSelected: function(idx) { appState.designMode = (idx === 0) ? "LiquidGlass" : "Material3"; }
                        }
                    }

                    ColumnLayout {
                        Layout.fillWidth: true; spacing: 6
                        Text { text: appState.isRtl ? "زبان و جهت رابط کاربری" : "Language & Layout Direction"; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 12 }
                        SlidingPillToggle {
                            Layout.fillWidth: true; theme: root.theme; motion: root.motion
                            options: ["فارسی (راست‌به‌چپ)", "English (LTR)"]
                            selectedIndex: appState.isRtl ? 0 : 1
                            onSelected: function(idx) { appState.language = (idx === 0) ? "FA" : "EN"; }
                        }
                    }

                    ColumnLayout {
                        Layout.fillWidth: true; spacing: 8
                        RowLayout {
                            Layout.fillWidth: true
                            Text { text: appState.isRtl ? "پالت رنگی سراسری Monet" : "Global Monet Accent Palette"; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 12; Layout.fillWidth: true }
                            Text { LayoutMirroring.enabled: false; text: appState.primaryHex + " / " + appState.secondaryHex; color: root.theme.primary; font.family: "Consolas"; font.pixelSize: 11 }
                        }
                        RowLayout {
                            Layout.fillWidth: true; spacing: 8
                            Repeater {
                                model: [ { p: "#F72585", s: "#7209B7" }, { p: "#00D4FF", s: "#C026D3" }, { p: "#F59E0B", s: "#E11D48" }, { p: "#10B981", s: "#2563EB" }, { p: "#8B5CF6", s: "#FB7185" }, { p: "#EF4444", s: "#4F46E5" } ]
                                delegate: Rectangle {
                                    required property var modelData
                                    Layout.fillWidth: true; Layout.preferredHeight: 34; radius: 17
                                    border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.30)
                                    gradient: Gradient { orientation: Gradient.Horizontal; GradientStop { position: 0.0; color: modelData.p } GradientStop { position: 1.0; color: modelData.s } }
                                    MouseArea { anchors.fill: parent; cursorShape: Qt.PointingHandCursor; onClicked: appState.applyMonetSeed(modelData.p, modelData.s) }
                                }
                            }
                        }
                    }
                }
            }

            // ---------------- TAB 1: GRAPHICS & MOTION ----------------
            Flickable {
                contentHeight: tab1Col.implicitHeight; clip: true
                ColumnLayout {
                    id: tab1Col; width: parent.width; spacing: 14

                    ColumnLayout {
                        Layout.fillWidth: true; spacing: 6
                        Text { text: appState.isRtl ? "حالت گرافیکی و نرخ فریم" : "Graphics Performance & Refresh Profile"; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 12 }
                        SlidingPillToggle {
                            Layout.fillWidth: true; theme: root.theme; motion: root.motion
                            options: appState.isRtl ? ["بالا (حداکثر Hz)", "متعادل (متغیر)", "کم‌مصرف (Low)"] : ["High (Max Hz)", "Balanced (Adaptive)", "Low (Power Save)"]
                            selectedIndex: appState.graphicsModeIndex
                            onSelected: function(idx) { appState.setGraphicsModeByIndex(idx); }
                        }
                        Text {
                            text: appState.graphicsMode === "High"
                                ? (appState.isRtl ? "حداکثر رفرش‌ریت مانیتور (144Hz) + تمام انیمیشن‌های ژله‌ای بدون محدودیت منابع" : "Max native refresh rate + all 120Hz+ jelly animations uncapped")
                                : (appState.graphicsMode === "Balanced"
                                    ? (appState.isRtl ? "فریم متغیر هوشمند (آرام در بیکاری، نرم در تعامل) با حفظ تمام انیمیشن‌ها" : "Adaptive variable FPS (low idle power, smooth bursts on interaction) keeping ALL animations")
                                    : (appState.isRtl ? "کاهش حرکت و توقف چرخش مداوم برای کمترین مصرف باتری و GPU" : "Reduce Motion & static idle wallpaper for lowest battery/GPU usage"))
                            color: root.theme.primary; font.family: root.theme.fontFamily; font.pixelSize: 11; wrapMode: Text.Wrap; Layout.fillWidth: true
                        }
                    }

                    RowLayout {
                        Layout.fillWidth: true; spacing: 8
                        LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: appState.lightMotion; text: appState.isRtl ? "چرخش ۳۶۰° نور پس‌زمینه" : "360° Background Orbit"; onClicked: appState.lightMotion = !appState.lightMotion }
                        LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: appState.floorReflection; text: appState.isRtl ? "انعکاس آینه‌ای کف" : "Mirrored Floor Reflection"; onClicked: appState.floorReflection = !appState.floorReflection }
                    }

                    ColumnLayout {
                        Layout.fillWidth: true; spacing: 6
                        RowLayout {
                            Layout.fillWidth: true
                            Text { text: appState.isRtl ? "شدت نور کریستال" : "Crystal Light Intensity"; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 12; Layout.fillWidth: true }
                            Text { LayoutMirroring.enabled: false; text: Math.round(appState.lightIntensity * 100) + "%"; color: root.theme.primary; font.family: "Consolas"; font.pixelSize: 12; font.weight: Font.Bold }
                        }
                        LuminaSlider { id: lightSliderInSettings; Layout.fillWidth: true; theme: root.theme; motion: root.motion; from: 0.0; to: 1.5; value: appState.lightIntensity; onMoved: function(v) { appState.lightIntensity = v; } }
                    }
                }
            }

            // ---------------- TAB 2: CONNECTION & ANDROID DAEMON (Phase 1 + Phase 2 + Phase 3) ----------------
            Flickable {
                contentHeight: tab2Col.implicitHeight; clip: true; boundsBehavior: Flickable.StopAtBounds
                ColumnLayout {
                    id: tab2Col; width: parent.width; spacing: 9

                    Rectangle {
                        Layout.fillWidth: true; Layout.preferredHeight: gTxt.implicitHeight + 14; radius: 11
                        color: Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.14)
                        border.width: 1; border.color: Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.35)
                        Text {
                            id: gTxt; anchors.fill: parent; anchors.margins: 7
                            text: appState.isRtl
                                ? "راهنما: ۱) کابل USB را وصل کن و «اتصال USB» را بزن (روی گوشی Allow بزن). ۲) برای بی‌سیم، «فعال‌سازی بی‌سیم ۵۵۵۵» را بزن و کابل را جدا کن. ۳) سپس «نصب و اجرای دیمن» را بزن تا حالت آینه GPU، تایپ فارسی و خاموش‌کردن صفحه فعال شوند."
                                : "Guide: 1) Plug USB -> click Connect USB (tap Allow). 2) Click Enable Wi-Fi 5555 to go wireless. 3) Click Deploy & Start Daemon to unlock GPU Mirror, Persian typing & Panel-Off."
                            color: "#E2E8F0"; font.family: root.theme.fontFamily; font.pixelSize: 10; wrapMode: Text.Wrap
                        }
                    }

                    RowLayout {
                        Layout.fillWidth: true; spacing: 8
                        Rectangle {
                            Layout.fillWidth: true; Layout.preferredHeight: 132; radius: 13
                            color: Qt.rgba(0, 0, 0, 0.32); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)
                            ColumnLayout {
                                anchors.fill: parent; anchors.margins: 8; spacing: 5
                                RowLayout {
                                    Layout.fillWidth: true
                                    Text { text: appState.isRtl ? ("دستگاه‌های USB / Wi-Fi (" + (netState.usbDevices.length + netState.discoveredDevices.length) + ")") : ("USB / Wi-Fi (" + (netState.usbDevices.length + netState.discoveredDevices.length) + ")"); color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 11; font.weight: Font.Bold; Layout.fillWidth: true }
                                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: appState.isRtl ? "اسکن مجدد" : "Rescan"; onClicked: netState.clearAndRescanDiscovery() }
                                }
                                Flickable {
                                    Layout.fillWidth: true; Layout.fillHeight: true; contentHeight: sDevCol.implicitHeight; clip: true
                                    ColumnLayout {
                                        id: sDevCol; width: parent.width; spacing: 4
                                        Repeater {
                                            model: netState.usbDevices
                                            delegate: Rectangle {
                                                required property var modelData
                                                Layout.fillWidth: true; Layout.preferredHeight: 34; radius: 9
                                                color: Qt.rgba(0.06, 0.72, 0.50, 0.16); border.width: 1; border.color: Qt.rgba(0.06, 0.72, 0.50, 0.45)
                                                RowLayout {
                                                    anchors.fill: parent; anchors.leftMargin: 8; anchors.rightMargin: 6
                                                    Text { LayoutMirroring.enabled: false; text: "[USB] " + modelData.serial; color: "#A7F3D0"; font.family: "Consolas"; font.pixelSize: 10; Layout.fillWidth: true; elide: Text.ElideRight }
                                                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; active: true; text: appState.isRtl ? "اتصال USB" : "USB"; onClicked: netState.connectUsb(modelData.devicePath) }
                                                }
                                            }
                                        }
                                        Repeater {
                                            model: netState.discoveredDevices
                                            delegate: Rectangle {
                                                required property var modelData
                                                Layout.fillWidth: true; Layout.preferredHeight: 34; radius: 9
                                                color: Qt.rgba(1, 1, 1, 0.06); border.width: 1; border.color: Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.35)
                                                RowLayout {
                                                    anchors.fill: parent; anchors.leftMargin: 8; anchors.rightMargin: 6
                                                    Text { LayoutMirroring.enabled: false; text: (modelData.isPairing ? "[PAIR] " : "[WIFI] ") + modelData.ip + ":" + modelData.port; color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 10; Layout.fillWidth: true; elide: Text.ElideRight }
                                                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: appState.isRtl ? "اتصال" : "Connect"; onClicked: { setIpField.text = modelData.ip; setPortField.text = String(modelData.port); netState.connectWireless(modelData.ip, modelData.port); } }
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }

                        Rectangle {
                            Layout.preferredWidth: 126; Layout.preferredHeight: 132; radius: 13
                            color: Qt.rgba(0, 0, 0, 0.34); border.width: 1; border.color: netState.isConnected ? "#10B981" : Qt.rgba(1, 1, 1, 0.12)
                            ColumnLayout {
                                anchors.fill: parent; anchors.margins: 6; spacing: 4
                                Rectangle {
                                    Layout.alignment: Qt.AlignHCenter; Layout.preferredWidth: 82; Layout.preferredHeight: 82; radius: 9
                                    color: netState.isConnected ? Qt.rgba(0.06, 0.72, 0.50, 0.20) : "#FFFFFF"; clip: true
                                    Image { anchors.fill: parent; anchors.margins: 3; visible: !netState.isConnected; source: "image://sfwall/qr?v=" + netState.qrRevision; fillMode: Image.PreserveAspectFit; smooth: false }
                                    Text { anchors.centerIn: parent; visible: netState.isConnected; text: "✓"; color: "#34D399"; font.pixelSize: 38; font.weight: Font.Bold }
                                }
                                Text { Layout.fillWidth: true; horizontalAlignment: Text.AlignHCenter; LayoutMirroring.enabled: false; text: netState.isConnected ? ("SAS " + netState.e2eSasCode) : ("PIN " + netState.qrPairingCode); color: netState.isConnected ? "#6EE7B7" : root.theme.primary; font.family: "Consolas"; font.pixelSize: 10; font.weight: Font.Bold }
                            }
                        }
                    }

                    RowLayout {
                        Layout.fillWidth: true; spacing: 6
                        TextField { id: setIpField; Layout.fillWidth: true; LayoutMirroring.enabled: false; placeholderText: "192.168.1.99"; color: "#FFFFFF"; placeholderTextColor: "#7F8BA3"; font.family: "Consolas"; font.pixelSize: 11; background: Rectangle { radius: 10; color: Qt.rgba(0,0,0,0.38); border.width: 1; border.color: Qt.rgba(1,1,1,0.14) } }
                        TextField { id: setPortField; Layout.preferredWidth: 68; LayoutMirroring.enabled: false; text: "5555"; color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 11; background: Rectangle { radius: 10; color: Qt.rgba(0,0,0,0.38); border.width: 1; border.color: Qt.rgba(1,1,1,0.14) } }
                        LuminaButton { visible: netState.isConnected && netState.isUsbActive; theme: root.theme; motion: root.motion; compact: true; active: true; text: appState.isRtl ? "بی‌سیم ۵۵۵۵" : "Wi-Fi 5555"; onClicked: netState.enableWirelessFromUsb() }
                        LuminaButton {
                            theme: root.theme; motion: root.motion; compact: true; active: !netState.isConnected
                            text: netState.isConnected ? (appState.isRtl ? "قطع" : "Disconnect") : (appState.isRtl ? "اتصال" : "Connect")
                            onClicked: { if (netState.isConnected) netState.disconnectDevice(); else { var p = parseInt(setPortField.text); netState.connectWireless(setIpField.text, isNaN(p) ? 0 : p); } }
                        }
                    }

                    // Daemon Actions Card (Android 14-17 Read-Only JAR Fixed!)
                    Rectangle {
                        Layout.fillWidth: true; Layout.preferredHeight: dActCol.implicitHeight + 16; radius: 13
                        color: Qt.rgba(0, 0, 0, 0.34); border.width: 1; border.color: netState.daemonRunning ? "#10B981" : Qt.rgba(1, 1, 1, 0.12)
                        ColumnLayout {
                            id: dActCol; anchors.fill: parent; anchors.margins: 8; spacing: 6
                            RowLayout {
                                Layout.fillWidth: true
                                Text { text: appState.isRtl ? "دیمن اختصاصی گوشی (syncframe-daemon.jar)" : "Android Daemon (syncframe-daemon.jar)"; color: netState.daemonRunning ? "#6EE7B7" : root.theme.primary; font.family: root.theme.fontFamily; font.pixelSize: 11; font.weight: Font.Bold; Layout.fillWidth: true }
                                Text { LayoutMirroring.enabled: false; text: netState.daemonRunning ? ("UID " + netState.daemonUid + " | " + netState.daemonBattery + "% | " + netState.daemonTempC.toFixed(1) + "C") : "Stopped"; color: netState.daemonRunning ? "#6EE7B7" : root.theme.textSecondary; font.family: "Consolas"; font.pixelSize: 10 }
                            }
                            RowLayout {
                                Layout.fillWidth: true; spacing: 6
                                LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: !netState.daemonRunning; text: netState.daemonRunning ? (appState.isRtl ? "توقف دیمن" : "Stop Daemon") : (appState.isRtl ? "نصب و اجرای دیمن" : "Deploy & Start"); onClicked: { if (netState.daemonRunning) netState.stopDaemon(); else netState.deployAndStartDaemon(); } }
                                LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; text: appState.isRtl ? "تست فارسی (گ پ ژ چ)" : "Test Persian"; onClicked: netState.testPersianInjection("سلام SyncFrame 2.0 — گ پ ژ چ و نیم‌فاصله!") }
                                LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: netState.phonePanelOff; text: netState.phonePanelOff ? (appState.isRtl ? "صفحه روشن" : "Panel ON") : (appState.isRtl ? "خاموش صفحه" : "Panel OFF"); onClicked: netState.togglePhoneScreenOff() }
                            }
                        }
                    }
                }
            }

            // ---------------- TAB 3: DEBUG & DIAGNOSTICS ----------------
            Flickable {
                contentHeight: tab3Col.implicitHeight; clip: true; boundsBehavior: Flickable.StopAtBounds
                ColumnLayout {
                    id: tab3Col; width: parent.width; spacing: 10

                    Rectangle {
                        Layout.fillWidth: true; Layout.preferredHeight: dBox.implicitHeight + 20; radius: 14
                        color: Qt.rgba(0, 0, 0, 0.36); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.12)
                        ColumnLayout {
                            id: dBox; anchors.fill: parent; anchors.margins: 10; spacing: 4
                            LayoutMirroring.enabled: false; LayoutMirroring.childrenInherit: true
                            Text { text: "SyncFrame 2.0.3 — Phase 3 Native Telemetry"; color: root.theme.primary; font.family: "Consolas"; font.pixelSize: 11; font.weight: Font.Bold }
                            Text { text: "GPU Backend : " + appState.rhiBackend + " | Mode: " + appState.graphicsMode + " | " + appState.fps + " FPS"; color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 11 }
                            Text { text: "Process RAM : " + appState.ramUsageMb.toFixed(1) + " MB (Single Native Process)"; color: "#6EE7B7"; font.family: "Consolas"; font.pixelSize: 11 }
                            Text { text: "Phone       : " + netState.deviceModel + " | " + netState.deviceAndroid + " | " + netState.deviceSoc; color: root.theme.textSecondary; font.family: "Consolas"; font.pixelSize: 10; elide: Text.ElideRight; Layout.fillWidth: true }
                            Text { text: "Daemon      : " + (netState.daemonRunning ? ("LIVE UID " + netState.daemonUid + " | " + netState.daemonCodecs) : "Stopped"); color: netState.daemonRunning ? "#6EE7B7" : "#FCD34D"; font.family: "Consolas"; font.pixelSize: 10; elide: Text.ElideRight; Layout.fillWidth: true }
                            Text { text: "Video Core  : " + mirrorState.decoderBackend + " | Mirror FPS: " + mirrorState.streamFps; color: root.theme.textSecondary; font.family: "Consolas"; font.pixelSize: 10 }
                            Text { text: "Security    : ADB FP " + netState.adbKeyFingerprint + " | E2E SAS " + netState.e2eSasCode; color: root.theme.textSecondary; font.family: "Consolas"; font.pixelSize: 10 }
                        }
                    }

                    RowLayout {
                        Layout.fillWidth: true; spacing: 6
                        LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; text: appState.isRtl ? "تست شل بومی" : "Shell Test"; onClicked: netState.runShellTest("getprop ro.product.model && uname -r") }
                        LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; text: appState.isRtl ? "ارسال فایل (SYNC)" : "Push File"; onClicked: netState.pushTestFile() }
                        LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: true; text: appState.isRtl ? "کپی گزارش امن" : "Copy Safe Diag"; onClicked: netState.copyMaskedDiagnostics() }
                    }

                    Rectangle {
                        visible: netState.lastShellOutput.length > 0
                        Layout.fillWidth: true; Layout.preferredHeight: Math.min(130, outTxt.implicitHeight + 16)
                        radius: 12; color: Qt.rgba(0, 0, 0, 0.42); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)
                        Flickable {
                            anchors.fill: parent; anchors.margins: 8; contentHeight: outTxt.implicitHeight; clip: true
                            Text { id: outTxt; width: parent.width; LayoutMirroring.enabled: false; horizontalAlignment: Text.AlignLeft; text: netState.lastShellOutput; color: "#93C5FD"; font.family: "Consolas"; font.pixelSize: 10; wrapMode: Text.Wrap }
                        }
                    }
                }
            }
        }
    }
}
