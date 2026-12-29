package com.syncframe.link

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.graphics.Color as AndroidColor
import android.hardware.Sensor
import android.hardware.SensorEvent
import android.hardware.SensorEventListener
import android.hardware.SensorManager
import android.os.Build
import android.os.Bundle
import android.os.PowerManager
import android.os.VibrationEffect
import android.os.Vibrator
import android.view.KeyEvent
import android.view.WindowManager
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.view.WindowCompat
import com.syncframe.link.ui.DeXWallpaperAtmosphereStage
import com.syncframe.link.ui.LuminaComposeTheme
import com.syncframe.link.ui.LuminaPalette
import com.syncframe.link.ui.LuminaSurfaceCard
import com.syncframe.link.ui.SyncFrameIcon
import com.syncframe.link.ui.rememberLuminaPalette
import com.syncframe.link.ui.rememberResolvedAccentArgb
import java.util.Locale

/**
 * SyncFrame Magic Mouse, 5-Point Air-Mouse & Presenter Remote — Redesigned in Jetpack Compose:
 * 100% unified with SyncFrame's Lumina Design Language (Frosty Glass / Material 3 / Power Saving / Live DeX Wallpaper & Cover Harmony)!
 */
class MagicInputActivity : ComponentActivity(), SensorEventListener {

    private var sensorManager: SensorManager? = null
    private var gyroSensor: Sensor? = null
    private var rotVecSensor: Sensor? = null
    private var lastGyroTsNs: Long = 0L
    private var lastQuatEmitMs: Long = 0L

    private var latestQx = 0.0
    private var latestQy = 0.0
    private var latestQz = 0.0
    private var latestQw = 1.0

    // Pre-tap rolling quaternion buffer (eliminates finger-tap shock during 5-point calibration!)
    private val quatRingSize = 18
    private val quatRing = Array(quatRingSize) { doubleArrayOf(0.0, 0.0, 0.0, 1.0, 0.0) }
    private var quatRingHead = 0
    private var quatRingCount = 0

    private var airMouseEnabled by mutableStateOf(false)
    private var calibratedAbsoluteMode by mutableStateOf(false)
    private var calibrationStep by mutableIntStateOf(-1)
    private var laserActive by mutableStateOf(false)
    private var isAppResumed by mutableStateOf(true)
    private var refreshNonce by mutableIntStateOf(0)
    private var isFa: Boolean = false
    private var powerReceiverReg = false

