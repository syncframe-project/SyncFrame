import QtQuick
import QtQuick.Controls
import QtQuick.Layouts

LuminaMorphSheet {
    id: root
    signal closeRequested()

    targetWidth: 560
    targetHeight: Math.min(parent ? parent.height - 130 : 560, 520)

    onOpenChanged: { if (open) dexState.refreshPhoneWidgets(); }

    ColumnLayout {
        anchors.fill: parent; spacing: 10

        RowLayout {
            Layout.fillWidth: true; spacing: 8
            LuminaIcon { name: "widgets"; width: 18; height: 18; color: root.theme.primary }
            Text { text: appState.isRtl ? "گالری ویجت‌های Lumina و گوشی" : "Lumina & Phone Widgets Gallery"; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 14; font.weight: Font.Bold; Layout.fillWidth: true }
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "close"; danger: true; onClicked: root.closeRequested() }
        }

        // Widget Search
        Rectangle {
            Layout.fillWidth: true; Layout.preferredHeight: 34; radius: 12
            color: Qt.rgba(0, 0, 0, 0.30); border.width: 1; border.color: wSrch.activeFocus ? root.theme.primary : Qt.rgba(1, 1, 1, 0.14)
            RowLayout {
                anchors.fill: parent; anchors.leftMargin: 10; anchors.rightMargin: 10; spacing: 8
                LuminaIcon { name: "search"; width: 14; height: 14; color: root.theme.textSecondary }
                TextField {
                    id: wSrch; Layout.fillWidth: true
                    placeholderText: appState.isRtl ? "جستجوی ویجت (ساعت نئونی، تقویم، گوشی)..." : "Search widgets..."
                    color: "#FFFFFF"; placeholderTextColor: "#8C98B0"; font.family: root.theme.fontFamily; font.pixelSize: 11
                    background: Rectangle { color: "transparent" }
                    onTextChanged: dexState.widgetSearchQuery = text
                }
            }
        }

        Flickable {
            Layout.fillWidth: true; Layout.fillHeight: true; contentHeight: wgCol.implicitHeight; clip: true
            ScrollBar.vertical: ScrollBar { policy: ScrollBar.AsNeeded }

            ColumnLayout {
                id: wgCol; width: parent.width; spacing: 10

                Text { text: appState.isRtl ? "ویجت‌های اختصاصی Lumina (پیش‌فرض)" : "Built-in Lumina Widgets"; color: root.theme.primary; font.family: root.theme.fontFamily; font.pixelSize: 12; font.weight: Font.Bold }

                // Live Preview Card for our Signature Neon Digital Clock!
                Rectangle {
                    Layout.fillWidth: true; Layout.preferredHeight: 112; radius: 16
                    color: Qt.rgba(0, 0, 0, 0.34); border.width: 1; border.color: Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.48)
                    RowLayout {
                        anchors.fill: parent; anchors.margins: 8; spacing: 10
                        DexNeonClockWidget { Layout.preferredWidth: 210; Layout.fillHeight: true; theme: root.theme; motion: root.motion; compactPreview: true }
                        ColumnLayout {
                            Layout.fillWidth: true; spacing: 4
                            Text { text: appState.isRtl ? "ساعت دیجیتال نئونی اختصاصی" : "Signature Neon Clock"; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 13; font.weight: Font.Bold }
                            Text { text: appState.isRtl ? "فونت برداری اختصاصی هماهنگ با رنگ Monet و تاریخ شمسی" : "Custom vector neon font synced with Monet skin"; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 10; wrapMode: Text.Wrap; Layout.fillWidth: true }
                            LuminaButton {
                                theme: root.theme; motion: root.motion; compact: true; active: dexState.isWidgetActive("neon_clock")
                                text: dexState.isWidgetActive("neon_clock") ? (appState.isRtl ? "حذف از دسکتاپ" : "Remove") : (appState.isRtl ? "افزودن به دسکتاپ" : "Add to Desktop")
                                onClicked: dexState.toggleDesktopWidget("neon_clock", "Neon Clock", "lumina")
                            }
                        }
                    }
                }

                // Remaining Lumina Built-in Widgets
                Repeater {
                    model: dexState.filteredLuminaWidgets
                    delegate: Rectangle {
                        required property var modelData
                        visible: modelData.id !== "neon_clock"
                        Layout.fillWidth: true; Layout.preferredHeight: visible ? 58 : 0; radius: 14
                        color: Qt.rgba(1, 1, 1, 0.05); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)
                        RowLayout {
                            anchors.fill: parent; anchors.margins: 10; spacing: 10
                            Rectangle {
                                Layout.preferredWidth: 36; Layout.preferredHeight: 36; radius: 11; color: root.theme.primaryContainer
                                LuminaIcon { anchors.centerIn: parent; name: modelData.icon; width: 18; height: 18; color: "#FFFFFF" }
                            }
                            ColumnLayout {
                                Layout.fillWidth: true; spacing: 2
                                Text { text: appState.isRtl ? modelData.titleFa : modelData.titleEn; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 12; font.weight: Font.Bold }
                                Text { text: appState.isRtl ? modelData.descFa : modelData.descEn; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 10; elide: Text.ElideRight; Layout.fillWidth: true }
                            }
                            LuminaButton {
                                theme: root.theme; motion: root.motion; compact: true; active: dexState.isWidgetActive(modelData.id)
                                text: dexState.isWidgetActive(modelData.id) ? (appState.isRtl ? "حذف" : "Remove") : (appState.isRtl ? "افزودن" : "Add")
                                onClicked: dexState.toggleDesktopWidget(modelData.id, modelData.titleEn, "lumina")
                            }
                        }
                    }
                }

                Text { text: appState.isRtl ? ("ویجت‌های گوشی اندروید (" + dexState.filteredPhoneWidgets.length + ")") : ("Android Phone Widgets (" + dexState.filteredPhoneWidgets.length + ")"); color: root.theme.primary; font.family: root.theme.fontFamily; font.pixelSize: 12; font.weight: Font.Bold; Layout.topMargin: 6 }

                Repeater {
                    model: dexState.filteredPhoneWidgets
                    delegate: Rectangle {
                        required property var modelData
                        Layout.fillWidth: true; Layout.preferredHeight: 48; radius: 12
                        color: Qt.rgba(1, 1, 1, 0.04); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.08)
                        RowLayout {
                            anchors.fill: parent; anchors.leftMargin: 10; anchors.rightMargin: 8; spacing: 8
                            Image { visible: modelData.iconUrl.length > 0; Layout.preferredWidth: 26; Layout.preferredHeight: 26; source: modelData.iconUrl; fillMode: Image.PreserveAspectFit }
                            Text { text: modelData.title; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 11; Layout.fillWidth: true; elide: Text.ElideRight }
                            LuminaButton {
                                theme: root.theme; motion: root.motion; compact: true; active: dexState.isWidgetActive(modelData.id)
                                text: dexState.isWidgetActive(modelData.id) ? (appState.isRtl ? "حذف" : "Remove") : (appState.isRtl ? "افزودن" : "Add")
                                onClicked: dexState.toggleDesktopWidget(modelData.id, modelData.title, "phone")
                            }
                        }
                    }
                }
            }
        }
    }
}
