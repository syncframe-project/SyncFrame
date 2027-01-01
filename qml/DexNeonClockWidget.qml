import QtQuick
import QtQuick.Layouts

Item {
    id: root
    required property var theme
    required property var motion
    property bool compactPreview: false

    implicitWidth: compactPreview ? 210 : 320
    implicitHeight: compactPreview ? 96 : 152

    Canvas {
        id: cyberCanvas
        anchors.fill: parent
        anchors.bottomMargin: root.compactPreview ? 22 : 42
        antialiasing: true
        renderStrategy: Canvas.Cooperative

        property string hh: dexState.clockHours
        property string mm: dexState.clockMinutes
        property string ss: dexState.clockSeconds
        property color c1: root.theme.primary
        property color c2: root.theme.secondary
        property bool glassMode: root.theme.isLiquidGlass

        onHhChanged: requestPaint()
        onMmChanged: requestPaint()
        onSsChanged: requestPaint()
        onC1Changed: requestPaint()
        onC2Changed: requestPaint()
        onGlassModeChanged: requestPaint()
        onWidthChanged: requestPaint()
        onHeightChanged: requestPaint()

        onPaint: {
            if (width <= 10 || height <= 10) return;
            var ctx = getContext("2d");
            if (!ctx) return;
            ctx.reset();

            var w = width, h = height;
            var glyphs = {
                "0": [ [[0.22,0.0],[0.88,0.0],[1.0,0.16],[0.92,0.84],[0.74,1.0],[0.12,1.0],[0.0,0.84],[0.08,0.16],[0.22,0.0]], [[0.26,0.72],[0.76,0.28]] ],
                "1": [ [[0.28,0.18],[0.62,0.0],[0.54,1.0]], [[0.26,1.0],[0.82,1.0]] ],
                "2": [ [[0.14,0.16],[0.30,0.0],[0.86,0.0],[0.98,0.16],[0.94,0.38],[0.78,0.50],[0.22,0.54],[0.04,0.74],[0.02,1.0],[0.94,1.0]] ],
                "3": [ [[0.14,0.10],[0.28,0.0],[0.86,0.0],[0.98,0.16],[0.94,0.38],[0.76,0.48],[0.38,0.48]], [[0.76,0.48],[0.96,0.62],[0.92,0.84],[0.76,1.0],[0.16,1.0],[0.04,0.88]] ],
                "4": [ [[0.74,1.0],[0.82,0.0],[0.06,0.64],[0.98,0.64]] ],
                "5": [ [[0.94,0.0],[0.20,0.0],[0.12,0.46],[0.82,0.46],[0.96,0.60],[0.92,0.86],[0.76,1.0],[0.16,1.0],[0.04,0.86]] ],
                "6": [ [[0.86,0.0],[0.32,0.0],[0.12,0.18],[0.04,0.84],[0.20,1.0],[0.78,1.0],[0.94,0.84],[0.96,0.60],[0.80,0.46],[0.10,0.46]] ],
                "7": [ [[0.08,0.0],[0.98,0.0],[0.42,1.0]], [[0.38,0.50],[0.78,0.50]] ],
                "8": [ [[0.24,0.0],[0.86,0.0],[0.98,0.14],[0.94,0.38],[0.78,0.48],[0.22,0.48],[0.08,0.36],[0.12,0.14],[0.24,0.0]], [[0.22,0.48],[0.04,0.62],[0.02,0.86],[0.18,1.0],[0.80,1.0],[0.94,0.86],[0.96,0.62],[0.78,0.48]] ],
                "9": [ [[0.92,0.52],[0.20,0.52],[0.06,0.38],[0.10,0.14],[0.26,0.0],[0.84,0.0],[0.98,0.16],[0.90,0.84],[0.72,1.0],[0.16,1.0]] ]
            };

            function traceCyberChar(x, y, dw, dh, ch) {
                var strokes = glyphs[ch];
                if (!strokes) return;
                for (var s = 0; s < strokes.length; ++s) {
                    var pts = strokes[s];
                    for (var i = 0; i < pts.length; ++i) {
                        var px = x + pts[i][0] * dw;
                        var py = y + pts[i][1] * dh;
                        if (i === 0) ctx.moveTo(px, py);
                        else ctx.lineTo(px, py);
                    }
                }
            }

            var dh = h * 0.68;
            var dw = Math.min(w * 0.165, dh * 0.62);
            var gap = dw * 0.28;
            var colW = dw * 0.44;
            var totalW = dw * 4 + gap * 2 + colW;
            var startX = (w - totalW) * 0.5;
            var startY = (h - dh) * 0.56;

            var x0 = startX, x1 = x0 + dw + gap, xCol = x1 + dw + colW * 0.5;
            var x2 = x1 + dw + colW, x3 = x2 + dw + gap;
            var h0 = hh.length > 0 ? hh.charAt(0) : "0", h1 = hh.length > 1 ? hh.charAt(1) : "0";
            var m0 = mm.length > 0 ? mm.charAt(0) : "0", m1 = mm.length > 1 ? mm.charAt(1) : "0";
            var blinkOn = (parseInt(ss) % 2) === 0;

            var grad = ctx.createLinearGradient(startX, startY, startX + totalW, startY + dh);
            grad.addColorStop(0.0, c1.toString());
            grad.addColorStop(0.5, Qt.lighter(c1, 1.22).toString());
            grad.addColorStop(1.0, c2.toString());

            function paintPass(col, widthMul, alphaVal) {
                ctx.save();
                ctx.globalAlpha = alphaVal;
                ctx.strokeStyle = col;
                ctx.lineCap = "square";
                ctx.lineJoin = "bevel";
                ctx.lineWidth = Math.max(1.6, dw * 0.125 * widthMul);

                ctx.beginPath();
                traceCyberChar(x0, startY, dw, dh, h0);
                traceCyberChar(x1, startY, dw, dh, h1);
                traceCyberChar(x2, startY, dw, dh, m0);
                traceCyberChar(x3, startY, dw, dh, m1);
                ctx.stroke();

                var dr = Math.max(2.0, dw * 0.08 * widthMul);
                ctx.fillStyle = col;
                ctx.globalAlpha = alphaVal * (blinkOn ? 1.0 : 0.35);
                var cy1 = startY + dh * 0.31, cy2 = startY + dh * 0.69;
                ctx.beginPath();
                ctx.moveTo(xCol, cy1 - dr); ctx.lineTo(xCol + dr, cy1); ctx.lineTo(xCol, cy1 + dr); ctx.lineTo(xCol - dr, cy1); ctx.closePath();
                ctx.moveTo(xCol, cy2 - dr); ctx.lineTo(xCol + dr, cy2); ctx.lineTo(xCol, cy2 + dr); ctx.lineTo(xCol - dr, cy2); ctx.closePath();
                ctx.fill();
                ctx.restore();
            }

            if (glassMode) { paintPass(grad, 2.7, 0.18); paintPass(grad, 1.7, 0.38); }
            else { paintPass(grad, 1.8, 0.22); }
            paintPass(grad, 1.05, 0.98);
            paintPass("#FFFFFF", 0.34, 0.90);
        }
    }

    Column {
        anchors.horizontalCenter: parent.horizontalCenter
        anchors.bottom: parent.bottom
        anchors.bottomMargin: root.compactPreview ? 4 : 11
        spacing: 2

        Text {
            anchors.horizontalCenter: parent.horizontalCenter
            text: dexState.jalaliFullDate
            color: "#F8FAFC"
            font.family: root.theme.fontFamily
            font.pixelSize: root.compactPreview ? 9 : 12
            font.weight: Font.DemiBold
        }
        Text {
            anchors.horizontalCenter: parent.horizontalCenter
            LayoutMirroring.enabled: false
            text: dexState.gregorianDate
            color: root.theme.primary
            font.family: "Consolas"
            font.pixelSize: root.compactPreview ? 8 : 10
            font.weight: Font.Bold
        }
    }
}