    private val powerSaveReceiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context?, intent: Intent?) {
            runOnUiThread { refreshNonce++ }
        }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        WindowCompat.setDecorFitsSystemWindows(window, false)
        @Suppress("DEPRECATION")
        window.statusBarColor = AndroidColor.TRANSPARENT
        @Suppress("DEPRECATION")
        window.navigationBarColor = AndroidColor.TRANSPARENT
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)

        val prefs = getSharedPreferences(SyncFrameLinkService.PREFS_NAME, MODE_PRIVATE)
        val savedLang = prefs.getString(SyncFrameLinkService.PREF_LANG, null)
        isFa = when (savedLang) {
            "FA" -> true
            "EN" -> false
            else -> Locale.getDefault().language.equals("fa", ignoreCase = true)
        }

        sensorManager = getSystemService(SENSOR_SERVICE) as? SensorManager
        gyroSensor = sensorManager?.getDefaultSensor(Sensor.TYPE_GYROSCOPE)
        rotVecSensor = sensorManager?.getDefaultSensor(Sensor.TYPE_GAME_ROTATION_VECTOR)
            ?: sensorManager?.getDefaultSensor(Sensor.TYPE_ROTATION_VECTOR)

        try {
            registerReceiver(powerSaveReceiver, IntentFilter(PowerManager.ACTION_POWER_SAVE_MODE_CHANGED))
            powerReceiverReg = true
        } catch (_: Throwable) {}

        setContent {
            val _tick = refreshNonce
            MagicInputComposeScreen()
        }
    }

    override fun onResume() {
        super.onResume()
        isAppResumed = true
        registerActiveSensors()
        refreshNonce++
    }

    override fun onPause() {
        isAppResumed = false
        sensorManager?.unregisterListener(this)
        if (laserActive) {
            laserActive = false
            SyncFrameLinkService.sendMagicLaser(false)
        }
        super.onPause()
    }

    override fun onDestroy() {
        if (powerReceiverReg) {
            try { unregisterReceiver(powerSaveReceiver) } catch (_: Throwable) {}
            powerReceiverReg = false
        }
        super.onDestroy()
    }

    override fun onKeyDown(keyCode: Int, event: KeyEvent?): Boolean {
        if (ConfigSyncStore.getBool(this, "MagicVolumeSlides", true)) {
            if (keyCode == KeyEvent.KEYCODE_VOLUME_UP) {
                SyncFrameLinkService.sendMagicShortcut("slide_prev")
                vibrateGentle(14L)
                return true
            }
            if (keyCode == KeyEvent.KEYCODE_VOLUME_DOWN) {
                SyncFrameLinkService.sendMagicShortcut("slide_next")
                vibrateGentle(14L)
                return true
            }
        }
        return super.onKeyDown(keyCode, event)
    }

    private fun registerActiveSensors() {
        sensorManager?.unregisterListener(this)
        lastGyroTsNs = 0L
        if (calibratedAbsoluteMode || calibrationStep >= 0) {
            rotVecSensor?.let { sensorManager?.registerListener(this, it, SensorManager.SENSOR_DELAY_GAME) }
        }
        if (airMouseEnabled && !calibratedAbsoluteMode) {
            gyroSensor?.let { sensorManager?.registerListener(this, it, SensorManager.SENSOR_DELAY_GAME) }
        }
    }

    override fun onAccuracyChanged(sensor: Sensor?, accuracy: Int) {}

    override fun onSensorChanged(event: SensorEvent?) {
        if (event == null) return
        val nowMs = System.currentTimeMillis()
        if (event.sensor.type == Sensor.TYPE_GAME_ROTATION_VECTOR || event.sensor.type == Sensor.TYPE_ROTATION_VECTOR) {
            val q = FloatArray(4)
            SensorManager.getQuaternionFromVector(q, event.values)
            latestQw = q[0].toDouble(); latestQx = q[1].toDouble(); latestQy = q[2].toDouble(); latestQz = q[3].toDouble()
            quatRing[quatRingHead] = doubleArrayOf(latestQx, latestQy, latestQz, latestQw, nowMs.toDouble())
            quatRingHead = (quatRingHead + 1) % quatRingSize
            if (quatRingCount < quatRingSize) quatRingCount++

            if ((calibratedAbsoluteMode || calibrationStep >= 0) && (nowMs - lastQuatEmitMs) >= 14L) {
                lastQuatEmitMs = nowMs
                SyncFrameLinkService.sendMagicQuat(latestQx, latestQy, latestQz, latestQw, nowMs)
            }
            return
        }

        if (event.sensor.type == Sensor.TYPE_GYROSCOPE && airMouseEnabled && !calibratedAbsoluteMode) {
            if (lastGyroTsNs != 0L) {
                val dt = ((event.timestamp - lastGyroTsNs) / 1_000_000_000.0).coerceIn(0.002, 0.08)
                val dx = -event.values[2].toDouble() * dt * 760.0
                val dy = -event.values[0].toDouble() * dt * 760.0
                if (kotlin.math.abs(dx) > 0.25 || kotlin.math.abs(dy) > 0.25) {
                    SyncFrameLinkService.sendMagicMove(dx, dy)
                }
            }
            lastGyroTsNs = event.timestamp
        }
    }

    private fun getPreTapAveragedQuat(): DoubleArray {
        val nowMs = System.currentTimeMillis().toDouble()
        var sx = 0.0; var sy = 0.0; var sz = 0.0; var sw = 0.0; var cnt = 0
        for (i in 0 until quatRingCount) {
            val rec = quatRing[i]
            val age = nowMs - rec[4]
            if (age in 70.0..230.0) {
                sx += rec[0]; sy += rec[1]; sz += rec[2]; sw += rec[3]; cnt++
            }
        }
        if (cnt == 0) return doubleArrayOf(latestQx, latestQy, latestQz, latestQw)
        val mag = kotlin.math.sqrt(sx * sx + sy * sy + sz * sz + sw * sw).coerceAtLeast(1e-9)
        return doubleArrayOf(sx / mag, sy / mag, sz / mag, sw / mag)
    }

    private fun vibrateGentle(ms: Long) {
        try {
            @Suppress("DEPRECATION")
            val v = getSystemService(VIBRATOR_SERVICE) as? Vibrator ?: return
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) v.vibrate(VibrationEffect.createOneShot(ms, VibrationEffect.DEFAULT_AMPLITUDE))
            else @Suppress("DEPRECATION") v.vibrate(ms)
        } catch (_: Throwable) {}
    }

    @Composable
    private fun MagicInputComposeScreen() {
        val uiState by LinkStateBus.state.collectAsState()
        val prefs = getSharedPreferences(SyncFrameLinkService.PREFS_NAME, MODE_PRIVATE)
        val isMat = ConfigSyncStore.getString(this, "ThemeSkin", "Glass").equals("Material", true)
        val sysPowerSave = try { (getSystemService(POWER_SERVICE) as? PowerManager)?.isPowerSaveMode == true } catch (_: Throwable) { false }
        val effectivePowerSave = prefs.getBoolean("local_power_saving", false) || sysPowerSave
        val effectivePureBlack = effectivePowerSave || prefs.getBoolean("local_pure_black", false)
        val colorSource = prefs.getString("local_color_source", "Cover") ?: "Cover"
        val dexLight = prefs.getBoolean("local_dex_light_motion", true)
        val wpKey = if (uiState.syncedDexWallpaper.isNotBlank()) uiState.syncedDexWallpaper else ConfigSyncStore.getString(this, "DexWallpaper", "DEFAULT")

        val resolvedAccent = rememberResolvedAccentArgb(colorSource, uiState.accentColor, effectivePowerSave)
        val palette = rememberLuminaPalette(resolvedAccent, isMat, effectivePureBlack, effectivePowerSave)
        var textDraft by remember { mutableStateOf("") }
        fun tr(en: String, fa: String) = if (isFa) fa else en

        CompositionLocalProvider(LocalLayoutDirection provides if (isFa) LayoutDirection.Rtl else LayoutDirection.Ltr) {
            LuminaComposeTheme(palette) {
                Box(modifier = Modifier.fillMaxSize()) {
                    DeXWallpaperAtmosphereStage(
                        palette = palette,
                        wallpaperKey = wpKey,
                        customWallpaperRev = uiState.customWallpaperRev,
                        dexWallpaperGlowEnabled = dexLight,
                        isAppResumed = isAppResumed
                    )

                    Column(
                        modifier = Modifier
                            .fillMaxSize()
                            .statusBarsPadding()
                            .navigationBarsPadding()
                            .verticalScroll(rememberScrollState())
                            .padding(horizontal = 16.dp, vertical = 12.dp),
                        verticalArrangement = Arrangement.spacedBy(12.dp)
                    ) {
                        // Top Lumina Header Bar
                        LuminaSurfaceCard(palette = palette) {
                            Row(
                                modifier = Modifier.fillMaxWidth().padding(horizontal = 14.dp, vertical = 12.dp),
                                verticalAlignment = Alignment.CenterVertically,
                                horizontalArrangement = Arrangement.spacedBy(10.dp)
                            ) {
                                Box(
                                    modifier = Modifier.size(36.dp).clip(CircleShape).background(palette.tileFill).clickable { finish() },
                                    contentAlignment = Alignment.Center
                                ) {
                                    Text("←", color = palette.textPrimary, fontSize = 18.sp, fontWeight = FontWeight.Bold)
                                }
                                Column(modifier = Modifier.weight(1f)) {
                                    Text(tr("Magic Mouse & Presenter", "موس جادویی و ریموت پرزنتر"), color = palette.textPrimary, fontWeight = FontWeight.Bold, fontSize = 15.5.sp)
                                    Text(
                                        if (uiState.isConnected) tr("Connected • Low-Latency UDP Active", "متصل • کانال سریع UDP فعال")
                                        else tr("Connect SyncFrame PC first", "ابتدا به SyncFrame کامپیوتر وصل شو"),
                                        color = if (uiState.isConnected) Color(0xFF4ADE80) else palette.textMuted,
                                        fontSize = 11.sp
                                    )
                                }
                            }
                        }

                        // Large Precision Touchpad Card
                        LuminaSurfaceCard(palette = palette) {
                            Column(modifier = Modifier.fillMaxWidth().padding(12.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                                Box(
                                    modifier = Modifier
                                        .fillMaxWidth()
                                        .height(215.dp)
                                        .clip(RoundedCornerShape(18.dp))
                                        .background(palette.tileFill.copy(alpha = 0.72f))
                                        .border(1.dp, palette.borderColor, RoundedCornerShape(18.dp))
                                        .pointerInput(Unit) {
                                            detectTapGestures(
                                                onTap = {
                                                    SyncFrameLinkService.sendMagicClick("left", "click")
                                                    vibrateGentle(12L)
                                                },
                                                onLongPress = {
                                                    SyncFrameLinkService.sendMagicClick("right", "click")
                                                    vibrateGentle(22L)
                                                }
                                            )
                                        }
                                        .pointerInput(Unit) {
                                            detectDragGestures { change, dragAmount ->
                                                change.consume()
                                                SyncFrameLinkService.sendMagicMove(dragAmount.x.toDouble() * 1.45, dragAmount.y.toDouble() * 1.45)
                                            }
                                        },
                                    contentAlignment = Alignment.Center
                                ) {
                                    Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(4.dp)) {
                                        SyncFrameIcon("magic_aim", palette.accent, palette.isMaterial, Modifier.size(28.dp))
                                        Text(tr("Lumina Precision Trackpad", "تاچ‌پد دقیق لومینا"), color = palette.textPrimary, fontWeight = FontWeight.SemiBold, fontSize = 13.5.sp)
                                        Text(tr("Drag = Move • Tap = Left Click • Hold = Right Click", "کشیدن = حرکت • ضربه = کلیک چپ • نگه داشتن = راست‌کلیک"), color = palette.textMuted, fontSize = 10.5.sp, textAlign = TextAlign.Center)
                                    }
                                }

                                // Left / Right Click & Scroll Row
                                Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                                    MagicActionPill(palette, tr("Left Click", "کلیک چپ"), false, Modifier.weight(1f)) {
                                        SyncFrameLinkService.sendMagicClick("left", "click"); vibrateGentle(12L)
                                    }
                                    MagicActionPill(palette, tr("Right Click", "کلیک راست"), false, Modifier.weight(1f)) {
                                        SyncFrameLinkService.sendMagicClick("right", "click"); vibrateGentle(16L)
                                    }
                                    MagicActionPill(palette, "▲", false, Modifier.size(width = 48.dp, height = 42.dp)) {
                                        SyncFrameLinkService.sendMagicScroll(120, 0)
                                    }
                                    MagicActionPill(palette, "▼", false, Modifier.size(width = 48.dp, height = 42.dp)) {
                                        SyncFrameLinkService.sendMagicScroll(-120, 0)
                                    }
                                }
                            }
                        }

                        // Gyro Air-Mouse & 5-Point Calibration Card
                        LuminaSurfaceCard(palette = palette) {
                            Column(modifier = Modifier.fillMaxWidth().padding(14.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                                Text(tr("Gyroscope Air-Mouse & 5-Point Calibration", "موس هوایی ژیروسکوپ و کالیبراسیون ۵ نقطه‌ای"), color = palette.accent, fontWeight = FontWeight.Bold, fontSize = 13.sp)

                                Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                                    MagicActionPill(palette, tr(if (airMouseEnabled) "Gyro Air-Mouse: ON" else "Gyro Air-Mouse: OFF", if (airMouseEnabled) "ژیروسکوپ نرم: روشن" else "ژیروسکوپ نرم: خاموش"), airMouseEnabled, Modifier.weight(1f)) {
                                        airMouseEnabled = !airMouseEnabled
                                        if (airMouseEnabled) { calibratedAbsoluteMode = false; SyncFrameLinkService.sendMagicCalToggle(false) }
                                        registerActiveSensors(); vibrateGentle(16L)
                                    }
                                    MagicActionPill(palette, tr(if (calibratedAbsoluteMode) "5-Point: ON" else "5-Point: OFF", if (calibratedAbsoluteMode) "۵ نقطه‌ای: روشن" else "۵ نقطه‌ای: خاموش"), calibratedAbsoluteMode, Modifier.weight(1f)) {
                                        calibratedAbsoluteMode = !calibratedAbsoluteMode
                                        if (calibratedAbsoluteMode) airMouseEnabled = false
                                        SyncFrameLinkService.sendMagicCalToggle(calibratedAbsoluteMode)
                                        registerActiveSensors(); vibrateGentle(16L)
                                    }
                                }

                                if (calibrationStep >= 0) {
                                    val stepNames = if (isFa) listOf("۱/۵ مرکز", "۲/۵ بالا-چپ", "۳/۵ بالا-راست", "۴/۵ پایین-راست", "۵/۵ پایین-چپ")
                                                    else listOf("1/5 Center", "2/5 Top-Left", "3/5 Top-Right", "4/5 Bottom-Right", "5/5 Bottom-Left")
                                    Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                                        MagicActionPill(palette, tr("Capture ", "ثبت ") + stepNames[calibrationStep.coerceIn(0, 4)], true, Modifier.weight(1.4f)) {
                                            val avg = getPreTapAveragedQuat()
                                            SyncFrameLinkService.sendMagicCalCapture(avg[0], avg[1], avg[2], avg[3])
                                            vibrateGentle(20L)
                                            if (calibrationStep >= 4) {
                                                calibrationStep = -1
                                                calibratedAbsoluteMode = true
                                                SyncFrameLinkService.sendMagicCalToggle(true)
                                                registerActiveSensors()
                                            } else calibrationStep++
                                        }
                                        MagicActionPill(palette, tr("Cancel", "لغو"), false, Modifier.weight(0.6f)) {
                                            calibrationStep = -1
                                            SyncFrameLinkService.sendMagicCalCancel()
                                            registerActiveSensors()
                                        }
                                    }
                                } else {
                                    Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                                        MagicActionPill(palette, tr("Start 5-Point Calibration", "شروع کالیبراسیون ۵ نقطه‌ای"), false, Modifier.weight(1f)) {
                                            calibrationStep = 0
                                            SyncFrameLinkService.sendMagicCalStart()
                                            registerActiveSensors(); vibrateGentle(18L)
                                        }
                                        MagicActionPill(palette, tr("Recenter", "مرکز مجدد"), false, Modifier.weight(0.7f)) {
                                            val avg = getPreTapAveragedQuat()
                                            SyncFrameLinkService.sendMagicCalRecenter(avg[0], avg[1], avg[2], avg[3])
                                            vibrateGentle(14L)
                                        }
                                    }
                                }
                            }
                        }

                        // Presenter Director & Laser Controls Card
                        LuminaSurfaceCard(palette = palette) {
                            Column(modifier = Modifier.fillMaxWidth().padding(14.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                                Text(tr("Presenter Remote & Laser", "ریموت ارائه و لیزر پوینتر"), color = palette.accent, fontWeight = FontWeight.Bold, fontSize = 13.sp)
                                Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                                    MagicActionPill(palette, tr("◀ Prev Slide", "◀ اسلاید قبل"), false, Modifier.weight(1f)) {
                                        SyncFrameLinkService.sendMagicShortcut("slide_prev"); vibrateGentle(14L)
                                    }
                                    MagicActionPill(palette, tr("Next Slide ▶", "اسلاید بعد ▶"), true, Modifier.weight(1f)) {
                                        SyncFrameLinkService.sendMagicShortcut("slide_next"); vibrateGentle(14L)
                                    }
                                }
                                Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                                    MagicActionPill(palette, tr(if (laserActive) "Laser: ON" else "Laser: OFF", if (laserActive) "لیزر: روشن" else "لیزر: خاموش"), laserActive, Modifier.weight(1f)) {
                                        laserActive = !laserActive
                                        SyncFrameLinkService.sendMagicLaser(laserActive); vibrateGentle(16L)
                                    }
                                    MagicActionPill(palette, tr("Blackout (B)", "صفحه سیاه"), false, Modifier.weight(1f)) {
                                        SyncFrameLinkService.sendMagicShortcut("blackout")
                                    }
                                    MagicActionPill(palette, tr("Start (F5)", "شروع (F5)"), false, Modifier.weight(0.9f)) {
                                        SyncFrameLinkService.sendMagicShortcut("start_pres")
                                    }
                                }
                            }
                        }

                        // Remote Keyboard & Shortcuts Card
                        LuminaSurfaceCard(palette = palette) {
                            Column(modifier = Modifier.fillMaxWidth().padding(14.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                                Text(tr("Wireless Keyboard & PC Shortcuts", "کیبورد بی‌سیم و میانبرهای کامپیوتر"), color = palette.accent, fontWeight = FontWeight.Bold, fontSize = 13.sp)
                                Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
                                    OutlinedTextField(
                                        value = textDraft,
                                        onValueChange = { textDraft = it },
                                        singleLine = true,
                                        placeholder = { Text(tr("Type Persian / English to PC...", "تایپ فارسی / انگلیسی روی کامپیوتر..."), fontSize = 12.sp, color = palette.textMuted) },
                                        colors = OutlinedTextFieldDefaults.colors(
                                            focusedTextColor = palette.textPrimary,
                                            unfocusedTextColor = palette.textPrimary,
                                            focusedBorderColor = palette.accent,
                                            unfocusedBorderColor = palette.borderColor
                                        ),
                                        modifier = Modifier.weight(1f)
                                    )
                                    MagicActionPill(palette, tr("Send", "ارسال"), true, Modifier.size(width = 72.dp, height = 50.dp)) {
                                        if (textDraft.isNotEmpty()) {
                                            SyncFrameLinkService.sendMagicText(textDraft)
                                            textDraft = ""
                                            vibrateGentle(14L)
                                        }
                                    }
                                }
                                Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                                    MagicActionPill(palette, "Enter ↵", false, Modifier.weight(1f)) { SyncFrameLinkService.sendMagicShortcut("enter") }
                                    MagicActionPill(palette, "⌫", false, Modifier.weight(0.7f)) { SyncFrameLinkService.sendMagicShortcut("backspace") }
                                    MagicActionPill(palette, "Esc", false, Modifier.weight(0.7f)) { SyncFrameLinkService.sendMagicShortcut("esc") }
                                    MagicActionPill(palette, "Alt+Tab", false, Modifier.weight(1f)) { SyncFrameLinkService.sendMagicShortcut("alt_tab") }
                                }
                            }
                        }
                        Spacer(Modifier.height(12.dp))
                    }
                }
            }
        }
    }
}

@Composable
private fun MagicActionPill(
    palette: LuminaPalette,
    label: String,
    active: Boolean,
    modifier: Modifier = Modifier,
    onClick: () -> Unit
) {
    Box(
        modifier = modifier
            .height(42.dp)
            .clip(RoundedCornerShape(palette.tileRadius))
            .background(if (active) palette.accent else palette.tileFill)
            .border(1.dp, if (active) palette.accent else palette.borderColor, RoundedCornerShape(palette.tileRadius))
            .clickable(onClick = onClick)
            .padding(horizontal = 10.dp),
        contentAlignment = Alignment.Center
    ) {
        Text(
            text = label,
            color = if (active) palette.onAccent else palette.textPrimary,
            fontSize = 12.sp,
            fontWeight = FontWeight.SemiBold,
            maxLines = 1
        )
    }
}
