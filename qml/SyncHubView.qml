import QtQuick
import QtQuick.Controls
import QtQuick.Layouts

Item {
    id: root
    required property Item backdropTarget
    required property var sharedBackdrop
    required property var theme
    required property var motion
    property bool active: false
    property int hubTab: 0

    signal exitSyncHubRequested()
    signal openConnectSettings()

    visible: opacity > 0.015
    opacity: active ? 1.0 : 0.0
    Behavior on opacity { NumberAnimation { duration: root.motion.opticalFadeMs; easing.type: Easing.OutCubic } }

    onActiveChanged: {
        if (active && netState.isConnected) {
            if (syncState.fileEntries.length === 0) syncState.listPhoneDirectory("/sdcard");
            syncState.inspectPcClipboard();
        }
    }

    Item {
        anchors.centerIn: parent
        width: Math.min(parent.width - 52, 980)
        height: Math.min(parent.height - 36, 630)

        LuminaSurface {
            anchors.fill: parent
            backdropTarget: root.backdropTarget; sharedBackdrop: root.sharedBackdrop; theme: root.theme
            radius: root.theme.isLiquidGlass ? 24 : 28; accentColor: root.theme.primary
        }

        ColumnLayout {
            anchors.fill: parent; anchors.margins: 20; spacing: 12

            // Header
            RowLayout {
                Layout.fillWidth: true; spacing: 10
                LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconGlyph: "⌂"; text: appState.isRtl ? "خانه" : "Home"; onClicked: root.exitSyncHubRequested() }
                Text {
                    text: appState.isRtl ? "مرکز سینک و Continuity — فاز ۴" : "Sync Hub & Continuity — Phase 4"
                    color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 16; font.weight: Font.Bold
                    Layout.fillWidth: true
                }
                Text {
                    LayoutMirroring.enabled: false
                    text: netState.isConnected ? (netState.deviceModel + " • " + netState.daemonBattery + "%") : "Disconnected"
                    color: netState.isConnected ? "#6EE7B7" : "#FCD34D"
                    font.family: "Consolas"; font.pixelSize: 11
                }
                LuminaButton {
                    visible: !netState.isConnected
                    theme: root.theme; motion: root.motion; compact: true; active: true
                    text: appState.isRtl ? "اتصال گوشی" : "Connect"
                    onClicked: root.openConnectSettings()
                }
            }

            // Elastic 4-Tab Sliding Pill Bar
            SlidingPillToggle {
                Layout.fillWidth: true; theme: root.theme; motion: root.motion
                options: appState.isRtl
                    ? ["فایل‌اکسپلورر بومی", "سینی SuperHub", "کلیپ‌بورد و کد OTP", "اعلان و کنترل سریع"]
                    : ["File Explorer", "SuperHub Tray", "Clipboard & OTP", "Notifications & Quick"]
                selectedIndex: root.hubTab
                onSelected: function(idx) {
                    root.hubTab = idx;
                    if (idx === 0 && netState.isConnected && syncState.fileEntries.length === 0) syncState.listPhoneDirectory("/sdcard");
                    if (idx === 3 && netState.isConnected) syncState.refreshNotifications();
                }
            }

            // Live Auto-Detected OTP Banner (Appears elastically whenever an OTP is found!)
            Rectangle {
                visible: syncState.detectedOtp.length > 0
                Layout.fillWidth: true; Layout.preferredHeight: 44; radius: 13
                color: Qt.rgba(0.06, 0.72, 0.50, 0.20)
                border.width: 1; border.color: "#10B981"

                RowLayout {
                    anchors.fill: parent; anchors.leftMargin: 12; anchors.rightMargin: 8; spacing: 8
                    Text { text: appState.isRtl ? ("کد تایید (OTP) شناسایی شد از " + syncState.detectedOtpSource + ":") : ("OTP detected from " + syncState.detectedOtpSource + ":"); color: "#D1FAE5"; font.family: root.theme.fontFamily; font.pixelSize: 12 }
                    Text { LayoutMirroring.enabled: false; text: syncState.detectedOtp; color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 15; font.weight: Font.Bold; Layout.fillWidth: true }
                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; active: true; text: appState.isRtl ? "کپی کد OTP" : "Copy OTP"; onClicked: syncState.copyDetectedOtp() }
                }
            }

            // Tab Content Pager (locked while brightness slider is dragged!)
            SwipeView {
                id: hubPager
                Layout.fillWidth: true; Layout.fillHeight: true; clip: true
                interactive: !phoneBrightSlider.dragging
                currentIndex: root.hubTab
                onCurrentIndexChanged: root.hubTab = currentIndex

                // ---------------- TAB 0: NATIVE PHONE FILE EXPLORER ----------------
                ColumnLayout {
                    spacing: 8
                    RowLayout {
                        Layout.fillWidth: true; spacing: 6
                        LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: "↑"; onClicked: syncState.navigateUp() }
                        LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: "Download"; onClicked: syncState.listPhoneDirectory("/sdcard/Download") }
                        LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: "DCIM"; onClicked: syncState.listPhoneDirectory("/sdcard/DCIM/Camera") }
                        Rectangle {
                            Layout.fillWidth: true; Layout.preferredHeight: 32; radius: 10; color: Qt.rgba(0,0,0,0.34)
                            Text { anchors.verticalCenter: parent.verticalCenter; anchors.left: parent.left; anchors.leftMargin: 10; LayoutMirroring.enabled: false; text: syncState.currentPath; color: "#E2E8F0"; font.family: "Consolas"; font.pixelSize: 11 }
                        }
                        LuminaButton { theme: root.theme; motion: root.motion; compact: true; active: true; text: appState.isRtl ? "آپلود فایل" : "Upload"; onClicked: syncState.uploadFileToCurrentDir() }
                        LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: appState.isRtl ? "بروزرسانی" : "Refresh"; onClicked: syncState.listPhoneDirectory(syncState.currentPath) }
                    }

                    Rectangle {
                        Layout.fillWidth: true; Layout.fillHeight: true; radius: 14
                        color: Qt.rgba(0, 0, 0, 0.30); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)

                        ListView {
                            anchors.fill: parent; anchors.margins: 8; clip: true; spacing: 5
                            model: syncState.fileEntries
                            delegate: Rectangle {
                                required property var modelData
                                width: ListView.view.width; height: 38; radius: 10
                                color: fMa.containsMouse ? Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.18) : Qt.rgba(1, 1, 1, 0.04)
                                RowLayout {
                                    anchors.fill: parent; anchors.leftMargin: 10; anchors.rightMargin: 8; spacing: 8
                                    Text { text: modelData.isDir ? "▸" : "•"; color: modelData.isDir ? root.theme.primary : "#94A3B8"; font.pixelSize: 13 }
                                    Text { LayoutMirroring.enabled: false; text: modelData.name; color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 11; Layout.fillWidth: true; elide: Text.ElideRight }
                                    Text { LayoutMirroring.enabled: false; text: modelData.sizeText; color: root.theme.textSecondary; font.family: "Consolas"; font.pixelSize: 10 }
                                    LuminaButton {
                                        visible: !modelData.isDir
                                        theme: root.theme; motion: root.motion; compact: true
                                        text: appState.isRtl ? "دانلود" : "Download"
                                        onClicked: syncState.downloadPhoneFile(modelData.fullPath, modelData.name)
                                    }
                                }
                                MouseArea {
                                    id: fMa; anchors.fill: parent; hoverEnabled: true
                                    enabled: modelData.isDir
                                    cursorShape: modelData.isDir ? Qt.PointingHandCursor : Qt.ArrowCursor
                                    onClicked: syncState.listPhoneDirectory(modelData.fullPath)
                                }
                            }
                        }
                    }

                    Text { LayoutMirroring.enabled: false; text: syncState.transferStatus; color: root.theme.textSecondary; font.family: "Consolas"; font.pixelSize: 10 }
                }

                // ---------------- TAB 1: SUPERHUB SMART TRANSFER TRAY ----------------
                ColumnLayout {
                    spacing: 10
                    RowLayout {
                        Layout.fillWidth: true; spacing: 8
                        LuminaButton { theme: root.theme; motion: root.motion; compact: true; active: true; iconGlyph: "+"; text: appState.isRtl ? "افزودن فایل از ویندوز" : "Add PC File"; onClicked: syncState.addFileToSuperHub() }
                        LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconGlyph: "⧉"; text: appState.isRtl ? "افزودن متن کلیپ‌بورد" : "Add Clipboard Text"; onClicked: syncState.addClipboardTextToSuperHub() }
                        Item { Layout.fillWidth: true }
                        LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: appState.isRtl ? "پاک کردن سینی" : "Clear"; onClicked: syncState.clearSuperHub() }
                        LuminaButton { theme: root.theme; motion: root.motion; compact: true; active: true; text: appState.isRtl ? "ارسال همه به گوشی" : "Send All to Phone"; onClicked: syncState.sendSuperHubToPhone() }
                    }

                    Rectangle {
                        Layout.fillWidth: true; Layout.fillHeight: true; radius: 14
                        color: Qt.rgba(0, 0, 0, 0.30); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)

                        Text {
                            anchors.centerIn: parent
                            visible: syncState.superHubItems.length === 0
                            text: appState.isRtl ? "فایل‌ها و متن‌های خود را اینجا جمع کن و با یک کلیک به گوشی بفرست" : "Collect files & text snippets here and send them all to your phone in 1 click"
                            color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 12
                        }

                        ListView {
                            anchors.fill: parent; anchors.margins: 10; clip: true; spacing: 6
                            model: syncState.superHubItems
                            delegate: Rectangle {
                                required property var modelData
                                required property int index
                                width: ListView.view.width; height: 42; radius: 11
                                color: Qt.rgba(1, 1, 1, 0.06); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)
                                RowLayout {
                                    anchors.fill: parent; anchors.leftMargin: 10; anchors.rightMargin: 8; spacing: 8
                                    Text { text: modelData.kind === "file" ? "[FILE]" : "[TEXT]"; color: root.theme.primary; font.family: "Consolas"; font.pixelSize: 10; font.weight: Font.Bold }
                                    Text { text: modelData.title; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 12; Layout.fillWidth: true; elide: Text.ElideRight }
                                    Text { LayoutMirroring.enabled: false; text: modelData.sizeText; color: root.theme.textSecondary; font.family: "Consolas"; font.pixelSize: 10 }
                                    LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: "✕"; onClicked: syncState.removeSuperHubItem(index) }
                                }
                            }
                        }
                    }
                }

                // ---------------- TAB 2: SECURE CLIPBOARD TUNNEL + OTP GUARD ----------------
                ColumnLayout {
                    spacing: 12
                    Rectangle {
                        Layout.fillWidth: true; Layout.preferredHeight: 120; radius: 15
                        color: Qt.rgba(0, 0, 0, 0.34); border.width: 1
                        border.color: syncState.clipboardIsSensitive ? "#F59E0B" : Qt.rgba(1, 1, 1, 0.12)

                        ColumnLayout {
                            anchors.fill: parent; anchors.margins: 12; spacing: 6
                            RowLayout {
                                Layout.fillWidth: true
                                Text { text: appState.isRtl ? "محتوای فعلی کلیپ‌بورد ویندوز" : "Current Windows Clipboard"; color: root.theme.primary; font.family: root.theme.fontFamily; font.pixelSize: 12; font.weight: Font.Bold; Layout.fillWidth: true }
                                Text { visible: syncState.clipboardIsSensitive; text: "⚠ Sensitive: " + syncState.clipboardGuardReason; color: "#FCD34D"; font.family: "Consolas"; font.pixelSize: 11 }
                            }
                            Text {
                                Layout.fillWidth: true; Layout.fillHeight: true; wrapMode: Text.Wrap
                                text: syncState.clipboardPreview.length > 0 ? syncState.clipboardPreview : (appState.isRtl ? "(کلیپ‌بورد خالی است)" : "(Clipboard empty)")
                                color: "#E2E8F0"; font.family: "Consolas"; font.pixelSize: 12
                            }
                        }
                    }

                    RowLayout {
                        Layout.fillWidth: true; spacing: 8
                        LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; active: true; text: appState.isRtl ? "ارسال کلیپ‌بورد به گوشی" : "Push Clipboard to Phone"; onClicked: syncState.pushPcClipboardToPhone() }
                        LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; text: appState.isRtl ? "بررسی مجدد و اسکن OTP" : "Re-scan OTP"; onClicked: syncState.inspectPcClipboard() }
                        LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; text: appState.isRtl ? "پاک‌سازی امن کلیپ‌بورد" : "Secure Clear"; onClicked: syncState.clearSensitiveClipboardNow() }
                    }
                    Item { Layout.fillHeight: true }
                }

                // ---------------- TAB 3: LIVE NOTIFICATIONS & PHONE QUICK CONTROLS ----------------
                RowLayout {
                    spacing: 12

                    // Notifications List (Left/Main)
                    Rectangle {
                        Layout.fillWidth: true; Layout.fillHeight: true; radius: 15
                        color: Qt.rgba(0, 0, 0, 0.30); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)
                        ColumnLayout {
                            anchors.fill: parent; anchors.margins: 10; spacing: 8
                            RowLayout {
                                Layout.fillWidth: true
                                Text { text: appState.isRtl ? ("اعلان‌های زنده گوشی (" + syncState.notifications.length + ")") : ("Phone Notifications (" + syncState.notifications.length + ")"); color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 12; font.weight: Font.Bold; Layout.fillWidth: true }
                                LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: appState.isRtl ? "دریافت اعلان‌ها" : "Refresh"; onClicked: syncState.refreshNotifications() }
                            }
                            ListView {
                                Layout.fillWidth: true; Layout.fillHeight: true; clip: true; spacing: 6
                                model: syncState.notifications
                                delegate: Rectangle {
                                    required property var modelData
                                    width: ListView.view.width; height: 54; radius: 11
                                    color: Qt.rgba(1, 1, 1, 0.05); border.width: 1; border.color: modelData.otp.length > 0 ? "#10B981" : Qt.rgba(1, 1, 1, 0.08)
                                    ColumnLayout {
                                        anchors.fill: parent; anchors.margins: 8; spacing: 2
                                        RowLayout {
                                            Layout.fillWidth: true
                                            Text { text: modelData.title.length > 0 ? modelData.title : modelData.pkg; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 11; font.weight: Font.Bold; Layout.fillWidth: true; elide: Text.ElideRight }
                                            Text { visible: modelData.otp.length > 0; LayoutMirroring.enabled: false; text: "OTP: " + modelData.otp; color: "#6EE7B7"; font.family: "Consolas"; font.pixelSize: 11; font.weight: Font.Bold }
                                        }
                                        Text { text: modelData.text; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 10; Layout.fillWidth: true; elide: Text.ElideRight }
                                    }
                                }
                            }
                        }
                    }

                    // Phone Quick Controls Panel (Right)
                    Rectangle {
                        Layout.preferredWidth: 270; Layout.fillHeight: true; radius: 15
                        color: Qt.rgba(0, 0, 0, 0.34); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)
                        ColumnLayout {
                            anchors.fill: parent; anchors.margins: 12; spacing: 10
                            Text { text: appState.isRtl ? "کنترل سریع و باتری گوشی" : "Phone Quick Controls"; color: root.theme.primary; font.family: root.theme.fontFamily; font.pixelSize: 12; font.weight: Font.Bold }

                            Rectangle {
                                Layout.fillWidth: true; Layout.preferredHeight: 46; radius: 11; color: Qt.rgba(1, 1, 1, 0.05)
                                RowLayout {
                                    anchors.fill: parent; anchors.margins: 10
                                    Text { LayoutMirroring.enabled: false; text: "Battery: " + netState.daemonBattery + "%"; color: "#6EE7B7"; font.family: "Consolas"; font.pixelSize: 12; font.weight: Font.Bold; Layout.fillWidth: true }
                                    Text { LayoutMirroring.enabled: false; text: netState.daemonTempC.toFixed(1) + " °C"; color: "#93C5FD"; font.family: "Consolas"; font.pixelSize: 12 }
                                }
                            }

                            ColumnLayout {
                                Layout.fillWidth: true; spacing: 4
                                RowLayout {
                                    Layout.fillWidth: true
                                    Text { text: appState.isRtl ? "روشنایی صفحه گوشی" : "Phone Brightness"; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 11; Layout.fillWidth: true }
                                    Text { LayoutMirroring.enabled: false; text: Math.round(syncState.phoneBrightness * 100 / 255) + "%"; color: root.theme.primary; font.family: "Consolas"; font.pixelSize: 11 }
                                }
                                LuminaSlider {
                                    id: phoneBrightSlider
                                    Layout.fillWidth: true; theme: root.theme; motion: root.motion
                                    from: 10; to: 255; value: syncState.phoneBrightness
                                    onMoved: function(v) { syncState.phoneBrightness = Math.round(v); }
                                }
                            }

                            RowLayout {
                                Layout.fillWidth: true; spacing: 6
                                LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: syncState.phoneWifiOn; text: "Wi-Fi"; onClicked: syncState.togglePhoneWifi() }
                                LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: syncState.phoneDndOn; text: "DND"; onClicked: syncState.togglePhoneDnd() }
                            }
                            RowLayout {
                                Layout.fillWidth: true; spacing: 6
                                LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; text: "Vol -"; onClicked: syncState.sendPhoneVolumeKey(25) }
                                LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; text: "Mute"; onClicked: syncState.sendPhoneVolumeKey(164) }
                                LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; text: "Vol +"; onClicked: syncState.sendPhoneVolumeKey(24) }
                            }
                            Item { Layout.fillHeight: true }
                        }
                    }
                }
            }
        }
    }
}
