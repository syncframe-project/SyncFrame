import QtQuick
import QtQuick.Window

Item {
    id: root
    required property Window targetWindow
    property int edgeSize: 7
    anchors.fill: parent
    z: 300

    MouseArea { anchors.left: parent.left; anchors.top: parent.top; width: root.edgeSize * 2; height: root.edgeSize * 2; cursorShape: Qt.SizeFDiagCursor; onPressed: root.targetWindow.startSystemResize(Qt.LeftEdge | Qt.TopEdge) }
    MouseArea { anchors.right: parent.right; anchors.top: parent.top; width: root.edgeSize * 2; height: root.edgeSize * 2; cursorShape: Qt.SizeBDiagCursor; onPressed: root.targetWindow.startSystemResize(Qt.RightEdge | Qt.TopEdge) }
    MouseArea { anchors.left: parent.left; anchors.bottom: parent.bottom; width: root.edgeSize * 2; height: root.edgeSize * 2; cursorShape: Qt.SizeBDiagCursor; onPressed: root.targetWindow.startSystemResize(Qt.LeftEdge | Qt.BottomEdge) }
    MouseArea { anchors.right: parent.right; anchors.bottom: parent.bottom; width: root.edgeSize * 2; height: root.edgeSize * 2; cursorShape: Qt.SizeFDiagCursor; onPressed: root.targetWindow.startSystemResize(Qt.RightEdge | Qt.BottomEdge) }

    MouseArea { anchors.left: parent.left; anchors.top: parent.top; anchors.bottom: parent.bottom; anchors.topMargin: 14; anchors.bottomMargin: 14; width: root.edgeSize; cursorShape: Qt.SizeHorCursor; onPressed: root.targetWindow.startSystemResize(Qt.LeftEdge) }
    MouseArea { anchors.right: parent.right; anchors.top: parent.top; anchors.bottom: parent.bottom; anchors.topMargin: 14; anchors.bottomMargin: 14; width: root.edgeSize; cursorShape: Qt.SizeHorCursor; onPressed: root.targetWindow.startSystemResize(Qt.RightEdge) }
    MouseArea { anchors.top: parent.top; anchors.left: parent.left; anchors.right: parent.right; anchors.leftMargin: 14; anchors.rightMargin: 14; height: root.edgeSize; cursorShape: Qt.SizeVerCursor; onPressed: root.targetWindow.startSystemResize(Qt.TopEdge) }
    MouseArea { anchors.bottom: parent.bottom; anchors.left: parent.left; anchors.right: parent.right; anchors.leftMargin: 14; anchors.rightMargin: 14; height: root.edgeSize; cursorShape: Qt.SizeVerCursor; onPressed: root.targetWindow.startSystemResize(Qt.BottomEdge) }
}
