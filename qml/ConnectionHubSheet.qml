import QtQuick
import QtQuick.Controls
import QtQuick.Layouts

LuminaMorphSheet {
    id: root
    signal closeRequested()
    targetWidth: 560
    targetHeight: Math.min(parent ? parent.height - 120 : 620, hubCol.implicitHeight + 32)
    onOpenChanged: { if (open) netState.startDiscovery(); }

    Flickable {
        anchors.fill: parent; contentHeight: hubCol.implicitHeight; clip: true; boundsBehavior: Flickable.StopAtBounds
        ColumnLayout {
            id: hubCol; width: parent.width; spacing: 11

            RowLayout {
                Layout.fillWidth: true
                ColumnLayout {
                    spacing: 2; Layout.fillWidth: true
                    Text { text: appState.isRtl ? "اتصال بومی گوشی و امنیت E2E (فاز ۱)" : "Native Connectivity & E2E Security (Phase 1)"; color: root.theme.textPrimary; font.family: root.theme.fontFamily; font.pixelSize: 14; font.weight: Font.Bold }
                    Text { text: netState.statusMessage + (netState.isConnected ? ("  •  " + netState.latencyMs + " ms") : ""); color: netState.isConnected ? "#6EE7B7" : root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 11; elide: Text.ElideRight; Layout.fillWidth: true }
                }
                LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: "✕"; onClicked: root.closeRequested() }
            }

            RowLayout {
                Layout.fillWidth: true; spacing: 10
                Rectangle {
                    Layout.fillWidth: true; Layout.preferredHeight: 178; radius: 16
                    color: Qt.rgba(0, 0, 0, 0.32); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)
                    ColumnLayout {
                        anchors.fill: parent; anchors.margins: 10; spacing: 7
                        RowLayout {
                            Layout.fillWidth: true
                            Item {
                                width: 22; height: 22
                                Rectangle {
                                    id: radarRing; anchors.centerIn: parent; width: 22; height: 22; radius: 11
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
                                text: appState.isRtl ? ("اسکن خودکار Wi-Fi (mDNS) و USB (" + (netState.discoveredDevices.length + netState.usbDevices.length) + ")")
                                                     : ("Auto mDNS Wi-Fi & WinUSB (" + (netState.discoveredDevices.length + netState.usbDevices.length) + ")")
                                color: root.theme.textPrimary; font.family: root.theme.fontFamily; font.pixelSize: 11; font.weight: Font.DemiBold; Layout.fillWidth: true
                            }
                            LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: appState.isRtl ? "اسکن" : "Scan"; onClicked: netState.startDiscovery() }
                        }

                        Flickable {
                            Layout.fillWidth: true; Layout.fillHeight: true; contentHeight: devListCol.implicitHeight; clip: true
                            ColumnLayout {
                                id: devListCol; width: parent.width; spacing: 5
                                Text {
                                    visible: netState.discoveredDevices.length === 0 && netState.usbDevices.length === 0
                                    text: appState.isRtl ? "Wireless Debugging گوشی را روشن کن یا کابل USB را وصل کن تا خودکار پیدا شود..." : "Enable Wireless Debugging on phone or plug USB cable for zero-adb.exe detection..."
                                    color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 11; wrapMode: Text.Wrap; Layout.fillWidth: true
                                }
                                Repeater {
                                    model: netState.discoveredDevices
                                    delegate: Rectangle {
                                        required property var modelData
                                        Layout.fillWidth: true; Layout.preferredHeight: 34; radius: 10
                                        color: Qt.rgba(1, 1, 1, 0.06); border.width: 1; border.color: Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.35)
                                        RowLayout {
                                            anchors.fill: parent; anchors.leftMargin: 8; anchors.rightMargin: 6
                                            Text { LayoutMirroring.enabled: false; text: (modelData.isPairing ? "[PAIR] " : "[WIFI] ") + modelData.ip + ":" + modelData.port; color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 11; Layout.fillWidth: true; elide: Text.ElideRight }
                                            LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: appState.isRtl ? "اتصال" : "Connect"; onClicked: { ipField.text = modelData.ip; portField.text = String(modelData.port); netState.connectWireless(modelData.ip, modelData.port); } }
                                        }
                                    }
                                }
                                Repeater {
                                    model: netState.usbDevices
                                    delegate: Rectangle {
                                        required property var modelData
                                        Layout.fillWidth: true; Layout.preferredHeight: 32; radius: 10
                                        color: Qt.rgba(0.06, 0.72, 0.50, 0.16); border.width: 1; border.color: Qt.rgba(0.06, 0.72, 0.50, 0.45)
                                        RowLayout {
                                            anchors.fill: parent; anchors.leftMargin: 8; anchors.rightMargin: 8
                                            Text { LayoutMirroring.enabled: false; text: "[USB] " + modelData.name + " (" + modelData.serial + ")"; color: "#A7F3D0"; font.family: "Consolas"; font.pixelSize: 10; Layout.fillWidth: true; elide: Text.ElideRight }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }

                Rectangle {
                    Layout.preferredWidth: 162; Layout.preferredHeight: 178; radius: 16
                    color: Qt.rgba(0, 0, 0, 0.34); border.width: 1; border.color: netState.isConnected ? "#10B981" : Qt.rgba(1, 1, 1, 0.12)
                    ColumnLayout {
                        anchors.fill: parent; anchors.margins: 8; spacing: 5
                        Rectangle {
                            Layout.alignment: Qt.AlignHCenter; Layout.preferredWidth: 112; Layout.preferredHeight: 112; radius: 12
                            color: netState.isConnected ? Qt.rgba(0.06, 0.72, 0.50, 0.20) : "#FFFFFF"; clip: true
                            Image { anchors.fill: parent; anchors.margins: 4; visible: !netState.isConnected; source: "image://sfwall/qr?v=" + netState.qrRevision; fillMode: Image.PreserveAspectFit; smooth: false }
                            Text { anchors.centerIn: parent; visible: netState.isConnected; text: "✓"; color: "#34D399"; font.pixelSize: 52; font.weight: Font.Bold }
                        }
                        Text { Layout.fillWidth: true; horizontalAlignment: Text.AlignHCenter; LayoutMirroring.enabled: false; text: netState.isConnected ? ("SAS: " + netState.e2eSasCode) : ("PIN: " + netState.qrPairingCode); color: netState.isConnected ? "#6EE7B7" : root.theme.primary; font.family: "Consolas"; font.pixelSize: 11; font.weight: Font.Bold }
                        LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; text: appState.isRtl ? "کد QR جدید" : "New QR"; onClicked: netState.regeneratePairingQr() }
                    }
                }
            }

            RowLayout {
                Layout.fillWidth: true; spacing: 6
                TextField {
                    id: ipField; Layout.fillWidth: true; LayoutMirroring.enabled: false
                    placeholderText: appState.isRtl ? "آی‌پی گوشی (مثلاً 192.168.1.50)" : "Phone IP (e.g. 192.168.1.50)"
                    color: "#FFFFFF"; placeholderTextColor: "#7F8BA3"; font.family: "Consolas"; font.pixelSize: 12
                    background: Rectangle { radius: 11; color: Qt.rgba(0, 0, 0, 0.38); border.width: 1; border.color: ipField.activeFocus ? root.theme.primary : Qt.rgba(1, 1, 1, 0.14) }
                }
                TextField {
                    id: portField; Layout.preferredWidth: 84; LayoutMirroring.enabled: false; text: "5555"; placeholderText: "Port"
                    color: "#FFFFFF"; placeholderTextColor: "#7F8BA3"; font.family: "Consolas"; font.pixelSize: 12
                    background: Rectangle { radius: 11; color: Qt.rgba(0, 0, 0, 0.38); border.width: 1; border.color: portField.activeFocus ? root.theme.primary : Qt.rgba(1, 1, 1, 0.14) }
                }
                LuminaButton {
                    theme: root.theme; motion: root.motion; compact: true; active: !netState.isConnected
                    text: netState.isConnected ? (appState.isRtl ? "قطع اتصال" : "Disconnect") : (appState.isRtl ? "اتصال بومی" : "Connect")
                    onClicked: { if (netState.isConnected) netState.disconnectDevice(); else { var p = parseInt(portField.text); netState.connectWireless(ipField.text, isNaN(p) ? 0 : p); } }
                }
            }

            Rectangle {
                Layout.fillWidth: true; Layout.preferredHeight: verCol.implicitHeight + 20; radius: 14
                color: Qt.rgba(0, 0, 0, 0.34); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)
                ColumnLayout {
                    id: verCol; anchors.fill: parent; anchors.margins: 10; spacing: 6
                    RowLayout {
                        Layout.fillWidth: true
                        Text { text: appState.isRtl ? "امنیت E2E و پروفایل دستگاه (بدون adb.exe)" : "E2E Security & Device Profile (Zero adb.exe)"; color: root.theme.primary; font.family: root.theme.fontFamily; font.pixelSize: 11; font.weight: Font.Bold; Layout.fillWidth: true }
                        Text { LayoutMirroring.enabled: false; text: netState.e2eVerified ? ("E2E OK | SAS " + netState.e2eSasCode) : "E2E Pending"; color: "#6EE7B7"; font.family: "Consolas"; font.pixelSize: 10 }
                    }
                    ColumnLayout {
                        Layout.fillWidth: true; LayoutMirroring.enabled: false; LayoutMirroring.childrenInherit: true; spacing: 3
                        Text { text: "ADB RSA-2048 FP : " + netState.adbKeyFingerprint + "  |  Model: " + netState.deviceModel; color: root.theme.textPrimary; font.family: "Consolas"; font.pixelSize: 10; horizontalAlignment: Text.AlignLeft; elide: Text.ElideRight; Layout.fillWidth: true }
                        Text { text: "OS / SoC        : " + netState.deviceAndroid + "  |  " + netState.deviceSoc; color: root.theme.textSecondary; font.family: "Consolas"; font.pixelSize: 10; horizontalAlignment: Text.AlignLeft; elide: Text.ElideRight; Layout.fillWidth: true }
                    }
                    RowLayout {
                        Layout.fillWidth: true; spacing: 6
                        LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; text: appState.isRtl ? "تست شل بومی" : "Test Native Shell"; onClicked: netState.runShellTest("getprop ro.product.model && uname -r") }
                        LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; text: appState.isRtl ? "ارسال فایل تست (SYNC)" : "Push Test File"; onClicked: netState.pushTestFile() }
                        LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; text: appState.isRtl ? "کپی گزارش امن" : "Copy Safe Diag"; onClicked: netState.copyMaskedDiagnostics() }
                    }
                    Text { visible: netState.lastShellOutput.length > 0; LayoutMirroring.enabled: false; horizontalAlignment: Text.AlignLeft; text: "> " + netState.lastShellOutput; color: "#93C5FD"; font.family: "Consolas"; font.pixelSize: 10; wrapMode: Text.Wrap; Layout.fillWidth: true }
                }
            }
        }
    }
}
