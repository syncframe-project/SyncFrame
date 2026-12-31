import QtQuick
QtObject {
    id: root
    readonly property bool reduced: appState.reduceMotion
    readonly property bool isLiquidGlass: appState.isLiquidGlass

    // Frosty Glass = silky fluid physics; Material 3 Expressive = energetic expressive bounce!
    readonly property real jellySpring: isLiquidGlass ? 5.2 : 7.8
    readonly property real jellyDamping: isLiquidGlass ? 0.40 : 0.30
    readonly property real jellyMass: isLiquidGlass ? 0.74 : 0.58

    readonly property real buttonSpring: isLiquidGlass ? 6.6 : 8.6
    readonly property real buttonDamping: isLiquidGlass ? 0.40 : 0.30

    readonly property int opticalFadeMs: reduced ? 1 : (isLiquidGlass ? 220 : 175)
    readonly property int opticalColorMs: reduced ? 1 : (isLiquidGlass ? 240 : 190)
    readonly property int staggerStepMs: reduced ? 0 : (isLiquidGlass ? 22 : 16)
}
