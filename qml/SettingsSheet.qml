import QtQuick
import QtQuick.Layouts

LuminaMorphSheet {
    id: root

    signal closeRequested()

    targetWidth: 420
    targetHeight: setCol.implicitHeight + 32

    ColumnLayout {
        id: setCol
        anchors.fill: parent
        spacing: 11

        RowLayout {
            Layout.fillWidth: true
            Text {
                text: appState.isRtl ? "زبان طراحی، انیمیشن و عیب‌یابی فاز ۰" : "Design, Motion & Phase 0 Telemetry"
                color: root.theme.textPrimary
                font.family: root.theme.fontFamily
                font.pixelSize: 13.5
                font.weight: Font.Bold
                Layout.fillWidth: true
            }
            LuminaButton {
                theme: root.theme
                motion: root.motion
                compact: true
                text: "✕"
                onClicked: root.closeRequested()
            }
        }

        // Elastic Sliding Pill for Design Mode
        StaggeredReveal {
            motion: root.motion
            active: root.open
            orderIndex: 1
            Layout.fillWidth: true
            Layout.preferredHeight: 60

            ColumnLayout {
                anchors.fill: parent
                spacing: 5
                Text {
                    text: appState.isRtl ? "زبان طراحی (Lumina Frame 2.0)" : "Design Language (Lumina Frame 2.0)"
                    color: root.theme.textSecondary
                    font.family: root.theme.fontFamily
                    font.pixelSize: 11
                }
                SlidingPillToggle {
                    Layout.fillWidth: true
                    theme: root.theme
                    motion: root.motion
                    leftText: appState.isRtl ? "شیشه مایع (Liquid Glass)" : "Liquid Glass (GPU)"
                    rightText: "Material 3 Expressive"
                    selectedIndex: appState.isLiquidGlass ? 0 : 1
                    onSelected: function(idx) { appState.designMode = (idx === 0) ? "LiquidGlass" : "Material3"; }
                }
            }
        }

        // Elastic Sliding Pill for Language (RTL vs LTR)
        StaggeredReveal {
            motion: root.motion
            active: root.open
            orderIndex: 2
            Layout.fillWidth: true
            Layout.preferredHeight: 60

            ColumnLayout {
                anchors.fill: parent
                spacing: 5
                Text {
                    text: appState.isRtl ? "زبان و جهت رابط کاربری" : "Language & Layout Direction"
                    color: root.theme.textSecondary
                    font.family: root.theme.fontFamily
                    font.pixelSize: 11
                }
                SlidingPillToggle {
                    Layout.fillWidth: true
                    theme: root.theme
                    motion: root.motion
                    leftText: "فارسی (راست‌به‌چپ RTL)"
                    rightText: "English (LTR)"
                    selectedIndex: appState.isRtl ? 0 : 1
                    onSelected: function(idx) { appState.language = (idx === 0) ? "FA" : "EN"; }
                }
            }
        }

        // Lumina Motion 2.0 Toggle (Fluid Jelly Physics vs Reduce Motion)
        StaggeredReveal {
            motion: root.motion
            active: root.open
            orderIndex: 3
            Layout.fillWidth: true
            Layout.preferredHeight: 60

            ColumnLayout {
                anchors.fill: parent
                spacing: 5
                Text {
                    text: appState.isRtl ? "موتور انیمیشن (Lumina Motion 2.0)" : "Motion Engine (Lumina Motion 2.0)"
                    color: root.theme.textSecondary
                    font.family: root.theme.fontFamily
                    font.pixelSize: 11
                }
                SlidingPillToggle {
                    Layout.fillWidth: true
                    theme: root.theme
                    motion: root.motion
                    leftText: appState.isRtl ? "فیزیک ژله‌ای ۱۲۰ هرتز" : "120Hz Fluid Jelly"
                    rightText: appState.isRtl ? "کاهش حرکت" : "Reduce Motion"
                    selectedIndex: appState.reduceMotion ? 1 : 0
                    onSelected: function(idx) { appState.reduceMotion = (idx === 1); }
                }
            }
        }

        // Phase 0 Live Exit-Criteria Telemetry
        StaggeredReveal {
            motion: root.motion
            active: root.open
            orderIndex: 4
            Layout.fillWidth: true
            Layout.preferredHeight: diagCol.implicitHeight + 20

            Rectangle {
                anchors.fill: parent
                radius: 14
                color: Qt.rgba(0, 0, 0, 0.36)
                border.width: 1
                border.color: Qt.rgba(1, 1, 1, 0.10)

                ColumnLayout {
                    id: diagCol
                    anchors.fill: parent
                    anchors.margins: 10
                    spacing: 5

                    Text {
                        text: appState.isRtl ? "گزارش زنده سخت‌افزار (معیار خروج فاز ۰)" : "Live Hardware Telemetry (Phase 0 Exit Criteria)"
                        color: root.theme.primary
                        font.family: root.theme.fontFamily
                        font.pixelSize: 11
                        font.weight: Font.Bold
                    }
                    Text {
                        text: "GPU RHI Backend : " + appState.rhiBackend
                        color: root.theme.textPrimary; font.family: "Consolas"; font.pixelSize: 11
                    }
                    Text {
                        text: "Process RAM     : " + appState.ramUsageMb.toFixed(1) + " MB (Single Native Process)"
                        color: appState.ramUsageMb < 85 ? "#6EE7B7" : "#FCD34D"
                        font.family: "Consolas"; font.pixelSize: 11
                    }
                    Text {
                        text: "Render Rate     : " + appState.fps + " FPS (GPU ShaderEffect)"
                        color: "#6EE7B7"; font.family: "Consolas"; font.pixelSize: 11
                    }
                    Text {
                        text: "Active .sfwall  : " + appState.wallpaperName + " (" + (appState.isSmoothGlass ? "SmoothGlass" : "FacetedCrystal") + ", y=" + appState.contactY.toFixed(3) + ")"
                        color: root.theme.textSecondary; font.family: "Consolas"; font.pixelSize: 10.5
                        elide: Text.ElideRight; Layout.fillWidth: true
                    }
                }
            }
        }
    }
}
