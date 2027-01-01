import QtQuick
QtObject {
    id: root
    readonly property bool isLiquidGlass: appState.isLiquidGlass
    readonly property bool isRtl: appState.isRtl
    readonly property real blurLevel: appState.glassBlurLevel
    readonly property color primary: appState.primaryColor
    readonly property color secondary: appState.secondaryColor

    // Material 3 Expressive Tonal Surfaces vs Frosty Glass Translucent Obsidian
    readonly property color m3Surface: Qt.tint("#131218", Qt.rgba(primary.r, primary.g, primary.b, 0.06))
    readonly property color m3SurfaceContainer: Qt.tint("#1E1C26", Qt.rgba(primary.r, primary.g, primary.b, 0.11))
    readonly property color m3SurfaceContainerHigh: Qt.tint("#282534", Qt.rgba(primary.r, primary.g, primary.b, 0.16))
    readonly property color m3PrimaryContainer: Qt.tint("#2D223B", Qt.rgba(primary.r, primary.g, primary.b, 0.42))
    readonly property color m3OutlineVariant: Qt.rgba(primary.r, primary.g, primary.b, 0.28)

    readonly property color surfaceTint: isLiquidGlass
        ? Qt.rgba(0.045, 0.055, 0.088, 0.28 + blurLevel * 0.34)
        : m3SurfaceContainer

    readonly property color primaryContainer: isLiquidGlass
        ? Qt.rgba(primary.r, primary.g, primary.b, 0.30)
        : m3PrimaryContainer

    readonly property color textPrimary: "#F8FAFC"
    readonly property color textSecondary: isLiquidGlass ? "#B4BFD4" : "#C4BFD4"
    readonly property real cornerCard: isLiquidGlass ? 18 : 28
    readonly property real blurStrength: isLiquidGlass ? (4.0 + blurLevel * 14.0) : 0.0
    readonly property real refractStrength: isLiquidGlass ? (0.18 + blurLevel * 0.25) : 0.0
    readonly property string fontFamily: isRtl ? appState.persianFontFamily : "Segoe UI Variable Text"
}
