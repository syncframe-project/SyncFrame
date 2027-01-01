import QtQuick
import QtQuick.Controls
import QtQuick.Layouts

LuminaMorphSheet {
    id: root
    signal closeRequested()

    targetWidth: 386
    targetHeight: 430

    onOpenChanged: { if (open) syncState.refreshNotifications(); }

    ColumnLayout {
        anchors.fill: parent; spacing: 8

        RowLayout {
            Layout.fillWidth: true; spacing: 6
            LuminaIcon { name: "bell"; width: 16; height: 16; color: root.theme.primary }
            Text { text: appState.isRtl ? "اعلان‌های گوشی و ویندوز" : "Phone & Windows Notifications"; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 13; font.weight: Font.Bold; Layout.fillWidth: true }
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; active: appState.forwardNotifsToWindows; text: appState.isRtl ? "ویندوز" : "Win"; tipText: appState.isRtl ? "ارسال خودکار به Notification Center ویندوز" : "Forward to Windows Notification Center"; onClicked: appState.forwardNotifsToWindows = !appState.forwardNotifsToWindows }
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "refresh"; onClicked: syncState.refreshNotifications() }
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "close"; danger: true; onClicked: root.closeRequested() }
        }

        Rectangle {
            visible: syncState.detectedOtp.length > 0
            Layout.fillWidth: true; Layout.preferredHeight: 38; radius: 12
            color: Qt.rgba(0.06, 0.72, 0.50, 0.22); border.width: 1; border.color: "#10B981"
            RowLayout {
                anchors.fill: parent; anchors.leftMargin: 10; anchors.rightMargin: 6
                Text { text: "OTP: " + syncState.detectedOtp; color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 12; font.weight: Font.Bold; Layout.fillWidth: true }
                LuminaButton { theme: root.theme; motion: root.motion; compact: true; active: true; text: appState.isRtl ? "کپی (۶۰s)" : "Copy (60s)"; onClicked: syncState.copyDetectedOtp() }
            }
        }

        Item {
            Layout.fillWidth: true; Layout.fillHeight: true
            Text {
                anchors.centerIn: parent; visible: syncState.notifications.length === 0
                text: appState.isRtl ? "اعلان جدیدی روی گوشی وجود ندارد" : "No active phone notifications"
                color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 11
            }
            ListView {
                anchors.fill: parent; clip: true; spacing: 6
                ScrollBar.vertical: ScrollBar { policy: ScrollBar.AsNeeded }
                model: syncState.notifications
                delegate: Rectangle {
                    required property var modelData
                    width: ListView.view.width
                    height: nCol.implicitHeight + 16; radius: 12
                    color: Qt.rgba(1, 1, 1, 0.05); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)

                    ColumnLayout {
                        id: nCol; anchors.fill: parent; anchors.margins: 8; spacing: 4
                        RowLayout {
                            Layout.fillWidth: true; spacing: 6
                            Text { text: modelData.title; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 11; font.weight: Font.Bold; Layout.fillWidth: true; elide: Text.ElideRight }
                            LuminaButton {
                                visible: modelData.key !== undefined && modelData.key.length > 0
                                theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "close"
                                tipText: appState.isRtl ? "پاک کردن دوطرفه از گوشی" : "Dismiss on Phone"
                                onClicked: syncState.dismissPhoneNotification(modelData.key)
                            }
                        }
                        Text { text: modelData.text; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 10; wrapMode: Text.Wrap; Layout.fillWidth: true }
                        RowLayout {
                            visible: modelData.canReply === true && modelData.key !== undefined && modelData.key.length > 0
                            Layout.fillWidth: true; spacing: 6
                            Rectangle {
                                Layout.fillWidth: true; Layout.preferredHeight: 28; radius: 8; color: Qt.rgba(0, 0, 0, 0.30); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.14)
                                TextField {
                                    id: repBox; anchors.fill: parent; anchors.leftMargin: 6; anchors.rightMargin: 6
                                    placeholderText: appState.isRtl ? "پاسخ سریع..." : "Quick reply..."
                                    color: "#FFFFFF"; placeholderTextColor: "#8C98B0"; font.family: root.theme.fontFamily; font.pixelSize: 10
                                    background: Rectangle { color: "transparent" }
                                    onAccepted: { syncState.replyPhoneNotification(modelData.key, text); text = ""; }
                                }
                            }
                            LuminaButton { theme: root.theme; motion: root.motion; compact: true; active: true; text: appState.isRtl ? "ارسال" : "Send"; onClicked: { syncState.replyPhoneNotification(modelData.key, repBox.text); repBox.text = ""; } }
                        }
                    }
                }
            }
        }
    }
}
