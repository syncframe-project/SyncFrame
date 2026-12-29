package com.syncframe.link.ui

import androidx.compose.foundation.Canvas
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.drawscope.Stroke

@Composable
fun SyncFrameIcon(
    name: String,
    tint: Color,
    isMaterialStyle: Boolean,
    modifier: Modifier = Modifier
) {
    Canvas(modifier = modifier) {
        val s = minOf(size.width, size.height)
        val ox = (size.width - s) * 0.5f
        val oy = (size.height - s) * 0.5f
        val u = s / 24f
        val sw = if (isMaterialStyle) u * 2.25f else u * 1.75f
        val stroke = Stroke(width = sw, cap = StrokeCap.Round, join = StrokeJoin.Round)
        val duotone = tint.copy(alpha = if (isMaterialStyle) 0.34f else 0.18f)

        fun pt(x: Float, y: Float) = Offset(ox + x * u, oy + y * u)

        when (name) {
            "folder_files" -> {
                val fp = Path().apply {
                    moveTo(ox + 3.0f * u, oy + 6.8f * u)
                    lineTo(ox + 9.2f * u, oy + 6.8f * u)
                    lineTo(ox + 11.2f * u, oy + 9.2f * u)
                    lineTo(ox + 21.0f * u, oy + 9.2f * u)
                    lineTo(ox + 21.0f * u, oy + 18.8f * u)
                    lineTo(ox + 3.0f * u, oy + 18.8f * u)
                    close()
                }
                drawPath(fp, duotone)
                drawPath(fp, tint, style = stroke)
            }
            "bridge_home" -> {
                drawRoundRect(duotone, pt(3.2f, 5.5f), Size(12f * u, 11f * u), CornerRadius(3.2f * u))
                drawRoundRect(tint, pt(3.2f, 5.5f), Size(12f * u, 11f * u), CornerRadius(3.2f * u), style = stroke)
                drawRoundRect(if (isMaterialStyle) tint else duotone, pt(9.2f, 8.5f), Size(11.6f * u, 10.7f * u), CornerRadius(3.2f * u))
                drawRoundRect(tint, pt(9.2f, 8.5f), Size(11.6f * u, 10.7f * u), CornerRadius(3.2f * u), style = stroke)
            }
            "shield_perm" -> {
                val p = Path().apply {
                    moveTo(ox + 12f * u, oy + 2.8f * u)
                    lineTo(ox + 19.5f * u, oy + 5.8f * u)
                    lineTo(ox + 19.5f * u, oy + 11.8f * u)
                    quadraticTo(ox + 19.5f * u, oy + 17.8f * u, ox + 12f * u, oy + 21.2f * u)
                    quadraticTo(ox + 4.5f * u, oy + 17.8f * u, ox + 4.5f * u, oy + 11.8f * u)
                    lineTo(ox + 4.5f * u, oy + 5.8f * u)
                    close()
                }
                drawPath(p, duotone)
                drawPath(p, tint, style = stroke)
                val chk = Path().apply {
                    moveTo(ox + 8.6f * u, oy + 12.2f * u)
                    lineTo(ox + 11.1f * u, oy + 14.7f * u)
                    lineTo(ox + 15.8f * u, oy + 9.6f * u)
                }
                drawPath(chk, tint, style = stroke)
            }
            "sliders_settings" -> {
                drawLine(tint, pt(4f, 8f), pt(20f, 8f), sw, StrokeCap.Round)
                drawLine(tint, pt(4f, 16f), pt(20f, 16f), sw, StrokeCap.Round)
                drawCircle(if (isMaterialStyle) tint else duotone, 2.7f * u, pt(9.5f, 8f))
                drawCircle(tint, 2.7f * u, pt(9.5f, 8f), style = stroke)
                drawCircle(if (isMaterialStyle) tint else duotone, 2.7f * u, pt(15.2f, 16f))
                drawCircle(tint, 2.7f * u, pt(15.2f, 16f), style = stroke)
            }
            "magic_aim" -> {
                drawArc(tint, -155f, 210f, false, pt(3.2f, 3.2f), Size(17.6f * u, 17.6f * u), style = stroke)
                val arrow = Path().apply {
                    moveTo(ox + 9.2f * u, oy + 7.8f * u)
                    lineTo(ox + 18.6f * u, oy + 12.2f * u)
                    lineTo(ox + 13.6f * u, oy + 14.0f * u)
                    lineTo(ox + 11.8f * u, oy + 19.0f * u)
                    close()
                }
                drawPath(arrow, if (isMaterialStyle) tint else duotone)
                drawPath(arrow, tint, style = stroke)
            }
            "lock_pc" -> {
                drawRoundRect(duotone, pt(2.8f, 4.2f), Size(18.4f * u, 12.4f * u), CornerRadius(2.8f * u))
                drawRoundRect(tint, pt(2.8f, 4.2f), Size(18.4f * u, 12.4f * u), CornerRadius(2.8f * u), style = stroke)
                drawLine(tint, pt(9f, 20f), pt(15f, 20f), sw, StrokeCap.Round)
                drawLine(tint, pt(12f, 16.6f), pt(12f, 20f), sw, StrokeCap.Round)
                drawRoundRect(tint, pt(9.2f, 9.8f), Size(5.6f * u, 4.4f * u), CornerRadius(1.4f * u))
            }
            "privacy_open", "privacy_closed" -> {
                val p = Path().apply {
                    moveTo(ox + 2.6f * u, oy + 12f * u)
                    quadraticTo(ox + 12f * u, oy + 4.4f * u, ox + 21.4f * u, oy + 12f * u)
                    quadraticTo(ox + 12f * u, oy + 19.6f * u, ox + 2.6f * u, oy + 12f * u)
                    close()
                }
                drawPath(p, duotone)
                drawPath(p, tint, style = stroke)
                if (name == "privacy_open") drawCircle(tint, 2.9f * u, pt(12f, 12f))
                else drawLine(tint, pt(4.2f, 19.6f), pt(19.8f, 4.4f), sw, StrokeCap.Round)
            }
            "doc_scan" -> {
                drawRoundRect(duotone, pt(7.2f, 6.5f), Size(9.6f * u, 11f * u), CornerRadius(1.8f * u))
                drawLine(tint, pt(5.2f, 12f), pt(18.8f, 12f), sw, StrokeCap.Round)
                val p = Path().apply {
                    moveTo(ox + 3.8f * u, oy + 8.2f * u); lineTo(ox + 3.8f * u, oy + 4.2f * u); lineTo(ox + 8.2f * u, oy + 4.2f * u)
                    moveTo(ox + 15.8f * u, oy + 4.2f * u); lineTo(ox + 20.2f * u, oy + 4.2f * u); lineTo(ox + 20.2f * u, oy + 8.2f * u)
                    moveTo(ox + 20.2f * u, oy + 15.8f * u); lineTo(ox + 20.2f * u, oy + 19.8f * u); lineTo(ox + 15.8f * u, oy + 19.8f * u)
                    moveTo(ox + 8.2f * u, oy + 19.8f * u); lineTo(ox + 3.8f * u, oy + 19.8f * u); lineTo(ox + 3.8f * u, oy + 15.8f * u)
                }
                drawPath(p, tint, style = stroke)
            }
            "sync_pulse" -> {
                drawArc(tint, -145f, 120f, false, pt(4.6f, 4.6f), Size(14.8f * u, 14.8f * u), style = stroke)
                drawArc(tint, 35f, 120f, false, pt(4.6f, 4.6f), Size(14.8f * u, 14.8f * u), style = stroke)
                drawCircle(tint, 1.8f * u, pt(18.4f, 8.8f))
                drawCircle(tint, 1.8f * u, pt(5.6f, 15.2f))
            }
            "clip_up" -> {
                drawRoundRect(duotone, pt(5.2f, 5.8f), Size(13.6f * u, 14.8f * u), CornerRadius(2.8f * u))
                drawRoundRect(tint, pt(5.2f, 5.8f), Size(13.6f * u, 14.8f * u), CornerRadius(2.8f * u), style = stroke)
                drawRoundRect(tint, pt(8.8f, 3.2f), Size(6.4f * u, 3.6f * u), CornerRadius(1.5f * u))
                drawLine(tint, pt(12f, 16.6f), pt(12f, 10.6f), sw, StrokeCap.Round)
            }
            "check_done" -> {
                drawCircle(duotone, 8.6f * u, pt(12f, 12f))
                val p = Path().apply {
                    moveTo(ox + 7.4f * u, oy + 12.4f * u); lineTo(ox + 10.6f * u, oy + 15.6f * u); lineTo(ox + 16.8f * u, oy + 8.8f * u)
                }
                drawPath(p, tint, style = stroke)
            }
            "play" -> {
                val tri = Path().apply {
                    moveTo(ox + 7.5f * u, oy + 5.2f * u); lineTo(ox + 19.2f * u, oy + 12f * u); lineTo(ox + 7.5f * u, oy + 18.8f * u); close()
                }
                drawPath(tri, tint)
            }
            "pause" -> {
                drawRoundRect(tint, pt(6.5f, 5.5f), Size(3.6f * u, 13f * u), CornerRadius(1.5f * u))
                drawRoundRect(tint, pt(13.9f, 5.5f), Size(3.6f * u, 13f * u), CornerRadius(1.5f * u))
            }
            "prev" -> {
                drawRoundRect(tint, pt(5.5f, 6.2f), Size(2.4f * u, 11.6f * u), CornerRadius(1f * u))
                val tri = Path().apply {
                    moveTo(ox + 18.5f * u, oy + 6.2f * u); lineTo(ox + 9.2f * u, oy + 12f * u); lineTo(ox + 18.5f * u, oy + 17.8f * u); close()
                }
                drawPath(tri, tint)
            }
            "next" -> {
                drawRoundRect(tint, pt(16.1f, 6.2f), Size(2.4f * u, 11.6f * u), CornerRadius(1f * u))
                val tri = Path().apply {
                    moveTo(ox + 5.5f * u, oy + 6.2f * u); lineTo(ox + 14.8f * u, oy + 12f * u); lineTo(ox + 5.5f * u, oy + 17.8f * u); close()
                }
                drawPath(tri, tint)
            }
            else -> drawCircle(tint, 6f * u, pt(12f, 12f), style = stroke)
        }
    }
}
