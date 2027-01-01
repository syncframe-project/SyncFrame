import QtQuick
import QtQuick.Layouts

LuminaMorphSheet {
    id: root
    signal closeRequested()
    signal openFullSettingsRequested()

    targetWidth: 344
    targetHeight: qsCol.implicitHeight + 36

    ColumnLayout {
        id: qsCol
        anchors.fill: parent; spacing: 10

        RowLayout {
            Layout.fillWidth: true
            LuminaIcon { name: "quick"; width: 16; height: 16; color: root.theme.primary }
            Text { text: appState.isRtl ? "تنظیمات سریع" : "Quick Settings"; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 13; font.weight: Font.Bold; Layout.fillWidth: true }
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "settings"; tipText: appState.isRtl ? "تنظیمات کامل" : "All Settings"; onClicked: { root.closeRequested(); root.openFullSettingsRequested(); } }
        }

        // 2x2 Expressive Quick Tiles
        GridLayout {
            Layout.fillWidth: true; columns: 2; columnSpacing: 8; rowSpacing: 8
            LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: syncState.phoneWifiOn; text: "Wi-Fi"; onClicked: syncState.togglePhoneWifi() }
            LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: syncState.phoneDndOn; iconName: "dnd"; text: "DND"; onClicked: syncState.togglePhoneDnd() }
            LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: appState.isLiquidGlass; iconName: appState.isLiquidGlass ? "glass" : "m3"; text: appState.isLiquidGlass ? "Frosty" : "M3"; onClicked: appState.toggleDesignMode() }
            LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: appState.autoSyncClipboard; text: appState.isRtl ? "کلیپ خودکار" : "Auto Clip"; onClicked: appState.autoSyncClipboard = !appState.autoSyncClipboard }
        }

        // Phone Brightness Slider
        ColumnLayout {
            Layout.fillWidth: true; spacing: 4
            RowLayout {
                Layout.fillWidth: true
                Text { text: appState.isRtl ? "روشنایی گوشی" : "Phone Brightness"; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 11; Layout.fillWidth: true }
                Text { LayoutMirroring.enabled: false; text: Math.round(syncState.phoneBrightness * 100 / 255) + "%"; color: root.theme.primary; font.family: "Consolas"; font.pixelSize: 11 }
            }
            LuminaSlider { Layout.fillWidth: true; theme: root.theme; motion: root.motion; from: 10; to: 255; value: syncState.phoneBrightness; onMoved: function(v) { syncState.phoneBrightness = Math.round(v); } }
        }

        // Global Blur Slider
        ColumnLayout {
            visible: appState.isLiquidGlass
            Layout.fillWidth: true; spacing: 4
            RowLayout {
                Layout.fillWidth: true
                Text { text: appState.isRtl ? "میزان بلر فراستی گلس" : "Frosty Glass Blur"; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 11; Layout.fillWidth: true }
                Text { LayoutMirroring.enabled: false; text: Math.round(appState.glassBlurLevel * 100) + "%"; color: root.theme.primary; font.family: "Consolas"; font.pixelSize: 11 }
            }
            LuminaSlider { Layout.fillWidth: true; theme: root.theme; motion: root.motion; from: 0.0; to: 1.0; value: appState.glassBlurLevel; onMoved: function(v) { appState.glassBlurLevel = v; } }
        }

        // Volume Row
        RowLayout {
            Layout.fillWidth: true; spacing: 6
            LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; iconName: "volDown"; text: "Vol -"; onClicked: syncState.sendPhoneVolumeKey(25) }
            LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; text: "Mute"; onClicked: syncState.sendPhoneVolumeKey(164) }
            LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; iconName: "volUp"; text: "Vol +"; onClicked: syncState.sendPhoneVolumeKey(24) }
        }
    }
}
