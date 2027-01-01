import QtQuick
import QtQuick.Controls
import QtQuick.Layouts

LuminaMorphSheet {
    id: root
    signal closeRequested()
    property int wgTab: 0

    targetWidth: 590
    targetHeight: Math.min(parent ? parent.height - 126 : 560, 540)

    onOpenChanged: { if (open) dexState.refreshPhoneWidgets(); }

    ColumnLayout {
        anchors.fill: parent; spacing: 10

        RowLayout {
            Layout.fillWidth: true; spacing: 8
            LuminaIcon { name: "widgets"; width: 18; height: 18; color: root.theme.primary }
            Text { text: appState.isRtl ? "گالری ویجت‌ها" : "Widgets Gallery"; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 14; font.weight: Font.Bold; Layout.fillWidth: true }
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "refresh"; tipText: appState.isRtl ? "بروزرسانی ویجت‌های گوشی" : "Refresh Phone Widgets"; onClicked: dexState.refreshPhoneWidgets() }
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "close"; danger: true; onClicked: root.closeRequested() }
        }

        SlidingPillToggle {
            Layout.fillWidth: true; theme: root.theme; motion: root.motion
            options: appState.isRtl
                ? ["ویجت‌های Lumina", "گوشی (" + dexState.filteredPhoneWidgets.length + ")", "پلاگین (" + dexState.pluginWidgets.length + ")"]
                : ["Lumina", "Phone (" + dexState.filteredPhoneWidgets.length + ")", "Plugins (" + dexState.pluginWidgets.length + ")"]
            selectedIndex: root.wgTab
            onSelected: function(idx) { root.wgTab = idx; wgPager.setCurrentIndex(idx); }
        }

        Rectangle {
            Layout.fillWidth: true; Layout.preferredHeight: 34; radius: 12
            color: Qt.rgba(0, 0, 0, 0.30); border.width: 1; border.color: wSrch.activeFocus ? root.theme.primary : Qt.rgba(1, 1, 1, 0.14)
            RowLayout {
                anchors.fill: parent; anchors.leftMargin: 10; anchors.rightMargin: 10; spacing: 8
                LuminaIcon { name: "search"; width: 14; height: 14; color: root.theme.textSecondary }
                TextField {
                    id: wSrch; Layout.fillWidth: true
                    placeholderText: appState.isRtl ? "جستجوی ویجت..." : "Search widgets..."
                    color: "#FFFFFF"; placeholderTextColor: "#8C98B0"; font.family: root.theme.fontFamily; font.pixelSize: 11
                    background: Rectangle { color: "transparent" }
                    onTextChanged: dexState.widgetSearchQuery = text
                }
            }
        }

        SwipeView {
            id: wgPager
            Layout.fillWidth: true; Layout.fillHeight: true; clip: true
            onCurrentIndexChanged: root.wgTab = currentIndex

            Flickable {
                contentHeight: builtCol.implicitHeight; clip: true
                ScrollBar.vertical: ScrollBar { policy: ScrollBar.AsNeeded }
                ColumnLayout {
                    id: builtCol; width: parent.width; spacing: 10

                    Rectangle {
                        Layout.fillWidth: true; Layout.preferredHeight: 110; radius: 16
                        color: Qt.rgba(0, 0, 0, 0.34); border.width: 1; border.color: Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.50)
                        RowLayout {
                            anchors.fill: parent; anchors.margins: 8; spacing: 12
                            DexNeonClockWidget { Layout.preferredWidth: 210; Layout.fillHeight: true; theme: root.theme; motion: root.motion; compactPreview: true }
                            ColumnLayout {
                                Layout.fillWidth: true; spacing: 4
                                Text { text: appState.isRtl ? "ساعت سایبرپانکی SyncFrame" : "Cyberpunk Neon Clock"; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 13; font.weight: Font.Bold }
                                Text { text: appState.isRtl ? "فونت سایبرپانکی نئونی (بدون ثانیه‌شمار) با تاریخ وسط‌چین" : "Custom cyberpunk vector font synced with Monet skin"; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 10; wrapMode: Text.Wrap; Layout.fillWidth: true }
                                LuminaButton {
                                    theme: root.theme; motion: root.motion; compact: true; active: dexState.isWidgetActive("neon_clock")
                                    text: dexState.isWidgetActive("neon_clock") ? (appState.isRtl ? "حذف از دسکتاپ" : "Remove") : (appState.isRtl ? "افزودن به دسکتاپ" : "Add")
                                    onClicked: dexState.toggleDesktopWidget("neon_clock", "Cyberpunk Clock", "lumina")
                                }
                            }
                        }
                    }

                    GridLayout {
                        Layout.fillWidth: true; columns: 2; columnSpacing: 10; rowSpacing: 10
                        Repeater {
                            model: dexState.filteredLuminaWidgets
                            delegate: Rectangle {
                                required property var modelData
                                visible: modelData.id !== "neon_clock"
                                Layout.fillWidth: true; Layout.preferredHeight: visible ? 116 : 0; radius: 15
                                color: Qt.rgba(1, 1, 1, 0.05); border.width: 1; border.color: dexState.isWidgetActive(modelData.id) ? root.theme.primary : Qt.rgba(1, 1, 1, 0.10)
                                ColumnLayout {
                                    anchors.fill: parent; anchors.margins: 10; spacing: 6
                                    RowLayout {
                                        Layout.fillWidth: true; spacing: 8
                                        Rectangle {
                                            Layout.preferredWidth: 34; Layout.preferredHeight: 34; radius: 11; color: root.theme.primaryContainer
                                            LuminaIcon { anchors.centerIn: parent; name: modelData.icon; width: 18; height: 18; color: "#FFFFFF" }
                                        }
                                        ColumnLayout {
                                            Layout.fillWidth: true; spacing: 1
                                            Text { text: appState.isRtl ? modelData.titleFa : modelData.titleEn; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 11; font.weight: Font.Bold; elide: Text.ElideRight; Layout.fillWidth: true }
                                            Text { text: appState.isRtl ? modelData.descFa : modelData.descEn; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 9; elide: Text.ElideRight; Layout.fillWidth: true }
                                        }
                                    }
                                    Item { Layout.fillHeight: true }
                                    LuminaButton {
                                        Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: dexState.isWidgetActive(modelData.id)
                                        text: dexState.isWidgetActive(modelData.id) ? (appState.isRtl ? "حذف از دسکتاپ" : "Remove") : (appState.isRtl ? "افزودن به دسکتاپ" : "Add to Desktop")
                                        onClicked: dexState.toggleDesktopWidget(modelData.id, modelData.titleEn, "lumina")
                                    }
                                }
                            }
                        }
                    }
                }
            }

            Item {
                Text {
                    anchors.centerIn: parent; width: parent.width - 40; horizontalAlignment: Text.AlignHCenter; wrapMode: Text.Wrap
                    visible: dexState.filteredPhoneWidgets.length === 0
                    text: appState.isRtl ? "ویجت‌های گوشی هنوز بارگذاری نشده‌اند — مطمئن شو SyncFrame Link 2.0 (نسخه ۲.۲.۰) روی گوشی باز است و دکمه بروزرسانی را بزن." : "Open SyncFrame Link 2.0 (v2.2.0) on phone and click Refresh."
                    color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 11
                }

                GridView {
                    anchors.fill: parent; clip: true
                    cellWidth: Math.floor(width * 0.5); cellHeight: 158
                    ScrollBar.vertical: ScrollBar { policy: ScrollBar.AsNeeded }
                    model: dexState.filteredPhoneWidgets
                    delegate: Item {
                        required property var modelData
                        width: GridView.view.cellWidth; height: 154
                        Rectangle {
                            anchors.fill: parent; anchors.margins: 4; radius: 15
                            color: Qt.rgba(1, 1, 1, 0.05); border.width: 1; border.color: dexState.isWidgetActive(modelData.id) ? root.theme.primary : Qt.rgba(1, 1, 1, 0.10)
                            ColumnLayout {
                                anchors.fill: parent; anchors.margins: 8; spacing: 6
                                Rectangle {
                                    Layout.fillWidth: true; Layout.fillHeight: true; radius: 11; color: Qt.rgba(0, 0, 0, 0.30); clip: true
                                    Image {
                                        anchors.fill: parent; anchors.margins: 4
                                        source: "image://sfwall/wprev_" + modelData.previewKey + "?v=" + dexState.widgetPreviewRevision
                                        fillMode: Image.PreserveAspectFit; smooth: true
                                    }
                                }
                                RowLayout {
                                    Layout.fillWidth: true; spacing: 6
                                    Text { text: modelData.title; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 10; font.weight: Font.Bold; Layout.fillWidth: true; elide: Text.ElideRight }
                                    LuminaButton {
                                        theme: root.theme; motion: root.motion; compact: true; minWidthOverride: 56; active: dexState.isWidgetActive(modelData.id)
                                        text: dexState.isWidgetActive(modelData.id) ? (appState.isRtl ? "حذف" : "Del") : (appState.isRtl ? "افزودن" : "Add")
                                        onClicked: dexState.toggleDesktopWidget(modelData.id, modelData.title, "phone")
                                    }
                                }
                            }
                        }
                    }
                }
            }

            // PAGE 2: COMMUNITY JSON WIDGET PLUGINS (assets/plugins/widgets/*.json)
            Item {
                Text {
                    anchors.centerIn: parent; visible: dexState.pluginWidgets.length === 0
                    text: appState.isRtl ? "فایل JSON پلاگین در assets/plugins/widgets قرار دهید" : "Drop JSON plugins into assets/plugins/widgets/"
                    color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 11
                }
                ListView {
                    anchors.fill: parent; clip: true; spacing: 8
                    model: dexState.pluginWidgets
                    delegate: Rectangle {
                        required property var modelData
                        property bool isAdded: dexState.isWidgetActive(modelData.id)
                        width: ListView.view.width; height: 64; radius: 14
                        color: isAdded ? Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.22) : Qt.rgba(1, 1, 1, 0.05)
                        border.width: 1; border.color: isAdded ? root.theme.primary : Qt.rgba(1, 1, 1, 0.12)
                        RowLayout {
                            anchors.fill: parent; anchors.margins: 10; spacing: 10
                            LuminaIcon { name: "widgets"; width: 22; height: 22; color: root.theme.primary }
                            ColumnLayout {
                                Layout.fillWidth: true; spacing: 2
                                Text { text: modelData.title; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 12; font.weight: Font.Bold }
                                Text { text: modelData.subtitle; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 9; elide: Text.ElideRight; Layout.fillWidth: true }
                            }
                            LuminaButton {
                                theme: root.theme; motion: root.motion; compact: true; active: isAdded
                                text: isAdded ? (appState.isRtl ? "حذف" : "Remove") : (appState.isRtl ? "افزودن" : "Add")
                                onClicked: dexState.toggleDesktopWidget(modelData.id, modelData.title, "plugin")
                            }
                        }
                    }
                }
            }
        }
    }
}
