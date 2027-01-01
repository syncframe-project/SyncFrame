import QtQuick
import QtQuick.Layouts

Rectangle {
    id: root
    required property var theme
    required property var motion
    property bool open: false
    property int step: 0

    signal finished()

    anchors.fill: parent
    z: 90
    visible: open
    color: Qt.rgba(0.02, 0.03, 0.06, 0.82)

    MouseArea { anchors.fill: parent }

    Rectangle {
        anchors.centerIn: parent
        width: Math.min(parent.width - 28, 390)
        height: 368
        radius: root.theme.isLiquidGlass ? 20 : 24
        color: root.theme.isLiquidGlass ? Qt.rgba(0.07, 0.09, 0.14, 0.94) : root.theme.m3SurfaceContainerHigh
        border.width: 1; border.color: Qt.rgba(root.theme.primary.r, root.theme.primary.g, root.theme.primary.b, 0.55)

        ColumnLayout {
            anchors.fill: parent; anchors.margins: 18; spacing: 12

            RowLayout {
                Layout.fillWidth: true; spacing: 8
                Image { source: "qrc:/icons/logo.png"; Layout.preferredWidth: 26; Layout.preferredHeight: 26; fillMode: Image.PreserveAspectFit; smooth: true }
                Text { text: appState.isRtl ? "خوش آمدید به SyncFrame v1.0.0" : "Welcome to SyncFrame v1.0.0"; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 14; font.weight: Font.Bold; Layout.fillWidth: true }
                Text { text: (root.step + 1) + " / 3"; color: root.theme.primary; font.family: "Consolas"; font.pixelSize: 11; font.weight: Font.Bold }
            }

            ColumnLayout {
                visible: root.step === 0
                Layout.fillWidth: true; Layout.fillHeight: true; spacing: 10
                Text { Layout.fillWidth: true; wrapMode: Text.Wrap; text: appState.isRtl ? "زبان و سبک طراحی دلخواه خود را انتخاب کن (به‌صورت خودکار با اپ گوشی همگام می‌شود):" : "Choose your preferred language and visual skin (synced live with your phone):"; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 11 }
                RowLayout {
                    Layout.fillWidth: true; spacing: 8
                    LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; active: appState.language === "FA"; text: "فارسی (FA)"; onClicked: appState.language = "FA" }
                    LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; active: appState.language === "EN"; text: "English (EN)"; onClicked: appState.language = "EN" }
                }
                RowLayout {
                    Layout.fillWidth: true; spacing: 8
                    LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; active: appState.designMode === "FrostyGlass"; iconName: "glass"; text: appState.isRtl ? "فراستی گلس" : "Frosty Glass"; onClicked: appState.designMode = "FrostyGlass" }
                    LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; active: appState.designMode === "Material3"; iconName: "m3"; text: appState.isRtl ? "متریال ۳" : "Material 3"; onClicked: appState.designMode = "Material3" }
                }
                Item { Layout.fillHeight: true }
            }

            ColumnLayout {
                visible: root.step === 1
                Layout.fillWidth: true; Layout.fillHeight: true; spacing: 10
                Text { Layout.fillWidth: true; wrapMode: Text.Wrap; text: appState.isRtl ? "۱. در گوشی وارد Developer Options شو و USB Debugging یا Wireless Debugging را روشن کن.\n۲. گوشی را با کابل USB یا روی یک Wi-Fi مشترک متصل کن — SyncFrame بدون نیاز به adb.exe و scrcpy.exe به‌طور بومی وصل می‌شود." : "1. Enable USB Debugging or Wireless Debugging in Android Developer Options.\n2. Connect via USB or same Wi-Fi — SyncFrame connects natively with zero adb.exe or scrcpy.exe."; color: "#E2E8F0"; font.family: root.theme.fontFamily; font.pixelSize: 11; lineHeight: 1.45 }
                Item { Layout.fillHeight: true }
            }

            ColumnLayout {
                visible: root.step === 2
                Layout.fillWidth: true; Layout.fillHeight: true; spacing: 10
                Text { Layout.fillWidth: true; wrapMode: Text.Wrap; text: appState.isRtl ? "پس از اتصال گوشی، اپ SyncFrame Link 1.0.0 به‌صورت خودکار نصب می‌شود.\nبرای ویجت‌های زنده دسکتاپ، وب‌کم 4K و اعلان‌های دوطرفه، مجوزهای نمایش روی اپ‌ها (Overlay)، دوربین و اعلان را در گوشی فعال کن." : "Once connected, SyncFrame Link 1.0.0 installs automatically.\nGrant Overlay, Camera, Files, and Notification permissions on phone for live DeX widgets, 4K Webcam, and 2-way notifications."; color: "#E2E8F0"; font.family: root.theme.fontFamily; font.pixelSize: 11; lineHeight: 1.45 }
                Item { Layout.fillHeight: true }
            }

            RowLayout {
                Layout.fillWidth: true; spacing: 8
                LuminaButton { visible: root.step > 0; theme: root.theme; motion: root.motion; compact: true; text: appState.isRtl ? "قبلی" : "Back"; onClicked: root.step -= 1 }
                Item { Layout.fillWidth: true }
                LuminaButton {
                    theme: root.theme; motion: root.motion; compact: true; active: true
                    text: root.step < 2 ? (appState.isRtl ? "بعدی" : "Next") : (appState.isRtl ? "شروع کار با SyncFrame" : "Get Started")
                    onClicked: {
                        if (root.step < 2) { root.step += 1; }
                        else { appState.onboardingCompleted = true; root.open = false; root.finished(); }
                    }
                }
            }
        }
    }
}
