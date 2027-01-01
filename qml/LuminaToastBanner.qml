import QtQuick

Rectangle {
    id: root
    required property var theme
    property int bottomOffset: 16

    anchors.horizontalCenter: parent.horizontalCenter
    anchors.bottom: parent.bottom
    anchors.bottomMargin: bottomOffset
    z: 250

    width: Math.min(parent.width - 28, tTxt.implicitWidth + 28)
    height: 34
    radius: 17
    color: theme.isLiquidGlass ? Qt.rgba(0.05, 0.065, 0.11, 0.92) : theme.m3SurfaceContainerHigh
    border.width: 1
    border.color: theme.primary

    visible: opacity > 0.02
    opacity: appState.statusToast.length > 0 ? 1.0 : 0.0
    Behavior on opacity { NumberAnimation { duration: 170; easing.type: Easing.OutCubic } }

    Text {
        id: tTxt
        anchors.centerIn: parent
        width: parent.width - 18
        horizontalAlignment: Text.AlignHCenter
        elide: Text.ElideRight
        text: appState.statusToast
        color: "#FFFFFF"
        font.family: root.theme.fontFamily
        font.pixelSize: 11
        font.weight: Font.Medium
    }
}
