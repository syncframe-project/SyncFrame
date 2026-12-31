import QtQuick

QtObject {
    id: root

    readonly property bool reduced: appState.reduceMotion
    readonly property bool isLiquidGlass: appState.isLiquidGlass

    // Spatial Jelly Spring (controlled elastic overshoot for menus, buttons & sliding pills)
    readonly property real jellySpring: reduced ? 0.0 : (isLiquidGlass ? 5.4 : 6.4)
    readonly property real jellyDamping: reduced ? 1.0 : (isLiquidGlass ? 0.37 : 0.34)
    readonly property real jellyMass: isLiquidGlass ? 0.72 : 0.65

    // Tactile Button Press Spring (crisp & bouncy feedback)
    readonly property real buttonSpring: reduced ? 0.0 : (isLiquidGlass ? 6.8 : 7.6)
    readonly property real buttonDamping: reduced ? 1.0 : (isLiquidGlass ? 0.38 : 0.34)

    // Optical Smooth Durations (zero bounce for opacity, colors, blur)
    readonly property int opticalFadeMs: reduced ? 1 : 210
    readonly property int opticalColorMs: reduced ? 1 : 240
    readonly property int staggerStepMs: reduced ? 0 : 22
}
