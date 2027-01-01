import QtQuick
import QtQuick.Controls
import QtQuick.Layouts

LuminaMorphSheet {
    id: root
    signal closeRequested()
    signal openFullSettingsRequested()

    property int qsTab: 0
    targetWidth: 388
    targetHeight: 416

    ColumnLayout {
        anchors.fill: parent; spacing: 9

        RowLayout {
            Layout.fillWidth: true; spacing: 8
            LuminaIcon { name: "quick"; width: 17; height: 17; color: root.theme.primary }
            ColumnLayout {
                Layout.fillWidth: true; spacing: 0
                Text { text: appState.isRtl ? "تنظیمات سریع Lumina DeX" : "Lumina Quick Settings"; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 13; font.weight: Font.Bold }
                Text { text: root.theme.isLiquidGlass ? (appState.isRtl ? "فراستی گلس" : "Frosty Glass") : (appState.isRtl ? "متریال ۳ اکسپرسیو" : "Material 3 Expressive"); color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 9 }
            }
            Rectangle {
                implicitWidth: batLbl.implicitWidth + 14; implicitHeight: 22; radius: 11; color: Qt.rgba(0.06, 0.72, 0.50, 0.22)
                Text { id: batLbl; anchors.centerIn: parent; text: (netState.daemonBattery >= 0 ? (netState.daemonBattery + "%") : "--%") + " • " + netState.daemonTempC.toFixed(0) + "°"; color: "#6EE7B7"; font.family: "Consolas"; font.pixelSize: 9; font.weight: Font.Bold }
            }
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; iconOnly: true; iconName: "settings"; tipText: appState.isRtl ? "تنظیمات کامل" : "All Settings"; onClicked: { root.closeRequested(); root.openFullSettingsRequested(); } }
        }

        SlidingPillToggle {
            Layout.fillWidth: true; implicitHeight: 30; theme: root.theme; motion: root.motion
            options: appState.isRtl ? ["کنترل و صدا", "میزکار و ورودی"] : ["Controls & Audio", "Workspace & Input"]
            selectedIndex: root.qsTab
            onSelected: function(i) { root.qsTab = i; }
        }

        ColumnLayout {
            visible: root.qsTab === 0
            Layout.fillWidth: true; Layout.fillHeight: true; spacing: 8
            GridLayout {
                Layout.fillWidth: true; columns: 2; columnSpacing: 8; rowSpacing: 7
                LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: syncState.phoneWifiOn; iconName: "wifi"; text: "Wi-Fi"; onClicked: syncState.togglePhoneWifi() }
                LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: syncState.phoneDndOn; iconName: "dnd"; text: appState.isRtl ? "حالت سکوت (DND)" : "Do Not Disturb"; onClicked: syncState.togglePhoneDnd() }
                LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: netState.phonePanelOff; iconName: "power"; text: appState.isRtl ? "خاموش صفحه گوشی" : "Phone Screen Off"; onClicked: dexState.togglePhoneScreenFromDex() }
                LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: audioState.livePhoneAudioActive; iconName: "audio"; text: appState.isRtl ? "صدای زنده گوشی" : "Live Phone Audio"; onClicked: audioState.toggleLivePhoneAudio() }
                LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; iconName: "bell"; text: appState.isRtl ? "پیدا کردن گوشی" : "Find My Phone"; onClicked: netState.findMyPhoneRing() }
                LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; iconName: "screenshot"; text: appState.isRtl ? "اسکرین‌شات فوری" : "Instant Screenshot"; onClicked: syncState.pullLatestScreenshot() }
            }
            ColumnLayout {
                Layout.fillWidth: true; spacing: 3
                RowLayout {
                    Layout.fillWidth: true
                    Text { text: appState.isRtl ? "روشنایی صفحه گوشی" : "Phone Brightness"; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 10; Layout.fillWidth: true }
                    Text { text: Math.round(syncState.phoneBrightness / 2.55) + "%"; color: root.theme.primary; font.family: "Consolas"; font.pixelSize: 10 }
                }
                LuminaSlider { Layout.fillWidth: true; theme: root.theme; motion: root.motion; from: 15; to: 255; value: syncState.phoneBrightness; onMoved: function(v) { syncState.phoneBrightness = Math.round(v); } }
            }
            RowLayout {
                Layout.fillWidth: true; spacing: 6
                LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; iconName: "volDown"; text: appState.isRtl ? "صدا -" : "Vol -"; onClicked: syncState.sendPhoneVolumeKey(25) }
                LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; iconName: "volUp"; text: appState.isRtl ? "صدا +" : "Vol +"; onClicked: syncState.sendPhoneVolumeKey(24) }
                LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: dexState.privacyShieldActive; text: appState.isRtl ? "سپر حریم" : "Privacy"; onClicked: dexState.privacyShieldActive = !dexState.privacyShieldActive }
            }
            Item { Layout.fillHeight: true }
        }

        ColumnLayout {
            visible: root.qsTab === 1
            Layout.fillWidth: true; Layout.fillHeight: true; spacing: 8
            GridLayout {
                Layout.fillWidth: true; columns: 2; columnSpacing: 8; rowSpacing: 7
                LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: appState.designMode === "FrostyGlass"; iconName: "glass"; text: appState.isRtl ? "فراستی گلس" : "Frosty Glass"; onClicked: appState.designMode = (appState.designMode === "FrostyGlass" ? "Material3" : "FrostyGlass") }
                LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: appState.isJalaliCalendar; iconName: "calendar"; text: appState.isJalaliCalendar ? (appState.isRtl ? "تقویم شمسی" : "Jalali Cal") : (appState.isRtl ? "تقویم میلادی" : "Gregorian"); onClicked: appState.dexCalendarMode = appState.isJalaliCalendar ? "Gregorian" : "Jalali" }
                LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: appState.forwardNotifsToWindows; iconName: "bell"; text: appState.isRtl ? "اعلان ویندوز" : "Win Notifs"; onClicked: appState.forwardNotifsToWindows = !appState.forwardNotifsToWindows }
                LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: appState.magicInputEnabled; iconName: "magic"; text: appState.isRtl ? "مجیک موس" : "Magic Mouse"; onClicked: appState.magicInputEnabled = !appState.magicInputEnabled }
                LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; iconName: "magic"; text: appState.isRtl ? "اجرا روی گوشی" : "Open Magic App"; onClicked: netState.launchMagicMouseOnPhone() }
                LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; active: appState.lightMotion; text: appState.isRtl ? "نور ۳۶۰° دسکتاپ" : "360° Light"; onClicked: appState.lightMotion = !appState.lightMotion }
            }
            ColumnLayout {
                Layout.fillWidth: true; spacing: 3
                RowLayout {
                    Layout.fillWidth: true
                    Text { text: appState.isRtl ? "مقیاس DPI اپ‌های DeX" : "DeX App DPI"; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 10; Layout.fillWidth: true }
                    Text { text: appState.dexAppDpi + " dpi"; color: root.theme.primary; font.family: "Consolas"; font.pixelSize: 10 }
                }
                LuminaSlider { Layout.fillWidth: true; theme: root.theme; motion: root.motion; from: 130; to: 180; value: appState.dexAppDpi; onMoved: function(v) { appState.dexAppDpi = Math.round(v); } }
            }
            RowLayout {
                Layout.fillWidth: true; spacing: 6
                LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; iconName: "clipPush"; text: appState.isRtl ? "ارسال کلیپ" : "Push Clip"; onClicked: syncState.pushPcClipboardToPhone() }
                LuminaButton { Layout.fillWidth: true; theme: root.theme; motion: root.motion; compact: true; iconName: "clipPull"; text: appState.isRtl ? "دریافت کلیپ" : "Pull Clip"; onClicked: syncState.pullPhoneClipboard() }
            }
            Item { Layout.fillHeight: true }
        }
    }
}
