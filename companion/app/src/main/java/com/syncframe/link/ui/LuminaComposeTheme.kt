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
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                dynamicDarkColorScheme(ctx).primary.toArgb()
            } else {
                android.graphics.Color.parseColor("#38BDF8")
            }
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
            cardTop = if (isPureBlack) Color(0xFF0A0B0F) else Color(0xFF1B1F2E),
            cardBottom = if (isPureBlack) Color(0xFF0A0B0F) else Color(0xFF1B1F2E),
            tileFill = if (isPureBlack) Color(0xFF13151E) else Color(0xFF24293D),
            dockFill = if (isPureBlack) Color(0xF806070A) else Color(0xF81A1E2D),
            borderColor = accent.copy(alpha = if (isPureBlack) 0.30f else 0.22f),
            specularRim = Color.Transparent,
            textPrimary = Color(0xFFF8FAFC),
            textMuted = Color(0xFFAAB4CA),
            cardRadius = 28.dp,
            tileRadius = 22.dp
        )
    } else {
        // Light, airy Translucent Frosted Glass so the DeX wallpaper & optical lighting shine cleanly underneath!
        LuminaPalette(
            isMaterial = false,
            isPureBlack = isPureBlack,
            accent = accent,
            secondaryAccent = secondary,
            onAccent = Color(0xFF040710),
            bgRoot = if (isPureBlack) Color.Black else Color(0xFF040508),
            cardTop = if (isPureBlack) Color.White.copy(alpha = 0.08f) else Color.White.copy(alpha = 0.16f),
            cardBottom = if (isPureBlack) Color(0x66040508) else Color(0x36080C18),
            tileFill = Color.White.copy(alpha = if (isPureBlack) 0.09f else 0.14f),
            dockFill = if (isPureBlack) Color(0xDC040508) else Color(0x8E0A0F1D),
            borderColor = Color.White.copy(alpha = if (isPureBlack) 0.26f else 0.36f),
            specularRim = Color.White.copy(alpha = if (isPureBlack) 0.36f else 0.62f),
            textPrimary = Color.White,
            textMuted = Color(0xFFC2D0E6),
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
 * - Renders the exact bespoke DeX dark-glass sculpture behind the frosted glass cards!
 * - Drives a silky orbiting chromatic light aura + contour-emission glow ONLY when:
 *   (1) `dexWallpaperGlowEnabled == true`, (2) `isAppResumed == true` (stops 100% when screen off or backgrounded!),
 *   and (3) `!palette.isPureBlack` (keeps AMOLED pixels 100% off in Pure Black mode!).
 */
@Composable
fun DeXWallpaperAtmosphereStage(
    palette: LuminaPalette,
    wallpaperKey: String,
    dexWallpaperGlowEnabled: Boolean,
    isAppResumed: Boolean,
    modifier: Modifier = Modifier
) {
    // Pure Black AMOLED or Wallpaper disabled -> pitch-black / clean tonal canvas (0% GPU!)
    if (palette.isPureBlack || !dexWallpaperGlowEnabled) {
        Box(modifier = modifier.fillMaxSize().background(palette.bgRoot))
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

    // Battery-Safe Lifecycle-Gated Orbiting Phase: runs ONLY while app is foreground & screen ON!
    var phase by remember { mutableFloatStateOf(0f) }
    LaunchedEffect(isAppResumed, dexWallpaperGlowEnabled, palette.isPureBlack) {
        while (isAppResumed && dexWallpaperGlowEnabled && !palette.isPureBlack) {
            phase = (phase + 0.024f) % 6.283185f
            delay(36L)
        }
    }

    Box(modifier = modifier.fillMaxSize().background(Color(0xFF040508))) {
        // Layer 0: Bespoke DeX Dark-Glass Sculpture Wallpaper
        Image(
            painter = painterResource(id = wpRes),
            contentDescription = null,
            contentScale = ContentScale.Crop,
            modifier = Modifier.fillMaxSize().alpha(if (palette.isMaterial) 0.42f else 0.92f)
        )

        // Layer 1: Optical Contour-Emission Light Mask synced live to Music Cover / Monet color!
        val pulseAlpha = 0.56f + 0.24f * sin(phase)
        Image(
            painter = painterResource(id = maskRes),
            contentDescription = null,
            contentScale = ContentScale.Crop,
            colorFilter = ColorFilter.tint(palette.accent, BlendMode.SrcIn),
            modifier = Modifier.fillMaxSize().alpha(if (palette.isMaterial) 0.30f else pulseAlpha)
        )

        // Layer 2: Soft Orbiting Chromatic Caustic Bloom behind the light frosted glass cards!
        Canvas(modifier = Modifier.fillMaxSize()) {
            val w = size.width
            val h = size.height
            val c1 = Offset(w * (0.28f + 0.16f * sin(phase)), h * (0.28f + 0.08f * cos(phase)))
            drawCircle(
                brush = Brush.radialGradient(listOf(palette.accent.copy(alpha = 0.38f), Color.Transparent), center = c1, radius = w * 0.72f),
                radius = w * 0.72f,
                center = c1,
                blendMode = BlendMode.Screen
            )
            val c2 = Offset(w * (0.76f + 0.14f * cos(phase * 0.8f)), h * (0.64f + 0.08f * sin(phase * 0.9f)))
            drawCircle(
                brush = Brush.radialGradient(listOf(palette.secondaryAccent.copy(alpha = 0.32f), Color.Transparent), center = c2, radius = w * 0.66f),
                radius = w * 0.66f,
                center = c2,
                blendMode = BlendMode.Screen
            )
        }
    }
}

/**
 * Light Translucent Frosted Glass Card vs Material 3 Expressive Opaque Card:
 * In Glass mode, keeps alpha intentionally airy (12%-20%) + crisp specular top-rim highlight
 * so the glowing DeX sculpture and orbiting light beneath shine gracefully through!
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
        Brush.linearGradient(
            listOf(
                palette.accent.copy(alpha = if (palette.isPureBlack) 0.06f else 0.13f),
                palette.cardTop,
                palette.cardBottom
            )
        )
    }
    val rimBrush = if (palette.isMaterial) {
        Brush.verticalGradient(listOf(palette.borderColor, palette.borderColor))
    } else {
        Brush.verticalGradient(listOf(palette.specularRim, palette.borderColor, palette.borderColor.copy(alpha = 0.35f)))
    }
    Box(
        modifier = modifier
            .clip(shape)
            .background(bgBrush)
            .border(width = 1.dp, brush = rimBrush, shape = shape),
        content = content
    )
}
