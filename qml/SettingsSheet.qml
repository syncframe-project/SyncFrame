import QtQuick
import QtQuick.Layouts

Item {
    id: root

    required property Item backdropTarget
    required property var theme
    signal closeRequested()

    width: 400
    height: setCol.implicitHeight + 30

    LuminaSurface {
        anchors.fill: parent
        backdropTarget: root.backdropTarget
        theme: root.theme
        radius: root.theme.cornerCard
        accentColor: root.theme.primary
    }

    ColumnLayout {
        id: setCol
        anchors.fill: parent
        anchors.margins: 15
        spacing: 12

        RowLayout {
            Layout.fillWidth: true
            Text {
                text: appState.isRtl ? "تنظیمات زبان طراحی و عیب‌یابی فاز ۰" : "Design System & Phase 0 Telemetry"
                color: root.theme.textPrimary
                font.family: root.theme.fontFamily
                font.pixelSize: 13.5
                font.weight: Font.Bold
                Layout.fillWidth: true
            }
            LuminaButton {
                theme: root.theme
                compact: true
                text: "✕"
                onClicked: root.closeRequested()
            }
        }

        // Design Language Selector
        Text {
            text: appState.isRtl ? "زبان طراحی (Lumina Frame 2.0)" : "Design Language (Lumina Frame 2.0)"
            color: root.theme.textSecondary
            font.family: root.theme.fontFamily
            font.pixelSize: 11.5
        }
        RowLayout {
            Layout.fillWidth: true
            spacing: 8
            LuminaButton {
                Layout.fillWidth: true
                theme: root.theme
                active: appState.isLiquidGlass
                text: appState.isRtl ? "شیشه مایع (Liquid Glass)" : "Liquid Glass (GPU)"
                onClicked: appState.designMode = "LiquidGlass"
            }
            LuminaButton {
                Layout.fillWidth: true
                theme: root.theme
                active: !appState.isLiquidGlass
                text: "Material 3 Expressive"
                onClicked: appState.designMode = "Material3"
            }
        }

        // Language Selector (FA RTL vs EN LTR)
        Text {
            text: appState.isRtl ? "زبان و جهت رابط کاربری" : "Language & Layout Direction"
            color: root.theme.textSecondary
            font.family: root.theme.fontFamily
            font.pixelSize: 11.5
        }
        RowLayout {
            Layout.fillWidth: true
            spacing: 8
            LuminaButton {
                Layout.fillWidth: true
                theme: root.theme
                active: appState.isRtl
                text: "فارسی (راست‌به‌چپ RTL)"
                onClicked: appState.language = "FA"
            }
            LuminaButton {
                Layout.fillWidth: true
                theme: root.theme
                active: !appState.isRtl
                text: "English (LTR)"
                onClicked: appState.language = "EN"
            }
        }

        // Phase 0 Live Exit-Criteria Diagnostics Box
        Rectangle {
            Layout.fillWidth: true
            Layout.preferredHeight: diagCol.implicitHeight + 20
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
                    color: appState.ramUsageMb < 80 ? "#6EE7B7" : "#FCD34D"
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
