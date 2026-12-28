package com.syncframe.link.ui

import android.os.Build
import androidx.compose.animation.animateColorAsState
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxScope
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.dynamicDarkColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.Immutable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.BlendMode
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ColorFilter
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.syncframe.link.R
import kotlinx.coroutines.delay
import kotlin.math.cos
import kotlin.math.sin

@Immutable
data class LuminaPalette(
    val isMaterial: Boolean,
    val isPureBlack: Boolean,
    val accent: Color,
    val secondaryAccent: Color,
    val onAccent: Color,
    val bgRoot: Color,
    val cardTop: Color,
    val cardBottom: Color,
    val tileFill: Color,
    val dockFill: Color,
    val borderColor: Color,
    val specularRim: Color,
    val textPrimary: Color,
    val textMuted: Color,
    val cardRadius: Dp,
    val tileRadius: Dp
)

@Composable
fun rememberResolvedAccentArgb(colorSourceMode: String, coverAccentArgb: Int): Int {
    val ctx = LocalContext.current
    return when (colorSourceMode) {
        "Monet" -> {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) dynamicDarkColorScheme(ctx).primary.toArgb()
            else android.graphics.Color.parseColor("#38BDF8")
        }
        "Static" -> android.graphics.Color.parseColor("#38BDF8")
        else -> coverAccentArgb
    }
}

@Composable
fun rememberLuminaPalette(accentArgb: Int, isMaterial: Boolean, isPureBlack: Boolean): LuminaPalette {
    val accent by animateColorAsState(targetValue = Color(accentArgb), animationSpec = tween(420), label = "accent")

    val hsv = FloatArray(3)
    android.graphics.Color.colorToHSV(accentArgb, hsv)
    val secColor = Color(android.graphics.Color.HSVToColor(floatArrayOf((hsv[0] + 54f) % 360f, hsv[1].coerceIn(0.48f, 0.90f), 0.90f)))
    val secondary by animateColorAsState(targetValue = secColor, animationSpec = tween(420), label = "secondary")

    return if (isMaterial) {
        LuminaPalette(
            isMaterial = true,
            isPureBlack = isPureBlack,
            accent = accent,
            secondaryAccent = secondary,
            onAccent = Color(0xFF040710),
            bgRoot = if (isPureBlack) Color.Black else Color(0xFF10131C),
            cardTop = if (isPureBlack) Color(0xE80A0C12) else Color(0xF01A1E2D),
            cardBottom = if (isPureBlack) Color(0xF207080D) else Color(0xF5151926),
            tileFill = if (isPureBlack) Color(0xFF131620) else Color(0xFF23283B),
            dockFill = if (isPureBlack) Color(0xF806070A) else Color(0xF8181C2B),
            borderColor = accent.copy(alpha = if (isPureBlack) 0.34f else 0.24f),
            specularRim = Color.Transparent,
            textPrimary = Color(0xFFF8FAFC),
            textMuted = Color(0xFFB5C0D8),
            cardRadius = 28.dp,
            tileRadius = 22.dp
        )
    } else {
        // Readable Smoked Frosted Glass (NOT overly clear!) — crisp text contrast while DeX aura glows behind edges!
        LuminaPalette(
            isMaterial = false,
            isPureBlack = isPureBlack,
            accent = accent,
            secondaryAccent = secondary,
            onAccent = Color(0xFF040710),
            bgRoot = Color(0xFF040508),
            cardTop = if (isPureBlack) Color(0xBA090B12) else Color(0xAD111728),
            cardBottom = if (isPureBlack) Color(0xD4040508) else Color(0xC2090D18),
            tileFill = if (isPureBlack) Color(0xBA121622) else Color(0x9E192238),
            dockFill = if (isPureBlack) Color(0xEB050609) else Color(0xD40B101E),
            borderColor = Color.White.copy(alpha = if (isPureBlack) 0.24f else 0.34f),
            specularRim = Color.White.copy(alpha = if (isPureBlack) 0.42f else 0.58f),
            textPrimary = Color.White,
            textMuted = Color(0xFFC8D6EC),
            cardRadius = 24.dp,
            tileRadius = 18.dp
        )
    }
}

@Composable
fun LuminaComposeTheme(palette: LuminaPalette, content: @Composable () -> Unit) {
    val scheme = darkColorScheme(
        primary = palette.accent,
        onPrimary = palette.onAccent,
        secondary = palette.secondaryAccent,
        background = palette.bgRoot,
        surface = palette.cardTop,
        onSurface = palette.textPrimary,
        onSurfaceVariant = palette.textMuted
    )
    MaterialTheme(colorScheme = scheme, content = content)
}

/**
 * DeX Dark-Glass Wallpaper + Optical Contour-Emission Light Engine for Android Compose:
 * - Pure Black AMOLED mode DOES NOT erase the wallpaper — it applies an extra deep `#CC000000` dimming veil
 *   so the DeX sculpture & subtle colored glow remain softly visible in OLED darkness!
 * - Motion automatically pauses (0% CPU/GPU) whenever the screen turns off or app goes to background!
 */
