package com.syncframe.link

import android.content.Context
import android.content.res.ColorStateList
import android.graphics.Color
import android.graphics.drawable.Drawable
import android.graphics.drawable.GradientDrawable
import android.graphics.drawable.LayerDrawable
import android.graphics.drawable.RippleDrawable

data class LinkDesignTokens(
    val isMaterial: Boolean,
    val isPureBlack: Boolean,
    val accent: Int,
    val secondaryAccent: Int,
    val onAccent: Int,
    val primaryContainer: Int,
    val onPrimaryContainer: Int,
    val secondaryContainer: Int,
    val surfaceLowest: Int,
    val surfaceCard: Int,
    val surfaceTile: Int,
    val dockSurface: Int,
    val textPrimary: Int,
    val textMuted: Int,
    val strokeColor: Int,
    val specularRimColor: Int,
    val rippleColor: Int,
    val cardRadiusDp: Float,
    val tileRadiusDp: Float,
    val chipRadiusDp: Float,
    val dockRadiusDp: Float,
    val titleTextSp: Float,
    val headerTextSp: Float
)

/**
 * Dual-Skin + Pure Black AMOLED Design Token Engine (v0.5.0-p5):
 * 1) Frosty Liquid Glass: Truly translucent crystal surfaces (20-32% alpha), vivid specular top rim & refraction sheen over glowing chromatic orbs!
 * 2) Material 3 Expressive: Opaque tonal elevation surfaces, bold expressive typography & 28dp squircle containers.
 * 3) Pure Black AMOLED Overlay: True #000000 pitch-black canvas (OLED pixels off) with razor-sharp luminous borders!
 */
object LinkThemeEngine {

    fun build(accentColor: Int, isMaterial: Boolean, isPureBlack: Boolean = false): LinkDesignTokens {
        val hsv = FloatArray(3)
        Color.colorToHSV(accentColor, hsv)
        val hue = hsv[0]
        val sat = hsv[1].coerceIn(0.48f, 0.92f)

        val secondaryHue = (hue + 52f) % 360f
        val secondary = Color.HSVToColor(floatArrayOf(secondaryHue, (sat * 0.88f).coerceIn(0.48f, 0.90f), 0.90f))

        return if (isMaterial) {
            val surfLowest = if (isPureBlack) Color.BLACK else Color.HSVToColor(floatArrayOf(hue, 0.14f, 0.085f))
            val surfCard = if (isPureBlack) Color.parseColor("#0B0C10") else Color.HSVToColor(floatArrayOf(hue, 0.16f, 0.145f))
            val surfTile = if (isPureBlack) Color.parseColor("#13151D") else Color.HSVToColor(floatArrayOf(hue, 0.20f, 0.205f))
            val dockSurf = if (isPureBlack) Color.parseColor("#F508090D") else Color.HSVToColor(floatArrayOf(hue, 0.18f, 0.175f))
            val primCont = Color.HSVToColor(floatArrayOf(hue, 0.56f, if (isPureBlack) 0.24f else 0.30f))
            val onPrimCont = Color.HSVToColor(floatArrayOf(hue, 0.16f, 0.98f))
            val secCont = Color.HSVToColor(floatArrayOf(hue, 0.42f, if (isPureBlack) 0.22f else 0.27f))
            LinkDesignTokens(
                isMaterial = true,
                isPureBlack = isPureBlack,
                accent = Color.HSVToColor(floatArrayOf(hue, (sat * 0.82f).coerceIn(0.42f, 0.78f), 0.94f)),
                secondaryAccent = secondary,
                onAccent = Color.HSVToColor(floatArrayOf(hue, 0.50f, 0.10f)),
                primaryContainer = primCont,
                onPrimaryContainer = onPrimCont,
                secondaryContainer = secCont,
                surfaceLowest = surfLowest,
                surfaceCard = surfCard,
                surfaceTile = surfTile,
                dockSurface = dockSurf,
                textPrimary = Color.parseColor("#F8FAFC"),
                textMuted = Color.parseColor("#B0B9CC"),
                strokeColor = if (isPureBlack) Color.argb(62, Color.red(accentColor), Color.green(accentColor), Color.blue(accentColor))
                              else Color.argb(38, Color.red(accentColor), Color.green(accentColor), Color.blue(accentColor)),
                specularRimColor = Color.TRANSPARENT,
                rippleColor = Color.argb(78, Color.red(accentColor), Color.green(accentColor), Color.blue(accentColor)),
                cardRadiusDp = 28f,
                tileRadiusDp = 22f,
                chipRadiusDp = 16f,
                dockRadiusDp = 34f,
                titleTextSp = 21.5f,
                headerTextSp = 15.6f
            )
        } else {
            val r = Color.red(accentColor); val g = Color.green(accentColor); val b = Color.blue(accentColor)
            LinkDesignTokens(
                isMaterial = false,
                isPureBlack = isPureBlack,
                accent = accentColor,
                secondaryAccent = secondary,
                onAccent = Color.parseColor("#040710"),
                primaryContainer = Color.argb(if (isPureBlack) 38 else 56, r, g, b),
                onPrimaryContainer = Color.parseColor("#FFFFFF"),
                secondaryContainer = Color.argb(46, Color.red(secondary), Color.green(secondary), Color.blue(secondary)),
                surfaceLowest = if (isPureBlack) Color.BLACK else Color.parseColor("#04060A"),
                surfaceCard = Color.argb(if (isPureBlack) 18 else 36, 255, 255, 255),
                surfaceTile = Color.argb(if (isPureBlack) 22 else 38, 255, 255, 255),
                dockSurface = if (isPureBlack) Color.argb(232, 4, 5, 8) else Color.argb(158, 12, 16, 28),
                textPrimary = Color.parseColor("#FFFFFF"),
                textMuted = Color.parseColor("#B6C4DC"),
                strokeColor = Color.argb(if (isPureBlack) 72 else 104, 255, 255, 255),
                specularRimColor = Color.argb(if (isPureBlack) 108 else 155, 255, 255, 255),
                rippleColor = Color.argb(92, 255, 255, 255),
                cardRadiusDp = 24f,
                tileRadiusDp = 18f,
                chipRadiusDp = 14f,
                dockRadiusDp = 32f,
                titleTextSp = 19.8f,
                headerTextSp = 14.8f
            )
        }
    }

