import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import QtQuick.Window

Window {
    id: win
    property bool pinOnTop: false
    property bool showNewFolderRow: false

    width: 640; height: 560
    minimumWidth: 520; minimumHeight: 450
    visible: false
    color: "transparent"
    title: "SyncFrame 2.0 — Files"
    flags: Qt.Window | Qt.FramelessWindowHint | (pinOnTop ? Qt.WindowStaysOnTopHint : 0)

    function openExplorer() {
        win.show();
        win.raise();
        win.requestActivate();
        appState.registerGlassWindow(win, true, true);
        if (syncState.fileEntries.length === 0) syncState.listPhoneDirectory("/sdcard");
    }

    onVisibleChanged: { if (visible) appState.registerGlassWindow(win, true, true); }
    onPinOnTopChanged: { if (visible) Qt.callLater(function() { appState.registerGlassWindow(win, true, true); }); }

    LuminaTheme { id: lumina }
    LuminaMotion { id: luminaMotion }

    AcrylicShell {
        anchors.fill: parent
        theme: lumina
        LayoutMirroring.enabled: appState.isRtl
        LayoutMirroring.childrenInherit: true

        ColumnLayout {
            anchors.fill: parent; anchors.margins: 14; spacing: 9

            Item {
                Layout.fillWidth: true; Layout.preferredHeight: 34
                MouseArea { anchors.fill: parent; onPressed: win.startSystemMove() }
                RowLayout {
                    anchors.fill: parent; spacing: 7
                    LuminaIcon { name: "files"; width: 18; height: 18; color: lumina.primary }
                    Text {
                        text: appState.isRtl ? "مدیریت فایل گوشی (Drag & Drop مستقیم)" : "Phone File Explorer (Direct Drag & Drop)"
                        color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 13; font.weight: Font.Bold
                        Layout.fillWidth: true
                    }
                    Rectangle {
                        implicitWidth: modeChip.implicitWidth + 12; implicitHeight: 20; radius: 10
                        color: netState.companionOnline ? Qt.rgba(0.06, 0.72, 0.50, 0.25) : Qt.rgba(1, 1, 1, 0.08)
                        Text { id: modeChip; anchors.centerIn: parent; text: netState.companionOnline ? "Direct TCP" : "ADB Sync"; color: netState.companionOnline ? "#6EE7B7" : "#CBD5E1"; font.family: "Consolas"; font.pixelSize: 10 }
                    }
                    LuminaButton {
                        theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "pin"
                        active: win.pinOnTop
                        tipText: appState.isRtl ? "پین کردن پنجره روی بقیه برنامه‌ها" : "Pin window always on top"
                        onClicked: win.pinOnTop = !win.pinOnTop
                    }
                    LuminaButton {
                        theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "close"; danger: true
                        tipText: appState.isRtl ? "بستن پنجره فایل‌ها" : "Close Files"
                        onClicked: win.hide()
                    }
                }
            }

            RowLayout {
                Layout.fillWidth: true; spacing: 6
                LuminaButton {
                    theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; text: "↑"
                    tipText: appState.isRtl ? "پوشه بالایی" : "Parent folder"
                    onClicked: syncState.navigateUp()
                }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 54; text: "sdcard"; onClicked: syncState.listPhoneDirectory("/sdcard") }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 70; text: "Download"; onClicked: syncState.listPhoneDirectory("/sdcard/Download") }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 50; text: "DCIM"; onClicked: syncState.listPhoneDirectory("/sdcard/DCIM/Camera") }

                Rectangle {
                    Layout.fillWidth: true; Layout.preferredHeight: 32; radius: 11
                    color: Qt.rgba(0, 0, 0, 0.30); border.width: 1; border.color: searchField.activeFocus ? lumina.primary : Qt.rgba(1, 1, 1, 0.14)
                    RowLayout {
                        anchors.fill: parent; anchors.leftMargin: 9; anchors.rightMargin: 8; spacing: 6
                        LuminaIcon { name: "search"; width: 14; height: 14; color: lumina.textSecondary }
                        TextField {
                            id: searchField; Layout.fillWidth: true
                            placeholderText: appState.isRtl ? "جستجو در این پوشه..." : "Search in folder..."
                            color: "#FFFFFF"; placeholderTextColor: "#7F8BA3"; font.family: lumina.fontFamily; font.pixelSize: 11
                            background: Rectangle { color: "transparent" }
                            onTextChanged: syncState.searchQuery = text
                        }
                    }
                }

                LuminaButton {
                    theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "refresh"
                    tipText: appState.isRtl ? "بروزرسانی لیست" : "Refresh folder"
                    onClicked: syncState.listPhoneDirectory(syncState.currentPath)
                }
            }

            RowLayout {
                Layout.fillWidth: true; spacing: 8
                Text { LayoutMirroring.enabled: false; text: syncState.currentPath; color: lumina.primary; font.family: "Consolas"; font.pixelSize: 10; elide: Text.ElideLeft; Layout.fillWidth: true }
                Text {
                    visible: syncState.selectedCount > 0
                    text: appState.isRtl ? (syncState.selectedCount + " مورد انتخاب شده") : (syncState.selectedCount + " selected")
                    color: "#6EE7B7"; font.family: lumina.fontFamily; font.pixelSize: 10; font.weight: Font.Bold
                }
                LuminaButton {
                    theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 68
                    text: appState.isRtl ? "انتخاب همه" : "Select All"
                    onClicked: syncState.selectAllVisible()
                }
            }

            RowLayout {
                visible: win.showNewFolderRow
                Layout.fillWidth: true; spacing: 6
                TextField {
                    id: newFolderField; Layout.fillWidth: true
                    placeholderText: appState.isRtl ? "نام پوشه جدید را بنویس..." : "Enter new folder name..."
                    color: "#FFFFFF"; placeholderTextColor: "#94A3B8"; font.family: lumina.fontFamily; font.pixelSize: 11
                    background: Rectangle { radius: 10; color: Qt.rgba(0, 0, 0, 0.34); border.width: 1; border.color: lumina.primary }
                    onAccepted: { syncState.createNewFolder(newFolderField.text); newFolderField.text = ""; win.showNewFolderRow = false; }
                }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; active: true; text: appState.isRtl ? "ایجاد" : "Create"; onClicked: { syncState.createNewFolder(newFolderField.text); newFolderField.text = ""; win.showNewFolderRow = false; } }
                LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "close"; onClicked: win.showNewFolderRow = false }
            }

            ColumnLayout {
                visible: syncState.isTransferring
                Layout.fillWidth: true; spacing: 4
                RowLayout {
                    Layout.fillWidth: true
                    Text { text: syncState.transferStatus; color: "#E2E8F0"; font.family: lumina.fontFamily; font.pixelSize: 10; Layout.fillWidth: true; elide: Text.ElideRight }
                    Text { LayoutMirroring.enabled: false; text: syncState.transferSpeedText; color: lumina.primary; font.family: "Consolas"; font.pixelSize: 10; font.weight: Font.Bold }
                }
                Rectangle {
                    Layout.fillWidth: true; Layout.preferredHeight: 7; radius: 4; color: Qt.rgba(1, 1, 1, 0.12); clip: true
                    Rectangle {
                        anchors.left: parent.left; anchors.top: parent.top; anchors.bottom: parent.bottom
                        width: Math.max(8, parent.width * syncState.transferProgress); radius: 4
                        gradient: Gradient { orientation: Gradient.Horizontal; GradientStop { position: 0.0; color: lumina.primary } GradientStop { position: 1.0; color: lumina.secondary } }
                        Behavior on width { NumberAnimation { duration: 90 } }
                    }
                }
            }

            Rectangle {
                Layout.fillWidth: true; Layout.fillHeight: true; radius: 14
                color: Qt.rgba(0, 0, 0, 0.24); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)

                ListView {
                    anchors.fill: parent; anchors.margins: 6; clip: true; spacing: 4
                    ScrollBar.vertical: ScrollBar { policy: ScrollBar.AsNeeded }
                    model: syncState.fileEntries
                    delegate: Rectangle {
                        required property var modelData
                        property bool isSel: syncState.selectedPaths.indexOf(modelData.fullPath) >= 0

                        width: ListView.view.width; height: 38; radius: 10
                        color: isSel
                            ? Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.26)
                            : (rowMa.containsMouse ? Qt.rgba(1, 1, 1, 0.09) : Qt.rgba(1, 1, 1, 0.03))
                        border.width: isSel ? 1 : 0
                        border.color: lumina.primary

                        RowLayout {
                            anchors.fill: parent; anchors.leftMargin: 8; anchors.rightMargin: 10; spacing: 8

                            Rectangle {
                                width: 18; height: 18; radius: 5
                                color: isSel ? lumina.primary : Qt.rgba(1, 1, 1, 0.08)
                                border.width: 1; border.color: isSel ? lumina.primary : Qt.rgba(1, 1, 1, 0.25)
                                LuminaIcon { visible: isSel; anchors.centerIn: parent; name: "check"; width: 12; height: 12; color: "#FFFFFF" }
                                MouseArea { anchors.fill: parent; cursorShape: Qt.PointingHandCursor; onClicked: syncState.toggleSelectPath(modelData.fullPath) }
                            }

                            LuminaIcon {
                                name: modelData.isDir ? "files" : "download"
                                width: 15; height: 15
                                color: modelData.isDir ? lumina.primary : "#94A3B8"
                            }

                            Text {
                                LayoutMirroring.enabled: false
                                text: modelData.name
                                color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 11
                                Layout.fillWidth: true; elide: Text.ElideRight
                            }

                            Text {
                                LayoutMirroring.enabled: false
                                text: modelData.sizeText
                                color: lumina.textSecondary; font.family: "Consolas"; font.pixelSize: 10
                            }
                        }

                        MouseArea {
                            id: rowMa
                            anchors.fill: parent
                            anchors.leftMargin: 32
                            hoverEnabled: true
                            cursorShape: Qt.PointingHandCursor
                            property real pressX: 0
                            property real pressY: 0
                            property bool dragFired: false

                            onPressed: function(mouse) { pressX = mouse.x; pressY = mouse.y; dragFired = false; }
                            onPositionChanged: function(mouse) {
                                if (pressed && !dragFired && (Math.abs(mouse.x - pressX) > 10 || Math.abs(mouse.y - pressY) > 10)) {
                                    dragFired = true;
                                    syncState.startDragOutItem(modelData.fullPath, modelData.name, modelData.isDir);
                                }
                            }
                            onClicked: function(mouse) {
                                if (dragFired) return;
                                if (mouse.modifiers & Qt.ControlModifier) syncState.toggleSelectPath(modelData.fullPath);
                                else syncState.selectOnlyPath(modelData.fullPath);
                            }
                            onDoubleClicked: {
                                if (modelData.isDir) syncState.listPhoneDirectory(modelData.fullPath);
                            }
                        }
                    }
                }
            }

            RowLayout {
                Layout.fillWidth: true; spacing: 6
                LuminaButton {
                    Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; active: syncState.selectedCount > 0
                    iconName: "download"; text: appState.isRtl ? "دانلود" : "Download"
                    tipText: appState.isRtl ? "دانلود فایل‌ها و پوشه‌های انتخاب‌شده به ویندوز" : "Download selected items to Windows"
                    onClicked: syncState.downloadSelected()
                }
                LuminaButton {
                    Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true
                    iconName: "upload"; text: appState.isRtl ? "ارسال فایل" : "Upload"
                    tipText: appState.isRtl ? "انتخاب و ارسال فایل از ویندوز به گوشی" : "Pick and upload file to current folder"
                    onClicked: syncState.uploadFileToCurrentDir()
                }
                LuminaButton {
                    Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true
                    iconName: "folderPlus"; text: appState.isRtl ? "پوشه جدید" : "New Folder"
                    tipText: appState.isRtl ? "ساخت پوشه جدید در مسیر فعلی گوشی" : "Create a new folder on phone"
                    onClicked: { win.showNewFolderRow = !win.showNewFolderRow; if (win.showNewFolderRow) newFolderField.forceActiveFocus(); }
                }
                LuminaButton {
                    Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; danger: syncState.selectedCount > 0
                    iconName: "trash"; text: appState.isRtl ? "حذف" : "Delete"
                    tipText: appState.isRtl ? "حذف موارد انتخاب‌شده از گوشی" : "Delete selected items from phone"
                    onClicked: syncState.deleteSelected()
                }
                LuminaButton {
                    Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true
                    iconName: "files"; text: appState.isRtl ? "دانلودها" : "Downloads"
                    tipText: appState.isRtl ? "باز کردن پوشه دانلودهای SyncFrame در ویندوز" : "Open SyncFrame Downloads folder"
                    onClicked: syncState.openDownloadsFolder()
                }
            }
        }

        DropArea {
            id: explorerDrop
            anchors.fill: parent; z: 100
            onEntered: function(drag) { if (drag.hasUrls) drag.accept(Qt.CopyAction); }
            onPositionChanged: function(drag) { if (drag.hasUrls) drag.accept(Qt.CopyAction); }
            onDropped: function(drop) {
                if (drop.hasUrls) {
                    drop.accept(Qt.CopyAction);
                    var list = [];
                    for (var i = 0; i < drop.urls.length; ++i) list.push(drop.urls[i].toString());
                    syncState.uploadDroppedUrls(list);
                }
            }
        }
        Rectangle {
            anchors.fill: parent; anchors.margins: 8; radius: 14; z: 101
            visible: explorerDrop.containsDrag
            color: Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.28)
            border.width: 2; border.color: lumina.primary
            Text { anchors.centerIn: parent; text: appState.isRtl ? "فایل یا پوشه را رها کن تا روی گوشی آپلود شود!" : "Drop file(s) or folder(s) to upload to phone!"; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 15; font.weight: Font.Bold }
        }

        LuminaToastBanner { theme: lumina; bottomOffset: 56 }
        MouseArea { z: 200; anchors.right: parent.right; anchors.bottom: parent.bottom; width: 16; height: 16; cursorShape: Qt.SizeFDiagCursor; onPressed: win.startSystemResize(Qt.RightEdge | Qt.BottomEdge) }
    }
}
