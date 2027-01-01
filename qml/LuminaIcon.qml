import QtQuick

Canvas {
    id: root
    property string name: "dex"
    property color color: "#FFFFFF"
    property real strokeWidth: 1.9

    implicitWidth: 20
    implicitHeight: 20
    width: implicitWidth
    height: implicitHeight
    antialiasing: true
    renderStrategy: Canvas.Cooperative

    onNameChanged: requestPaint()
    onColorChanged: requestPaint()
    onWidthChanged: requestPaint()
    onHeightChanged: requestPaint()

    onVisibleChanged: if (visible) requestPaint()

    onPaint: {
        if (!visible || width <= 1 || height <= 1) return;
        var ctx = getContext("2d");
        if (!ctx) return;
        ctx.reset();
        var s = Math.min(width, height) / 24.0;
        ctx.scale(s, s);
        ctx.strokeStyle = root.color;
        ctx.fillStyle = root.color;
        ctx.lineWidth = root.strokeWidth;
        ctx.lineCap = "round";
        ctx.lineJoin = "round";

        function rrect(x, y, w, h, r) {
            ctx.beginPath();
            ctx.moveTo(x + r, y);
            ctx.lineTo(x + w - r, y);
            ctx.arcTo(x + w, y, x + w, y + r, r);
            ctx.lineTo(x + w, y + h - r);
            ctx.arcTo(x + w, y + h, x + w - r, y + h, r);
            ctx.lineTo(x + r, y + h);
            ctx.arcTo(x, y + h, x, y + h - r, r);
            ctx.lineTo(x, y + r);
            ctx.arcTo(x, y, x + r, y, r);
            ctx.closePath();
        }

        var n = root.name;
        if (n === "dex") {
            // Sleek monitor with floating multi-window DeX cards + stand
            rrect(2.5, 3.5, 19, 13.5, 2.5); ctx.stroke();
            rrect(5.2, 6.2, 6.5, 5.2, 1.1); ctx.stroke();
            rrect(13.5, 7.6, 5.2, 6.4, 1.1); ctx.stroke();
            ctx.beginPath(); ctx.moveTo(9, 20.5); ctx.lineTo(15, 20.5); ctx.moveTo(12, 17); ctx.lineTo(12, 20.5); ctx.stroke();
        } else if (n === "mirror") {
            // Modern bezel-less smartphone with pill home bar
            rrect(6, 2.2, 12, 19.6, 2.8); ctx.stroke();
            ctx.beginPath(); ctx.moveTo(10, 5.2); ctx.lineTo(14, 5.2); ctx.moveTo(9.5, 18.8); ctx.lineTo(14.5, 18.8); ctx.stroke();
        } else if (n === "webcam") {
            // Precision optical camera lens
            ctx.beginPath(); ctx.arc(12, 10.5, 7, 0, Math.PI * 2); ctx.stroke();
            ctx.beginPath(); ctx.arc(12, 10.5, 2.8, 0, Math.PI * 2); ctx.stroke();
            ctx.beginPath(); ctx.moveTo(7.5, 20.5); ctx.lineTo(16.5, 20.5); ctx.moveTo(12, 17.5); ctx.lineTo(12, 20.5); ctx.stroke();
        } else if (n === "sync") {
            // Dual precision sync arrows
            ctx.beginPath(); ctx.moveTo(4.5, 9); ctx.lineTo(19.5, 9); ctx.lineTo(15.5, 5); ctx.stroke();
            ctx.beginPath(); ctx.moveTo(19.5, 15); ctx.lineTo(4.5, 15); ctx.lineTo(8.5, 19); ctx.stroke();
        } else if (n === "audio") {
            // Audiophile headphones / Hi-Res wave
            ctx.beginPath(); ctx.arc(12, 12.5, 7.5, Math.PI, 0, false); ctx.stroke();
            rrect(3.5, 12.5, 3.6, 6.8, 1.6); ctx.stroke();
            rrect(16.9, 12.5, 3.6, 6.8, 1.6); ctx.stroke();
        } else if (n === "settings") {
            // Crisp gear
            ctx.beginPath(); ctx.arc(12, 12, 3.2, 0, Math.PI * 2); ctx.stroke();
            for (var i = 0; i < 6; ++i) {
                var a = i * Math.PI / 3.0;
                ctx.beginPath();
                ctx.moveTo(12 + Math.cos(a) * 6.0, 12 + Math.sin(a) * 6.0);
                ctx.lineTo(12 + Math.cos(a) * 8.8, 12 + Math.sin(a) * 8.8);
                ctx.stroke();
            }
            ctx.beginPath(); ctx.arc(12, 12, 6.5, 0, Math.PI * 2); ctx.stroke();
        } else if (n === "files") {
            // Clean folder icon
            ctx.beginPath();
            ctx.moveTo(3, 7); ctx.lineTo(3, 18.5); ctx.arcTo(3, 20, 4.5, 20, 1.5);
            ctx.lineTo(19.5, 20); ctx.arcTo(21, 20, 21, 18.5, 1.5);
            ctx.lineTo(21, 9.5); ctx.arcTo(21, 8, 19.5, 8, 1.5);
            ctx.lineTo(11.5, 8); ctx.lineTo(9.5, 5.5); ctx.lineTo(4.5, 5.5); ctx.arcTo(3, 5.5, 3, 7, 1.5);
            ctx.closePath(); ctx.stroke();
        } else if (n === "wallpaper") {
            // Cut crystal diamond
            ctx.beginPath();
            ctx.moveTo(12, 3); ctx.lineTo(20, 10); ctx.lineTo(12, 21); ctx.lineTo(4, 10); ctx.closePath(); ctx.stroke();
            ctx.beginPath(); ctx.moveTo(4, 10); ctx.lineTo(20, 10); ctx.moveTo(12, 3); ctx.lineTo(9, 10); ctx.lineTo(12, 21); ctx.lineTo(15, 10); ctx.closePath(); ctx.stroke();
        } else if (n === "home") {
            ctx.beginPath(); ctx.moveTo(3.5, 11.5); ctx.lineTo(12, 4); ctx.lineTo(20.5, 11.5); ctx.stroke();
            ctx.beginPath(); ctx.moveTo(6, 10.5); ctx.lineTo(6, 19.5); ctx.lineTo(18, 19.5); ctx.lineTo(18, 10.5); ctx.stroke();
        } else if (n === "debug") {
            rrect(3, 4.5, 18, 15, 2.5); ctx.stroke();
            ctx.beginPath(); ctx.moveTo(7, 10); ctx.lineTo(10, 12.5); ctx.lineTo(7, 15); ctx.moveTo(12.5, 15); ctx.lineTo(17, 15); ctx.stroke();
        } else if (n === "glass") {
            // Layered frosted glass panes
            rrect(3.5, 5.5, 11.5, 11.5, 2.8); ctx.stroke();
            rrect(9, 8.5, 11.5, 11.5, 2.8); ctx.stroke();
        } else if (n === "m3") {
            // Material 3 expressive squircle flower
            rrect(4, 4, 16, 16, 5.5); ctx.stroke();
            ctx.beginPath(); ctx.arc(12, 12, 3.2, 0, Math.PI * 2); ctx.fill();
        } else if (n === "disconnect") {
            ctx.beginPath(); ctx.arc(12, 12, 8, 0, Math.PI * 2); ctx.stroke();
            ctx.beginPath(); ctx.moveTo(9, 9); ctx.lineTo(15, 15); ctx.moveTo(15, 9); ctx.lineTo(9, 15); ctx.stroke();
        } else if (n === "power") {
            ctx.beginPath(); ctx.arc(12, 13, 6.5, -Math.PI * 0.25, Math.PI * 1.25, false); ctx.stroke();
            ctx.beginPath(); ctx.moveTo(12, 4.5); ctx.lineTo(12, 11.5); ctx.stroke();
        } else if (n === "github") {
            ctx.beginPath(); ctx.moveTo(7, 17); ctx.lineTo(17, 7); ctx.moveTo(9, 7); ctx.lineTo(17, 7); ctx.lineTo(17, 15); ctx.stroke();
        } else if (n === "close") {
            ctx.beginPath(); ctx.moveTo(6.5, 6.5); ctx.lineTo(17.5, 17.5); ctx.moveTo(17.5, 6.5); ctx.lineTo(6.5, 17.5); ctx.stroke();
        } else if (n === "minimize") {
            ctx.beginPath(); ctx.moveTo(6, 12); ctx.lineTo(18, 12); ctx.stroke();
        } else if (n === "rotate") {
            ctx.beginPath(); ctx.arc(12, 12, 6.5, 0.3, Math.PI * 1.75); ctx.stroke();
            ctx.beginPath(); ctx.moveTo(16.5, 4.8); ctx.lineTo(18.5, 8.8); ctx.lineTo(14.2, 8.6); ctx.stroke();
        } else if (n === "keyboard") {
            rrect(2.5, 6, 19, 12, 2.2); ctx.stroke();
            ctx.beginPath(); ctx.moveTo(6, 10); ctx.lineTo(7, 10); ctx.moveTo(10, 10); ctx.lineTo(11, 10); ctx.moveTo(14, 10); ctx.lineTo(15, 10); ctx.moveTo(18, 10); ctx.lineTo(18.5, 10);
            ctx.moveTo(8, 14.5); ctx.lineTo(16, 14.5); ctx.stroke();
        } else if (n === "magic") {
            ctx.beginPath();
            ctx.moveTo(12, 3); ctx.lineTo(14, 10); ctx.lineTo(21, 12); ctx.lineTo(14, 14);
            ctx.lineTo(12, 21); ctx.lineTo(10, 14); ctx.lineTo(3, 12); ctx.lineTo(10, 10);
            ctx.closePath(); ctx.stroke();
        } else if (n === "laser") {
            ctx.beginPath(); ctx.arc(12, 12, 7.5, 0, Math.PI * 2); ctx.stroke();
            ctx.beginPath(); ctx.arc(12, 12, 2.6, 0, Math.PI * 2); ctx.fill();
        } else if (n === "pin") {
            ctx.beginPath(); ctx.moveTo(8, 4.5); ctx.lineTo(16, 4.5); ctx.moveTo(9.5, 4.5); ctx.lineTo(8.5, 12); ctx.lineTo(15.5, 12); ctx.lineTo(14.5, 4.5);
            ctx.moveTo(12, 12); ctx.lineTo(12, 20); ctx.stroke();
        } else if (n === "clipPush") {
            ctx.beginPath(); ctx.moveTo(12, 17); ctx.lineTo(12, 5.5); ctx.moveTo(7.5, 10); ctx.lineTo(12, 5.5); ctx.lineTo(16.5, 10);
            ctx.moveTo(5, 19.5); ctx.lineTo(19, 19.5); ctx.stroke();
        } else if (n === "clipPull") {
            ctx.beginPath(); ctx.moveTo(12, 5.5); ctx.lineTo(12, 17); ctx.moveTo(7.5, 12.5); ctx.lineTo(12, 17); ctx.lineTo(16.5, 12.5);
            ctx.moveTo(5, 19.5); ctx.lineTo(19, 19.5); ctx.stroke();
        } else if (n === "screenshot") {
            rrect(3.5, 5.5, 17, 13, 2.2); ctx.stroke();
            ctx.beginPath(); ctx.arc(12, 12, 3, 0, Math.PI * 2); ctx.stroke();
        } else if (n === "wifi") {
            ctx.beginPath(); ctx.arc(12, 18.2, 1.3, 0, Math.PI * 2); ctx.fill();
            ctx.beginPath(); ctx.arc(12, 18.2, 4.8, Math.PI * 1.22, Math.PI * 1.78); ctx.stroke();
            ctx.beginPath(); ctx.arc(12, 18.2, 8.4, Math.PI * 1.20, Math.PI * 1.80); ctx.stroke();
            ctx.beginPath(); ctx.arc(12, 18.2, 12.0, Math.PI * 1.20, Math.PI * 1.80); ctx.stroke();
        } else if (n === "dnd") {
            ctx.beginPath(); ctx.arc(13, 12, 7, 0.7, Math.PI * 1.65); ctx.stroke();
            ctx.beginPath(); ctx.moveTo(7, 12); ctx.lineTo(14, 12); ctx.stroke();
        } else if (n === "call") {
            ctx.beginPath(); ctx.arc(12, 12, 7.5, 0, Math.PI * 2); ctx.stroke();
            ctx.beginPath(); ctx.moveTo(9, 10); ctx.quadraticCurveTo(12, 15, 15, 14); ctx.stroke();
        } else if (n === "play") {
            ctx.beginPath(); ctx.moveTo(8, 5.5); ctx.lineTo(18.5, 12); ctx.lineTo(8, 18.5); ctx.closePath(); ctx.fill();
        } else if (n === "pause") {
            rrect(6.5, 5.5, 3.6, 13, 1); ctx.fill();
            rrect(13.9, 5.5, 3.6, 13, 1); ctx.fill();
        } else if (n === "prev") {
            ctx.beginPath(); ctx.moveTo(6.5, 6); ctx.lineTo(6.5, 18); ctx.stroke();
            ctx.beginPath(); ctx.moveTo(17.5, 6.5); ctx.lineTo(9.5, 12); ctx.lineTo(17.5, 17.5); ctx.closePath(); ctx.fill();
        } else if (n === "next") {
            ctx.beginPath(); ctx.moveTo(17.5, 6); ctx.lineTo(17.5, 18); ctx.stroke();
            ctx.beginPath(); ctx.moveTo(6.5, 6.5); ctx.lineTo(14.5, 12); ctx.lineTo(6.5, 17.5); ctx.closePath(); ctx.fill();
        } else if (n === "back") {
            ctx.beginPath(); ctx.moveTo(15, 5.5); ctx.lineTo(8.5, 12); ctx.lineTo(15, 18.5); ctx.stroke();
        } else if (n === "recents") {
            rrect(5.5, 5.5, 13, 13, 2.5); ctx.stroke();
        } else if (n === "volUp") {
            ctx.beginPath(); ctx.moveTo(12, 6); ctx.lineTo(12, 18); ctx.moveTo(6, 12); ctx.lineTo(18, 12); ctx.stroke();
        } else if (n === "volDown") {
            ctx.beginPath(); ctx.moveTo(6, 12); ctx.lineTo(18, 12); ctx.stroke();
        } else if (n === "refresh") {
            ctx.beginPath(); ctx.arc(12, 12, 6.5, 0.4, Math.PI * 1.8); ctx.stroke();
            ctx.beginPath(); ctx.moveTo(16.5, 5.5); ctx.lineTo(18.5, 9.5); ctx.lineTo(14.5, 9.2); ctx.stroke();
        } else if (n === "download") {
            ctx.beginPath(); ctx.moveTo(12, 4.5); ctx.lineTo(12, 15.5); ctx.moveTo(7.5, 11.5); ctx.lineTo(12, 15.5); ctx.lineTo(16.5, 11.5);
            ctx.moveTo(4.5, 19); ctx.lineTo(19.5, 19); ctx.stroke();
        } else if (n === "upload") {
            ctx.beginPath(); ctx.moveTo(12, 15.5); ctx.lineTo(12, 4.5); ctx.moveTo(7.5, 8.5); ctx.lineTo(12, 4.5); ctx.lineTo(16.5, 8.5);
            ctx.moveTo(4.5, 19); ctx.lineTo(19.5, 19); ctx.stroke();
        } else if (n === "trash") {
            ctx.beginPath(); ctx.moveTo(4.5, 7); ctx.lineTo(19.5, 7); ctx.moveTo(9, 7); ctx.lineTo(9.8, 4.5); ctx.lineTo(14.2, 4.5); ctx.lineTo(15, 7);
            ctx.moveTo(6.5, 7); ctx.lineTo(7.5, 19.5); ctx.lineTo(16.5, 19.5); ctx.lineTo(17.5, 7);
            ctx.moveTo(10, 10.5); ctx.lineTo(10, 16.5); ctx.moveTo(14, 10.5); ctx.lineTo(14, 16.5); ctx.stroke();
        } else if (n === "folderPlus") {
            ctx.beginPath();
            ctx.moveTo(3, 7); ctx.lineTo(3, 18.5); ctx.arcTo(3, 20, 4.5, 20, 1.5);
            ctx.lineTo(19.5, 20); ctx.arcTo(21, 20, 21, 18.5, 1.5);
            ctx.lineTo(21, 9.5); ctx.arcTo(21, 8, 19.5, 8, 1.5);
            ctx.lineTo(11.5, 8); ctx.lineTo(9.5, 5.5); ctx.lineTo(4.5, 5.5); ctx.arcTo(3, 5.5, 3, 7, 1.5);
            ctx.closePath(); ctx.stroke();
            ctx.beginPath(); ctx.moveTo(12, 11.5); ctx.lineTo(12, 16.5); ctx.moveTo(9.5, 14); ctx.lineTo(14.5, 14); ctx.stroke();
        } else if (n === "search") {
            ctx.beginPath(); ctx.arc(10.5, 10.5, 6, 0, Math.PI * 2); ctx.stroke();
            ctx.beginPath(); ctx.moveTo(15.2, 15.2); ctx.lineTo(19.8, 19.8); ctx.stroke();
        } else if (n === "check") {
            ctx.beginPath(); ctx.moveTo(5.5, 12.5); ctx.lineTo(10, 17); ctx.lineTo(18.5, 7.5); ctx.stroke();
        } else if (n === "apps") {
            rrect(4, 4, 6.2, 6.2, 1.8); ctx.stroke();
            rrect(13.8, 4, 6.2, 6.2, 1.8); ctx.stroke();
            rrect(4, 13.8, 6.2, 6.2, 1.8); ctx.stroke();
            rrect(13.8, 13.8, 6.2, 6.2, 1.8); ctx.stroke();
        } else if (n === "widgets") {
            rrect(3.5, 4, 7.5, 16, 2.2); ctx.stroke();
            rrect(13.5, 4, 7, 7, 2.0); ctx.stroke();
            rrect(13.5, 13, 7, 7, 2.0); ctx.stroke();
        } else if (n === "bell") {
            ctx.beginPath(); ctx.arc(12, 10, 5.2, Math.PI, 0); ctx.lineTo(18.2, 16.2); ctx.lineTo(5.8, 16.2); ctx.closePath(); ctx.stroke();
            ctx.beginPath(); ctx.arc(12, 18.8, 1.4, 0, Math.PI * 2); ctx.fill();
        } else if (n === "clock") {
            ctx.beginPath(); ctx.arc(12, 12, 8.2, 0, Math.PI * 2); ctx.stroke();
            ctx.beginPath(); ctx.moveTo(12, 7.5); ctx.lineTo(12, 12); ctx.lineTo(15.8, 14); ctx.stroke();
        } else if (n === "calendar") {
            rrect(3.5, 5, 17, 15.5, 2.4); ctx.stroke();
            ctx.beginPath(); ctx.moveTo(3.5, 9.8); ctx.lineTo(20.5, 9.8); ctx.moveTo(8, 3.2); ctx.lineTo(8, 6.6); ctx.moveTo(16, 3.2); ctx.lineTo(16, 6.6); ctx.stroke();
        } else if (n === "battery") {
            rrect(3, 7, 16, 10, 2.2); ctx.stroke();
            ctx.beginPath(); ctx.moveTo(21, 10); ctx.lineTo(21, 14); ctx.stroke();
            rrect(5.5, 9.5, 8.5, 5, 1.0); ctx.fill();
        } else if (n === "note") {
            rrect(4.5, 3.5, 15, 17, 2.2); ctx.stroke();
            ctx.beginPath(); ctx.moveTo(8, 8.5); ctx.lineTo(16, 8.5); ctx.moveTo(8, 12.2); ctx.lineTo(16, 12.2); ctx.moveTo(8, 15.8); ctx.lineTo(13, 15.8); ctx.stroke();
        } else if (n === "quick") {
            ctx.beginPath(); ctx.moveTo(4, 8); ctx.lineTo(20, 8); ctx.moveTo(4, 16); ctx.lineTo(20, 16); ctx.stroke();
            ctx.beginPath(); ctx.arc(9, 8, 2.3, 0, Math.PI * 2); ctx.fill();
            ctx.beginPath(); ctx.arc(15, 16, 2.3, 0, Math.PI * 2); ctx.fill();
        } else if (n === "maximize") {
            rrect(5, 5, 14, 14, 2.2); ctx.stroke();
        } else if (n === "exit") {
            ctx.beginPath(); ctx.moveTo(10, 4.5); ctx.lineTo(5, 4.5); ctx.lineTo(5, 19.5); ctx.lineTo(10, 19.5);
            ctx.moveTo(10, 12); ctx.lineTo(19.5, 12); ctx.moveTo(15.5, 8); ctx.lineTo(19.5, 12); ctx.lineTo(15.5, 16); ctx.stroke();
        } else {
            ctx.beginPath(); ctx.arc(12, 12, 6, 0, Math.PI * 2); ctx.stroke();
        }
    }
}
