import QtQuick
import QtQuick.Controls
import QtQuick.Layouts

LuminaMorphSheet {
    id: root
    signal closeRequested()

    targetWidth: 380
    targetHeight: 430

    onOpenChanged: { if (open) syncState.refreshNotifications(); }

    ColumnLayout {
        anchors.fill: parent; spacing: 10

        RowLayout {
            Layout.fillWidth: true; spacing: 8
            LuminaIcon { name: "bell"; width: 16; height: 16; color: root.theme.primary }
            Text { text: appState.isRtl ? ("اعلان‌های گوشی (" + syncState.notifications.length + ")") : ("Notifications (" + syncState.notifications.length + ")"); color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 13; font.weight: Font.Bold; Layout.fillWidth: true }
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "refresh"; onClicked: syncState.refreshNotifications() }
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "close"; danger: true; onClicked: root.closeRequested() }
        }

        Rectangle {
            visible: syncState.detectedOtp.length > 0
            Layout.fillWidth: true; Layout.preferredHeight: 36; radius: 11
            color: Qt.rgba(0.06, 0.72, 0.50, 0.24); border.width: 1; border.color: "#10B981"
            RowLayout {
                anchors.fill: parent; anchors.leftMargin: 10; anchors.rightMargin: 6
                Text { LayoutMirroring.enabled: false; text: "OTP: " + syncState.detectedOtp; color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 12; font.weight: Font.Bold; Layout.fillWidth: true }
                LuminaButton { theme: root.theme; motion: root.motion; compact: true; active: true; text: appState.isRtl ? "کپی" : "Copy"; onClicked: syncState.copyDetectedOtp() }
            }
        }

        ListView {
            Layout.fillWidth: true; Layout.fillHeight: true; clip: true; spacing: 6
            ScrollBar.vertical: ScrollBar { policy: ScrollBar.AsNeeded }
            model: syncState.notifications
            delegate: Rectangle {
                required property var modelData
                width: ListView.view.width; height: 54; radius: 12
                color: Qt.rgba(1, 1, 1, 0.06); border.width: 1; border.color: modelData.otp.length > 0 ? "#10B981" : Qt.rgba(1, 1, 1, 0.08)
                ColumnLayout {
                    anchors.fill: parent; anchors.margins: 8; spacing: 2
                    RowLayout {
                        Layout.fillWidth: true
                        Text { text: modelData.title.length > 0 ? modelData.title : modelData.pkg; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 11; font.weight: Font.Bold; Layout.fillWidth: true; elide: Text.ElideRight }
                        Text { visible: modelData.otp.length > 0; text: modelData.otp; color: "#6EE7B7"; font.family: "Consolas"; font.pixelSize: 10; font.weight: Font.Bold }
                    }
                    Text { text: modelData.text; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 10; Layout.fillWidth: true; elide: Text.ElideRight }
                }
            }
        }
    }
}
