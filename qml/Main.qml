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
    property bool uiReady: false

    Component.onCompleted: Qt.callLater(function() { win.uiReady = true; })

    function toggleSheet(name) {
        openSheet = (openSheet === name) ? "" : name;
    }

    LuminaTheme {
        id: lumina
    }

    LuminaMotion {
        id: luminaMotion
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

        // Click empty backdrop to smoothly retract any open sheet back into the Dynamic Bar
        MouseArea {
            anchors.fill: parent
            enabled: win.openSheet.length > 0
            onClicked: win.openSheet = ""
        }

        // 2. Frameless Top Titlebar & Drag Area (smooth entrance)
        Item {
            id: titleBar
            anchors.top: parent.top
            anchors.left: parent.left
            anchors.right: parent.right
            height: 46
            opacity: win.uiReady ? 1.0 : 0.0
            transform: Translate {
                y: win.uiReady ? 0.0 : -14.0
                Behavior on y { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.jellySpring; damping: luminaMotion.jellyDamping } }
            }
            Behavior on opacity { NumberAnimation { duration: luminaMotion.opticalFadeMs } }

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
                        text: appState.isRtl ? "• فاز ۰ (Lumina Motion 2.0)" : "• Phase 0 (Lumina Motion 2.0)"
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
                            Behavior on color { ColorAnimation { duration: 140 } }

                            transform: Scale {
                                origin.x: 14; origin.y: 12
                                xScale: cMa.pressed ? 0.86 : 1.0
                                yScale: cMa.pressed ? 0.86 : 1.0
                                Behavior on xScale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.buttonSpring; damping: luminaMotion.buttonDamping } }
                                Behavior on yScale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.buttonSpring; damping: luminaMotion.buttonDamping } }
                            }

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

        // 3. Staggered Launcher Command Deck Preview
        LauncherDeck {
            id: launcherDeck
            anchors.left: parent.left
            anchors.leftMargin: 18
            anchors.top: titleBar.bottom
            anchors.topMargin: 18
            backdropTarget: wallpaperCanvas
            theme: lumina
            motion: luminaMotion
            entered: win.uiReady
            onOpenSheet: function(name) { win.toggleSheet(name); }
        }

        // 4. Organic Anchor-Morph Wallpaper Studio Sheet (grows directly out of Dynamic Bar!)
        WallpaperStudioSheet {
            id: wallpaperSheet
            anchors.horizontalCenter: parent.horizontalCenter
            anchors.bottom: dynamicBar.top
            anchors.bottomMargin: 14
            backdropTarget: wallpaperCanvas
            theme: lumina
            motion: luminaMotion
            open: win.openSheet === "wallpaper"
            onCloseRequested: win.openSheet = ""
        }

        // 5. Organic Anchor-Morph Settings & Motion Sheet
        SettingsSheet {
            id: settingsSheet
            anchors.horizontalCenter: parent.horizontalCenter
            anchors.bottom: dynamicBar.top
            anchors.bottomMargin: 14
            backdropTarget: wallpaperCanvas
            theme: lumina
            motion: luminaMotion
            open: win.openSheet === "settings"
            onCloseRequested: win.openSheet = ""
        }

        // 6. Floating Bottom Dynamic Bar (smooth upward elastic entrance)
        DynamicBar {
            id: dynamicBar
            anchors.horizontalCenter: parent.horizontalCenter
            anchors.bottom: parent.bottom
            anchors.bottomMargin: 18
            backdropTarget: wallpaperCanvas
            theme: lumina
            motion: luminaMotion
            activeSheet: win.openSheet
            opacity: win.uiReady ? 1.0 : 0.0
            transform: Translate {
                y: win.uiReady ? 0.0 : 28.0
                Behavior on y { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.jellySpring; damping: luminaMotion.jellyDamping } }
            }
            Behavior on opacity { NumberAnimation { duration: luminaMotion.opticalFadeMs } }
            onToggleSheet: function(name) { win.toggleSheet(name); }
        }

        // 7. Elastic Kinetic Status Toast Pill
        LuminaSurface {
            id: toastPill
            anchors.horizontalCenter: parent.horizontalCenter
            anchors.top: titleBar.bottom
            anchors.topMargin: 10
            width: toastTxt.implicitWidth + 32
            height: 36
            radius: 18
            backdropTarget: wallpaperCanvas
            theme: lumina
            visible: opacity > 0.015
            opacity: appState.statusToast.length > 0 ? 1.0 : 0.0

            transform: [
                Scale {
                    origin.x: toastPill.width * 0.5; origin.y: 0
                    xScale: appState.statusToast.length > 0 ? 1.0 : 0.86
                    yScale: appState.statusToast.length > 0 ? 1.0 : 0.72
                    Behavior on xScale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.jellySpring; damping: luminaMotion.jellyDamping } }
                    Behavior on yScale { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.jellySpring; damping: luminaMotion.jellyDamping } }
                },
                Translate {
                    y: appState.statusToast.length > 0 ? 0.0 : -16.0
                    Behavior on y { enabled: !luminaMotion.reduced; SpringAnimation { spring: luminaMotion.jellySpring; damping: luminaMotion.jellyDamping } }
                }
            ]
            Behavior on opacity { NumberAnimation { duration: luminaMotion.opticalFadeMs } }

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
