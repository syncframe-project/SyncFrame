import QtQuick
QtObject {
    id: root
    readonly property bool isLiquidGlass: appState.isLiquidGlass
    readonly property bool isRtl: appState.isRtl
    readonly property color primary: appState.primaryColor
    readonly property color secondary: appState.secondaryColor
    readonly property color surfaceTint: isLiquidGlass
        ? Qt.rgba(0.055, 0.062, 0.095, 0.56)
        : Qt.tint(Qt.rgba(0.095, 0.098, 0.125, 0.96), Qt.rgba(primary.r, primary.g, primary.b, 0.11))
    readonly property color primaryContainer: isLiquidGlass
        ? Qt.rgba(primary.r, primary.g, primary.b, 0.28)
        : Qt.rgba(primary.r, primary.g, primary.b, 0.34)
    readonly property color textPrimary: "#F8FAFC"
    readonly property color textSecondary: "#B4BFD4"
    readonly property real cornerCard: isLiquidGlass ? 22 : 26
    readonly property real blurStrength: isLiquidGlass ? 15.0 : 0.0
    readonly property real refractStrength: isLiquidGlass ? 1.15 : 0.0
    readonly property string fontFamily: isRtl ? "Segoe UI" : "Segoe UI Variable Text"
}
