import QtQuick
import QtQuick.Layouts
import QtQuick.Window

Window {
    id: win
    width: 470; height: 470
    minimumWidth: 420; minimumHeight: 420
    visible: true
    color: "transparent"
    title: "SyncFrame 1.0 — Magic Mouse & Presenter"
    flags: Qt.Window | Qt.FramelessWindowHint
    transientParent: null

    signal closedRequested()

    Component.onCompleted: appState.registerGlassWindow(win, true, true)
    onClosing: closedRequested()

    LuminaTheme { id: lumina }
    LuminaMotion { id: luminaMotion }

    AcrylicShell {
        anchors.fill: parent
        theme: lumina
        cornerRadius: lumina.isLiquidGlass ? 20 : 26
        LayoutMirroring.enabled: appState.isRtl
        LayoutMirroring.childrenInherit: true

        ColumnLayout {
            anchors.fill: parent; anchors.margins: 16; spacing: 12

            Item {
                Layout.fillWidth: true; Layout.preferredHeight: 34
                MouseArea { anchors.fill: parent; onPressed: win.startSystemMove() }
                RowLayout {
                    anchors.fill: parent; spacing: 8
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "home"; tipText: appState.isRtl ? "بازگشت به لانچر" : "Back to Launcher"; onClicked: win.close() }
                    LuminaIcon { name: "magic"; width: 18; height: 18; color: lumina.primary }
                    Text { text: appState.isRtl ? "مجیک موس و کنترل ارائه (Presenter)" : "Magic Mouse & Presenter"; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 14; font.weight: Font.Bold; Layout.fillWidth: true }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "minimize"; onClicked: win.showMinimized() }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "close"; danger: true; onClicked: win.close() }
                }
            }

            Rectangle {
                Layout.fillWidth: true; Layout.preferredHeight: 92; radius: 16
                color: Qt.rgba(0, 0, 0, 0.28); border.width: 1; border.color: appState.magicInputEnabled ? lumina.primary : Qt.rgba(1, 1, 1, 0.14)
                ColumnLayout {
                    anchors.fill: parent; anchors.margins: 12; spacing: 6
                    RowLayout {
                        Layout.fillWidth: true; spacing: 8
                        Rectangle { width: 9; height: 9; radius: 5; color: appState.magicInputEnabled ? "#10B981" : "#EF4444" }
                        Text { text: appState.magicInputEnabled ? (appState.isRtl ? "گیرنده UDP 53555 فعال و آماده ارائه" : "UDP 53555 Receiver Active") : (appState.isRtl ? "مجیک موس غیرفعال است" : "Magic Mouse Paused"); color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 12; font.weight: Font.Bold; Layout.fillWidth: true }
                        LuminaButton { theme: lumina; motion: luminaMotion; compact: true; active: appState.magicInputEnabled; text: appState.magicInputEnabled ? (appState.isRtl ? "فعال" : "ON") : (appState.isRtl ? "خاموش" : "OFF"); onClicked: appState.magicInputEnabled = !appState.magicInputEnabled }
                    }
                    Text {
                        Layout.fillWidth: true; wrapMode: Text.Wrap
                        text: appState.isRtl ? "گوشی خود را به تاچ‌پد دقیق، ایرماوس ژیروسکوپی، نشانگر لیزری و ریموت اسلاید تبدیل کن." : "Turn your phone into a precision trackpad, gyro air-mouse, laser pointer & slide clicker."
                        color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 10
                    }
                }
            }

            LuminaButton {
                Layout.fillWidth: true; theme: lumina; motion: luminaMotion; active: true; iconName: "magic"
                text: appState.isRtl ? "باز کردن مستقیم مجیک موس روی گوشی" : "Launch Magic Mouse on Phone"
                onClicked: netState.launchMagicMouseOnPhone()
            }

            ColumnLayout {
                Layout.fillWidth: true; spacing: 4
                RowLayout {
                    Layout.fillWidth: true
                    Text { text: appState.isRtl ? "حساسیت حرکت موس و ایرماوس" : "Cursor & Gyro Sensitivity"; color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 11; Layout.fillWidth: true }
                    Text { LayoutMirroring.enabled: false; text: appState.magicSensitivity.toFixed(2) + "x"; color: lumina.primary; font.family: "Consolas"; font.pixelSize: 11; font.weight: Font.Bold }
                }
                LuminaSlider { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; from: 0.3; to: 3.0; value: appState.magicSensitivity; onMoved: function(v) { appState.magicSensitivity = v; } }
            }

            GridLayout {
                Layout.fillWidth: true; columns: 2; columnSpacing: 8; rowSpacing: 8
                LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; active: appState.magicVolSlides; text: appState.isRtl ? "اسلاید با کلیدهای ولوم" : "Volume-Key Slides"; onClicked: appState.magicVolSlides = !appState.magicVolSlides }
                LuminaButton { Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; active: mirrorState.laserActive; iconName: "laser"; text: appState.isRtl ? "تست نشانگر لیزری" : "Toggle Laser Dot"; onClicked: mirrorState.laserActive = !mirrorState.laserActive }
            }

            Rectangle {
                Layout.fillWidth: true; Layout.fillHeight: true; radius: 14
                color: Qt.rgba(1, 1, 1, 0.04); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.09)
                ColumnLayout {
                    anchors.fill: parent; anchors.margins: 12; spacing: 5
                    Text { text: appState.isRtl ? "راهنمای سریع ارائه:" : "Quick Presenter Controls:"; color: lumina.primary; font.family: lumina.fontFamily; font.pixelSize: 11; font.weight: Font.Bold }
                    Text { Layout.fillWidth: true; wrapMode: Text.Wrap; text: appState.isRtl ? "• کشیدن انگشت روی صفحه گوشی = حرکت نرم موس ویندوز\n• ضربه کوتاه = کلیک چپ • دبل‌تپ = دبل‌کلیک\n• دکمه ایرماوس = کنترل نشانگر با حرکت دست در هوا\n• کلید ولوم بالا / پایین = اسلاید بعدی / قبلی در پاورپوینت" : "• Drag on phone pad = Smooth Windows cursor\n• Tap = Left click • Double-tap = Double-click\n• Gyro Air Mouse = Point & move in mid-air\n• Volume Up / Down = Next / Previous presentation slide"; color: "#CBD5E1"; font.family: lumina.fontFamily; font.pixelSize: 10; lineHeight: 1.4 }
                }
            }
        }
        LuminaToastBanner { theme: lumina; bottomOffset: 14 }
    }
}
