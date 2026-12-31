import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import QtQuick.Window

Window {
    id: win
    width: 660; height: 540
    minimumWidth: 540; minimumHeight: 440
    visible: false
    color: "transparent"
    title: "SyncFrame 2.0 — Files (Drag & Drop)"
    flags: Qt.Window | Qt.FramelessWindowHint

    function openExplorer() {
        win.show();
        win.raise();
        win.requestActivate();
        appState.registerGlassWindow(win, true);
        if (syncState.fileEntries.length === 0) syncState.listPhoneDirectory("/sdcard");
    }

    onVisibleChanged: {
        if (visible) appState.registerGlassWindow(win, true);
    }

    LuminaTheme { id: lumina }
    LuminaMotion { id: luminaMotion }

    AcrylicShell {
        anchors.fill: parent
        theme: lumina
        LayoutMirroring.enabled: appState.isRtl
        LayoutMirroring.childrenInherit: true

        ColumnLayout {
            anchors.fill: parent; anchors.margins: 14; spacing: 10

            // Header
            Item {
                Layout.fillWidth: true; Layout.preferredHeight: 32
                MouseArea { anchors.fill: parent; onPressed: win.startSystemMove() }
                RowLayout {
                    anchors.fill: parent; spacing: 8
                    Text { text: "▤"; color: lumina.primary; font.pixelSize: 16; font.weight: Font.Bold }
                    Text { text: appState.isRtl ? "مدیریت فایل گوشی (Drag & Drop) و SuperHub" : "Phone File Explorer (Drag & Drop) & SuperHub"; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 13; font.weight: Font.Bold; Layout.fillWidth: true }
                    Rectangle {
                        implicitWidth: modeChip.implicitWidth + 12; implicitHeight: 20; radius: 10
                        color: netState.companionOnline ? Qt.rgba(0.06, 0.72, 0.50, 0.25) : Qt.rgba(1, 1, 1, 0.08)
                        Text { id: modeChip; anchors.centerIn: parent; text: netState.companionOnline ? "Direct TCP" : "ADB Sync"; color: netState.companionOnline ? "#6EE7B7" : "#CBD5E1"; font.family: "Consolas"; font.pixelSize: 10 }
                    }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; text: "✕"; onClicked: win.hide() }
                }
            }

            // Navigation & Quick Folder Shortcuts
            RowLayout {
                Layout.fillWidth: true; spacing: 6
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; text: "↑"; onClicked: syncState.navigateUp() }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 56; text: "sdcard"; onClicked: syncState.listPhoneDirectory("/sdcard") }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 74; text: "Download"; onClicked: syncState.listPhoneDirectory("/sdcard/Download") }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 54; text: "DCIM"; onClicked: syncState.listPhoneDirectory("/sdcard/DCIM/Camera") }
                Rectangle {
                    Layout.fillWidth: true; Layout.preferredHeight: 32; radius: 10; color: Qt.rgba(0, 0, 0, 0.30)
                    Text { anchors.verticalCenter: parent.verticalCenter; anchors.left: parent.left; anchors.right: parent.right; anchors.margins: 8; LayoutMirroring.enabled: false; text: syncState.currentPath; color: "#E2E8F0"; font.family: "Consolas"; font.pixelSize: 11; elide: Text.ElideLeft }
                }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; active: true; text: appState.isRtl ? "آپلود" : "Upload"; onClicked: syncState.uploadFileToCurrentDir() }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; text: "↻"; onClicked: syncState.listPhoneDirectory(syncState.currentPath) }
            }

            // Live 64KB Streaming Progress Bar
            Rectangle {
                visible: syncState.isTransferring
                Layout.fillWidth: true; Layout.preferredHeight: 7; radius: 4; color: Qt.rgba(1, 1, 1, 0.12); clip: true
                Rectangle {
                    anchors.left: parent.left; anchors.top: parent.top; anchors.bottom: parent.bottom
                    width: Math.max(8, parent.width * syncState.transferProgress); radius: 4
                    gradient: Gradient { orientation: Gradient.Horizontal; GradientStop { position: 0.0; color: lumina.primary } GradientStop { position: 1.0; color: lumina.secondary } }
                    Behavior on width { NumberAnimation { duration: 100 } }
                }
            }

            // Split Main Area: Phone Files List + Right SuperHub Drop Tray
            RowLayout {
                Layout.fillWidth: true; Layout.fillHeight: true; spacing: 10

                // Phone File List
                Rectangle {
                    Layout.fillWidth: true; Layout.fillHeight: true; radius: 14
                    color: Qt.rgba(0, 0, 0, 0.26); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)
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
                                Rectangle {
                                    visible: !modelData.isDir
                                    width: 28; height: 28; radius: 14
                                    color: drgMa.containsMouse ? lumina.primaryContainer : Qt.rgba(1, 1, 1, 0.06)
                                    Text { anchors.centerIn: parent; text: "⋮⋮"; color: "#CBD5E1"; font.pixelSize: 11 }
                                    ToolTip.visible: drgMa.containsMouse
                                    ToolTip.delay: 150
                                    ToolTip.text: appState.isRtl ? "بکش و روی دسکتاپ ویندوز رها کن!" : "Drag out to Windows Desktop/Explorer"
                                    MouseArea {
                                        id: drgMa; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.OpenHandCursor
                                        property real startX: 0; property real startY: 0; property bool fired: false
                                        onPressed: function(mouse) { startX = mouse.x; startY = mouse.y; fired = false; }
                                        onPositionChanged: function(mouse) {
                                            if (pressed && !fired && (Math.abs(mouse.x - startX) > 6 || Math.abs(mouse.y - startY) > 6)) {
                                                fired = true;
                                                syncState.startDragOutPhoneFile(modelData.fullPath, modelData.name);
                                            }
                                        }
                                    }
                                }
                                LuminaButton { visible: !modelData.isDir; theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; text: "↓"; onClicked: syncState.downloadPhoneFile(modelData.fullPath, modelData.name) }
                            }
                            MouseArea { id: fMa; anchors.fill: parent; hoverEnabled: true; enabled: modelData.isDir; cursorShape: modelData.isDir ? Qt.PointingHandCursor : Qt.ArrowCursor; onClicked: syncState.listPhoneDirectory(modelData.fullPath) }
                        }
                    }
                }

                // Right SuperHub Tray
                Rectangle {
                    Layout.preferredWidth: 205; Layout.fillHeight: true; radius: 14
                    color: Qt.rgba(0, 0, 0, 0.28); border.width: 1; border.color: Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.28)
                    ColumnLayout {
                        anchors.fill: parent; anchors.margins: 8; spacing: 6
                        RowLayout {
                            Layout.fillWidth: true
                            Text { text: "SuperHub (" + syncState.superHubItems.length + ")"; color: lumina.primary; font.family: "Consolas"; font.pixelSize: 11; font.weight: Font.Bold; Layout.fillWidth: true }
                            LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; text: "+"; onClicked: syncState.addFileToSuperHub() }
                        }
                        ListView {
                            Layout.fillWidth: true; Layout.fillHeight: true; clip: true; spacing: 4
                            model: syncState.superHubItems
                            delegate: Rectangle {
                                required property var modelData
                                required property int index
                                width: ListView.view.width; height: 32; radius: 8; color: Qt.rgba(1, 1, 1, 0.06)
                                RowLayout {
                                    anchors.fill: parent; anchors.leftMargin: 6; anchors.rightMargin: 4
                                    Text { text: modelData.title; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 10; Layout.fillWidth: true; elide: Text.ElideRight }
                                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; text: "✕"; onClicked: syncState.removeSuperHubItem(index) }
                                }
                            }
                        }
                        LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; active: true; text: appState.isRtl ? "ارسال همه" : "Send All"; onClicked: syncState.sendSuperHubToPhone() }
                    }
                }
            }

            Text { LayoutMirroring.enabled: false; text: syncState.transferStatus; color: lumina.textSecondary; font.family: "Consolas"; font.pixelSize: 10; elide: Text.ElideRight; Layout.fillWidth: true }
        }

        // REAL WINDOWS EXPLORER DRAG & DROP LAYER (z: 100 + explicit drag.accept(Qt.CopyAction)!)
        DropArea {
            id: explorerDrop
            anchors.fill: parent
            z: 100
            onEntered: function(drag) {
                if (drag.hasUrls) drag.accept(Qt.CopyAction);
            }
            onPositionChanged: function(drag) {
                if (drag.hasUrls) drag.accept(Qt.CopyAction);
            }
            onDropped: function(drop) {
                if (drop.hasUrls) {
                    drop.accept(Qt.CopyAction);
                    var list = [];
                    for (var i = 0; i < drop.urls.length; ++i) list.push(drop.urls[i].toString());
                    syncState.addDroppedUrls(list, true); // Direct upload to current phone folder!
                }
            }
        }

        Rectangle {
            anchors.fill: parent; anchors.margins: 8; radius: 14; z: 101
            visible: explorerDrop.containsDrag
            color: Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.28)
            border.width: 2; border.color: lumina.primary
            Text {
                anchors.centerIn: parent
                text: appState.isRtl ? "فایل را رها کن تا مستقیم روی گوشی آپلود شود!" : "Drop file(s) to stream directly to phone!"
                color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 16; font.weight: Font.Bold
            }
        }

        MouseArea { anchors.right: parent.right; anchors.bottom: parent.bottom; width: 14; height: 14; cursorShape: Qt.SizeFDiagCursor; onPressed: win.startSystemResize(Qt.RightEdge | Qt.BottomEdge) }
    }
}
