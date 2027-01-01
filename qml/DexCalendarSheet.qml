import QtQuick
import QtQuick.Layouts

LuminaMorphSheet {
    id: root
    signal closeRequested()

    targetWidth: 332
    targetHeight: 354

    ColumnLayout {
        anchors.fill: parent; spacing: 8
        RowLayout {
            Layout.fillWidth: true
            LuminaIcon { name: "calendar"; width: 16; height: 16; color: root.theme.primary }
            Text { text: dexState.jalaliMonthHeader; color: "#FFFFFF"; font.family: root.theme.fontFamily; font.pixelSize: 14; font.weight: Font.Bold; Layout.fillWidth: true }
            Text { LayoutMirroring.enabled: false; text: dexState.gregorianDate; color: root.theme.primary; font.family: "Consolas"; font.pixelSize: 10 }
        }
        SlidingPillToggle {
            Layout.fillWidth: true; implicitHeight: 30; theme: root.theme; motion: root.motion
            options: [ appState.isRtl ? "تقویم شمسی" : "Jalali", appState.isRtl ? "تقویم میلادی" : "Gregorian" ]
            selectedIndex: appState.isJalaliCalendar ? 0 : 1
            onSelected: function(idx) { appState.dexCalendarMode = (idx === 0) ? "Jalali" : "Gregorian"; }
        }
        Text { text: dexState.jalaliFullDate; color: root.theme.textSecondary; font.family: root.theme.fontFamily; font.pixelSize: 11 }
        GridLayout {
            Layout.fillWidth: true; Layout.fillHeight: true; columns: 7; columnSpacing: 3; rowSpacing: 3
            Repeater {
                model: ["ش","ی","د","س","چ","پ","ج"]
                delegate: Text { required property string modelData; Layout.fillWidth: true; horizontalAlignment: Text.AlignHCenter; text: modelData; color: root.theme.primary; font.family: root.theme.fontFamily; font.pixelSize: 11; font.weight: Font.Bold }
            }
            Repeater {
                model: dexState.jalaliCalendarDays
                delegate: Rectangle {
                    required property var modelData
                    Layout.fillWidth: true; Layout.preferredHeight: 28; radius: 14
                    color: modelData.isToday ? root.theme.primary : "transparent"
                    Text { anchors.centerIn: parent; text: modelData.label; color: modelData.isToday ? "#FFFFFF" : "#E2E8F0"; font.family: root.theme.fontFamily; font.pixelSize: 11; font.weight: modelData.isToday ? Font.Bold : Font.Normal }
                }
            }
        }
    }
}
