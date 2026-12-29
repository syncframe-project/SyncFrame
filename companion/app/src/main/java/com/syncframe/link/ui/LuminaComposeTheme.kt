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
            cardTop = if (isPureBlack) Color(0xE80A0C12) else Color(0xEE1A1E2D),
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
        LuminaPalette(
            isMaterial = false,
            isPureBlack = isPureBlack,
            accent = accent,
            secondaryAccent = secondary,
            onAccent = Color(0xFF040710),
            bgRoot = Color(0xFF040508),
            cardTop = if (isPureBlack) Color(0xB8090B12) else Color(0xA6111728),
            cardBottom = if (isPureBlack) Color(0xD2040508) else Color(0xBD090D18),
            tileFill = if (isPureBlack) Color(0xB8121622) else Color(0x9C192238),
            dockFill = if (isPureBlack) Color(0xEA050609) else Color(0xD60B101E),
            borderColor = Color.White.copy(alpha = if (isPureBlack) 0.24f else 0.34f),
            specularRim = Color.White.copy(alpha = if (isPureBlack) 0.44f else 0.60f),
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

@Composable
fun DeXWallpaperAtmosphereStage(
    palette: LuminaPalette,
    wallpaperKey: String,
    customWallpaperRev: Int,
    dexWallpaperGlowEnabled: Boolean,
    isAppResumed: Boolean,
    modifier: Modifier = Modifier
) {
    val ctx = LocalContext.current
    val customBmp = remember(customWallpaperRev, wallpaperKey) {
        val f = File(ctx.filesDir, SyncFrameLinkService.CUSTOM_WALLPAPER_FILE)
        if (f.exists() && f.length() > 128L) {
            try { BitmapFactory.decodeFile(f.absolutePath)?.asImageBitmap() } catch (_: Throwable) { null }
        } else null
    }

    if (!dexWallpaperGlowEnabled && customBmp == null) {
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
        if (customBmp != null) {
            Image(
                bitmap = customBmp,
                contentDescription = null,
                contentScale = ContentScale.Crop,
                modifier = Modifier.fillMaxSize().alpha(if (palette.isPureBlack) 0.36f else (if (palette.isMaterial) 0.50f else 0.90f))
            )
        } else {
            Image(
                painter = painterResource(id = wpRes),
                contentDescription = null,
                contentScale = ContentScale.Crop,
                modifier = Modifier.fillMaxSize().alpha(if (palette.isPureBlack) 0.34f else (if (palette.isMaterial) 0.45f else 0.90f))
            )
            if (dexWallpaperGlowEnabled) {
                val pulseAlpha = (if (palette.isPureBlack) 0.26f else 0.56f) + 0.16f * sin(phase)
                Image(
                    painter = painterResource(id = maskRes),
                    contentDescription = null,
                    contentScale = ContentScale.Crop,
                    colorFilter = ColorFilter.tint(palette.accent, BlendMode.SrcIn),
                    modifier = Modifier.fillMaxSize().alpha(if (palette.isMaterial) 0.26f else pulseAlpha)
                )
            }
        }

        if (dexWallpaperGlowEnabled) {
            Canvas(modifier = Modifier.fillMaxSize()) {
                val w = size.width
                val h = size.height
                val bloomMul = if (palette.isPureBlack) 0.42f else 1.0f
                val c1 = Offset(w * (0.28f + 0.15f * sin(phase)), h * (0.28f + 0.08f * cos(phase)))
                drawCircle(
                    brush = Brush.radialGradient(listOf(palette.accent.copy(alpha = 0.34f * bloomMul), Color.Transparent), center = c1, radius = w * 0.72f),
                    radius = w * 0.72f, center = c1, blendMode = BlendMode.Screen
                )
                val c2 = Offset(w * (0.76f + 0.14f * cos(phase * 0.8f)), h * (0.64f + 0.08f * sin(phase * 0.9f)))
                drawCircle(
                    brush = Brush.radialGradient(listOf(palette.secondaryAccent.copy(alpha = 0.26f * bloomMul), Color.Transparent), center = c2, radius = w * 0.64f),
                    radius = w * 0.64f, center = c2, blendMode = BlendMode.Screen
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
    val bgBrush = if (palette.isMaterial) {
        Brush.verticalGradient(listOf(palette.cardTop, palette.cardBottom))
    } else {
        Brush.verticalGradient(
            listOf(
                palette.accent.copy(alpha = if (palette.isPureBlack) 0.09f else 0.15f),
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
            .border(width = 1.dp, brush = rimBrush, shape = shape)
    ) {
        val blurMod = if (!palette.isMaterial && Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) Modifier.blur(10.dp) else Modifier
        Box(modifier = Modifier.matchParentSize().then(blurMod).background(bgBrush))
        Box(content = content)
    }
}
