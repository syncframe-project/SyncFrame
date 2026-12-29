package com.syncframe.link.ui

import android.graphics.BitmapFactory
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
import androidx.compose.ui.draw.blur
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.BlendMode
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ColorFilter
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.lerp
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.syncframe.link.R
import com.syncframe.link.SyncFrameLinkService
import kotlinx.coroutines.delay
import java.io.File
import kotlin.math.cos
import kotlin.math.sin

@Immutable
data class LuminaPalette(
    val isMaterial: Boolean,
    val isPureBlack: Boolean,
    val isPowerSaving: Boolean,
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
fun rememberResolvedAccentArgb(colorSourceMode: String, coverAccentArgb: Int, isPowerSaving: Boolean = false): Int {
    if (isPowerSaving) return android.graphics.Color.parseColor("#94A3B8")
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
fun rememberLuminaPalette(
    accentArgb: Int,
    isMaterial: Boolean,
    isPureBlack: Boolean,
    isPowerSaving: Boolean = false
): LuminaPalette {
    if (isPowerSaving) {
        // Ultra-low-power AMOLED mode: pitch black #000000, neutral accent (no cover tinting, 0% animation/blur!)
        return LuminaPalette(
            isMaterial = true,
            isPureBlack = true,
            isPowerSaving = true,
            accent = Color(0xFF94A3B8),
            secondaryAccent = Color(0xFF64748B),
            onAccent = Color(0xFF040710),
            bgRoot = Color.Black,
            cardTop = Color(0xFF0A0C10),
            cardBottom = Color(0xFF07080B),
            tileFill = Color(0xFF12151C),
            dockFill = Color(0xFF06070A),
            borderColor = Color(0x33FFFFFF),
            specularRim = Color.Transparent,
            textPrimary = Color(0xFFF1F5F9),
            textMuted = Color(0xFF94A3B8),
            cardRadius = 22.dp,
            tileRadius = 16.dp
        )
    }

    val accent by animateColorAsState(targetValue = Color(accentArgb), animationSpec = tween(420), label = "accent")

    val hsv = FloatArray(3)
    android.graphics.Color.colorToHSV(accentArgb, hsv)
    val secColor = Color(android.graphics.Color.HSVToColor(floatArrayOf((hsv[0] + 54f) % 360f, hsv[1].coerceIn(0.48f, 0.90f), 0.90f)))
    val secondary by animateColorAsState(targetValue = secColor, animationSpec = tween(420), label = "secondary")

    // Issue #13: Harmonize entire background, cards, tiles & dock with active Cover/Monet accent!
    val tintedBg = lerp(Color(0xFF090C14), accent, if (isPureBlack) 0.04f else 0.16f)
    val tintedCardTop = lerp(Color(0xFF121828), accent, if (isPureBlack) 0.09f else 0.24f)
    val tintedCardBot = lerp(Color(0xFF0B0F1A), secondary, if (isPureBlack) 0.06f else 0.16f)
    val tintedTile = lerp(Color(0xFF1B2338), accent, if (isPureBlack) 0.10f else 0.22f)
    val tintedDock = lerp(Color(0xFF0D1220), accent, if (isPureBlack) 0.08f else 0.18f)

    return if (isMaterial) {
        LuminaPalette(
            isMaterial = true,
            isPureBlack = isPureBlack,
            isPowerSaving = false,
            accent = accent,
            secondaryAccent = secondary,
            onAccent = Color(0xFF040710),
            bgRoot = if (isPureBlack) Color.Black else tintedBg,
            cardTop = if (isPureBlack) tintedCardTop.copy(alpha = 0.92f) else tintedCardTop.copy(alpha = 0.95f),
            cardBottom = if (isPureBlack) tintedCardBot.copy(alpha = 0.95f) else tintedCardBot.copy(alpha = 0.97f),
            tileFill = tintedTile,
            dockFill = if (isPureBlack) Color(0xF806070A) else tintedDock.copy(alpha = 0.97f),
            borderColor = accent.copy(alpha = if (isPureBlack) 0.36f else 0.30f),
            specularRim = Color.Transparent,
            textPrimary = Color(0xFFF8FAFC),
            textMuted = Color(0xFFB8C4DC),
            cardRadius = 28.dp,
            tileRadius = 22.dp
        )
    } else {
        LuminaPalette(
            isMaterial = false,
            isPureBlack = isPureBlack,
            isPowerSaving = false,
            accent = accent,
            secondaryAccent = secondary,
            onAccent = Color(0xFF040710),
            bgRoot = tintedBg,
            cardTop = tintedCardTop.copy(alpha = if (isPureBlack) 0.72f else 0.68f),
            cardBottom = tintedCardBot.copy(alpha = if (isPureBlack) 0.82f else 0.76f),
            tileFill = tintedTile.copy(alpha = if (isPureBlack) 0.74f else 0.66f),
            dockFill = tintedDock.copy(alpha = if (isPureBlack) 0.90f else 0.84f),
            borderColor = accent.copy(alpha = if (isPureBlack) 0.32f else 0.42f),
            specularRim = Color.White.copy(alpha = if (isPureBlack) 0.44f else 0.62f),
            textPrimary = Color.White,
            textMuted = Color(0xFFD0DCF0),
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

@Composable
fun DeXWallpaperAtmosphereStage(
    palette: LuminaPalette,
    wallpaperKey: String,
    customWallpaperRev: Int,
    dexWallpaperGlowEnabled: Boolean,
    isAppResumed: Boolean,
    modifier: Modifier = Modifier
) {
    // Power Saving Mode: strictly pure #000000 pitch-black, 0% GPU/animation!
    if (palette.isPowerSaving) {
        Box(modifier = modifier.fillMaxSize().background(Color.Black))
        return
    }

    val ctx = LocalContext.current
    val customBmp = remember(customWallpaperRev, wallpaperKey) {
        val f = File(ctx.filesDir, SyncFrameLinkService.CUSTOM_WALLPAPER_FILE)
        if (f.exists() && f.length() > 128L) {
            try { BitmapFactory.decodeFile(f.absolutePath)?.asImageBitmap() } catch (_: Throwable) { null }
        } else null
    }

    // Issue #12: Support ALL 6 Studio Gradient DeX presets as well as the 4 Dark-Glass sculptures & Custom images!
    val presetGradient: List<Color>? = when (wallpaperKey.uppercase()) {
        "AZURE_BLOOM" -> listOf(Color(0xFF0A1936), Color(0xFF1E3A8A), Color(0xFF091224))
        "AURORA" -> listOf(Color(0xFF082032), Color(0xFF0F766E), Color(0xFF3B0764))
        "EMERALD" -> listOf(Color(0xFF042F2E), Color(0xFF065F46), Color(0xFF071318))
        "SUNSET" -> listOf(Color(0xFF3B0A2A), Color(0xFF9A3412), Color(0xFF1C0C1E))
        "OBSIDIAN" -> listOf(Color(0xFF0B0E17), Color(0xFF1E293B), Color(0xFF04060A))
        "MONET" -> listOf(lerp(Color(0xFF070B14), palette.accent, 0.45f), lerp(Color(0xFF0A0E18), palette.secondaryAccent, 0.38f), Color(0xFF05070D))
        else -> null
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

    Box(modifier = modifier.fillMaxSize().background(palette.bgRoot)) {
        if (customBmp != null) {
            Image(
                bitmap = customBmp,
                contentDescription = null,
                contentScale = ContentScale.Crop,
                modifier = Modifier.fillMaxSize().alpha(if (palette.isPureBlack) 0.36f else (if (palette.isMaterial) 0.54f else 0.92f))
            )
        } else if (presetGradient != null) {
            Box(
                modifier = Modifier
                    .fillMaxSize()
                    .background(Brush.verticalGradient(presetGradient))
                    .alpha(if (palette.isPureBlack) 0.42f else 0.95f)
            )
        } else {
            Image(
                painter = painterResource(id = wpRes),
                contentDescription = null,
                contentScale = ContentScale.Crop,
                modifier = Modifier.fillMaxSize().alpha(if (palette.isPureBlack) 0.34f else (if (palette.isMaterial) 0.48f else 0.90f))
            )
            if (dexWallpaperGlowEnabled) {
                val pulseAlpha = (if (palette.isPureBlack) 0.30f else 0.64f) + 0.16f * sin(phase)
                Image(
                    painter = painterResource(id = maskRes),
                    contentDescription = null,
                    contentScale = ContentScale.Crop,
                    colorFilter = ColorFilter.tint(palette.accent, BlendMode.SrcIn),
                    modifier = Modifier.fillMaxSize().alpha(if (palette.isMaterial) 0.32f else pulseAlpha)
                )
            }
        }

        // Rich cover/monet-harmonized ambient radial aura across the entire backdrop!
        if (dexWallpaperGlowEnabled) {
            Canvas(modifier = Modifier.fillMaxSize()) {
                val w = size.width
                val h = size.height
                val bloomMul = if (palette.isPureBlack) 0.42f else 1.0f
                val c1 = Offset(w * (0.26f + 0.16f * sin(phase)), h * (0.24f + 0.08f * cos(phase)))
                drawCircle(
                    brush = Brush.radialGradient(listOf(palette.accent.copy(alpha = 0.48f * bloomMul), Color.Transparent), center = c1, radius = w * 0.80f),
                    radius = w * 0.80f, center = c1, blendMode = BlendMode.Screen
                )
                val c2 = Offset(w * (0.78f + 0.14f * cos(phase * 0.8f)), h * (0.68f + 0.08f * sin(phase * 0.9f)))
                drawCircle(
                    brush = Brush.radialGradient(listOf(palette.secondaryAccent.copy(alpha = 0.38f * bloomMul), Color.Transparent), center = c2, radius = w * 0.72f),
                    radius = w * 0.72f, center = c2, blendMode = BlendMode.Screen
                )
            }
        }

        if (palette.isPureBlack) {
            Box(modifier = Modifier.fillMaxSize().background(Color(0x9E000000)))
        }
    }
}

@Composable
fun LuminaSurfaceCard(
    palette: LuminaPalette,
    modifier: Modifier = Modifier,
    radius: Dp = palette.cardRadius,
    content: @Composable BoxScope.() -> Unit
) {
    val shape = RoundedCornerShape(radius)
    val bgBrush = if (palette.isPowerSaving || palette.isMaterial) {
        Brush.verticalGradient(listOf(palette.cardTop, palette.cardBottom))
    } else {
        Brush.verticalGradient(
            listOf(
                palette.accent.copy(alpha = if (palette.isPureBlack) 0.12f else 0.22f),
                palette.cardTop,
                palette.cardBottom
            )
        )
    }
    val rimBrush = if (palette.isPowerSaving || palette.isMaterial) {
        Brush.verticalGradient(listOf(palette.borderColor, palette.borderColor))
    } else {
        Brush.verticalGradient(listOf(palette.specularRim, palette.borderColor, palette.borderColor.copy(alpha = 0.32f)))
    }
    Box(
        modifier = modifier
            .clip(shape)
            .border(width = 1.dp, brush = rimBrush, shape = shape)
    ) {
        val blurMod = if (!palette.isMaterial && !palette.isPowerSaving && Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) Modifier.blur(10.dp) else Modifier
        Box(modifier = Modifier.matchParentSize().then(blurMod).background(bgBrush))
        Box(content = content)
    }
}
