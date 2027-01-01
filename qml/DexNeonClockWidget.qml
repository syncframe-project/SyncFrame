import QtQuick
import QtQuick.Layouts

Item {
    id: root
    required property var theme
    required property var motion
    property bool compactPreview: false

    implicitWidth: compactPreview ? 210 : 326
    implicitHeight: compactPreview ? 104 : 158

    // Custom Geometric Neon Vector Tube Typography Renderer (SyncFrame Signature Font!)
    Canvas {
        id: neonCanvas
        anchors.fill: parent
        anchors.bottomMargin: root.compactPreview ? 18 : 34
        antialiasing: true
        renderStrategy: Canvas.Cooperative

        property string hh: dexState.clockHours
        property string mm: dexState.clockMinutes
        property string ss: dexState.clockSeconds
        property real secProg: dexState.secondsProgress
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

            var w = width;
            var h = height;
            // Custom futuristic rounded-bezel geometric 7-segment bitmask:
            // bit0=top, bit1=topRight, bit2=botRight, bit3=bot, bit4=botLeft, bit5=topLeft, bit6=mid
            var segMap = {
                "0": 0x3F, "1": 0x06, "2": 0x5B, "3": 0x4F, "4": 0x66,
                "5": 0x6D, "6": 0x7D, "7": 0x07, "8": 0x7F, "9": 0x6F
            };

            function drawDigitPath(x, y, dw, dh, ch) {
                var mask = segMap[ch] || 0;
                var gap = dw * 0.13;
                var skew = dw * 0.06; // subtle italic aerodynamic forward slant!
                var midY = y + dh * 0.5;

                // Top
                if (mask & 0x01) { ctx.moveTo(x + gap + skew, y); ctx.lineTo(x + dw - gap + skew, y); }
                // Top-Right
                if (mask & 0x02) { ctx.moveTo(x + dw + skew * 0.8, y + gap); ctx.lineTo(x + dw + skew * 0.15, midY - gap); }
                // Bottom-Right
                if (mask & 0x04) { ctx.moveTo(x + dw - skew * 0.1, midY + gap); ctx.lineTo(x + dw - skew * 0.8, y + dh - gap); }
                // Bottom
                if (mask & 0x08) { ctx.moveTo(x + gap - skew, y + dh); ctx.lineTo(x + dw - gap - skew, y + dh); }
                // Bottom-Left
                if (mask & 0x10) { ctx.moveTo(x - skew * 0.1, midY + gap); ctx.lineTo(x - skew * 0.8, y + dh - gap); }
                // Top-Left
                if (mask & 0x20) { ctx.moveTo(x + skew * 0.8, y + gap); ctx.lineTo(x + skew * 0.15, midY - gap); }
                // Middle
                if (mask & 0x40) { ctx.moveTo(x + gap, midY); ctx.lineTo(x + dw - gap, midY); }
            }

            var padX = w * 0.08;
            var padY = h * 0.18;
            var dh = h * 0.64;
            var dw = Math.min((w - padX * 2) * 0.165, dh * 0.56);
            var sp = dw * 0.34;
            var colonW = dw * 0.42;
            var secW = dw * 0.58;
            var secH = dh * 0.46;
            var totalW = dw * 4 + sp * 2 + colonW + sp * 1.1 + secW * 2 + sp * 0.45;
            var startX = (w - totalW) * 0.5;

            var x0 = startX;
            var x1 = x0 + dw + sp;
            var xCol = x1 + dw + colonW * 0.5;
            var x2 = x1 + dw + colonW;
            var x3 = x2 + dw + sp;
            var xS0 = x3 + dw + sp * 1.1;
            var xS1 = xS0 + secW + sp * 0.45;
            var secY = padY + dh - secH;

            // Create horizontal dual-tone Monet neon gradient across digits!
            var grad = ctx.createLinearGradient(startX, padY, startX + totalW, padY + dh);
            grad.addColorStop(0.0, c1.toString());
            grad.addColorStop(0.55, Qt.lighter(c1, 1.18).toString());
            grad.addColorStop(1.0, c2.toString());

            // 0. Subtle unlit ghost segments (authentic luxury digital tube depth)
            ctx.beginPath();
            drawDigitPath(x0, padY, dw, dh, "8");
            drawDigitPath(x1, padY, dw, dh, "8");
            drawDigitPath(x2, padY, dw, dh, "8");
            drawDigitPath(x3, padY, dw, dh, "8");
            ctx.strokeStyle = "rgba(255,255,255,0.055)";
            ctx.lineWidth = Math.max(2.0, dw * 0.13);
            ctx.lineCap = "round";
            ctx.stroke();

            // Build active time path
            var h0 = hh.length > 0 ? hh.charAt(0) : "0";
            var h1 = hh.length > 1 ? hh.charAt(1) : "0";
            var m0 = mm.length > 0 ? mm.charAt(0) : "0";
            var m1 = mm.length > 1 ? mm.charAt(1) : "0";
            var s0 = ss.length > 0 ? ss.charAt(0) : "0";
            var s1 = ss.length > 1 ? ss.charAt(1) : "0";
            var secEven = (parseInt(ss) % 2) === 0;

            function strokeAllActive(strokeCol, widthMul, alphaVal) {
                ctx.save();
                ctx.globalAlpha = alphaVal;
                ctx.strokeStyle = strokeCol;
                ctx.lineCap = "round";
                ctx.lineJoin = "round";

                ctx.beginPath();
                drawDigitPath(x0, padY, dw, dh, h0);
                drawDigitPath(x1, padY, dw, dh, h1);
                drawDigitPath(x2, padY, dw, dh, m0);
                drawDigitPath(x3, padY, dw, dh, m1);
                ctx.lineWidth = Math.max(1.5, dw * 0.135 * widthMul);
                ctx.stroke();

                // Small neon seconds digits (bottom-right)
                ctx.beginPath();
                drawDigitPath(xS0, secY, secW, secH, s0);
                drawDigitPath(xS1, secY, secW, secH, s1);
                ctx.lineWidth = Math.max(1.2, secW * 0.13 * widthMul);
                ctx.stroke();

                // Pulsing Neon Colon Dots
                var dotR = Math.max(1.6, dw * 0.085 * widthMul);
                ctx.fillStyle = strokeCol;
                ctx.globalAlpha = alphaVal * (secEven ? 1.0 : 0.42);
                ctx.beginPath();
                ctx.arc(xCol, padY + dh * 0.32, dotR, 0, Math.PI * 2);
                ctx.arc(xCol, padY + dh * 0.68, dotR, 0, Math.PI * 2);
                ctx.fill();
                ctx.restore();
            }

            // 3-LAYER ADDITIVE NEON BLOOM PIPELINE!
            if (glassMode) {
                strokeAllActive(grad, 2.75, 0.18); // Wide outer neon aura
                strokeAllActive(grad, 1.75, 0.38); // Mid vibrant neon tube glow
            } else {
                strokeAllActive(grad, 1.85, 0.22); // M3 softer tonal glow
            }
            strokeAllActive(grad, 1.05, 0.96);      // Saturated primary neon body
            strokeAllActive("#FFFFFF", 0.36, 0.88); // Hot white inner filament core!

            // Neon Seconds Sweep Bar directly below the seconds digits
            var barW = secW * 2 + sp * 0.45;
            var barY = padY + 4;
            ctx.fillStyle = "rgba(255,255,255,0.12)";
            ctx.fillRect(xS0, barY, barW, 3);
            ctx.fillStyle = grad;
            ctx.fillRect(xS0, barY, Math.max(3, barW * secProg), 3);
        }
    }

    // Bottom Dual Jalali & Gregorian Date Strip
    RowLayout {
        anchors.left: parent.left; anchors.right: parent.right; anchors.bottom: parent.bottom
        anchors.leftMargin: 14; anchors.rightMargin: 14; anchors.bottomMargin: root.compactPreview ? 4 : 10
        spacing: 8

        Text {
            text: dexState.jalaliFullDate
            color: "#F8FAFC"
            font.family: root.theme.fontFamily
            font.pixelSize: root.compactPreview ? 9 : 11
            font.weight: Font.DemiBold
            Layout.fillWidth: true
            elide: Text.ElideRight
        }
        Text {
            LayoutMirroring.enabled: false
            text: dexState.gregorianDate
            color: root.theme.primary
            font.family: "Consolas"
            font.pixelSize: root.compactPreview ? 9 : 10
            font.weight: Font.Bold
        }
    }
}
