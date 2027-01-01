import QtQuick
import QtQuick.Controls
import QtQuick.Layouts

LuminaMorphSheet {
    id: root
    signal closeRequested()
    property int currentTab: 0

    targetWidth: 560
    targetHeight: Math.min(parent ? parent.height - 130 : 580, 540)

    function selectTab(idx) {
        currentTab = Math.max(0, Math.min(3, idx));
        dexSetPager.setCurrentIndex(currentTab);
        if (currentTab === 2) netState.startDiscovery();
    }

    onOpenChanged: { if (open && currentTab === 2) netState.startDiscovery(); }

    ColumnLayout {
        anchors.fill: parent; spacing: 11

        RowLayout {
            Layout.fillWidth: true; spacing: 8
            Image { Layout.preferredWidth: 24; Layout.preferredHeight: 24; source: "qrc:/icons/logo.png"; fillMode: Image.PreserveAspectFit; smooth: true }
            Text { text: appState.isRtl ? "تنظیمات یکپارچه SyncFrame 2.0" : "SyncFrame 2.0 Settings"; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 14; font.weight: Font.Bold; Layout.fillWidth: true }
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "close"; danger: true; onClicked: root.closeRequested() }
        }

        SlidingPillToggle {
            Layout.fillWidth: true; theme: root.theme; motion: root.motion
            options: appState.isRtl ? ["ظاهر و زبان", "گرافیک و آینه", "اتصال و اپ", "دیباگ"] : ["Appearance", "Graphics", "Connect", "Debug"]
            selectedIndex: root.currentTab
            onSelected: function(idx) { root.selectTab(idx); }
        }

        SwipeView {
            id: dexSetPager
            Layout.fillWidth: true; Layout.fillHeight: true; clip: true
            interactive: !dexBlurSl.dragging && !dexLightSl.dragging
            onCurrentIndexChanged: root.currentTab = currentIndex

            Flickable {
                contentHeight: dt0.implicitHeight; clip: true
                ColumnLayout {
                    id: dt0; width: parent.width; spacing: 12
                    Text { text: appState.isRtl ? "زبان طراحی" : "Design Language"; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 12 }
                    SlidingPillToggle {
                        Layout.fillWidth: true; theme: root.theme; motion: root.motion
                        options: [ appState.isRtl ? "فراستی گلس (Frosty Glass)" : "Frosty Glass", "Material 3 Expressive" ]
                        selectedIndex: appState.isLiquidGlass ? 0 : 1
                        onSelected: function(idx) { appState.designMode = (idx === 0) ? "FrostyGlass" : "Material3"; }
                    }
                    ColumnLayout {
                        visible: appState.isLiquidGlass; Layout.fillWidth: true; spacing: 6
                        RowLayout {
                            Layout.fillWidth: true
                            Text { text: appState.isRtl ? "میزان بلر فراستی گلس (سراسری)" : "Global Frosty Glass Blur"; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 12; Layout.fillWidth: true }
                            Text { LayoutMirroring.enabled: false; text: Math.round(appState.glassBlurLevel * 100) + "%"; color: root.theme.primary; font.family: "Consolas"; font.pixelSize: 12; font.weight: Font.Bold }
                        }
                        LuminaSlider { id: dexBlurSl; Layout.fillWidth: true; theme: root.theme; motion: root.motion; from: 0.0; to: 1.0; value: appState.glassBlurLevel; onMoved: function(v) { appState.glassBlurLevel = v; } }
                    }
                    Text { text: appState.isRtl ? "زبان رابط کاربری" : "Language"; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 12 }
                    SlidingPillToggle {
                        Layout.fillWidth: true; theme: root.theme; motion: root.motion
                        options: ["فارسی (RTL)", "English (LTR)"]
                        selectedIndex: appState.isRtl ? 0 : 1
                        onSelected: function(idx) { appState.language = (idx === 0) ? "FA" : "EN"; }
                    }
                    RowLayout {
                        Layout.fillWidth: true; spacing: 8
                        Repeater {
                            model: [ { p: "#F72585", s: "#7209B7" }, { p: "#00D4FF", s: "#C026D3" }, { p: "#F59E0B", s: "#E11D48" }, { p: "#10B981", s: "#2563EB" }, { p: "#8B5CF6", s: "#FB7185" }, { p: "#EF4444", s: "#4F46E5" } ]
                            delegate: Rectangle {
                                required property var modelData
                                Layout.fillWidth: true; Layout.preferredHeight: 30; radius: 15
                                border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.30)
                                gradient: Gradient { orientation: Gradient.Horizontal; GradientStop { position: 0.0; color: modelData.p } GradientStop { position: 1.0; color: modelData.s } }
                                MouseArea { anchors.fill: parent; cursorShape: Qt.PointingHandCursor; onClicked: appState.applyMonetSeed(modelData.p, modelData.s) }
                            }
                        }
                    }
                }
            }

            Flickable {
                contentHeight: dt1.implicitHeight; clip: true
                ColumnLayout {
                    id: dt1; width: parent.width; spacing: 12
                    SlidingPillToggle {
                        Layout.fillWidth: true; theme: root.theme; motion: root.motion
                        options: appState.isRtl ? ["بالا", "متعادل", "کم‌مصرف"] : ["High", "Balanced", "Low"]
                        selectedIndex: appState.graphicsModeIndex
                        onSelected: function(idx) { appState.setGraphicsModeByIndex(idx); }
                    }
                    RowLayout {
                        Layout.fillWidth: true; spacing: 8
                        LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: appState.autoScreenOffOnMirror; text: appState.isRtl ? "خاموشی خودکار صفحه در آینه" : "Auto Screen-Off in Mirror"; onClicked: appState.autoScreenOffOnMirror = !appState.autoScreenOffOnMirror }
                        LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: appState.autoSyncClipboard; text: appState.isRtl ? "سینک خودکار کلیپ‌بورد" : "Auto Clipboard Sync"; onClicked: appState.autoSyncClipboard = !appState.autoSyncClipboard }
                    }
                    RowLayout {
                        Layout.fillWidth: true
                        Text { text: appState.isRtl ? "شدت نور کریستال DeX" : "DeX Crystal Light"; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 12; Layout.fillWidth: true }
                        Text { LayoutMirroring.enabled: false; text: Math.round(appState.lightIntensity * 100) + "%"; color: root.theme.primary; font.family: "Consolas"; font.pixelSize: 12 }
                    }
                    LuminaSlider { id: dexLightSl; Layout.fillWidth: true; theme: root.theme; motion: root.motion; from: 0.0; to: 1.5; value: appState.lightIntensity; onMoved: function(v) { appState.lightIntensity = v; } }
                }
            }

            Flickable {
                contentHeight: dt2.implicitHeight; clip: true
                ColumnLayout {
                    id: dt2; width: parent.width; spacing: 10
                    Text { text: netState.isConnected ? (netState.deviceModel + " • " + netState.deviceAndroid) : (appState.isRtl ? "گوشی متصل نیست" : "No phone connected"); color: netState.isConnected ? "#6EE7B7" : "#FCD34D"; font.family: "Consolas"; font.pixelSize: 11 }
                    RowLayout {
                        Layout.fillWidth: true; spacing: 6
                        LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: !netState.daemonRunning; text: netState.daemonRunning ? (appState.isRtl ? "توقف دیمن" : "Stop Daemon") : (appState.isRtl ? "نصب و اجرای دیمن" : "Start Daemon"); onClicked: { if (netState.daemonRunning) netState.stopDaemon(); else netState.deployAndStartDaemon(); } }
                        LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: !netState.companionInstalled; text: netState.companionInstalled ? (appState.isRtl ? "آپدیت اپ گوشی" : "Reinstall App") : (appState.isRtl ? "نصب اپ روی گوشی" : "Install App"); onClicked: netState.installCompanionApk() }
                        LuminaButton { visible: netState.isConnected; theme: root.theme; motion: root.motion; compact: true; danger: true; text: appState.isRtl ? "قطع" : "Cut"; onClicked: netState.disconnectDevice() }
                    }
                }
            }

            Flickable {
                contentHeight: dt3.implicitHeight; clip: true
                ColumnLayout {
                    id: dt3; width: parent.width; spacing: 8
                    RowLayout {
                        Layout.fillWidth: true; spacing: 6
                        LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; text: "Daemon HELLO"; onClicked: netState.testDaemonPing() }
                        LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: true; text: appState.isRtl ? "کپی گزارش" : "Copy Diag"; onClicked: netState.copyMaskedDiagnostics() }
                    }
                    Rectangle {
                        Layout.fillWidth: true; Layout.preferredHeight: 280; radius: 12; color: Qt.rgba(0, 0, 0, 0.40)
                        Flickable {
                            anchors.fill: parent; anchors.margins: 8; contentHeight: dLogTxt.implicitHeight; clip: true
                            Text { id: dLogTxt; width: parent.width; LayoutMirroring.enabled: false; text: netState.fullDiagnosticsText; color: "#93C5FD"; font.family: "Consolas"; font.pixelSize: 10; wrapMode: Text.Wrap }
                        }
                    }
                }
            }
        }
    }
}
