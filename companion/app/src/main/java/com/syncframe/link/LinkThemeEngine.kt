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
 * Dual-Skin Design Token Engine for SyncFrame Link v0.5.0-p4:
 * Generates genuinely distinct visual hierarchies for:
 * 1) Frosty Liquid Glass: Deep obsidian backdrop + drifting ambient chromatic orbs + translucent specular-rim cards + Duotone hairline icons.
 * 2) Material 3 Expressive: Opaque tonal elevation surfaces + bold expressive typography + large 28dp squircle containers + Filled bold icons.
 */
object LinkThemeEngine {

    fun build(accentColor: Int, isMaterial: Boolean): LinkDesignTokens {
        val hsv = FloatArray(3)
        Color.colorToHSV(accentColor, hsv)
        val hue = hsv[0]
        val sat = hsv[1].coerceIn(0.45f, 0.90f)

        val secondaryHue = (hue + 48f) % 360f
        val secondary = Color.HSVToColor(floatArrayOf(secondaryHue, (sat * 0.85f).coerceIn(0.45f, 0.88f), 0.86f))

        return if (isMaterial) {
            // Material 3 Expressive Tonal Surfaces (Zero glass haze, clear opaque elevation!)
            val surfLowest = Color.HSVToColor(floatArrayOf(hue, 0.14f, 0.085f))
            val surfCard = Color.HSVToColor(floatArrayOf(hue, 0.16f, 0.145f))
            val surfTile = Color.HSVToColor(floatArrayOf(hue, 0.20f, 0.205f))
            val dockSurf = Color.HSVToColor(floatArrayOf(hue, 0.18f, 0.175f))
            val primCont = Color.HSVToColor(floatArrayOf(hue, 0.56f, 0.30f))
            val onPrimCont = Color.HSVToColor(floatArrayOf(hue, 0.18f, 0.97f))
            val secCont = Color.HSVToColor(floatArrayOf(hue, 0.40f, 0.27f))
            LinkDesignTokens(
                isMaterial = true,
                accent = Color.HSVToColor(floatArrayOf(hue, (sat * 0.82f).coerceIn(0.42f, 0.78f), 0.92f)),
                secondaryAccent = secondary,
                onAccent = Color.HSVToColor(floatArrayOf(hue, 0.50f, 0.11f)),
                primaryContainer = primCont,
                onPrimaryContainer = onPrimCont,
                secondaryContainer = secCont,
                surfaceLowest = surfLowest,
                surfaceCard = surfCard,
                surfaceTile = surfTile,
                dockSurface = dockSurf,
                textPrimary = Color.parseColor("#F5F6FA"),
                textMuted = Color.parseColor("#B4BCCF"),
                strokeColor = Color.argb(38, Color.red(accentColor), Color.green(accentColor), Color.blue(accentColor)),
                specularRimColor = Color.TRANSPARENT,
                rippleColor = Color.argb(72, Color.red(accentColor), Color.green(accentColor), Color.blue(accentColor)),
                cardRadiusDp = 28f,
                tileRadiusDp = 22f,
                chipRadiusDp = 16f,
                dockRadiusDp = 34f,
                titleTextSp = 21.5f,
                headerTextSp = 15.6f
            )
        } else {
            // Frosty Liquid Glass (Translucent crystal surfaces + specular top rim + ambient orbs)
            val r = Color.red(accentColor); val g = Color.green(accentColor); val b = Color.blue(accentColor)
            LinkDesignTokens(
                isMaterial = false,
                accent = accentColor,
                secondaryAccent = secondary,
                onAccent = Color.parseColor("#040710"),
                primaryContainer = Color.argb(46, r, g, b),
                onPrimaryContainer = Color.parseColor("#F8FAFC"),
                secondaryContainer = Color.argb(40, Color.red(secondary), Color.green(secondary), Color.blue(secondary)),
                surfaceLowest = Color.parseColor("#040507"),
                surfaceCard = Color.argb(28, 255, 255, 255),
                surfaceTile = Color.argb(24, 255, 255, 255),
                dockSurface = Color.argb(215, 11, 14, 22),
                textPrimary = Color.parseColor("#F8FAFC"),
                textMuted = Color.parseColor("#A3B1C8"),
                strokeColor = Color.argb(66, 255, 255, 255),
                specularRimColor = Color.argb(92, 255, 255, 255),
                rippleColor = Color.argb(76, 255, 255, 255),
                cardRadiusDp = 22f,
                tileRadiusDp = 17f,
                chipRadiusDp = 13f,
                dockRadiusDp = 30f,
                titleTextSp = 19.8f,
                headerTextSp = 14.6f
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
                setStroke((1.0f * d).toInt(), t.strokeColor)
            }
        }
        val r = Color.red(t.accent); val g = Color.green(t.accent); val b = Color.blue(t.accent)
        val base = GradientDrawable(
            GradientDrawable.Orientation.TL_BR,
            intArrayOf(
                Color.argb(44, r, g, b),
                Color.argb(28, 255, 255, 255),
                Color.argb(185, 8, 11, 19)
            )
        ).apply {
            cornerRadius = rad
            setStroke((1.05f * d).toInt(), t.strokeColor)
        }
        val sheen = GradientDrawable(
            GradientDrawable.Orientation.TOP_BOTTOM,
            intArrayOf(Color.argb(42, 255, 255, 255), Color.TRANSPARENT)
        ).apply {
            cornerRadii = floatArrayOf(rad, rad, rad, rad, 0f, 0f, 0f, 0f)
        }
        return LayerDrawable(arrayOf(base, sheen)).apply {
            setLayerInset(1, (1f * d).toInt(), (1f * d).toInt(), (1f * d).toInt(), (42f * d).toInt())
        }
    }

    fun buildInteractiveTileDrawable(ctx: Context, t: LinkDesignTokens, customFill: Int = 0, customStroke: Int = 0, radiusDp: Float = -1f): Drawable {
        val d = ctx.resources.displayMetrics.density
        val rad = (if (radiusDp > 0f) radiusDp else t.tileRadiusDp) * d
        val fill = if (customFill != 0) customFill else t.surfaceTile
        val stroke = if (customStroke != 0) customStroke else t.strokeColor
        val content = GradientDrawable().apply {
            cornerRadius = rad
            setColor(fill)
            if (!t.isMaterial || customStroke != 0) {
                setStroke((1.0f * d).toInt(), stroke)
            }
        }
        val mask = GradientDrawable().apply {
            cornerRadius = rad
            setColor(Color.WHITE)
        }
        return RippleDrawable(ColorStateList.valueOf(t.rippleColor), content, mask)
    }

    fun buildFloatingDockDrawable(ctx: Context, t: LinkDesignTokens): Drawable {
        val d = ctx.resources.displayMetrics.density
        return GradientDrawable().apply {
            cornerRadius = t.dockRadiusDp * d
            setColor(t.dockSurface)
            setStroke((1.15f * d).toInt(), if (t.isMaterial) t.strokeColor else Color.argb(82, 255, 255, 255))
        }
    }
}
