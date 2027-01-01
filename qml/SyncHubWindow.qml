import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import QtQuick.Window

Window {
    id: win
    property bool pinOnTop: false

    width: 446; height: 590
    minimumWidth: 400; minimumHeight: 500
    visible: true
    color: "transparent"
    title: "SyncFrame 2.0 — Sync"
    flags: Qt.Window | Qt.FramelessWindowHint | (pinOnTop ? Qt.WindowStaysOnTopHint : 0)

    signal closedRequested()
    signal openConnectRequested(int screenX, int screenY)

    Component.onCompleted: {
        appState.registerGlassWindow(win, true, false);
        syncState.refreshSyncHubAll();
    }
    onPinOnTopChanged: { if (visible) Qt.callLater(function() { appState.registerGlassWindow(win, true, false); }); }
    onClosing: { fileExpWin.hide(); closedRequested(); }

    LuminaTheme { id: lumina }
    LuminaMotion { id: luminaMotion }

    FileExplorerWindow { id: fileExpWin }

    AcrylicShell {
        anchors.fill: parent
        theme: lumina
        LayoutMirroring.enabled: appState.isRtl
        LayoutMirroring.childrenInherit: true

        ColumnLayout {
            anchors.fill: parent; anchors.margins: 14; spacing: 10

            Item {
                Layout.fillWidth: true; Layout.preferredHeight: 34
                MouseArea { anchors.fill: parent; onPressed: win.startSystemMove() }
                RowLayout {
                    anchors.fill: parent; spacing: 6
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "home"; tipText: appState.isRtl ? "بازگشت به منوی اصلی" : "Back to Launcher"; onClicked: win.close() }
                    Text { text: appState.isRtl ? "حالت سینک" : "Sync Hub"; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 14; font.weight: Font.Bold; Layout.fillWidth: true }
                    Rectangle {
                        implicitWidth: batTxt.implicitWidth + 14; implicitHeight: 22; radius: 11
                        color: netState.companionOnline ? Qt.rgba(0.06, 0.72, 0.50, 0.22) : Qt.rgba(1, 1, 1, 0.08)
                        Text { id: batTxt; anchors.centerIn: parent; LayoutMirroring.enabled: false; text: netState.isConnected ? (netState.daemonBattery + "% • " + netState.daemonTempC.toFixed(0) + "°C") : "Offline"; color: netState.isConnected ? "#6EE7B7" : "#FCD34D"; font.family: "Consolas"; font.pixelSize: 10 }
                    }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "pin"; active: win.pinOnTop; tipText: appState.isRtl ? "پین روی پنجره‌ها" : "Pin on Top"; onClicked: win.pinOnTop = !win.pinOnTop }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "refresh"; tipText: appState.isRtl ? "بروزرسانی اعلان و مدیا" : "Refresh All"; onClicked: syncState.refreshSyncHubAll() }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "minimize"; tipText: appState.isRtl ? "کوچک کردن" : "Minimize"; onClicked: win.showMinimized() }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "close"; danger: true; tipText: appState.isRtl ? "بستن سینک" : "Close"; onClicked: win.close() }
                }
            }

            LuminaButton {
                Layout.fillWidth: true; implicitHeight: 44
                theme: lumina; motion: luminaMotion; active: true; iconName: "files"
                text: appState.isRtl ? "Files (Drag and Drop) — مدیریت فایل‌ها" : "Files (Drag and Drop)"
                tipText: appState.isRtl ? "باز کردن پنجره دوطرفه مدیریت فایل گوشی" : "Open two-way phone File Explorer"
                onClicked: fileExpWin.openExplorer()
            }

            Rectangle {
                Layout.fillWidth: true; Layout.preferredHeight: 54; radius: 27
                LayoutMirroring.enabled: false
                LayoutMirroring.childrenInherit: true
                color: lumina.isLiquidGlass ? Qt.rgba(0, 0, 0, 0.28) : lumina.m3SurfaceContainer
                border.width: 1; border.color: Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.36)

                RowLayout {
                    anchors.fill: parent; anchors.leftMargin: 10; anchors.rightMargin: 10; spacing: 8
                    Rectangle {
                        Layout.preferredWidth: 36; Layout.preferredHeight: 36; radius: 18
                        gradient: Gradient { orientation: Gradient.Horizontal; GradientStop { position: 0.0; color: lumina.primary } GradientStop { position: 1.0; color: lumina.secondary } }
                        LuminaIcon { anchors.centerIn: parent; name: "audio"; width: 18; height: 18; color: "#FFFFFF" }
                    }
                    ColumnLayout {
                        Layout.fillWidth: true; spacing: 1
                        Text { text: syncState.mediaTitle; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 12; font.weight: Font.Bold; horizontalAlignment: Text.AlignLeft; Layout.fillWidth: true; elide: Text.ElideRight }
                        Text { visible: syncState.mediaArtist.length > 0; text: syncState.mediaArtist; color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 10; horizontalAlignment: Text.AlignLeft; Layout.fillWidth: true; elide: Text.ElideRight }
                    }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "prev"; tipText: appState.isRtl ? "آهنگ قبلی" : "Previous"; onClicked: syncState.sendMediaAction("PREV") }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; active: syncState.mediaPlaying; iconName: syncState.mediaPlaying ? "pause" : "play"; tipText: appState.isRtl ? "پخش / مکث" : "Play / Pause"; onClicked: syncState.sendMediaAction("PLAY_PAUSE") }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; iconOnly: true; iconName: "next"; tipText: appState.isRtl ? "آهنگ بعدی" : "Next"; onClicked: syncState.sendMediaAction("NEXT") }
                }
            }

            RowLayout {
                Layout.fillWidth: true; spacing: 7
                LuminaButton {
                    Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 80
                    iconName: "clipPush"; text: appState.isRtl ? "ارسال کلیپ" : "Push Clip"
                    tipText: appState.isRtl ? "ارسال متن کلیپ‌بورد ویندوز به گوشی" : "Send PC clipboard to phone"
                    onClicked: syncState.pushPcClipboardToPhone()
                }
                LuminaButton {
                    Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 80
                    iconName: "clipPull"; text: appState.isRtl ? "دریافت کلیپ" : "Pull Clip"
                    tipText: appState.isRtl ? "دریافت متن کلیپ‌بورد گوشی به ویندوز" : "Pull phone clipboard to PC"
                    onClicked: syncState.pullPhoneClipboard()
                }
                LuminaButton {
                    Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true; minWidthOverride: 80
                    iconName: "screenshot"; text: appState.isRtl ? "اسکرین‌شات" : "Screenshot"
                    tipText: appState.isRtl ? "دریافت آخرین اسکرین‌شات گوشی در کلیپ‌بورد ویندوز" : "Grab latest phone screenshot"
                    onClicked: syncState.pullLatestScreenshot()
                }
            }

            RowLayout {
                Layout.fillWidth: true; spacing: 8
                LuminaButton {
                    Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true
                    active: syncState.phoneDndOn; iconName: "dnd"
                    text: appState.isRtl ? (syncState.phoneDndOn ? "حالت سکوت: روشن" : "حالت سکوت (DND)") : (syncState.phoneDndOn ? "DND: ON" : "Do Not Disturb")
                    tipText: appState.isRtl ? "روشن/خاموش کردن حالت مزاحم نشوید روی گوشی" : "Toggle Do Not Disturb on phone"
                    onClicked: syncState.togglePhoneDnd()
                }
                LuminaButton {
                    Layout.fillWidth: true; theme: lumina; motion: luminaMotion; compact: true
                    active: syncState.callAudioRoute === "PC"; iconName: "call"
                    text: appState.isRtl ? ("صدای تماس: " + (syncState.callAudioRoute === "PC" ? "لپ‌تاپ" : "گوشی")) : ("Call Audio: " + syncState.callAudioRoute)
                    tipText: appState.isRtl ? "انتخاب منبع پخش و پاسخ به تماس" : "Select call audio output source"
                    onClicked: syncState.toggleCallAudioRoute()
                }
            }

            Rectangle {
                visible: syncState.detectedOtp.length > 0
                Layout.fillWidth: true; Layout.preferredHeight: 38; radius: 12
                color: Qt.rgba(0.06, 0.72, 0.50, 0.22); border.width: 1; border.color: "#10B981"
                RowLayout {
                    anchors.fill: parent; anchors.leftMargin: 10; anchors.rightMargin: 6; spacing: 6
                    Text { LayoutMirroring.enabled: false; text: "OTP: " + syncState.detectedOtp + "  (" + syncState.detectedOtpSource + ")"; color: "#FFFFFF"; font.family: "Consolas"; font.pixelSize: 12; font.weight: Font.Bold; Layout.fillWidth: true; elide: Text.ElideRight }
                    LuminaButton { theme: lumina; motion: luminaMotion; compact: true; active: true; minWidthOverride: 54; text: appState.isRtl ? "کپی" : "Copy"; onClicked: syncState.copyDetectedOtp() }
                }
            }

            Rectangle {
                Layout.fillWidth: true; Layout.fillHeight: true; radius: 14
                color: Qt.rgba(0, 0, 0, 0.24); border.width: 1; border.color: Qt.rgba(1, 1, 1, 0.10)

                ColumnLayout {
                    anchors.fill: parent; anchors.margins: 8; spacing: 6
                    RowLayout {
                        Layout.fillWidth: true
                        Text { text: appState.isRtl ? ("اعلان‌های گوشی (" + syncState.notifications.length + ")") : ("Phone Notifications (" + syncState.notifications.length + ")"); color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 11; font.weight: Font.Bold; Layout.fillWidth: true }
                        Text { text: netState.companionOnline ? (appState.isRtl ? "اپ متصل" : "Link Online") : (appState.isRtl ? "اپ گوشی را باز کن" : "Open Link App"); color: netState.companionOnline ? "#6EE7B7" : "#F59E0B"; font.family: lumina.fontFamily; font.pixelSize: 10 }
                    }
                    Text {
                        visible: syncState.notifications.length === 0
                        Layout.fillWidth: true; Layout.fillHeight: true
                        horizontalAlignment: Text.AlignHCenter; verticalAlignment: Text.AlignVCenter; wrapMode: Text.Wrap
                        text: appState.isRtl ? "اعلان فعالی نیست — پیامک‌ها و کدهای OTP به‌صورت زنده اینجا نمایش داده می‌شوند." : "No active notifications — incoming alerts & OTP codes appear here."
                        color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 11
                    }
                    ListView {
                        visible: syncState.notifications.length > 0
                        Layout.fillWidth: true; Layout.fillHeight: true; clip: true; spacing: 5
                        ScrollBar.vertical: ScrollBar { policy: ScrollBar.AsNeeded }
                        model: syncState.notifications
                        delegate: Rectangle {
                            required property var modelData
                            width: ListView.view.width; height: 52; radius: 10
                            color: Qt.rgba(1, 1, 1, 0.05); border.width: 1; border.color: modelData.otp.length > 0 ? "#10B981" : Qt.rgba(1, 1, 1, 0.08)
                            ColumnLayout {
                                anchors.fill: parent; anchors.margins: 7; spacing: 2
                                RowLayout {
                                    Layout.fillWidth: true
                                    Text { text: modelData.title.length > 0 ? modelData.title : modelData.pkg; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 11; font.weight: Font.Bold; Layout.fillWidth: true; elide: Text.ElideRight }
                                    Text { visible: modelData.otp.length > 0; LayoutMirroring.enabled: false; text: "OTP: " + modelData.otp; color: "#6EE7B7"; font.family: "Consolas"; font.pixelSize: 10; font.weight: Font.Bold }
                                }
                                Text { text: modelData.text; color: lumina.textSecondary; font.family: lumina.fontFamily; font.pixelSize: 10; Layout.fillWidth: true; elide: Text.ElideRight }
                            }
                        }
                    }
                }
            }
        }

        DropArea {
            id: syncDrop
            anchors.fill: parent; z: 100
            onEntered: function(drag) { if (drag.hasUrls) drag.accept(Qt.CopyAction); }
            onPositionChanged: function(drag) { if (drag.hasUrls) drag.accept(Qt.CopyAction); }
            onDropped: function(drop) {
                if (drop.hasUrls) {
                    drop.accept(Qt.CopyAction);
                    var list = [];
                    for (var i = 0; i < drop.urls.length; ++i) list.push(drop.urls[i].toString());
                    syncState.uploadDroppedUrls(list);
                }
            }
        }
        Rectangle {
            anchors.fill: parent; anchors.margins: 6; radius: 14; z: 101
            visible: syncDrop.containsDrag
            color: Qt.rgba(lumina.primary.r, lumina.primary.g, lumina.primary.b, 0.28)
            border.width: 2; border.color: lumina.primary
            Text { anchors.centerIn: parent; text: appState.isRtl ? "رها کن تا مستقیم به گوشی ارسال شود!" : "Drop to send directly to phone!"; color: "#FFFFFF"; font.family: lumina.fontFamily; font.pixelSize: 14; font.weight: Font.Bold }
        }

        LuminaToastBanner { theme: lumina; bottomOffset: 14 }
    }
}
