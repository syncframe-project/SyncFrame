import QtQuick
import QtQuick.Controls
import QtQuick.Layouts

LuminaMorphSheet {
    id: root

    signal closeRequested()

    targetWidth: 452
    targetHeight: Math.min(parent ? parent.height - 130 : 570, studioCol.implicitHeight + 32)

    Flickable {
        anchors.fill: parent
        contentHeight: studioCol.implicitHeight
        clip: true
        boundsBehavior: Flickable.StopAtBounds

        ColumnLayout {
            id: studioCol
            width: parent.width
            spacing: 11

            RowLayout {
                Layout.fillWidth: true
                ColumnLayout {
                    spacing: 2
                    Layout.fillWidth: true
                    Text {
                        text: appState.isRtl ? "استودیوی کریستال 4K و شیدر GPU" : "4K Crystal & GPU Shader Studio"
                        color: root.theme.textPrimary
                        font.family: root.theme.fontFamily
                        font.pixelSize: 14
                        font.weight: Font.Bold
                    }
                    Text {
                        text: appState.isRtl
                            ? "رندر مستقیم ۱۲۰ فریم روی GPU با نور دوتایی Monet و انعکاس زنده کف"
                            : "Real-time 120Hz GPU Monet dual-tone refraction & live mirrored floor"
                        color: root.theme.textSecondary
                        font.family: root.theme.fontFamily
                        font.pixelSize: 10.5
                    }
                }
                LuminaButton {
                    theme: root.theme
                    motion: root.motion
                    compact: true
                    text: "✕"
                    onClicked: root.closeRequested()
                }
            }

            // 2x2 Grid of 4 Flagship 4K .sfwall Wallpapers with Staggered Reveal
            GridLayout {
                Layout.fillWidth: true
                columns: 2
                columnSpacing: 8
                rowSpacing: 8

                Repeater {
                    model: [
                        { key: "rostam", fa: "رستم کریستالی 4K", en: "Crystal Rostam 4K" },
                        { key: "rose",   fa: "گل رز شیشه‌ای 4K", en: "Crystal Rose 4K"   },
                        { key: "owl",    fa: "جغد و طاووس 4K",   en: "Crystal Owl 4K"    },
                        { key: "logo",   fa: "لوگوی SyncFrame",  en: "SyncFrame Glass"   }
                    ]

                    delegate: StaggeredReveal {
                        required property var modelData
                        required property int index
                        motion: root.motion
                        active: root.open
                        orderIndex: index + 1
                        Layout.fillWidth: true
                        Layout.preferredHeight: 98

                        property bool isActive: appState.activeWallpaperKey === modelData.key

                        Rectangle {
                            id: wpCard
                            anchors.fill: parent
                            radius: 14
                            color: isActive ? root.theme.primaryContainer : Qt.rgba(1, 1, 1, 0.05)
                            border.width: isActive ? 1.5 : 1.0
                            border.color: isActive ? root.theme.primary : Qt.rgba(1, 1, 1, 0.14)

                            Behavior on color { ColorAnimation { duration: root.motion.opticalColorMs } }
                            Behavior on border.color { ColorAnimation { duration: root.motion.opticalColorMs } }

                            transform: Scale {
                                origin.x: wpCard.width * 0.5
                                origin.y: wpCard.height * 0.5
                                xScale: wpMa.pressed ? 0.94 : (wpMa.containsMouse ? 1.03 : 1.0)
                                yScale: wpMa.pressed ? 0.92 : (wpMa.containsMouse ? 1.03 : 1.0)
                                Behavior on xScale { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.buttonSpring; damping: root.motion.buttonDamping } }
                                Behavior on yScale { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.buttonSpring; damping: root.motion.buttonDamping } }
                            }

                            ColumnLayout {
                                anchors.fill: parent
                                anchors.margins: 6
                                spacing: 4

                                Rectangle {
                                    Layout.fillWidth: true
                                    Layout.fillHeight: true
                                    radius: 10
                                    color: "#000000"
                                    clip: true

                                    Image {
                                        anchors.fill: parent
                                        source: "image://sfwall/thumb_" + modelData.key
                                        fillMode: Image.PreserveAspectCrop
                                        smooth: true
                                    }
                                }

                                Text {
                                    Layout.fillWidth: true
                                    text: (isActive ? "✓ " : "") + (appState.isRtl ? modelData.fa : modelData.en)
                                    color: "#FFFFFF"
                                    font.family: root.theme.fontFamily
                                    font.pixelSize: 11
                                    font.weight: isActive ? Font.Bold : Font.Medium
                                    horizontalAlignment: Text.AlignHCenter
                                }
                            }

                            MouseArea {
                                id: wpMa
                                anchors.fill: parent
                                hoverEnabled: true
                                cursorShape: Qt.PointingHandCursor
                                onClicked: appState.selectBuiltInWallpaper(modelData.key)
                            }
                        }
                    }
                }
            }

            // Custom .sfwall / PNG / JPG Importer + Copy 4K AI Prompt
            RowLayout {
                Layout.fillWidth: true
                spacing: 8
                LuminaButton {
                    Layout.fillWidth: true
                    theme: root.theme
                    motion: root.motion
                    compact: true
                    iconGlyph: "📂"
                    text: appState.isRtl ? "انتخاب عکس / .sfwall" : "Import Image / .sfwall"
                    onClicked: appState.browseAndImportWallpaper()
                }
                LuminaButton {
                    Layout.fillWidth: true
                    theme: root.theme
                    motion: root.motion
                    compact: true
                    iconGlyph: "📋"
                    text: appState.isRtl ? "کپی پرامپت 4K" : "Copy 4K AI Prompt"
                    onClicked: appState.copyAiWallpaperPrompt()
                }
            }

            // Live Monet Dual-Tone Swatches
            ColumnLayout {
                Layout.fillWidth: true
                spacing: 6
                RowLayout {
                    Layout.fillWidth: true
                    Text {
                        text: appState.isRtl ? "تست زنده پالت دوتایی Monet" : "Live Monet Dual-Tone Test"
                        color: root.theme.textSecondary
                        font.family: root.theme.fontFamily
                        font.pixelSize: 11
                        Layout.fillWidth: true
                    }
                    Text {
                        text: appState.primaryHex + "  /  " + appState.secondaryHex + " (" + Math.round(appState.hueSeparationDeg) + "°)"
                        color: root.theme.primary
                        font.family: "Consolas"
                        font.pixelSize: 10.5
                    }
                }

                RowLayout {
                    Layout.fillWidth: true
                    spacing: 8

                    Repeater {
                        model: [
                            { p: "#F72585", s: "#7209B7" },
                            { p: "#00D4FF", s: "#C026D3" },
                            { p: "#F59E0B", s: "#E11D48" },
                            { p: "#10B981", s: "#2563EB" },
                            { p: "#8B5CF6", s: "#FB7185" },
                            { p: "#EF4444", s: "#4F46E5" }
                        ]
                        delegate: Rectangle {
                            id: swCard
                            required property var modelData
                            Layout.fillWidth: true
                            Layout.preferredHeight: 28
                            radius: 14
                            border.width: 1.4
                            border.color: Qt.rgba(1, 1, 1, swMa.containsMouse ? 0.80 : 0.25)
                            gradient: Gradient {
                                orientation: Gradient.Horizontal
                                GradientStop { position: 0.0; color: modelData.p }
                                GradientStop { position: 1.0; color: modelData.s }
                            }
                            transform: Scale {
                                origin.x: swCard.width * 0.5
                                origin.y: swCard.height * 0.5
                                xScale: swMa.pressed ? 0.88 : (swMa.containsMouse ? 1.08 : 1.0)
                                yScale: swMa.pressed ? 0.85 : (swMa.containsMouse ? 1.08 : 1.0)
                                Behavior on xScale { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.buttonSpring; damping: root.motion.buttonDamping } }
                                Behavior on yScale { enabled: !root.motion.reduced; SpringAnimation { spring: root.motion.buttonSpring; damping: root.motion.buttonDamping } }
                            }

                            MouseArea {
                                id: swMa
                                anchors.fill: parent
                                hoverEnabled: true
                                cursorShape: Qt.PointingHandCursor
                                onClicked: appState.applyMonetSeed(modelData.p, modelData.s)
                            }
                        }
                    }
                }
            }

            // Live GPU Sliders & Jelly Switches
            ColumnLayout {
                Layout.fillWidth: true
                spacing: 6

                RowLayout {
                    Layout.fillWidth: true
                    Text {
                        text: appState.isRtl ? "شدت نور کریستالی GPU" : "GPU Crystal Light Intensity"
                        color: root.theme.textSecondary
                        font.family: root.theme.fontFamily
                        font.pixelSize: 11.5
                        Layout.fillWidth: true
                    }
                    Text {
                        text: Math.round(appState.lightIntensity * 100) + "%"
                        color: root.theme.primary
                        font.family: "Consolas"
                        font.pixelSize: 11.5
                        font.weight: Font.Bold
                    }
                }
                Slider {
                    Layout.fillWidth: true
                    from: 0.0; to: 1.5; value: appState.lightIntensity
                    onMoved: appState.lightIntensity = value
                }

                RowLayout {
                    Layout.fillWidth: true
                    Text {
                        text: appState.isRtl ? "تیرگی ملایم پس‌زمینه" : "Wallpaper Dimmer"
                        color: root.theme.textSecondary
                        font.family: root.theme.fontFamily
                        font.pixelSize: 11.5
                        Layout.fillWidth: true
                    }
                    Text {
                        text: Math.round(appState.wallpaperDim * 100) + "%"
                        color: root.theme.textSecondary
                        font.family: "Consolas"
                        font.pixelSize: 11.5
                    }
                }
                Slider {
                    Layout.fillWidth: true
                    from: 0.0; to: 0.65; value: appState.wallpaperDim
                    onMoved: appState.wallpaperDim = value
                }

                RowLayout {
                    Layout.fillWidth: true
                    spacing: 8
                    LuminaButton {
                        Layout.fillWidth: true
                        theme: root.theme
                        motion: root.motion
                        compact: true
                        active: appState.lightMotion
                        text: appState.isRtl ? "چرخش ۳۶۰° نور" : "360° Light Orbit"
                        onClicked: appState.lightMotion = !appState.lightMotion
                    }
                    LuminaButton {
                        Layout.fillWidth: true
                        theme: root.theme
                        motion: root.motion
                        compact: true
                        active: appState.floorReflection
                        text: appState.isRtl ? "انعکاس آینه‌ای کف" : "Mirror Floor Reflection"
                        onClicked: appState.floorReflection = !appState.floorReflection
                    }
                }
            }
        }
    }
}
