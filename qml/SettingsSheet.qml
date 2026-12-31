import QtQuick
import QtQuick.Layouts

LuminaMorphSheet {
    id: root
    signal closeRequested()
    targetWidth: 460
    targetHeight: setCol.implicitHeight + 32

    ColumnLayout {
        id: setCol
        anchors.fill: parent
        spacing: 11

        RowLayout {
            Layout.fillWidth: true
            Text { text: appState.isRtl ? "زبان طراحی، گرافیک و تله‌متری" : "Design, Graphics & Telemetry"; color: root.theme.textPrimary; font.family: root.theme.fontFamily; font.pixelSize: 14; font.weight: Font.Bold; Layout.fillWidth: true }
            LuminaButton { theme: root.theme; motion: root.motion; compact: true; text: "✕"; onClicked: root.closeRequested() }
        }

        StaggeredReveal {
            motion: root.motion; active: root.open; orderIndex: 1; Layout.fillWidth: true; Layout.preferredHeight: 60
            ColumnLayout {
                anchors.fill: parent; spacing: 5
                Text { text: appState.isRtl ? "زبان طراحی (Lumina Frame 2.0)" : "Design Language (Lumina Frame 2.0)"; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 11 }
                SlidingPillToggle {
                    Layout.fillWidth: true; theme: root.theme; motion: root.motion
                    options: [ appState.isRtl ? "شیشه مات (Frosty Glass)" : "Frosty Glass (GPU)", "Material 3 Expressive" ]
                    selectedIndex: appState.isLiquidGlass ? 0 : 1
                    onSelected: function(idx) { appState.designMode = (idx === 0) ? "LiquidGlass" : "Material3"; }
                }
            }
        }

        StaggeredReveal {
            motion: root.motion; active: root.open; orderIndex: 2; Layout.fillWidth: true; Layout.preferredHeight: 60
            ColumnLayout {
                anchors.fill: parent; spacing: 5
                Text { text: appState.isRtl ? "زبان و جهت رابط کاربری" : "Language & Layout Direction"; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 11 }
                SlidingPillToggle {
                    Layout.fillWidth: true; theme: root.theme; motion: root.motion
                    options: ["فارسی (راست‌به‌چپ)", "English (LTR)"]
                    selectedIndex: appState.isRtl ? 0 : 1
                    onSelected: function(idx) { appState.language = (idx === 0) ? "FA" : "EN"; }
                }
            }
        }

        StaggeredReveal {
            motion: root.motion; active: root.open; orderIndex: 3; Layout.fillWidth: true; Layout.preferredHeight: 74
            ColumnLayout {
                anchors.fill: parent; spacing: 5
                Text { text: appState.isRtl ? "حالت گرافیکی و نرخ فریم" : "Graphics Performance & Refresh Profile"; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 11 }
                SlidingPillToggle {
                    Layout.fillWidth: true; theme: root.theme; motion: root.motion
                    options: appState.isRtl ? ["بالا (حداکثر Hz)", "متعادل (متغیر)", "کم‌مصرف (Low)"] : ["High (Max Hz)", "Balanced (Adaptive)", "Low (Power Save)"]
                    selectedIndex: appState.graphicsModeIndex
                    onSelected: function(idx) { appState.setGraphicsModeByIndex(idx); }
                }
                Text {
                    text: appState.graphicsMode === "High"
                        ? (appState.isRtl ? "حداکثر رفرش‌ریت مانیتور (144Hz) + تمام انیمیشن‌های ژله‌ای بدون محدودیت" : "Max monitor refresh rate + all 120Hz+ jelly animations uncapped")
                        : (appState.graphicsMode === "Balanced"
                            ? (appState.isRtl ? "فریم متغیر هوشمند (آرام در حالت بیکاری، نرم هنگام تعامل) با حفظ تمام انیمیشن‌ها" : "Adaptive variable FPS (low idle power, smooth bursts on interaction) keeping ALL animations")
                            : (appState.isRtl ? "کاهش حرکت و توقف چرخش مداوم برای کمترین مصرف انرژی" : "Reduce Motion & static idle wallpaper for minimum power"))
                    color: root.theme.primary; font.family: root.theme.fontFamily; font.pixelSize: 10; elide: Text.ElideRight; Layout.fillWidth: true
                }
            }
        }

        StaggeredReveal {
            motion: root.motion; active: root.open; orderIndex: 4; Layout.fillWidth: true; Layout.preferredHeight: diagCol.implicitHeight + 20
            Rectangle {
                anchors.fill: parent; radius: 14; color: Qt.rgba(0, 0, 0, 0.36); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)
                ColumnLayout {
                    id: diagCol; anchors.fill: parent; anchors.margins: 10; spacing: 5
                    Text { text: appState.isRtl ? "گزارش زنده سخت‌افزار و هسته" : "Live Hardware & Core Telemetry"; color: root.theme.primary; font.family: root.theme.fontFamily; font.pixelSize: 11; font.weight: Font.Bold; Layout.fillWidth: true }
                    ColumnLayout {
                        Layout.fillWidth: true; LayoutMirroring.enabled: false; LayoutMirroring.childrenInherit: true; spacing: 3
                        Text { text: "GPU RHI Backend : " + appState.rhiBackend + " (" + appState.graphicsMode + ")"; color: root.theme.textPrimary; font.family: "Consolas"; font.pixelSize: 11; horizontalAlignment: Text.AlignLeft; Layout.fillWidth: true }
                        Text { text: "Process RAM     : " + appState.ramUsageMb.toFixed(1) + " MB (Shared 1/4-Res Blur)"; color: appState.ramUsageMb < 360 ? "#6EE7B7" : "#FCD34D"; font.family: "Consolas"; font.pixelSize: 11; horizontalAlignment: Text.AlignLeft; Layout.fillWidth: true }
                        Text { text: "Render Rate     : " + appState.fps + " FPS"; color: "#6EE7B7"; font.family: "Consolas"; font.pixelSize: 11; horizontalAlignment: Text.AlignLeft; Layout.fillWidth: true }
                        Text { text: "Native Core     : Phase 2 (WinUSB + Daemon DEX | SAS " + netState.e2eSasCode + ")"; color: root.theme.textSecondary; font.family: "Consolas"; font.pixelSize: 10; horizontalAlignment: Text.AlignLeft; elide: Text.ElideRight; Layout.fillWidth: true }
                    }
                }
            }
        }
    }
}
