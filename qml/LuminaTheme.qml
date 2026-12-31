import QtQuick
QtObject {
    id: root
    readonly property bool isLiquidGlass: appState.isLiquidGlass
    readonly property bool isRtl: appState.isRtl
    readonly property real blurLevel: appState.glassBlurLevel
    readonly property color primary: appState.primaryColor
    readonly property color secondary: appState.secondaryColor
    readonly property color surfaceTint: isLiquidGlass
        ? Qt.rgba(0.050, 0.062, 0.094, 0.34 + blurLevel * 0.38)
        : Qt.tint(Qt.rgba(0.092, 0.096, 0.125, 1.0), Qt.rgba(primary.r, primary.g, primary.b, 0.10))
    readonly property color primaryContainer: isLiquidGlass
        ? Qt.rgba(primary.r, primary.g, primary.b, 0.30)
        : Qt.rgba(primary.r, primary.g, primary.b, 0.36)
    readonly property color textPrimary: "#F8FAFC"
    readonly property color textSecondary: "#B4BFD4"
    readonly property real cornerCard: isLiquidGlass ? 18 : 24
    readonly property real blurStrength: isLiquidGlass ? (4.0 + blurLevel * 14.0) : 0.0
    readonly property real refractStrength: isLiquidGlass ? (0.18 + blurLevel * 0.25) : 0.0
    readonly property string fontFamily: isRtl ? "Segoe UI" : "Segoe UI Variable Text"
}
