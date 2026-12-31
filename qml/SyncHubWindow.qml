import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import QtQuick.Window

Window {
    id: win
    width: 468; height: 610
    minimumWidth: 420; minimumHeight: 520
    visible: true
    color: "transparent"
    title: "SyncFrame 2.0 — Sync Hub"
    flags: Qt.Window | Qt.FramelessWindowHint

    property int hubTab: 0
    signal closedRequested()
    signal openConnectRequested(int screenX, int screenY)

    Component.onCompleted: {
        appState.registerGlassWindow(win, true);
        syncState.inspectPcClipboard();
        if (netState.isConnected && syncState.fileEntries.length === 0) {
            syncState.listPhoneDirectory("/sdcard");
        }
    }
    onClosing: closedRequested()

    LuminaTheme { id: lumina }
    LuminaMotion { id: luminaMotion }

    AcrylicShell {
        anchors.fill: parent
        theme: lumina
        LayoutMirroring.enabled: appState.isRtl
        LayoutMirroring.childrenInherit: true

        // REAL WINDOWS DRAG & DROP ANYWHERE ON THE COMPACT SYNC HUB WINDOW!
        DropArea {
            id: fileDropArea
            anchors.fill: parent
            onDropped: function(drop) {
                if (drop.hasUrls) {
                    var directUpload = (win.hubTab === 0);
                    syncState.addDroppedUrls(drop.urls, directUpload);
                }
            }
        }

        ColumnLayout {
            anchors.fill: parent
            anchors.margins: 14
            spacing: 10

            // Compact Draggable Header
            Item {
                Layout.fillWidth: true; Layout.preferredHeight: 32
                MouseArea { anchors.fill: parent; onPressed: win.startSystemMove() }
                RowLayout {
                    anchors.fill: parent; spacing: 8
                    Text { text: "⇄"; color: lumina.primary; font.pixelSize: 16; font.weight: Font.Bold }
                    Text { text: appState.isRtl ? "سینک و SuperHub" : "Sync Hub"; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 14; font.weight: Font.Bold; Layout.fillWidth: true }
                    Rectangle {
                        implicitWidth: batTxt.implicitWidth + 14; implicitHeight: 22; radius: 11
                        color: Qt.rgba(0.06, 0.72, 0.50, 0.18)
                        Text { id: batTxt; anchors.centerIn: parent; LayoutMirroring.enabled: false; text: netState.isConnected ? (netState.daemonBattery + "% • " + netState.daemonTempC.toFixed(0) + "°C") : "Offline"; color: netState.isConnected ? "#6EE7B7" : "#FCD34D"; font.family: "Consolas"; font.pixelSize: 10 }
                    }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; text: "—"; onClicked: win.showMinimized() }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; text: "✕"; onClicked: win.close() }
                }
            }

            // 4-Tab Compact Sliding Pill
            SlidingPillToggle {
                Layout.fillWidth: true; theme: lumina; motion: luminaMotion
                options: appState.isRtl ? ["فایل‌ها", "SuperHub", "کلیپ‌بورد", "اعلان/کنترل"] : ["Files", "SuperHub", "Clipboard", "Notifs"]
                selectedIndex: win.hubTab
                onSelected: function(idx) {
                    win.hubTab = idx;
                    syncPager.setCurrentIndex(idx);
                    if (idx === 0 && netState.isConnected && syncState.fileEntries.length === 0) syncState.listPhoneDirectory("/sdcard");
                    if (idx === 3 && netState.isConnected) syncState.refreshNotifications();
                }
            }

            // Live 1-Click OTP Banner
            Rectangle {
                visible: syncState.detectedOtp.length > 0
                Layout.fillWidth: true; Layout.preferredHeight: 38; radius: 12
                color: Qt.rgba(0.06, 0.72, 0.50, 0.22); border.width: 1; border.color: "#10B981"
                RowLayout {
                    anchors.fill: parent; anchors.leftMargin: 10; anchors.rightMargin: 6; spacing: 6
                    Text { LayoutMirroring.enabled: false; text: "OTP: " + syncState.detectedOtp; color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 13; font.weight: Font.Bold; Layout.fillWidth: true }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; active: true; text: appState.isRtl ? "کپی" : "Copy"; onClicked: syncState.copyDetectedOtp() }
                }
            }

            // Live 64KB Streaming Progress Bar (Liquid Monet Gradient!)
            Rectangle {
                visible: syncState.isTransferring
                Layout.fillWidth: true; Layout.preferredHeight: 8; radius: 4
                color: Qt.rgba(1, 1, 1, 0.12); clip: true
                Rectangle {
                    anchors.left: parent.left; anchors.top: parent.top; anchors.bottom: parent.bottom
                    width: Math.max(8, parent.width * syncState.transferProgress); radius: 4
                    gradient: Gradient { orientation: Gradient.Horizontal; GradientStop { position: 0.0; color: lumina.primary } GradientStop { position: 1.0; color: lumina.secondary } }
                    Behavior on width { NumberAnimation { duration: 120 } }
                }
            }

            // SwipeView Content
            SwipeView {
                id: syncPager
                Layout.fillWidth: true; Layout.fillHeight: true; clip: true
                interactive: !hubBrightSlider.dragging
                onCurrentIndexChanged: win.hubTab = currentIndex

                // TAB 0: NATIVE PHONE FILES (Supports Drag & Drop directly from Explorer!)
                ColumnLayout {
                    spacing: 7
                    RowLayout {
                        Layout.fillWidth: true; spacing: 5
                        LuminaButton { theme: lumina; motion: luminaMotion; compact: true; text: "↑"; onClicked: syncState.navigateUp() }
                        LuminaButton { theme: lumina; motion: luminaMotion; compact: true; text: "DL"; onClicked: syncState.listPhoneDirectory("/sdcard/Download") }
                        LuminaButton { theme: lumina; motion: luminaMotion; compact: true; text: "DCIM"; onClicked: syncState.listPhoneDirectory("/sdcard/DCIM/Camera") }
                        LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; active: true; text: appState.isRtl ? "آپلود فایل" : "Upload"; onClicked: syncState.uploadFileToCurrentDir() }
                        LuminaButton { theme: lumina; motion: luminaMotion; compact: true; text: "↻"; onClicked: syncState.listPhoneDirectory(syncState.currentPath) }
                    }
                    Text { LayoutMirroring.enabled: false; text: syncState.currentPath; color: lumina.primary; font.family: "Consolas"; font.pixelSize: 10; elide: Text.ElideLeft; Layout.fillWidth: true }
                    Rectangle {
                        Layout.fillWidth: true; Layout.fillHeight: true; radius: 13
                        color: Qt.rgba(0, 0, 0, 0.28); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)
                        ListView {
                            anchors.fill: parent; anchors.margins: 6; clip: true; spacing: 4
                            model: syncState.fileEntries
                            delegate: Rectangle {
                                required property var modelData
                                width: ListView.view.width; height: 36; radius: 9
                                color: fMa.containsMouse ? Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.18) : Qt.rgba(1, 1, 1, 0.04)
                                RowLayout {
                                    anchors.fill: parent; anchors.leftMargin: 8; anchors.rightMargin: 6; spacing: 6
                                    Text { text: modelData.isDir ? "▸" : "•"; color: modelData.isDir ? lumina.primary : "#94A3B8"; font.pixelSize: 12 }
                                    Text { LayoutMirroring.enabled: false; text: modelData.name; color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 11; Layout.fillWidth: true; elide: Text.ElideRight }
                                    Text { LayoutMirroring.enabled: false; text: modelData.sizeText; color: lumina.textSecondary; font.family: "Consolas"; font.pixelSize: 9 }
                                    LuminaButton { visible: !modelData.isDir; theme: lumina; motion: luminaMotion; compact: true; text: "↓"; onClicked: syncState.downloadPhoneFile(modelData.fullPath, modelData.name) }
                                }
                                MouseArea { id: fMa; anchors.fill: parent; hoverEnabled: true; enabled: modelData.isDir; cursorShape: modelData.isDir ? Qt.PointingHandCursor : Qt.ArrowCursor; onClicked: syncState.listPhoneDirectory(modelData.fullPath) }
                            }
                        }
                    }
                    Text { LayoutMirroring.enabled: false; text: syncState.transferStatus; color: lumina.textSecondary; font.family: "Consolas"; font.pixelSize: 10; elide: Text.ElideRight; Layout.fillWidth: true }
                }

                // TAB 1: SUPERHUB DRAG & DROP TRAY
                ColumnLayout {
                    spacing: 8
                    RowLayout {
                        Layout.fillWidth: true; spacing: 6
                        LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; iconGlyph: "+"; text: appState.isRtl ? "افزودن فایل" : "Add File"; onClicked: syncState.addFileToSuperHub() }
                        LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; iconGlyph: "⧉"; text: appState.isRtl ? "متن کلیپ‌بورد" : "Clipboard"; onClicked: syncState.addClipboardTextToSuperHub() }
                    }
                    Rectangle {
                        Layout.fillWidth: true; Layout.fillHeight: true; radius: 13
                        color: Qt.rgba(0, 0, 0, 0.28); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)
                        Text {
                            anchors.centerIn: parent; width: parent.width - 32; horizontalAlignment: Text.AlignHCenter; wrapMode: Text.Wrap
                            visible: syncState.superHubItems.length === 0
                            text: appState.isRtl ? "فایل‌ها را مستقیم از دسکتاپ یا پوشه ویندوز بکش و اینجا رها کن (Drag & Drop)" : "Drag & Drop files directly from Windows Desktop/Explorer here"
                            color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 11
                        }
                        ListView {
                            anchors.fill: parent; anchors.margins: 8; clip: true; spacing: 5
                            model: syncState.superHubItems
                            delegate: Rectangle {
                                required property var modelData
                                required property int index
                                width: ListView.view.width; height: 38; radius: 10
                                color: Qt.rgba(1, 1, 1, 0.06)
                                RowLayout {
                                    anchors.fill: parent; anchors.leftMargin: 8; anchors.rightMargin: 6; spacing: 6
                                    Text { text: modelData.kind === "file" ? "[F]" : "[T]"; color: lumina.primary; font.family: "Consolas"; font.pixelSize: 10; font.weight: Font.Bold }
                                    Text { text: modelData.title; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 11; Layout.fillWidth: true; elide: Text.ElideRight }
                                    Text { LayoutMirroring.enabled: false; text: modelData.sizeText; color: lumina.textSecondary; font.family: "Consolas"; font.pixelSize: 9 }
                                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; text: "✕"; onClicked: syncState.removeSuperHubItem(index) }
                                }
                            }
                        }
                    }
                    RowLayout {
                        Layout.fillWidth: true; spacing: 6
                        LuminaButton { theme: lumina; motion: luminaMotion; compact: true; text: appState.isRtl ? "پاک" : "Clear"; onClicked: syncState.clearSuperHub() }
                        LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; active: true; text: appState.isRtl ? "ارسال جریانی همه به گوشی" : "Stream All to Phone"; onClicked: syncState.sendSuperHubToPhone() }
                    }
                }

                // TAB 2: CLIPBOARD & OTP GUARD
                ColumnLayout {
                    spacing: 10
                    Rectangle {
                        Layout.fillWidth: true; Layout.preferredHeight: 130; radius: 13
                        color: Qt.rgba(0, 0, 0, 0.30); border.width: 1; border.color: syncState.clipboardIsSensitive ? "#F59E0B" : Qt.rgba(1, 1, 1, 0.12)
                        ColumnLayout {
                            anchors.fill: parent; anchors.margins: 10; spacing: 6
                            RowLayout {
                                Layout.fillWidth: true
                                Text { text: appState.isRtl ? "کلیپ‌بورد ویندوز" : "Windows Clipboard"; color: lumina.primary; font.family: lumina.fontFamily; font.pixelSize: 11; font.weight: Font.Bold; Layout.fillWidth: true }
                                Text { visible: syncState.clipboardIsSensitive; text: "⚠ " + syncState.clipboardGuardReason; color: "#FCD34D"; font.family: "Consolas"; font.pixelSize: 10 }
                            }
                            Text { Layout.fillWidth: true; Layout.fillHeight: true; wrapMode: Text.Wrap; text: syncState.clipboardPreview.length > 0 ? syncState.clipboardPreview : "(Empty)"; color: "#E2E8F0"; font.family: "Consolas"; font.pixelSize: 11 }
                        }
                    }
                    LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; active: true; text: appState.isRtl ? "ارسال کلیپ‌بورد به گوشی" : "Push Clipboard to Phone"; onClicked: syncState.pushPcClipboardToPhone() }
                    RowLayout {
                        Layout.fillWidth: true; spacing: 6
                        LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; text: appState.isRtl ? "اسکن مجدد OTP" : "Scan OTP"; onClicked: syncState.inspectPcClipboard() }
                        LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; text: appState.isRtl ? "پاک‌سازی امن" : "Secure Clear"; onClicked: syncState.clearSensitiveClipboardNow() }
                    }
                    Item { Layout.fillHeight: true }
                }

                // TAB 3: NOTIFICATIONS & PHONE QUICK CONTROLS
                ColumnLayout {
                    spacing: 8
                    RowLayout {
                        Layout.fillWidth: true; spacing: 6
                        LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; active: syncState.phoneWifiOn; text: "Wi-Fi"; onClicked: syncState.togglePhoneWifi() }
                        LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; active: syncState.phoneDndOn; text: "DND"; onClicked: syncState.togglePhoneDnd() }
                        LuminaButton { theme: lumina; motion: luminaMotion; compact: true; text: "−"; onClicked: syncState.sendPhoneVolumeKey(25) }
                        LuminaButton { theme: lumina; motion: luminaMotion; compact: true; text: "+"; onClicked: syncState.sendPhoneVolumeKey(24) }
                        LuminaButton { theme: lumina; motion: luminaMotion; compact: true; text: "↻"; onClicked: syncState.refreshNotifications() }
                    }
                    RowLayout {
                        Layout.fillWidth: true; spacing: 6
                        Text { text: appState.isRtl ? "روشنایی:" : "Bright:"; color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 11 }
                        LuminaSlider { id: hubBrightSlider; Layout.fillWidth: true; theme: lumina; motion: luminaMotion; from: 10; to: 255; value: syncState.phoneBrightness; onMoved: function(v) { syncState.phoneBrightness = Math.round(v); } }
                    }
                    Rectangle {
                        Layout.fillWidth: true; Layout.fillHeight: true; radius: 13
                        color: Qt.rgba(0, 0, 0, 0.28); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)
                        ListView {
                            anchors.fill: parent; anchors.margins: 6; clip: true; spacing: 5
                            model: syncState.notifications
                            delegate: Rectangle {
                                required property var modelData
                                width: ListView.view.width; height: 50; radius: 10
                                color: Qt.rgba(1, 1, 1, 0.05); border.width: 1; border.color: modelData.otp.length > 0 ? "#10B981" : Qt.rgba(1, 1, 1, 0.08)
                                ColumnLayout {
                                    anchors.fill: parent; anchors.margins: 7; spacing: 2
                                    RowLayout {
                                        Layout.fillWidth: true
                                        Text { text: modelData.title.length > 0 ? modelData.title : modelData.pkg; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 11; font.weight: Font.Bold; Layout.fillWidth: true; elide: Text.ElideRight }
                                        Text { visible: modelData.otp.length > 0; LayoutMirroring.enabled: false; text: "OTP: " + modelData.otp; color: "#6EE7B7"; font.family: "Consolas"; font.pixelSize: 10; font.weight: Font.Bold }
                                    }
                                    Text { text: modelData.text; color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 10; Layout.fillWidth: true; elide: Text.ElideRight }
                                }
                            }
                        }
                    }
                }
            }
        }

        // Elastic Glowing Drop Overlay when user drags files from Windows Desktop/Explorer!
        Rectangle {
            anchors.fill: parent; anchors.margins: 6; radius: 14
            visible: fileDropArea.containsDrag
            color: Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.24)
            border.width: 2; border.color: lumina.primary
            Text {
                anchors.centerIn: parent
                text: appState.isRtl
                    ? (win.hubTab === 0 ? "فایل را رها کن تا مستقیم آپلود شود!" : "فایل را رها کن تا به SuperHub اضافه شود!")
                    : (win.hubTab === 0 ? "Drop to Upload Directly!" : "Drop to Add to SuperHub!")
                color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 15; font.weight: Font.Bold
            }
        }

        MouseArea { anchors.right: parent.right; anchors.bottom: parent.bottom; width: 14; height: 14; cursorShape: Qt.SizeFDiagCursor; onPressed: win.startSystemResize(Qt.RightEdge | Qt.BottomEdge) }
    }
}