    fun buildCardDrawable(ctx: Context, t: LinkDesignTokens, radiusOverrideDp: Float = -1f): Drawable {
        val d = ctx.resources.displayMetrics.density
        val rad = (if (radiusOverrideDp > 0f) radiusOverrideDp else t.cardRadiusDp) * d
        if (t.isMaterial) {
            return GradientDrawable().apply {
                cornerRadius = rad
                setColor(t.surfaceCard)
                setStroke((1.05f * d).toInt(), t.strokeColor)
            }
        }
        val r = Color.red(t.accent); val g = Color.green(t.accent); val b = Color.blue(t.accent)
        // Genuine Liquid Glass translucency (20-32% alpha — lets glowing orbs & chromatic depth shine cleanly through!)
        val base = GradientDrawable(
            GradientDrawable.Orientation.TL_BR,
            if (t.isPureBlack) intArrayOf(
                Color.argb(34, r, g, b),
                Color.argb(16, 255, 255, 255),
                Color.argb(110, 4, 6, 10)
            ) else intArrayOf(
                Color.argb(58, r, g, b),
                Color.argb(38, 255, 255, 255),
                Color.argb(72, 10, 14, 26)
            )
        ).apply {
            cornerRadius = rad
            setStroke((1.15f * d).toInt(), t.strokeColor)
        }
        // Crisp Liquid Glass Top Specular Refraction Rim
        val topRim = GradientDrawable(
            GradientDrawable.Orientation.TOP_BOTTOM,
            intArrayOf(t.specularRimColor, Color.argb(26, 255, 255, 255), Color.TRANSPARENT)
        ).apply {
            cornerRadii = floatArrayOf(rad, rad, rad, rad, 0f, 0f, 0f, 0f)
        }
        return LayerDrawable(arrayOf(base, topRim)).apply {
            setLayerInset(1, (1f * d).toInt(), (1f * d).toInt(), (1f * d).toInt(), (48f * d).toInt())
        }
    }

    fun buildInteractiveTileDrawable(ctx: Context, t: LinkDesignTokens, customFill: Int = 0, customStroke: Int = 0, radiusDp: Float = -1f): Drawable {
        val d = ctx.resources.displayMetrics.density
        val rad = (if (radiusDp > 0f) radiusDp else t.tileRadiusDp) * d
        val fill = if (customFill != 0) customFill else t.surfaceTile
        val stroke = if (customStroke != 0) customStroke else t.strokeColor

        val content: Drawable = if (!t.isMaterial && customFill == 0) {
            val base = GradientDrawable(
                GradientDrawable.Orientation.TOP_BOTTOM,
                intArrayOf(
                    Color.argb(if (t.isPureBlack) 34 else 58, 255, 255, 255),
                    Color.argb(if (t.isPureBlack) 14 else 22, 255, 255, 255)
                )
            ).apply {
                cornerRadius = rad
                setStroke((1.05f * d).toInt(), stroke)
            }
            base
        } else {
            GradientDrawable().apply {
                cornerRadius = rad
                setColor(fill)
                if (!t.isMaterial || customStroke != 0) setStroke((1.05f * d).toInt(), stroke)
            }
        }
        val mask = GradientDrawable().apply { cornerRadius = rad; setColor(Color.WHITE) }
        return RippleDrawable(ColorStateList.valueOf(t.rippleColor), content, mask)
    }

    fun buildFloatingDockDrawable(ctx: Context, t: LinkDesignTokens): Drawable {
        val d = ctx.resources.displayMetrics.density
        val rad = t.dockRadiusDp * d
        if (t.isMaterial) {
            return GradientDrawable().apply {
                cornerRadius = rad; setColor(t.dockSurface); setStroke((1.15f * d).toInt(), t.strokeColor)
            }
        }
        val base = GradientDrawable(
            GradientDrawable.Orientation.TOP_BOTTOM,
            intArrayOf(
                Color.argb(if (t.isPureBlack) 42 else 68, 255, 255, 255),
                t.dockSurface
            )
        ).apply {
            cornerRadius = rad
            setStroke((1.2f * d).toInt(), Color.argb(if (t.isPureBlack) 90 else 128, 255, 255, 255))
        }
        return base
    }
}
