package com.syncframe.link

import android.Manifest
import android.content.Context
import android.content.pm.PackageManager
import android.graphics.Bitmap
import android.graphics.Color
import android.graphics.drawable.GradientDrawable
import android.os.Build
import java.util.Locale
import kotlin.math.PI
import kotlin.math.abs

object CompanionUiHelpers {

    fun hasGalleryPermission(ctx: Context): Boolean {
        return try {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                ctx.checkSelfPermission(Manifest.permission.READ_MEDIA_IMAGES) == PackageManager.PERMISSION_GRANTED
            } else {
                ctx.checkSelfPermission(Manifest.permission.READ_EXTERNAL_STORAGE) == PackageManager.PERMISSION_GRANTED
            }
        } catch (_: Throwable) {
            false
        }
    }

    fun formatMmSs(ms: Long): String {
        val totalSec = (ms / 1000L).coerceAtLeast(0L)
        val m = totalSec / 60L
        val s = totalSec % 60L
        return String.format(Locale.US, "%02d:%02d", m, s)
    }

    fun extractVibrantAccent(bmp: Bitmap?): Int {
        if (bmp == null || bmp.isRecycled || bmp.width <= 0 || bmp.height <= 0) {
            return Color.parseColor("#38BDF8")
        }
        return try {
            val scaled = Bitmap.createScaledBitmap(bmp, 24, 24, true)
            var bestColor = Color.parseColor("#38BDF8")
            var bestScore = -1f
            val hsv = FloatArray(3)
            for (y in 0 until scaled.height step 2) {
                for (x in 0 until scaled.width step 2) {
                    val px = scaled.getPixel(x, y)
                    Color.colorToHSV(px, hsv)
                    val sat = hsv[1]
                    val bri = hsv[2]
                    if (bri < 0.22f || bri > 0.96f || sat < 0.25f) continue
                    val score = sat * 1.6f + (1f - abs(bri - 0.65f))
                    if (score > bestScore) {
                        bestScore = score
                        hsv[1] = sat.coerceIn(0.55f, 0.92f)
                        hsv[2] = bri.coerceIn(0.72f, 0.94f)
                        bestColor = Color.HSVToColor(hsv)
                    }
                }
            }
            if (scaled !== bmp) scaled.recycle()
            bestColor
        } catch (_: Throwable) {
            Color.parseColor("#38BDF8")
        }
    }

    fun buildRootBackdrop(accentColor: Int, isMaterial: Boolean): GradientDrawable {
        val hsv = FloatArray(3)
        Color.colorToHSV(accentColor, hsv)
        if (isMaterial) {
            val top = Color.HSVToColor(floatArrayOf(hsv[0], 0.22f, 0.10f))
            val bot = Color.HSVToColor(floatArrayOf(hsv[0], 0.18f, 0.06f))
            return GradientDrawable(GradientDrawable.Orientation.TOP_BOTTOM, intArrayOf(top, bot))
        }
        val topTint = Color.HSVToColor(floatArrayOf(hsv[0], 0.34f, 0.11f))
        val mid = Color.parseColor("#07090F")
        val bot = Color.parseColor("#040507")
        return GradientDrawable(GradientDrawable.Orientation.TOP_BOTTOM, intArrayOf(topTint, mid, bot))
    }
}

class OneEuroFilter(
    private val minCutoff: Double = 1.25,
    private val beta: Double = 0.045,
    private val dCutoff: Double = 1.0
) {
    private var prevVal: Double = 0.0
    private var prevDeriv: Double = 0.0
    private var initialized: Boolean = false

    fun reset() {
        prevVal = 0.0
        prevDeriv = 0.0
        initialized = false
    }

    fun filter(value: Double, dtSec: Double): Double {
        val dt = dtSec.coerceIn(0.004, 0.10)
        if (!initialized) {
            initialized = true
            prevVal = value
            prevDeriv = 0.0
            return value
        }
        val rawDeriv = (value - prevVal) / dt
        val aD = alpha(dt, dCutoff)
        val ed = aD * rawDeriv + (1.0 - aD) * prevDeriv
        val cutoff = minCutoff + beta * abs(ed)
        val a = alpha(dt, cutoff)
        val filtered = a * value + (1.0 - a) * prevVal
        prevVal = filtered
        prevDeriv = ed
        return filtered
    }

    private fun alpha(dt: Double, cutoff: Double): Double {
        val tau = 1.0 / (2.0 * PI * cutoff)
        return 1.0 / (1.0 + tau / dt)
    }
}