@Composable
fun DeXWallpaperAtmosphereStage(
    palette: LuminaPalette,
    wallpaperKey: String,
    dexWallpaperGlowEnabled: Boolean,
    isAppResumed: Boolean,
    modifier: Modifier = Modifier
) {
    if (!dexWallpaperGlowEnabled) {
        Box(modifier = modifier.fillMaxSize().background(if (palette.isPureBlack) Color.Black else palette.bgRoot))
        return
    }

    val wpRes = when {
        wallpaperKey.contains("rose", ignoreCase = true) -> R.drawable.dex_wp_rose
        wallpaperKey.contains("feather", ignoreCase = true) -> R.drawable.dex_wp_feather
        wallpaperKey.contains("owl", ignoreCase = true) -> R.drawable.dex_wp_owl
        else -> R.drawable.dex_wp_logo
    }
    val maskRes = when {
        wallpaperKey.contains("rose", ignoreCase = true) -> R.drawable.dex_wp_rose_mask
        wallpaperKey.contains("feather", ignoreCase = true) -> R.drawable.dex_wp_feather_mask
        wallpaperKey.contains("owl", ignoreCase = true) -> R.drawable.dex_wp_owl_mask
        else -> R.drawable.dex_wp_logo_mask
    }

    var phase by remember { mutableFloatStateOf(0f) }
    LaunchedEffect(isAppResumed, dexWallpaperGlowEnabled) {
        while (isAppResumed && dexWallpaperGlowEnabled) {
            phase = (phase + 0.022f) % 6.283185f
            delay(38L)
        }
    }

    Box(modifier = modifier.fillMaxSize().background(Color.Black)) {
        Image(
            painter = painterResource(id = wpRes),
            contentDescription = null,
            contentScale = ContentScale.Crop,
            modifier = Modifier.fillMaxSize().alpha(if (palette.isPureBlack) 0.34f else (if (palette.isMaterial) 0.45f else 0.90f))
        )

        val pulseAlpha = (if (palette.isPureBlack) 0.26f else 0.56f) + 0.16f * sin(phase)
        Image(
            painter = painterResource(id = maskRes),
            contentDescription = null,
            contentScale = ContentScale.Crop,
            colorFilter = ColorFilter.tint(palette.accent, BlendMode.SrcIn),
            modifier = Modifier.fillMaxSize().alpha(if (palette.isMaterial) 0.26f else pulseAlpha)
        )

        Canvas(modifier = Modifier.fillMaxSize()) {
            val w = size.width
            val h = size.height
            val bloomMul = if (palette.isPureBlack) 0.42f else 1.0f
            val c1 = Offset(w * (0.28f + 0.15f * sin(phase)), h * (0.28f + 0.08f * cos(phase)))
            drawCircle(
                brush = Brush.radialGradient(listOf(palette.accent.copy(alpha = 0.36f * bloomMul), Color.Transparent), center = c1, radius = w * 0.72f),
                radius = w * 0.72f, center = c1, blendMode = BlendMode.Screen
            )
            val c2 = Offset(w * (0.76f + 0.14f * cos(phase * 0.8f)), h * (0.64f + 0.08f * sin(phase * 0.9f)))
            drawCircle(
                brush = Brush.radialGradient(listOf(palette.secondaryAccent.copy(alpha = 0.28f * bloomMul), Color.Transparent), center = c2, radius = w * 0.64f),
                radius = w * 0.64f, center = c2, blendMode = BlendMode.Screen
            )
        }

        // Pure Black AMOLED Deep Dimming Veil (keeps dark OLED look without erasing the DeX sculpture!)
        if (palette.isPureBlack) {
            Box(modifier = Modifier.fillMaxSize().background(Color(0x9E000000)))
        }
    }
}

/**
 * Smoked Frosted Glass Card vs Material 3 Expressive Opaque Card:
 * Ensures high contrast legibility over DeX wallpapers while preserving specular top-rim frostiness!
 */
@Composable
fun LuminaSurfaceCard(
    palette: LuminaPalette,
    modifier: Modifier = Modifier,
    radius: Dp = palette.cardRadius,
    content: @Composable BoxScope.() -> Unit
) {
    val shape = RoundedCornerShape(radius)
    val bgBrush = if (palette.isMaterial) {
        Brush.verticalGradient(listOf(palette.cardTop, palette.cardBottom))
    } else {
        Brush.verticalGradient(
            listOf(
                palette.accent.copy(alpha = if (palette.isPureBlack) 0.08f else 0.14f),
                palette.cardTop,
                palette.cardBottom
            )
        )
    }
    val rimBrush = if (palette.isMaterial) {
        Brush.verticalGradient(listOf(palette.borderColor, palette.borderColor))
    } else {
        Brush.verticalGradient(listOf(palette.specularRim, palette.borderColor, palette.borderColor.copy(alpha = 0.30f)))
    }
    Box(
        modifier = modifier
            .clip(shape)
            .background(bgBrush)
            .border(width = 1.dp, brush = rimBrush, shape = shape),
        content = content
    )
}
