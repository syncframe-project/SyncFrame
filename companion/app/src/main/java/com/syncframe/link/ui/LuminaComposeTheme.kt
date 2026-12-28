package com.syncframe.link.ui

import android.os.Build
import androidx.compose.animation.animateColorAsState
import androidx.compose.animation.core.LinearEasing
import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxScope
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.Immutable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.blur
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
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
fun rememberLuminaPalette(accentArgb: Int, isMaterial: Boolean, isPureBlack: Boolean): LuminaPalette {
    val rawAccent = Color(accentArgb)
    val accent by animateColorAsState(targetValue = rawAccent, animationSpec = tween(420), label = "accent")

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
            cardTop = if (isPureBlack) Color(0xFF0B0C11) else Color(0xFF1A1E2B),
            cardBottom = if (isPureBlack) Color(0xFF0B0C11) else Color(0xFF1A1E2B),
            tileFill = if (isPureBlack) Color(0xFF141620) else Color(0xFF23283A),
            dockFill = if (isPureBlack) Color(0xF508090D) else Color(0xF51A1E2C),
            borderColor = accent.copy(alpha = if (isPureBlack) 0.28f else 0.18f),
            specularRim = Color.Transparent,
            textPrimary = Color(0xFFF8FAFC),
            textMuted = Color(0xFFAAB4CA),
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
            bgRoot = if (isPureBlack) Color.Black else Color(0xFF04060B),
            cardTop = if (isPureBlack) Color.White.copy(alpha = 0.08f) else accent.copy(alpha = 0.20f),
            cardBottom = if (isPureBlack) Color(0x8804060A) else Color(0x520B101E),
            tileFill = Color.White.copy(alpha = if (isPureBlack) 0.09f else 0.14f),
            dockFill = if (isPureBlack) Color(0xE8050609) else Color(0xB80E1424),
            borderColor = Color.White.copy(alpha = if (isPureBlack) 0.28f else 0.42f),
            specularRim = Color.White.copy(alpha = if (isPureBlack) 0.34f else 0.56f),
            textPrimary = Color.White,
            textMuted = Color(0xFFB7C6DF),
            cardRadius = 24.dp,
            tileRadius = 18.dp
        )
    }
}

@Composable
fun LuminaComposeTheme(
    palette: LuminaPalette,
    content: @Composable () -> Unit
) {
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
 * Full-Screen GPU-Blurred Ambient Chromatic Orbs (Frosty Liquid Glass)
 * OR Pitch-Black #000000 OLED / Clean Tonal Surface (Pure Black / Material 3).
 */
@Composable
fun LuminaAmbientStage(palette: LuminaPalette, modifier: Modifier = Modifier) {
    if (palette.isMaterial || palette.isPureBlack) {
        Box(modifier = modifier.fillMaxSize().background(palette.bgRoot))
        return
    }
    val inf = rememberInfiniteTransition(label = "orbs")
    val phase by inf.animateFloat(
        initialValue = 0f,
        targetValue = (Math.PI * 2.0).toFloat(),
        animationSpec = infiniteRepeatable(tween(14000, easing = LinearEasing), RepeatMode.Restart),
        label = "orbPhase"
    )
    val blurMod = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) Modifier.blur(42.dp) else Modifier
    Canvas(modifier = modifier.fillMaxSize().background(palette.bgRoot).then(blurMod)) {
        val w = size.width
        val h = size.height
        val c1 = Offset(w * (0.22f + 0.10f * sin(phase)), h * (0.15f + 0.04f * cos(phase)))
        drawCircle(
            brush = Brush.radialGradient(listOf(palette.accent.copy(alpha = 0.52f), Color.Transparent), center = c1, radius = w * 0.72f),
            radius = w * 0.72f,
            center = c1
        )
        val c2 = Offset(w * (0.82f + 0.08f * cos(phase)), h * (0.46f + 0.05f * sin(phase)))
        drawCircle(
            brush = Brush.radialGradient(listOf(palette.secondaryAccent.copy(alpha = 0.44f), Color.Transparent), center = c2, radius = w * 0.65f),
            radius = w * 0.65f,
            center = c2
        )
        val c3 = Offset(w * (0.46f + 0.09f * sin(phase + 1.4f)), h * 0.86f)
        drawCircle(
            brush = Brush.radialGradient(listOf(palette.accent.copy(alpha = 0.36f), Color.Transparent), center = c3, radius = w * 0.60f),
            radius = w * 0.60f,
            center = c3
        )
    }
}

/**
 * Dual-Skin Surface Container:
 * - Glass: Genuine translucent refraction gradient + crisp specular top-rim highlight!
 * - Material 3: Opaque expressive 28dp tonal container!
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
        Brush.linearGradient(listOf(palette.cardTop, Color.White.copy(alpha = 0.12f), palette.cardBottom))
    }
    val rimBrush = if (palette.isMaterial) {
        Brush.verticalGradient(listOf(palette.borderColor, palette.borderColor))
    } else {
        Brush.verticalGradient(listOf(palette.specularRim, palette.borderColor, palette.borderColor.copy(alpha = 0.45f)))
    }
    Box(
        modifier = modifier
            .clip(shape)
            .background(bgBrush)
            .border(width = 1.dp, brush = rimBrush, shape = shape),
        content = content
    )
}
