import QtQuick
import QtQuick.Controls
import QtQuick.Layouts

LuminaMorphSheet {
    id: root
    signal closeRequested()
    signal appLaunched()

    targetWidth: 580
    targetHeight: Math.min(parent ? parent.height - 130 : 560, 520)

    onOpenChanged: { if (open) dexState.refreshInstalledApps(); }

    ColumnLayout {
        anchors.fill: parent; spacing: 11

        RowLayout {
            Layout.fillWidth: true; spacing: 8
            LuminaIcon { name: "apps"; width: 18; height: 18; color: root.theme.primary }
            Text { text: appState.isRtl ? "برنامه‌های نصب‌شده گوشی" : "Installed Android Apps"; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 14; font.weight: Font.Bold; Layout.fillWidth: true }
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "refresh"; tipText: appState.isRtl ? "بروزرسانی لیست اپ‌ها" : "Refresh Apps"; onClicked: dexState.refreshInstalledApps() }
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "close"; danger: true; onClicked: root.closeRequested() }
        }

        // Live App Search Bar
        Rectangle {
            Layout.fillWidth: true; Layout.preferredHeight: 36; radius: 13
            color: Qt.rgba(0, 0, 0, 0.30); border.width: 1; border.color: appSrch.activeFocus ? root.theme.primary : Qt.rgba(1, 1, 1, 0.14)
            RowLayout {
                anchors.fill: parent; anchors.leftMargin: 10; anchors.rightMargin: 10; spacing: 8
                LuminaIcon { name: "search"; width: 15; height: 15; color: root.theme.textSecondary }
                TextField {
                    id: appSrch; Layout.fillWidth: true
                    placeholderText: appState.isRtl ? "جستجو بین برنامه‌های گوشی..." : "Search Android apps..."
                    color: "#FFFFFF"; placeholderTextColor: "#8C98B0"; font.family: root.theme.fontFamily; font.pixelSize: 12
                    background: Rectangle { color: "transparent" }
                    onTextChanged: dexState.appSearchQuery = text
                }
            }
        }

        // App Grid with Real Icons & Pin-to-Desktop Button
        Item {
            Layout.fillWidth: true; Layout.fillHeight: true

            Text {
                anchors.centerIn: parent; width: parent.width - 40; horizontalAlignment: Text.AlignHCenter; wrapMode: Text.Wrap
                visible: dexState.filteredApps.length === 0
                text: dexState.loadingApps
                    ? (appState.isRtl ? "در حال دریافت لیست و آیکون برنامه‌ها از SyncFrame Link 2.0..." : "Loading apps & icons from SyncFrame Link 2.0...")
                    : (appState.isRtl ? "اپلیکیشن SyncFrame Link 2.0 را روی گوشی باز کن و دکمه بروزرسانی را بزن." : "Open SyncFrame Link 2.0 on phone & click Refresh.")
                color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 12
            }

            GridView {
                anchors.fill: parent; clip: true
                cellWidth: 108; cellHeight: 104
                ScrollBar.vertical: ScrollBar { policy: ScrollBar.AsNeeded }
                model: dexState.filteredApps

                delegate: Item {
                    id: aCell
                    required property var modelData
                    width: 104; height: 98

                    Rectangle {
                        anchors.fill: parent; anchors.margins: 3; radius: root.theme.isLiquidGlass ? 15 : 20
                        color: aMa.containsMouse ? Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.24) : Qt.rgba(1, 1, 1, 0.04)
                        border.width: 1; border.color: aMa.containsMouse ? root.theme.primary : Qt.rgba(1, 1, 1, 0.08)

                        transform: Scale {
                            origin.x: 49; origin.y: 46
                            xScale: aMa.pressed ? 0.92 : 1.0; yScale: aMa.pressed ? 0.92 : 1.0
                            Behavior on xScale { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.buttonSpring; damping: root.motion.buttonDamping } }
                            Behavior on yScale { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.buttonSpring; damping: root.motion.buttonDamping } }
                        }

                        ColumnLayout {
                            anchors.fill: parent; anchors.margins: 8; spacing: 5
                            Rectangle {
                                Layout.alignment: Qt.AlignHCenter; Layout.preferredWidth: 46; Layout.preferredHeight: 46; radius: 13
                                color: Qt.rgba(1, 1, 1, 0.08); clip: true
                                Image {
                                    anchors.fill: parent; anchors.margins: 3
                                    visible: modelData.iconUrl.length > 0
                                    source: modelData.iconUrl; fillMode: Image.PreserveAspectFit; smooth: true; mipmap: true
                                }
                                LuminaIcon { visible: modelData.iconUrl.length === 0; anchors.centerIn: parent; name: "apps"; width: 22; height: 22; color: root.theme.primary }
                            }
                            Text {
                                Layout.fillWidth: true; horizontalAlignment: Text.AlignHCenter
                                text: modelData.label; color: "#F8FAFC"; font.family: root.theme.fontFamily; font.pixelSize: 10; font.weight: Font.Medium
                                elide: Text.ElideRight
                            }
                        }

                        MouseArea {
                            id: aMa; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor
                            onClicked: {
                                dexState.launchAndroidApp(modelData.pkg, modelData.label, modelData.iconUrl);
                                root.appLaunched();
                                root.closeRequested();
                            }
                        }

                        // Pin / Unpin to DeX Desktop button (Top-Right of card)
                        Rectangle {
                            id: pinBadge
                            anchors.top: parent.top; anchors.right: parent.right; anchors.margins: 5
                            width: 22; height: 22; radius: 11
                            property bool pinned: dexState.isAppPinned(modelData.pkg)
                            color: pinBadge.pinned ? root.theme.primary : (pinMa.containsMouse ? Qt.rgba(1, 1, 1, 0.24) : Qt.rgba(0, 0, 0, 0.45))
                            opacity: (aMa.containsMouse || pinMa.containsMouse || pinBadge.pinned) ? 1.0 : 0.0
                            Behavior on opacity { NumberAnimation { duration: 120 } }
                            LuminaIcon { anchors.centerIn: parent; name: pinBadge.pinned ? "check" : "pin"; width: 11; height: 11; color: "#FFFFFF" }
                            LuminaToolTip { theme: root.theme; visible: pinMa.containsMouse; text: pinBadge.pinned ? (appState.isRtl ? "حذف از دسکتاپ" : "Unpin from Desktop") : (appState.isRtl ? "افزودن به صفحه اصلی DeX" : "Pin to DeX Desktop") }
                            MouseArea { id: pinMa; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: dexState.togglePinApp(modelData.pkg) }
                        }
                    }
                }
            }
        }
    }
}
