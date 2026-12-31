import QtQuick
import QtQuick.Layouts
import QtQuick.Window

Window {
    id: win
    width: 1360
    height: 780
    minimumWidth: 960
    minimumHeight: 580
    visible: true
    color: "#000000"
    title: "SyncFrame 2.0 — Lumina Frame (Phase 0)"
    flags: Qt.Window | Qt.FramelessWindowHint | Qt.WindowMinimizeButtonHint | Qt.WindowMaximizeButtonHint

    property string openSheet: ""

    function toggleSheet(name) {
        openSheet = (openSheet === name) ? "" : name;
    }

    LuminaTheme {
        id: lumina
    }

    Item {
        id: rootLayout
        anchors.fill: parent
        LayoutMirroring.enabled: appState.isRtl
        LayoutMirroring.childrenInherit: true

        // 1. Live 120Hz 4K GPU Crystal Wallpaper Backdrop
        CrystalWallpaperCanvas {
            id: wallpaperCanvas
            anchors.fill: parent
        }

        // 2. Frameless Top Titlebar & Drag Area
        Item {
            id: titleBar
            anchors.top: parent.top
            anchors.left: parent.left
            anchors.right: parent.right
            height: 46

            // Native Win11 system move & double-click maximize
            MouseArea {
                anchors.fill: parent
                onPressed: win.startSystemMove()
                onDoubleClicked: {
                    if (win.visibility === Window.Maximized) win.showNormal();
                    else win.showMaximized();
                }
            }

            // Brand Pill
            LuminaSurface {
                anchors.verticalCenter: parent.verticalCenter
                anchors.left: parent.left
                anchors.leftMargin: 16
                width: brandRow.implicitWidth + 24
                height: 32
                radius: 16
                backdropTarget: wallpaperCanvas
                theme: lumina

                Row {
                    id: brandRow
                    anchors.centerIn: parent
                    spacing: 8

                    Rectangle {
                        width: 8; height: 8; radius: 4
                        color: lumina.primary
                        anchors.verticalCenter: parent.verticalCenter
                    }
                    Text {
                        text: "SyncFrame 2.0"
                        color: lumina.textPrimary
                        font.family: lumina.fontFamily
                        font.pixelSize: 12.5
                        font.weight: Font.Bold
                        anchors.verticalCenter: parent.verticalCenter
                    }
                    Text {
                        text: appState.isRtl ? "• فاز ۰ (موتور GPU)" : "• Phase 0 (GPU Core)"
                        color: lumina.textSecondary
                        font.family: lumina.fontFamily
                        font.pixelSize: 11
                        anchors.verticalCenter: parent.verticalCenter
                    }
                }
            }

            // Window Controls Pill (Minimize / Maximize / Close)
            LuminaSurface {
                anchors.verticalCenter: parent.verticalCenter
                anchors.right: parent.right
                anchors.rightMargin: 16
                width: ctrlRow.implicitWidth + 14
                height: 32
                radius: 16
                backdropTarget: wallpaperCanvas
                theme: lumina

                Row {
                    id: ctrlRow
                    anchors.centerIn: parent
                    spacing: 4

                    Repeater {
                        model: [
                            { glyph: "—", action: "min", danger: false },
                            { glyph: "▢", action: "max", danger: false },
                            { glyph: "✕", action: "cls", danger: true  }
                        ]
                        delegate: Rectangle {
                            required property var modelData
                            width: 28; height: 24; radius: 12
                            color: cMa.containsMouse
                                ? (modelData.danger ? "#DC2626" : Qt.rgba(1, 1, 1, 0.16))
                                : "transparent"
                            Text {
                                anchors.centerIn: parent
                                text: modelData.glyph
                                color: "#FFFFFF"
                                font.pixelSize: 11
                            }
                            MouseArea {
                                id: cMa
                                anchors.fill: parent
                                hoverEnabled: true
                                cursorShape: Qt.PointingHandCursor
                                onClicked: {
                                    if (modelData.action === "min") win.showMinimized();
                                    else if (modelData.action === "max") {
                                        if (win.visibility === Window.Maximized) win.showNormal();
                                        else win.showMaximized();
                                    } else Qt.quit();
                                }
                            }
                        }
                    }
                }
            }
        }

        // 3. Left/Right Launcher Command Deck Preview
        LauncherDeck {
            id: launcherDeck
            anchors.left: parent.left
            anchors.leftMargin: 18
            anchors.top: titleBar.bottom
            anchors.topMargin: 18
            backdropTarget: wallpaperCanvas
            theme: lumina
            onOpenSheet: function(name) { win.toggleSheet(name); }
        }

        // 4. Morphing Wallpaper Studio Sheet
        WallpaperStudioSheet {
            id: wallpaperSheet
            anchors.horizontalCenter: parent.horizontalCenter
            anchors.bottom: dynamicBar.top
            anchors.bottomMargin: 14
            backdropTarget: wallpaperCanvas
            theme: lumina
            visible: opacity > 0.01
            opacity: win.openSheet === "wallpaper" ? 1.0 : 0.0
            scale: win.openSheet === "wallpaper" ? 1.0 : 0.94
            onCloseRequested: win.openSheet = ""

            Behavior on opacity { NumberAnimation { duration: 190; easing.type: Easing.OutCubic } }
            Behavior on scale { SpringAnimation { spring: 6.5; damping: 0.45 } }
        }

        // 5. Morphing Settings & Telemetry Sheet
        SettingsSheet {
            id: settingsSheet
            anchors.horizontalCenter: parent.horizontalCenter
            anchors.bottom: dynamicBar.top
            anchors.bottomMargin: 14
            backdropTarget: wallpaperCanvas
            theme: lumina
            visible: opacity > 0.01
            opacity: win.openSheet === "settings" ? 1.0 : 0.0
            scale: win.openSheet === "settings" ? 1.0 : 0.94
            onCloseRequested: win.openSheet = ""

            Behavior on opacity { NumberAnimation { duration: 190; easing.type: Easing.OutCubic } }
            Behavior on scale { SpringAnimation { spring: 6.5; damping: 0.45 } }
        }

        // 6. Floating Bottom Dynamic Bar
        DynamicBar {
            id: dynamicBar
            anchors.horizontalCenter: parent.horizontalCenter
            anchors.bottom: parent.bottom
            anchors.bottomMargin: 18
            backdropTarget: wallpaperCanvas
            theme: lumina
            activeSheet: win.openSheet
            onToggleSheet: function(name) { win.toggleSheet(name); }
        }

        // 7. Kinetic Status Toast Pill
        LuminaSurface {
            anchors.horizontalCenter: parent.horizontalCenter
            anchors.top: titleBar.bottom
            anchors.topMargin: 10
            width: toastTxt.implicitWidth + 32
            height: 36
            radius: 18
            backdropTarget: wallpaperCanvas
            theme: lumina
            visible: opacity > 0.01
            opacity: appState.statusToast.length > 0 ? 1.0 : 0.0

            Behavior on opacity { NumberAnimation { duration: 180 } }

            Text {
                id: toastTxt
                anchors.centerIn: parent
                text: appState.statusToast
                color: "#FFFFFF"
                font.family: lumina.fontFamily
                font.pixelSize: 12
                font.weight: Font.Medium
            }
        }

        // 8. Native Frameless Window Edge Resize Handles
        MouseArea {
            anchors.right: parent.right; anchors.bottom: parent.bottom
            width: 14; height: 14; cursorShape: Qt.SizeFDiagCursor
            onPressed: win.startSystemResize(Qt.RightEdge | Qt.BottomEdge)
        }
        MouseArea {
            anchors.left: parent.left; anchors.bottom: parent.bottom
            width: 14; height: 14; cursorShape: Qt.SizeBDiagCursor
            onPressed: win.startSystemResize(Qt.LeftEdge | Qt.BottomEdge)
        }
    }
}
