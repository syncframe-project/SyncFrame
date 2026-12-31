import QtQuick
import QtQuick.Controls
import QtQuick.Layouts

LuminaMorphSheet {
    id: root
    signal closeRequested()
    targetWidth: 620
    targetHeight: Math.min(parent ? parent.height - 108 : 660, hubCol.implicitHeight + 32)

    onOpenChanged: { if (open) netState.startDiscovery(); }

    Connections {
        target: netState
        function onStateChanged() {
            if (netState.detectedWifiIp.length > 0 && ipField.text.trim().length === 0) {
                ipField.text = netState.detectedWifiIp;
                portField.text = "5555";
            }
        }
    }

    Flickable {
        anchors.fill: parent; contentHeight: hubCol.implicitHeight; clip: true; boundsBehavior: Flickable.StopAtBounds
        ColumnLayout {
            id: hubCol; width: parent.width; spacing: 10

            // Header
            RowLayout {
                Layout.fillWidth: true
                ColumnLayout {
                    spacing: 2; Layout.fillWidth: true
                    Text { text: appState.isRtl ? "مرکز اتصال بومی (USB / Wi-Fi) و دیمن گوشی — فاز ۲" : "Native Connectivity & Android Daemon Hub (Phase 2)"; color: root.theme.textPrimary; font.family: root.theme.fontFamily; font.pixelSize: 14; font.weight: Font.Bold }
                    Text { text: netState.statusMessage + (netState.isConnected ? ("  •  " + netState.latencyMs + " ms") : ""); color: netState.isConnected ? "#6EE7B7" : root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 11; elide: Text.ElideRight; Layout.fillWidth: true }
                }
                LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: "✕"; onClicked: root.closeRequested() }
            }

            // Clear Guided Instructions Banner (Removes all confusion!)
            Rectangle {
                Layout.fillWidth: true
                Layout.preferredHeight: guideTxt.implicitHeight + 16
                radius: 12
                color: Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.14)
                border.width: 1
                border.color: Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.35)

                Text {
                    id: guideTxt
                    anchors.fill: parent; anchors.margins: 8
                    text: appState.isRtl
                        ? "راهنمای سریع: ۱) ساده‌ترین راه: کابل USB را بزن و دکمه «اتصال USB» را بزن (روی گوشی Allow را تایید کن)، سپس با یک کلیک «فعال‌سازی بی‌سیم ۵۵۵۵» را بزن و کابل را جدا کن! ۲) پس از اتصال، در کادر پایین «نصب و اجرای دیمن» را بزن تا تایپ فارسی و خاموش‌کردن صفحه فعال شود."
                        : "Quick Guide: 1) Easiest path: Plug USB cable -> click 'Connect USB' (tap Allow on phone) -> click 'Enable Wi-Fi 5555' and unplug cable! 2) Once connected, click 'Deploy & Start Daemon' below to enable Persian injection & Panel-Off."
                    color: "#E2E8F0"; font.family: root.theme.fontFamily; font.pixelSize: 11; wrapMode: Text.Wrap
                }
            }

            // Row 1: Discovered USB & Deduplicated mDNS Wi-Fi + QR Card
            RowLayout {
                Layout.fillWidth: true; spacing: 10
                Rectangle {
                    Layout.fillWidth: true; Layout.preferredHeight: 162; radius: 15
                    color: Qt.rgba(0, 0, 0, 0.32); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)
                    ColumnLayout {
                        anchors.fill: parent; anchors.margins: 10; spacing: 6
                        RowLayout {
                            Layout.fillWidth: true
                            Item {
                                width: 20; height: 20
                                Rectangle {
                                    id: radarRing; anchors.centerIn: parent; width: 20; height: 20; radius: 10
                                    color: "transparent"; border.width: 2; border.color: netState.isConnected ? "#10B981" : root.theme.primary; opacity: 0.0; scale: 0.3
                                    ParallelAnimation {
                                        running: netState.isScanning && !appState.reduceMotion && root.open; loops: Animation.Infinite
                                        NumberAnimation { target: radarRing; property: "scale"; from: 0.3; to: 1.25; duration: 1500; easing.type: Easing.OutCubic }
                                        SequentialAnimation {
                                            NumberAnimation { target: radarRing; property: "opacity"; from: 0.0; to: 0.85; duration: 250 }
                                            NumberAnimation { target: radarRing; property: "opacity"; from: 0.85; to: 0.0; duration: 1250 }
                                        }
                                    }
                                }
                                Rectangle { anchors.centerIn: parent; width: 8; height: 8; radius: 4; color: netState.isConnected ? "#10B981" : root.theme.primary }
                            }
                            Text {
                                text: appState.isRtl ? ("گوشی‌های یافت‌شده USB و Wi-Fi (" + (netState.usbDevices.length + netState.discoveredDevices.length) + ")")
                                                     : ("Detected USB & Wi-Fi Devices (" + (netState.usbDevices.length + netState.discoveredDevices.length) + ")")
                                color: root.theme.textPrimary; font.family: root.theme.fontFamily; font.pixelSize: 11; font.weight: Font.DemiBold; Layout.fillWidth: true
                            }
                            LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: appState.isRtl ? "پاک‌سازی و اسکن" : "Reset & Scan"; onClicked: netState.clearAndRescanDiscovery() }
                        }

                        Flickable {
                            Layout.fillWidth: true; Layout.fillHeight: true; contentHeight: devListCol.implicitHeight; clip: true
                            ColumnLayout {
                                id: devListCol; width: parent.width; spacing: 5

                                Text {
                                    visible: netState.discoveredDevices.length === 0 && netState.usbDevices.length === 0
                                    text: appState.isRtl ? "کابل USB را با USB Debugging روشن وصل کن یا Wireless Debugging را روشن کن..." : "Plug USB cable (USB Debugging ON) or enable Wireless Debugging..."
                                    color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 11; wrapMode: Text.Wrap; Layout.fillWidth: true
                                }

                                // CLICKABLE NATIVE WINUSB DEVICES!
                                Repeater {
                                    model: netState.usbDevices
                                    delegate: Rectangle {
                                        required property var modelData
                                        Layout.fillWidth: true; Layout.preferredHeight: 38; radius: 10
                                        color: Qt.rgba(0.06, 0.72, 0.50, 0.16); border.width: 1; border.color: Qt.rgba(0.06, 0.72, 0.50, 0.50)
                                        RowLayout {
                                            anchors.fill: parent; anchors.leftMargin: 8; anchors.rightMargin: 6; spacing: 6
                                            Text { LayoutMirroring.enabled: false; text: "[USB] " + modelData.name + " (" + modelData.serial + ")"; color: "#A7F3D0"; font.family: "Consolas"; font.pixelSize: 10; Layout.fillWidth: true; elide: Text.ElideRight }
                                            LuminaButton {
                                                theme: root.theme; motion: root.motion; compact: true; active: true
                                                text: appState.isRtl ? "اتصال USB" : "Connect USB"
                                                onClicked: netState.connectUsb(modelData.devicePath)
                                            }
                                        }
                                    }
                                }

                                // DEDUPLICATED mDNS WI-FI DEVICES
                                Repeater {
                                    model: netState.discoveredDevices
                                    delegate: Rectangle {
                                        required property var modelData
                                        Layout.fillWidth: true; Layout.preferredHeight: 36; radius: 10
                                        color: Qt.rgba(1, 1, 1, 0.06); border.width: 1; border.color: Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.35)
                                        RowLayout {
                                            anchors.fill: parent; anchors.leftMargin: 8; anchors.rightMargin: 6; spacing: 6
                                            Text { LayoutMirroring.enabled: false; text: (modelData.isPairing ? "[PAIR] " : "[WIFI] ") + modelData.ip + ":" + modelData.port; color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 11; Layout.fillWidth: true; elide: Text.ElideRight }
                                            LuminaButton {
                                                theme: root.theme; motion: root.motion; compact: true
                                                text: appState.isRtl ? "اتصال" : "Connect"
                                                onClicked: { ipField.text = modelData.ip; portField.text = String(modelData.port); netState.connectWireless(modelData.ip, modelData.port); }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }

                // Compact QR & SAS Status Box
                Rectangle {
                    Layout.preferredWidth: 148; Layout.preferredHeight: 162; radius: 15
                    color: Qt.rgba(0, 0, 0, 0.34); border.width: 1; border.color: netState.isConnected ? "#10B981" : Qt.rgba(1, 1, 1, 0.12)
                    ColumnLayout {
                        anchors.fill: parent; anchors.margins: 8; spacing: 4
                        Rectangle {
                            Layout.alignment: Qt.AlignHCenter; Layout.preferredWidth: 96; Layout.preferredHeight: 96; radius: 10
                            color: netState.isConnected ? Qt.rgba(0.06, 0.72, 0.50, 0.20) : "#FFFFFF"; clip: true
                            Image { anchors.fill: parent; anchors.margins: 4; visible: !netState.isConnected; source: "image://sfwall/qr?v=" + netState.qrRevision; fillMode: Image.PreserveAspectFit; smooth: false }
                            Text { anchors.centerIn: parent; visible: netState.isConnected; text: "✓"; color: "#34D399"; font.pixelSize: 44; font.weight: Font.Bold }
                        }
                        Text { Layout.fillWidth: true; horizontalAlignment: Text.AlignHCenter; LayoutMirroring.enabled: false; text: netState.isConnected ? ("SAS " + netState.e2eSasCode) : ("PIN " + netState.qrPairingCode); color: netState.isConnected ? "#6EE7B7" : root.theme.primary; font.family: "Consolas"; font.pixelSize: 10; font.weight: Font.Bold }
                        LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; text: appState.isRtl ? "QR جدید" : "New QR"; onClicked: netState.regeneratePairingQr() }
                    }
                }
            }

            // Row 2: Direct IP:Port Bar + 1-Click Enable Wireless 5555 via USB!
            RowLayout {
                Layout.fillWidth: true; spacing: 6
                TextField {
                    id: ipField; Layout.fillWidth: true; LayoutMirroring.enabled: false
                    placeholderText: appState.isRtl ? "آی‌پی گوشی (مثلاً 192.168.1.99)" : "Phone IP (e.g. 192.168.1.99)"
                    color: "#FFFFFF"; placeholderTextColor: "#7F8BA3"; font.family: "Consolas"; font.pixelSize: 12
                    background: Rectangle { radius: 11; color: Qt.rgba(0, 0, 0, 0.38); border.width: 1; border.color: ipField.activeFocus ? root.theme.primary : Qt.rgba(1, 1, 1, 0.14) }
                }
                TextField {
                    id: portField; Layout.preferredWidth: 74; LayoutMirroring.enabled: false; text: "5555"; placeholderText: "Port"
                    color: "#FFFFFF"; placeholderTextColor: "#7F8BA3"; font.family: "Consolas"; font.pixelSize: 12
                    background: Rectangle { radius: 11; color: Qt.rgba(0, 0, 0, 0.38); border.width: 1; border.color: portField.activeFocus ? root.theme.primary : Qt.rgba(1, 1, 1, 0.14) }
                }
                LuminaButton {
                    visible: netState.isConnected && netState.isUsbActive
                    theme: root.theme; motion: root.motion; compact: true; active: true
                    text: appState.isRtl ? "فعال‌سازی بی‌سیم ۵۵۵۵" : "Enable Wi-Fi 5555"
                    onClicked: netState.enableWirelessFromUsb()
                }
                LuminaButton {
                    theme: root.theme; motion: root.motion; compact: true; active: !netState.isConnected
                    text: netState.isConnected ? (appState.isRtl ? "قطع اتصال" : "Disconnect") : (appState.isRtl ? "اتصال Wi-Fi" : "Connect Wi-Fi")
                    onClicked: {
                        if (netState.isConnected) netState.disconnectDevice();
                        else { var p = parseInt(portField.text); netState.connectWireless(ipField.text, isNaN(p) ? 0 : p); }
                    }
                }
            }

            // Row 3: PHASE 2 CUSTOM ANDROID DAEMON CONTROL CARD (`syncframe-daemon.dex`, UID 2000!)
            Rectangle {
                Layout.fillWidth: true; Layout.preferredHeight: dmnCol.implicitHeight + 20; radius: 14
                color: Qt.rgba(0, 0, 0, 0.36); border.width: 1
                border.color: netState.daemonRunning ? "#10B981" : Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.32)

                ColumnLayout {
                    id: dmnCol; anchors.fill: parent; anchors.margins: 10; spacing: 7

                    RowLayout {
                        Layout.fillWidth: true
                        Text {
                            text: appState.isRtl ? "دیمن اختصاصی گوشی — فاز ۲ (syncframe-daemon.dex)" : "Phase 2 Custom Android Daemon (syncframe-daemon.dex)"
                            color: netState.daemonRunning ? "#6EE7B7" : root.theme.primary
                            font.family: root.theme.fontFamily; font.pixelSize: 12; font.weight: Font.Bold; Layout.fillWidth: true
                        }
                        Text {
                            LayoutMirroring.enabled: false
                            text: netState.daemonRunning
                                ? ("UID " + netState.daemonUid + " | " + netState.daemonBattery + "% | " + netState.daemonTempC.toFixed(1) + "C")
                                : (netState.daemonBinaryPresent ? "DEX Ready" : "DEX Missing")
                            color: netState.daemonRunning ? "#6EE7B7" : root.theme.textSecondary
                            font.family: "Consolas"; font.pixelSize: 10
                        }
                    }

                    ColumnLayout {
                        Layout.fillWidth: true; LayoutMirroring.enabled: false; LayoutMirroring.childrenInherit: true; spacing: 2
                        Text { text: "Device  : " + netState.deviceModel + "  |  " + netState.deviceAndroid + "  |  " + netState.deviceSoc; color: root.theme.textPrimary; font.family: "Consolas"; font.pixelSize: 10; horizontalAlignment: Text.AlignLeft; elide: Text.ElideRight; Layout.fillWidth: true }
                        Text { text: "Codecs  : " + netState.daemonCodecs + "  |  Panel: " + (netState.phonePanelOff ? "OFF (Awake)" : "ON"); color: root.theme.textSecondary; font.family: "Consolas"; font.pixelSize: 10; horizontalAlignment: Text.AlignLeft; elide: Text.ElideRight; Layout.fillWidth: true }
                    }

                    RowLayout {
                        Layout.fillWidth: true; spacing: 6
                        LuminaButton {
                            Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: !netState.daemonRunning
                            text: netState.daemonRunning
                                ? (appState.isRtl ? "توقف دیمن و بازگردانی" : "Stop & Restore")
                                : (appState.isRtl ? "نصب و اجرای دیمن (UID 2000)" : "Deploy & Start Daemon")
                            onClicked: { if (netState.daemonRunning) netState.stopDaemon(); else netState.deployAndStartDaemon(); }
                        }
                        LuminaButton {
                            Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true
                            text: appState.isRtl ? "تست تایپ فارسی (گ پ ژ چ)" : "Test Persian Inject"
                            onClicked: netState.testPersianInjection("سلام SyncFrame 2.0 — گ پ ژ چ و نیم‌فاصله!")
                        }
                        LuminaButton {
                            Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: netState.phonePanelOff
                            text: netState.phonePanelOff
                                ? (appState.isRtl ? "روشن کردن صفحه" : "Panel ON")
                                : (appState.isRtl ? "خاموش کردن صفحه" : "Panel OFF")
                            onClicked: netState.togglePhoneScreenOff()
                        }
                    }

                    RowLayout {
                        Layout.fillWidth: true; spacing: 6
                        LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; text: appState.isRtl ? "تست شل بومی" : "Shell Test"; onClicked: netState.runShellTest("getprop ro.product.model && uname -r") }
                        LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; text: appState.isRtl ? "ارسال فایل (SYNC)" : "Push File"; onClicked: netState.pushTestFile() }
                        LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; text: appState.isRtl ? "کپی گزارش امن" : "Copy Safe Diag"; onClicked: netState.copyMaskedDiagnostics() }
                    }

                    Text {
                        visible: netState.lastShellOutput.length > 0
                        LayoutMirroring.enabled: false; horizontalAlignment: Text.AlignLeft
                        text: "> " + netState.lastShellOutput
                        color: "#93C5FD"; font.family: "Consolas"; font.pixelSize: 10; wrapMode: Text.Wrap; Layout.fillWidth: true
                    }
                }
            }
        }
    }
}
