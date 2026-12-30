package com.syncframe.link.ui

import android.graphics.BitmapFactory
import android.os.Build
import androidx.activity.compose.BackHandler
import androidx.compose.foundation.layout.heightIn
import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.animateColorAsState
import androidx.compose.animation.core.LinearEasing
import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.Spring
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.spring
import androidx.compose.animation.core.tween
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.slideInHorizontally
import androidx.compose.animation.slideOutHorizontally
import androidx.compose.animation.togetherWith
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxScope
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.blur
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.scale
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.syncframe.link.CompanionUiHelpers
import com.syncframe.link.LinkStateBus
import com.syncframe.link.PcFileItem
import com.syncframe.link.LinkUiState
import com.syncframe.link.R
import com.syncframe.link.SyncFrameLinkService
import kotlinx.coroutines.delay
import java.util.Calendar
import java.util.Locale
import kotlin.math.abs
import kotlin.math.sin

data class PermissionChecklistState(
    val overlay: Boolean,
    val widgets: Boolean,
    val mediaNotif: Boolean,
    val battery: Boolean,
    val calls: Boolean,
    val gallery: Boolean,
    val localNetwork: Boolean
) {
    val grantedCount: Int
        get() = listOf(overlay, widgets, mediaNotif, battery, calls, gallery, localNetwork).count { it }
}

data class SyncSettingsSnapshot(
    val isFa: Boolean,
    val themeSkin: String,
    val pureBlackAmoled: Boolean,
    val autoAmoled: Boolean,
    val powerSavingMode: Boolean,
    val systemPowerSaveActive: Boolean,
    val dexWallpaper: String,
    val dexLightMotion: Boolean,
    val colorSourceMode: String,
    val pcLanHost: String,
    val audioRoute: String,
    val callAnswerMode: String,
    val magicInputInDex: Boolean,
    val sensitiveClipFilter: Boolean,
    val autoSleepSec: Int,
    val widgetRefreshSec: Int,
    val batterySummary: String,
    val phoneBatteryPct: Int,
    val stagedUpdateVersion: String?
)

interface SyncFrameComposeActions {
    fun onConnectToggle()
    fun onMediaAction(action: String)
    fun onSeekMedia(posMs: Long)
    fun onOpenMagicMouse()
    fun onLockPc()
    fun onTogglePrivacy()
    fun onToggleLaser()
    fun onScanDoc()
    fun onSyncNow()
    fun onPushClipboard()
    fun onTriggerStagedUpdate()
    fun onGrantPermission(key: String)
    fun onSetSyncedString(key: String, value: String)
    fun onSetSyncedBool(key: String, value: Boolean)
    fun onSetLanguage(isFa: Boolean)
    fun onSetAutoSleep(sec: Int)
    fun onSetWidgetRate(sec: Int)
    fun onSetLocalBool(prefKey: String, value: Boolean)
    fun onSetLocalString(prefKey: String, value: String)
    fun onPickSendFileToPc()
    fun onBrowsePcFolder(path: String)
    fun onDownloadPcFile(item: PcFileItem)
}

@Composable
fun SyncFrameComposeApp(
    settings: SyncSettingsSnapshot,
    perms: PermissionChecklistState,
    isAppResumed: Boolean,
    actions: SyncFrameComposeActions
) {
    val uiState by LinkStateBus.state.collectAsState()
    val isFa = settings.isFa
    fun tr(en: String, fa: String) = if (isFa) fa else en

    // Smart Auto-AMOLED evaluation (Phone-local ONLY — independent from IPS PC!)
    val hour = remember { Calendar.getInstance().get(Calendar.HOUR_OF_DAY) }
    val effectivePowerSaving = settings.powerSavingMode || settings.systemPowerSaveActive
    val effectivePureBlack = effectivePowerSaving || settings.pureBlackAmoled ||
        (settings.autoAmoled && ((hour >= 22 || hour < 7) || (settings.phoneBatteryPct in 1..20)))

    val isMaterial = settings.themeSkin.equals("Material", ignoreCase = true)
    val resolvedAccent = rememberResolvedAccentArgb(settings.colorSourceMode, uiState.accentColor, effectivePowerSaving)
    val palette = rememberLuminaPalette(resolvedAccent, isMaterial, effectivePureBlack, effectivePowerSaving)
    var activeTab by remember { mutableIntStateOf(0) }

    BackHandler(enabled = activeTab == 1 && uiState.pcCurrentDir.isNotBlank()) {
        actions.onBrowsePcFolder(uiState.pcParentDir)
    }
    BackHandler(enabled = activeTab != 0 && (activeTab != 1 || uiState.pcCurrentDir.isBlank())) {
        activeTab = 0
    }

    CompositionLocalProvider(LocalLayoutDirection provides if (isFa) LayoutDirection.Rtl else LayoutDirection.Ltr) {
        LuminaComposeTheme(palette) {
            Box(modifier = Modifier.fillMaxSize()) {
                DeXWallpaperAtmosphereStage(
                    palette = palette,
                    wallpaperKey = if (uiState.syncedDexWallpaper.isNotBlank()) uiState.syncedDexWallpaper else settings.dexWallpaper,
                    customWallpaperRev = uiState.customWallpaperRev,
                    dexWallpaperGlowEnabled = settings.dexLightMotion,
                    isAppResumed = isAppResumed
                )

                Column(
                    modifier = Modifier
                        .fillMaxSize()
                        .statusBarsPadding()
                        .navigationBarsPadding()
                        .verticalScroll(rememberScrollState())
                        .padding(start = 18.dp, end = 18.dp, top = 12.dp, bottom = 104.dp),
                    verticalArrangement = Arrangement.spacedBy(12.dp)
                ) {
                    // Optional Staged Update Banner
                    if (!settings.stagedUpdateVersion.isNullOrBlank()) {
                        LuminaSurfaceCard(palette = palette, radius = 20.dp) {
                            Row(
                                modifier = Modifier.fillMaxWidth().padding(14.dp),
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Column(modifier = Modifier.weight(1f)) {
                                    Text(tr("Update ${settings.stagedUpdateVersion} Ready", "آپدیت ${settings.stagedUpdateVersion} آماده است"), color = palette.textPrimary, fontWeight = FontWeight.Bold, fontSize = 13.5.sp)
                                    Text(tr("Tap to install without losing settings", "برای نصب فوری بدون حذف تنظیمات ضربه بزن"), color = palette.textMuted, fontSize = 11.sp)
                                }
                                Box(
                                    modifier = Modifier
                                        .clip(RoundedCornerShape(14.dp))
                                        .background(palette.accent)
                                        .clickable { actions.onTriggerStagedUpdate() }
                                        .padding(horizontal = 14.dp, vertical = 8.dp)
                                ) {
                                    Text(tr("Update", "آپدیت"), color = palette.onAccent, fontWeight = FontWeight.Bold, fontSize = 12.sp)
                                }
                            }
                        }
                    }

                    // Top Brand Header + Breathing Status Pill + 6-Digit SAS Trust Badge
                    BrandHeaderBar(palette, uiState, tr("Connected", "متصل به PC"), tr("Standby", "آماده‌باش"))

                    // Smooth Animated Tab Switching (120Hz Physics Cross-Fade + Slide!)
                    AnimatedContent(
                        targetState = activeTab,
                        transitionSpec = {
                            val dir = if (targetState > initialState) 1 else -1
                            (fadeIn(tween(200)) + slideInHorizontally(tween(220)) { it / 8 * dir }) togetherWith
                                (fadeOut(tween(150)) + slideOutHorizontally(tween(180)) { -it / 8 * dir })
                        },
                        label = "tabPane"
                    ) { tab ->
                        when (tab) {
                            0 -> HomeTabContent(palette, uiState, settings, actions, ::tr)
                            1 -> FilesTransferTabContent(palette, uiState, actions, ::tr)
                            2 -> PermissionsTabContent(palette, perms, actions, ::tr)
                            else -> SettingsTabContent(palette, settings, actions, ::tr)
                        }
                    }
                }

                // Floating Frosted Glass Bottom Pill Navigation Dock
                FloatingPillBottomDock(
                    palette = palette,
                    activeTab = activeTab,
                    homeLbl = tr("Home", "خانه"),
                    filesLbl = tr("Files", "فایل‌ها"),
                    permsLbl = tr("Perms", "مجوزها"),
                    setLbl = tr("Settings", "تنظیمات"),
                    onSelect = {
                        activeTab = it
                        if (it == 1 && uiState.isConnected && uiState.pcDirItems.isEmpty()) {
                            actions.onBrowsePcFolder("")
                        }
                    },
                    modifier = Modifier
                        .align(Alignment.BottomCenter)
                        .navigationBarsPadding()
                        .padding(horizontal = 18.dp, vertical = 14.dp)
                )
            }
        }
    }
}

@Composable
private fun BrandHeaderBar(palette: LuminaPalette, st: LinkUiState, connText: String, standbyText: String) {
    val inf = rememberInfiniteTransition(label = "dotPulse")
    val pulse by inf.animateFloat(1f, 0.35f, infiniteRepeatable(tween(1400), RepeatMode.Reverse), label = "dotAlpha")
    val green = Color(0xFF4ADE80)

    Row(modifier = Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
        LuminaSurfaceCard(palette = palette, radius = 15.dp, modifier = Modifier.size(46.dp)) {
            Image(
                painter = painterResource(id = R.drawable.ic_syncframe_logo),
                contentDescription = "SyncFrame",
                contentScale = ContentScale.Fit,
                modifier = Modifier.fillMaxSize().padding(6.dp)
            )
        }
        Spacer(Modifier.width(12.dp))
        Column(modifier = Modifier.weight(1f)) {
            Text("SyncFrame Link", color = palette.textPrimary, fontSize = if (palette.isMaterial) 21.sp else 19.5.sp, fontWeight = FontWeight.Bold)
            Text("v0.5.1 • Compose + Secure v2", color = palette.textMuted, fontSize = 11.sp)
        }
        Column(horizontalAlignment = Alignment.End, verticalArrangement = Arrangement.spacedBy(4.dp)) {
            Row(
                modifier = Modifier
                    .clip(CircleShape)
                    .background(if (st.isConnected) green.copy(alpha = 0.16f) else palette.tileFill)
                    .border(1.dp, if (st.isConnected) green.copy(alpha = 0.42f) else palette.borderColor, CircleShape)
                    .padding(horizontal = 11.dp, vertical = 5.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Box(modifier = Modifier.size(8.dp).alpha(if (st.isConnected) pulse else 0.7f).clip(CircleShape).background(if (st.isConnected) green else palette.textMuted))
                Spacer(Modifier.width(6.dp))
                Text(if (st.isConnected) connText else standbyText, color = palette.textPrimary, fontSize = 11.sp, fontWeight = FontWeight.Bold)
            }
            if (st.isConnected && st.sixDigitSas.isNotBlank()) {
                Text("SAS: ${st.sixDigitSas}", color = palette.accent, fontSize = 10.sp, fontWeight = FontWeight.Bold)
            }
        }
    }
}

@Composable
private fun HomeTabContent(
    palette: LuminaPalette,
    st: LinkUiState,
    settings: SyncSettingsSnapshot,
    actions: SyncFrameComposeActions,
    tr: (String, String) -> String
) {
    val haptic = LocalHapticFeedback.current
    val green = Color(0xFF4ADE80)
    val danger = Color(0xFFFB7185)
    val warn = Color(0xFFFBBF24)

    Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
        // 1. Hero Bridge Card
        LuminaSurfaceCard(palette = palette) {
            Column(modifier = Modifier.fillMaxWidth().padding(16.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
                Row(modifier = Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Text(settings.batterySummary, color = palette.textMuted, fontSize = 11.5.sp, modifier = Modifier.weight(1f))
                    if (st.isConnected && st.isEncrypted) {
                        Box(modifier = Modifier.clip(CircleShape).background(green.copy(alpha = 0.16f)).padding(horizontal = 8.dp, vertical = 3.dp)) {
                            Text("AES-256-GCM", color = green, fontSize = 9.5.sp, fontWeight = FontWeight.Bold)
                        }
                    }
                }
                TactileSpringButton(
                    modifier = Modifier.fillMaxWidth(),
                    bg = if (st.isConnected) danger.copy(alpha = 0.16f) else palette.accent,
                    border = if (st.isConnected) danger.copy(alpha = 0.45f) else palette.accent,
                    radius = 16.dp,
                    onClick = { haptic.performHapticFeedback(HapticFeedbackType.LongPress); actions.onConnectToggle() }
                ) {
                    Text(
                        if (st.isConnected) tr("Disconnect Safely from PC", "قطع ایمن اتصال از کامپیوتر") else tr("Connect to SyncFrame PC", "اتصال به SyncFrame کامپیوتر"),
                        color = if (st.isConnected) danger else palette.onAccent,
                        fontWeight = FontWeight.Bold, fontSize = 14.sp,
                        modifier = Modifier.padding(vertical = 13.dp)
                    )
                }
            }
        }

        // 2. Full-Bleed GPU-Blurred Album Art Hero Media Card
        HeroMediaComposeCard(palette, st, actions, tr)

        // 3. Magic Mouse & 5-Point Presenter Hero Launcher Card
        TactileSpringButton(
            modifier = Modifier.fillMaxWidth(),
            bg = if (palette.isMaterial) palette.accent.copy(alpha = 0.22f) else palette.tileFill,
            border = palette.borderColor,
            radius = palette.cardRadius,
            onClick = { haptic.performHapticFeedback(HapticFeedbackType.LongPress); actions.onOpenMagicMouse() }
        ) {
            Row(modifier = Modifier.fillMaxWidth().padding(15.dp), verticalAlignment = Alignment.CenterVertically) {
                Box(
                    modifier = Modifier.size(46.dp).clip(RoundedCornerShape(15.dp)).background(palette.accent.copy(alpha = 0.18f)).border(1.dp, palette.borderColor, RoundedCornerShape(15.dp)),
                    contentAlignment = Alignment.Center
                ) {
                    SyncFrameIcon("magic_aim", palette.accent, palette.isMaterial, Modifier.size(24.dp))
                }
                Spacer(Modifier.width(12.dp))
                Column(modifier = Modifier.weight(1f)) {
                    Text(tr("Magic Mouse & 5-Point Air-Mouse", "موس جادویی و موس هوایی ۵ نقطه‌ای"), color = palette.textPrimary, fontWeight = FontWeight.Bold, fontSize = 14.5.sp)
                    Text(tr("Gravity-Locked 5-Pt Aim, 30ms Click-Freeze & Laser", "کالیبره ۵ نقطه‌ای دقیق، ضدلرزش کلیک و لیزر"), color = palette.textMuted, fontSize = 11.2.sp)
                }
            }
        }

        // 4. Live PC Telemetry Gauges + Tactile Action Tiles (Instant 0ms Privacy Eye Morph + Checkmark Confirmation!)
        LuminaSurfaceCard(palette = palette) {
            Column(modifier = Modifier.fillMaxWidth().padding(16.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
                Row(modifier = Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    AnimatedRingGauge(percent = if (st.isConnected) st.pcRamPct else -1, label = tr("RAM", "رم"), suffix = "%", color = palette.accent, isMat = palette.isMaterial)
                    Spacer(Modifier.width(10.dp))
                    AnimatedRingGauge(percent = if (st.isConnected) st.pcBatPct else -1, label = tr("PC", "لپ‌تاپ"), suffix = if (st.pcOnAc) "⚡" else "%", color = green, isMat = palette.isMaterial)
                    Spacer(Modifier.width(12.dp))
                    Column(modifier = Modifier.weight(1f)) {
                        Text(
                            if (st.isConnected && st.pcRamPct >= 0) tr("SyncFrame PC Live", "اتصال زنده به سیستم") else tr("Waiting for PC Telemetry...", "در انتظار وضعیت سیستم..."),
                            color = palette.textPrimary, fontWeight = FontWeight.Bold, fontSize = 13.sp
                        )
                        Text(
                            if (st.pcPrivacyActive) tr("Privacy Shield: ACTIVE", "پرده حریم خصوصی: روشن") else tr("STP/2 Data Plane Ready", "انتقال مقاوم STP/2 آماده"),
                            color = if (st.pcPrivacyActive) warn else palette.textMuted, fontSize = 11.sp
                        )
                    }
                }

                Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    ConfirmActionTile(palette, "lock_pc", tr("Lock PC", "قفل سیستم"), tr("Locked ✓", "قفل شد ✓"), danger, Modifier.weight(1f)) { actions.onLockPc() }
                    TactileSpringButton(
                        modifier = Modifier.weight(1f),
                        bg = if (st.pcPrivacyActive) warn else palette.tileFill,
                        border = if (st.pcPrivacyActive) warn else palette.borderColor,
                        radius = palette.tileRadius,
                        onClick = { haptic.performHapticFeedback(HapticFeedbackType.LongPress); actions.onTogglePrivacy() }
                    ) {
                        Column(modifier = Modifier.padding(vertical = 12.dp, horizontal = 6.dp), horizontalAlignment = Alignment.CenterHorizontally) {
                            SyncFrameIcon(if (st.pcPrivacyActive) "privacy_closed" else "privacy_open", if (st.pcPrivacyActive) palette.onAccent else warn, palette.isMaterial, Modifier.size(22.dp))
                            Spacer(Modifier.height(6.dp))
                            Text(if (st.pcPrivacyActive) tr("Privacy: ON", "حریم: روشن") else tr("Privacy", "حریم خصوصی"), color = if (st.pcPrivacyActive) palette.onAccent else palette.textPrimary, fontSize = 11.2.sp, fontWeight = FontWeight.Bold, maxLines = 1)
                        }
                    }
                    ConfirmActionTile(palette, "doc_scan", tr("Scan Doc", "اسکن سند"), tr("Camera ✓", "دوربین ✓"), palette.accent, Modifier.weight(1f)) { actions.onScanDoc() }
                }

                Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    TactileSpringButton(
                        modifier = Modifier.weight(1f),
                        bg = if (st.laserActive) danger else palette.tileFill,
                        border = if (st.laserActive) danger else palette.borderColor,
                        radius = palette.tileRadius,
                        onClick = { haptic.performHapticFeedback(HapticFeedbackType.LongPress); actions.onToggleLaser() }
                    ) {
                        Column(modifier = Modifier.padding(vertical = 12.dp, horizontal = 6.dp), horizontalAlignment = Alignment.CenterHorizontally) {
                            SyncFrameIcon("magic_aim", if (st.laserActive) Color.White else danger, palette.isMaterial, Modifier.size(22.dp))
                            Spacer(Modifier.height(6.dp))
                            Text(if (st.laserActive) tr("Laser: ON", "لیزر: روشن") else tr("Laser", "پوینتر لیزری"), color = if (st.laserActive) Color.White else palette.textPrimary, fontSize = 11.2.sp, fontWeight = FontWeight.Bold, maxLines = 1)
                        }
                    }
                    ConfirmActionTile(palette, "sync_pulse", tr("Sync Now", "همگام‌سازی"), tr("Synced ✓", "همگام شد ✓"), palette.accent, Modifier.weight(1f)) { actions.onSyncNow() }
                    ConfirmActionTile(palette, "clip_up", tr("Push Clipboard", "کلیپ‌بورد"), tr("Sent ✓", "ارسال شد ✓"), green, Modifier.weight(1f)) { actions.onPushClipboard() }
                }
            }
        }
    }
}

@Composable
private fun HeroMediaComposeCard(
    palette: LuminaPalette,
    st: LinkUiState,
    actions: SyncFrameComposeActions,
    tr: (String, String) -> String
) {
    val artBmp = remember(st.mediaArtHash) {
        val bytes = SyncFrameLinkService.activeMediaArtBytes
        if (bytes != null && bytes.size > 64) {
            try { BitmapFactory.decodeByteArray(bytes, 0, bytes.size)?.asImageBitmap() } catch (_: Throwable) { null }
        } else null
    }

    var dragging by remember { mutableStateOf(false) }
    var sliderVal by remember { mutableFloatStateOf(0f) }
    if (!dragging) {
        sliderVal = if (st.mediaDurMs > 0L) (st.mediaPosMs.toFloat() / st.mediaDurMs.toFloat()).coerceIn(0f, 1f) else 0f
    }

    LuminaSurfaceCard(palette = palette) {
        Box(modifier = Modifier.fillMaxWidth()) {
            if (artBmp != null) {
                val blurMod = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) Modifier.blur(26.dp) else Modifier
                Image(
                    bitmap = artBmp, contentDescription = null, contentScale = ContentScale.Crop,
                    modifier = Modifier.matchParentSize().alpha(if (palette.isMaterial) 0.14f else 0.34f).then(blurMod)
                )
            }
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .background(Brush.verticalGradient(listOf(Color(0x2804060A), Color(0xA604060A))))
                    .padding(16.dp),
                verticalArrangement = Arrangement.spacedBy(10.dp)
            ) {
                Row(modifier = Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Box(
                        modifier = Modifier.size(56.dp).clip(RoundedCornerShape(16.dp)).background(Color.White.copy(alpha = 0.14f)).border(1.dp, Color.White.copy(alpha = 0.3f), RoundedCornerShape(16.dp)),
                        contentAlignment = Alignment.Center
                    ) {
                        if (artBmp != null) Image(bitmap = artBmp, contentDescription = null, contentScale = ContentScale.Crop, modifier = Modifier.fillMaxSize())
                        else SyncFrameIcon("play", palette.accent, palette.isMaterial, Modifier.size(24.dp))
                    }
                    Spacer(Modifier.width(12.dp))
                    Column(modifier = Modifier.weight(1f)) {
                        Text(st.mediaTitle.ifBlank { tr("No active media", "موزیکی در حال پخش نیست") }, color = palette.textPrimary, fontWeight = FontWeight.Bold, fontSize = 15.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                        Text(st.mediaArtist.ifBlank { tr("Play music for live cover & aura", "برای کاور زنده، موزیک پخش کن") }, color = palette.textMuted, fontSize = 11.5.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    }
                    AnimatedSpectrumBars(playing = st.mediaPlaying, color = palette.accent, modifier = Modifier.size(28.dp, 18.dp))
                }

                CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Ltr) {
                    Column {
                        Slider(
                            value = sliderVal,
                            onValueChange = { dragging = true; sliderVal = it },
                            onValueChangeFinished = {
                                dragging = false
                                if (st.mediaDurMs > 0L) actions.onSeekMedia((sliderVal * st.mediaDurMs).toLong())
                            },
                            colors = SliderDefaults.colors(thumbColor = Color.White, activeTrackColor = palette.accent, inactiveTrackColor = Color.White.copy(alpha = 0.2f)),
                            modifier = Modifier.fillMaxWidth().height(26.dp)
                        )
                        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                            Text(CompanionUiHelpers.formatMmSs(if (dragging) (sliderVal * st.mediaDurMs).toLong() else st.mediaPosMs), color = palette.textMuted, fontSize = 10.sp)
                            Text(CompanionUiHelpers.formatMmSs(st.mediaDurMs), color = palette.textMuted, fontSize = 10.sp)
                        }
                    }

                    Row(
                        modifier = Modifier.fillMaxWidth().clip(RoundedCornerShape(20.dp)).background(Color.White.copy(alpha = 0.08f)).padding(vertical = 8.dp),
                        horizontalArrangement = Arrangement.Center,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        TactileSpringButton(Modifier.size(42.dp), Color.White.copy(alpha = 0.12f), Color.White.copy(alpha = 0.24f), 21.dp, { actions.onMediaAction("prev") }) {
                            SyncFrameIcon("prev", Color.White, palette.isMaterial, Modifier.size(20.dp))
                        }
                        Spacer(Modifier.width(20.dp))
                        TactileSpringButton(Modifier.size(52.dp), palette.accent, palette.accent, if (palette.isMaterial) 16.dp else 26.dp, { actions.onMediaAction("play_pause") }) {
                            SyncFrameIcon(if (st.mediaPlaying) "pause" else "play", palette.onAccent, palette.isMaterial, Modifier.size(24.dp))
                        }
                        Spacer(Modifier.width(20.dp))
                        TactileSpringButton(Modifier.size(42.dp), Color.White.copy(alpha = 0.12f), Color.White.copy(alpha = 0.24f), 21.dp, { actions.onMediaAction("next") }) {
                            SyncFrameIcon("next", Color.White, palette.isMaterial, Modifier.size(20.dp))
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun PermissionsTabContent(
    palette: LuminaPalette,
    perms: PermissionChecklistState,
    actions: SyncFrameComposeActions,
    tr: (String, String) -> String
) {
    val green = Color(0xFF4ADE80)
    val warn = Color(0xFFFBBF24)
    Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
        Row(modifier = Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
            Text(tr("BRIDGE PERMISSIONS (ANDROID 17 READY)", "مجوزهای پل ارتباطی (آماده اندروید ۱۷)"), color = palette.textMuted, fontWeight = FontWeight.Bold, fontSize = 11.5.sp, modifier = Modifier.weight(1f))
            Box(modifier = Modifier.clip(CircleShape).background(if (perms.grantedCount == 7) green.copy(alpha = 0.16f) else warn.copy(alpha = 0.16f)).padding(horizontal = 10.dp, vertical = 4.dp)) {
                Text("${perms.grantedCount} / 7", color = if (perms.grantedCount == 7) green else warn, fontWeight = FontWeight.Bold, fontSize = 11.sp)
            }
        }
        LuminaSurfaceCard(palette = palette) {
            Column(modifier = Modifier.fillMaxWidth().padding(14.dp)) {
                PermRow(palette, tr("Display Over Other Apps", "نمایش روی برنامه‌های دیگر"), tr("Live Android widgets on DeX", "ویجت‌های زنده گوشی روی ویندوز"), perms.overlay, tr("Granted", "فعال"), tr("Grant", "اعطا")) { actions.onGrantPermission("overlay") }
                HorizontalDivider(color = Color.White.copy(alpha = 0.10f))
                PermRow(palette, tr("Desktop Phone Widgets Binding", "اتصال ویجت‌های گوشی به دسکتاپ"), tr("Pin native widgets onto DeX", "سنجاق ویجت‌های اصلی گوشی روی ویندوز"), perms.widgets, tr("Granted", "فعال"), tr("Grant", "اعطا")) { actions.onGrantPermission("widgets") }
                HorizontalDivider(color = Color.White.copy(alpha = 0.10f))
                PermRow(palette, tr("Live Cover, SeekBar & 2-Way Notifications", "کاور زنده، سیک‌بار و اعلان دوطرفه"), tr("Album art & inline quick reply", "کاور آهنگ و پاسخ سریع دوطرفه"), perms.mediaNotif, tr("Active", "فعال"), tr("Enable", "فعال‌سازی")) { actions.onGrantPermission("media") }
                HorizontalDivider(color = Color.White.copy(alpha = 0.10f))
                PermRow(palette, tr("Unrestricted Background Bridge", "اجرای بدون محدودیت در پس‌زمینه"), tr("Prevents HyperOS from sleeping bridge", "جلوگیری از توقف سرویس در HyperOS"), perms.battery, tr("Optimal", "بهینه"), tr("Allow", "مجاز")) { actions.onGrantPermission("battery") }
                HorizontalDivider(color = Color.White.copy(alpha = 0.10f))
                PermRow(palette, tr("Incoming Call Banner & PC Routing", "بنر تماس ورودی و پاسخ روی سیستم"), tr("Caller banner & answer via Phone/PC", "بنر تماس روی دسکتاپ و پاسخ سریع"), perms.calls, tr("Granted", "فعال"), tr("Grant", "اعطا")) { actions.onGrantPermission("calls") }
                HorizontalDivider(color = Color.White.copy(alpha = 0.10f))
                PermRow(palette, tr("Gallery & Image Previews", "گالری و پیش‌نمایش تصاویر"), tr("Instant thumbnails in File Explorer", "بندانگشتی فوری عکس‌ها در ویندوز"), perms.gallery, tr("Granted", "فعال"), tr("Grant", "اعطا")) { actions.onGrantPermission("gallery") }
                HorizontalDivider(color = Color.White.copy(alpha = 0.10f))
                PermRow(palette, tr("Local Network Access (Android 17)", "دسترسی شبکه محلی (اندروید ۱۷)"), tr("Allows direct Wi-Fi pairing & STP/2", "لازم برای جفت‌سازی Wi-Fi و STP/2"), perms.localNetwork, tr("Ready", "آماده"), tr("Check", "بررسی")) { actions.onGrantPermission("local_net") }
            }
        }
    }
}

@Composable
private fun SettingsTabContent(
    palette: LuminaPalette,
    s: SyncSettingsSnapshot,
    actions: SyncFrameComposeActions,
    tr: (String, String) -> String
) {
    Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
        LuminaSurfaceCard(palette = palette) {
            Column(modifier = Modifier.fillMaxWidth().padding(16.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                Text(tr("Default DeX & PC Settings (2-Way Sync)", "تنظیمات پیش‌فرض DeX و اتصال (سینک دوطرفه)"), color = palette.accent, fontWeight = FontWeight.Bold, fontSize = 13.5.sp)

                Text(tr("Lumina Design Skin (2 Skins)", "اسکین ظاهری لومینا (۲ حالت اصلی)"), color = palette.textMuted, fontSize = 11.5.sp)
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    SkinChip(palette, tr("Frosty Glass", "فراستی گلس"), !s.themeSkin.equals("Material", true), Modifier.weight(1f)) { actions.onSetSyncedString("ThemeSkin", "Glass") }
                    SkinChip(palette, tr("Material 3", "متریال ۳"), s.themeSkin.equals("Material", true), Modifier.weight(1f)) { actions.onSetSyncedString("ThemeSkin", "Material") }
                }

                // Strictly Phone-Local AMOLED & Battery-Friendly Backdrop Controls!
                ToggleSettingRow(
                    palette,
                    if (s.systemPowerSaveActive) tr("Power Saving Mode (Auto-Active via Battery Saver)", "حالت صرفه‌جویی باتری (فعال خودکار توسط سیستم)")
                    else tr("Power Saving Mode (Pitch-Black, Zero Blur/Cover Tint)", "حالت صرفه‌جویی باتری (پس‌زمینه مشکی، بدون بلور و رنگ کاور)"),
                    s.powerSavingMode || s.systemPowerSaveActive
                ) { actions.onSetLocalBool("local_power_saving", it) }
                ToggleSettingRow(palette, tr("Pure Black AMOLED (#000000 — Phone Only)", "مشکی خالص AMOLED (#000000 — فقط گوشی)"), s.pureBlackAmoled) { actions.onSetLocalBool("local_pure_black", it) }
                ToggleSettingRow(palette, tr("Auto-AMOLED (Night or <=20% Bat)", "AMOLED خودکار (شب یا زیر ۲۰٪ باتری)"), s.autoAmoled) { actions.onSetLocalBool("local_auto_amoled", it) }
                ToggleSettingRow(palette, tr("DeX Wallpaper & Optical Light (Screen-On Only)", "پس‌زمینه و جلوه نوری DeX (فقط هنگام باز بودن)"), s.dexLightMotion) { actions.onSetLocalBool("local_dex_light_motion", it) }

                Text(tr("Accent Color Source (Battery-Smart)", "منبع رنگ منوها و نورپردازی"), color = palette.textMuted, fontSize = 11.5.sp)
                Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                    SkinChip(palette, tr("Music Cover", "کاور موزیک"), s.colorSourceMode == "Cover", Modifier.weight(1f)) { actions.onSetLocalString("local_color_source", "Cover") }
                    SkinChip(palette, tr("Phone Monet", "Monet گوشی"), s.colorSourceMode == "Monet", Modifier.weight(1f)) { actions.onSetLocalString("local_color_source", "Monet") }
                    SkinChip(palette, tr("Static", "ثابت کم‌مصرف"), s.colorSourceMode == "Static", Modifier.weight(1f)) { actions.onSetLocalString("local_color_source", "Static") }
                }

                Text(tr("DeX Dark-Glass Wallpaper (Synced)", "پس‌زمینه شیشه‌ای DeX (همگام با سیستم)"), color = palette.textMuted, fontSize = 11.5.sp)
                Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                    SkinChip(palette, "Logo", s.dexWallpaper.contains("logo", true), Modifier.weight(1f)) { actions.onSetSyncedString("DexWallpaper", "dex_wp_logo.png") }
                    SkinChip(palette, "Rose", s.dexWallpaper.contains("rose", true), Modifier.weight(1f)) { actions.onSetSyncedString("DexWallpaper", "dex_wp_rose.jpg") }
                    SkinChip(palette, "Rostam", s.dexWallpaper.contains("feather", true) || s.dexWallpaper.contains("rostam", true), Modifier.weight(1f)) { actions.onSetSyncedString("DexWallpaper", "dex_wp_feather.jpg") }
                    SkinChip(palette, "Owl", s.dexWallpaper.contains("owl", true), Modifier.weight(1f)) { actions.onSetSyncedString("DexWallpaper", "dex_wp_owl.jpg") }
                }

                Text(tr("Default Audio Route", "مسیر پیش‌فرض پخش صدا"), color = palette.textMuted, fontSize = 11.5.sp)
                Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                    SkinChip(palette, tr("PC", "سیستم"), s.audioRoute == "PC", Modifier.weight(1f)) { actions.onSetSyncedString("AudioRoute", "PC") }
                    SkinChip(palette, tr("Phone", "گوشی"), s.audioRoute == "Phone", Modifier.weight(1f)) { actions.onSetSyncedString("AudioRoute", "Phone") }
                    SkinChip(palette, tr("Both", "هر دو"), s.audioRoute == "Both", Modifier.weight(1f)) { actions.onSetSyncedString("AudioRoute", "Both") }
                }

                Text(tr("Call Answer Route", "شیوه پاسخ به تماس ورودی"), color = palette.textMuted, fontSize = 11.5.sp)
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    SkinChip(palette, tr("On Phone", "روی گوشی"), s.callAnswerMode != "PC", Modifier.weight(1f)) { actions.onSetSyncedString("CallAnswerMode", "Phone") }
                    SkinChip(palette, tr("On PC (HFP)", "روی سیستم"), s.callAnswerMode == "PC", Modifier.weight(1f)) { actions.onSetSyncedString("CallAnswerMode", "PC") }
                }

                HorizontalDivider(color = Color.White.copy(alpha = 0.10f))
                ToggleSettingRow(palette, tr("Enable Magic Mouse inside DeX", "فعال‌سازی موس جادویی در حالت DeX"), s.magicInputInDex) { actions.onSetSyncedBool("MagicInputInDex", it) }
                ToggleSettingRow(palette, tr("Sensitive Clipboard Filter", "فیلتر کلیپ‌بورد حساس (رمز و کارت)"), s.sensitiveClipFilter) { actions.onSetSyncedBool("SensitiveClipboardFilter", it) }
            }
        }

        LuminaSurfaceCard(palette = palette) {
            Column(modifier = Modifier.fillMaxWidth().padding(16.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                Text(tr("Direct Wi-Fi PC IP (Wireless Companion)", "آدرس IP ویندوز (اتصال بی‌سیم مستقیم)"), color = palette.textMuted, fontSize = 11.5.sp)
                var lanDraft by remember(s.pcLanHost) { mutableStateOf(s.pcLanHost) }
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
                    OutlinedTextField(
                        value = lanDraft,
                        onValueChange = { lanDraft = it },
                        singleLine = true,
                        placeholder = { Text("192.168.1.x", fontSize = 12.sp, color = palette.textMuted) },
                        modifier = Modifier.weight(1f)
                    )
                    SkinChip(palette, tr("Save", "ذخیره"), lanDraft.isNotBlank(), Modifier.width(78.dp)) {
                        actions.onSetLocalString(SyncFrameLinkService.PREF_PC_LAN_HOST, lanDraft.trim())
                        actions.onConnectToggle()
                    }
                }
                HorizontalDivider(color = Color.White.copy(alpha = 0.10f))
                Text(tr("App Language", "زبان برنامه"), color = palette.textMuted, fontSize = 11.5.sp)
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    SkinChip(palette, "English", !s.isFa, Modifier.weight(1f)) { actions.onSetLanguage(false) }
                    SkinChip(palette, "فارسی", s.isFa, Modifier.weight(1f)) { actions.onSetLanguage(true) }
                }
                Text(tr("Auto-Sleep After Disconnect", "خواب خودکار پس از قطع اتصال"), color = palette.textMuted, fontSize = 11.5.sp)
                Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                    SkinChip(palette, "12s", s.autoSleepSec == 12, Modifier.weight(1f)) { actions.onSetAutoSleep(12) }
                    SkinChip(palette, "30s", s.autoSleepSec == 30, Modifier.weight(1f)) { actions.onSetAutoSleep(30) }
                    SkinChip(palette, "60s", s.autoSleepSec == 60, Modifier.weight(1f)) { actions.onSetAutoSleep(60) }
                }
                Text(tr("Widget Refresh Rate", "سرعت بروزرسانی ویجت گوشی"), color = palette.textMuted, fontSize = 11.5.sp)
                Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                    SkinChip(palette, tr("Eco 20s", "اقتصادی ۲۰ث"), s.widgetRefreshSec == 20, Modifier.weight(1f)) { actions.onSetWidgetRate(20) }
                    SkinChip(palette, tr("Bal 12s", "متعادل ۱۲ث"), s.widgetRefreshSec == 12, Modifier.weight(1f)) { actions.onSetWidgetRate(12) }
                    SkinChip(palette, tr("Fast 6s", "سریع ۶ث"), s.widgetRefreshSec == 6, Modifier.weight(1f)) { actions.onSetWidgetRate(6) }
                }
            }
        }
        Text(
            tr("SyncFrame v0.5.1 • Dual License (GNU AGPLv3 / Commercial) • AES-256-GCM + STP/2", "SyncFrame نسخه 0.5.1 • لایسنس دوگانه (AGPLv3 / تجاری) • رمزنگاری AES-256-GCM"),
            color = palette.textMuted, fontSize = 10.5.sp, modifier = Modifier.align(Alignment.CenterHorizontally)
        )
    }
}

@Composable
private fun FilesTransferTabContent(
    palette: LuminaPalette,
    st: LinkUiState,
    actions: SyncFrameComposeActions,
    tr: (String, String) -> String
) {
    var searchQuery by remember { mutableStateOf("") }
    val innerListScroll = rememberScrollState()
    LaunchedEffect(st.pcCurrentDir) {
        innerListScroll.scrollTo(0)
    }

    Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
        if (st.transferActive) {
            LuminaSurfaceCard(palette = palette) {
                Column(modifier = Modifier.fillMaxWidth().padding(14.dp), verticalArrangement = Arrangement.spacedBy(7.dp)) {
                    Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                        Text(st.transferLabel, color = palette.textPrimary, fontWeight = FontWeight.Bold, fontSize = 13.sp, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f))
                        Text(
                            if (st.transferMbps > 0.05) String.format(Locale.US, "%d%% • %.1f MB/s", st.transferPct, st.transferMbps) else "${st.transferPct}%",
                            color = Color(0xFF4ADE80), fontWeight = FontWeight.Bold, fontSize = 12.sp
                        )
                    }
                    LinearProgressIndicator(
                        progress = { (st.transferPct / 100f).coerceIn(0f, 1f) },
                        modifier = Modifier.fillMaxWidth().height(7.dp).clip(RoundedCornerShape(99.dp)),
                        color = palette.accent,
                        trackColor = palette.tileFill
                    )
                }
            }
        }

        Box(
            modifier = Modifier
                .fillMaxWidth()
                .height(46.dp)
                .clip(RoundedCornerShape(palette.tileRadius))
                .background(palette.accent)
                .clickable { actions.onPickSendFileToPc() },
            contentAlignment = Alignment.Center
        ) {
            Text(tr("↑ Send File(s) from Phone to PC (STP/2)", "↑ انتخاب و ارسال فایل به کامپیوتر (STP/2)"), color = palette.onAccent, fontWeight = FontWeight.Bold, fontSize = 13.sp)
        }

        LuminaSurfaceCard(palette = palette) {
            Column(modifier = Modifier.fillMaxWidth().padding(14.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
                    Column(modifier = Modifier.weight(1f)) {
                        Text(tr("PC File Explorer (Download)", "مرورگر فایل کامپیوتر (دانلود)"), color = palette.accent, fontWeight = FontWeight.Bold, fontSize = 13.5.sp)
                        Text(
                            if (st.pcCurrentDir.isBlank()) tr("Windows Drives & Quick Folders", "درایوها و پوشه‌های سریع ویندوز") else st.pcCurrentDir,
                            color = palette.textMuted, fontSize = 10.5.sp, maxLines = 1, overflow = TextOverflow.Ellipsis
                        )
                    }
                    Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                        if (st.pcCurrentDir.isNotBlank()) {
                            Box(
                                modifier = Modifier
                                    .clip(RoundedCornerShape(10.dp))
                                    .background(palette.tileFill)
                                    .clickable { actions.onBrowsePcFolder(st.pcParentDir) }
                                    .padding(horizontal = 10.dp, vertical = 6.dp)
                            ) {
                                Text(tr("↑ Up", "↑ برگشت"), color = palette.textPrimary, fontSize = 11.sp, fontWeight = FontWeight.SemiBold)
                            }
                        }
                        Box(
                            modifier = Modifier
                                .clip(RoundedCornerShape(10.dp))
                                .background(palette.tileFill)
                                .clickable { actions.onBrowsePcFolder(st.pcCurrentDir) }
                                .padding(horizontal = 10.dp, vertical = 6.dp)
                        ) {
                            Text(tr("Refresh", "بروزرسانی"), color = palette.accent, fontSize = 11.sp, fontWeight = FontWeight.SemiBold)
                        }
                    }
                }

                if (st.pcDirLoading) {
                    LinearProgressIndicator(
                        modifier = Modifier.fillMaxWidth().height(3.dp).clip(RoundedCornerShape(99.dp)),
                        color = palette.accent,
                        trackColor = palette.tileFill
                    )
                }

                OutlinedTextField(
                    value = searchQuery,
                    onValueChange = { searchQuery = it },
                    singleLine = true,
                    placeholder = { Text(tr("Filter files in this folder...", "جستجو در این پوشه..."), fontSize = 12.sp, color = palette.textMuted) },
                    colors = OutlinedTextFieldDefaults.colors(
                        focusedTextColor = palette.textPrimary,
                        unfocusedTextColor = palette.textPrimary,
                        focusedBorderColor = palette.accent,
                        unfocusedBorderColor = palette.borderColor
                    ),
                    modifier = Modifier.fillMaxWidth()
                )

                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .heightIn(min = 340.dp, max = 480.dp)
                        .verticalScroll(innerListScroll),
                    verticalArrangement = Arrangement.spacedBy(7.dp)
                ) {
                    if (!st.isConnected) {
                        Text(tr("Connect to SyncFrame PC to browse Windows drives & download files.", "برای مشاهده فایل‌های کامپیوتر ابتدا متصل شو."), color = palette.textMuted, fontSize = 11.5.sp)
                    } else {
                        val q = searchQuery.trim()
                        val shown = if (q.isEmpty()) st.pcDirItems else st.pcDirItems.filter { it.name.contains(q, ignoreCase = true) }
                        if (shown.isEmpty() && !st.pcDirLoading) {
                            Box(
                                modifier = Modifier.fillMaxWidth().clip(RoundedCornerShape(12.dp)).background(palette.tileFill).clickable { actions.onBrowsePcFolder("") }.padding(12.dp),
                                contentAlignment = Alignment.Center
                            ) {
                                Text(tr("Tap to load PC Drives & Folders", "ضربه بزن تا درایوهای کامپیوتر نمایش داده شوند"), color = palette.textPrimary, fontSize = 12.sp)
                            }
                        } else {
                            for (item in shown.take(120)) {
                                Row(
                                    modifier = Modifier
                                        .fillMaxWidth()
                                        .clip(RoundedCornerShape(14.dp))
                                        .background(palette.tileFill.copy(alpha = 0.72f))
                                        .clickable {
                                            if (item.isDir) { searchQuery = ""; actions.onBrowsePcFolder(item.fullPath) }
                                            else actions.onDownloadPcFile(item)
                                        }
                                        .padding(horizontal = 12.dp, vertical = 10.dp),
                                    verticalAlignment = Alignment.CenterVertically,
                                    horizontalArrangement = Arrangement.spacedBy(10.dp)
                                ) {
                                    Text(if (item.isDir) "📁" else "📄", fontSize = 16.sp)
                                    Column(modifier = Modifier.weight(1f)) {
                                        Text(item.name, color = palette.textPrimary, fontSize = 12.5.sp, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis)
                                        val sub = if (item.isDir) {
                                            if (item.sizeBytes > 0L) String.format(Locale.US, "%.1f GB free", item.sizeBytes / 1073741824.0) else tr("Folder", "پوشه")
                                        } else {
                                            if (item.sizeBytes >= 1048576L) String.format(Locale.US, "%.1f MB • Tap to Download", item.sizeBytes / 1048576.0)
                                            else String.format(Locale.US, "%.0f KB • Tap to Download", (item.sizeBytes / 1024.0).coerceAtLeast(1.0))
                                        }
                                        Text(sub, color = palette.textMuted, fontSize = 10.2.sp)
                                    }
                                    Text(if (item.isDir) "›" else "↓", color = palette.accent, fontSize = 16.sp, fontWeight = FontWeight.Bold)
                                }
                            }
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun FloatingPillBottomDock(
    palette: LuminaPalette,
    activeTab: Int,
    homeLbl: String,
    filesLbl: String,
    permsLbl: String,
    setLbl: String,
    onSelect: (Int) -> Unit,
    modifier: Modifier = Modifier
) {
    val haptic = LocalHapticFeedback.current
    val shape = RoundedCornerShape(32.dp)
    Row(
        modifier = modifier
            .fillMaxWidth()
            .clip(shape)
            .background(palette.dockFill)
            .border(1.dp, palette.borderColor, shape)
            .padding(6.dp),
        horizontalArrangement = Arrangement.spacedBy(4.dp)
    ) {
        val tabs = listOf(Triple(0, "bridge_home", homeLbl), Triple(1, "folder_files", filesLbl), Triple(2, "shield_perm", permsLbl), Triple(3, "sliders_settings", setLbl))
        for ((idx, ico, lbl) in tabs) {
            val active = activeTab == idx
            val bg by animateColorAsState(if (active) palette.accent else Color.Transparent, tween(220), label = "tabBg")
            val fg = if (active) palette.onAccent else palette.textMuted
            Row(
                modifier = Modifier
                    .weight(1f)
                    .clip(RoundedCornerShape(24.dp))
                    .background(bg)
                    .clickable { haptic.performHapticFeedback(HapticFeedbackType.TextHandleMove); onSelect(idx) }
                    .padding(vertical = 11.dp),
                horizontalArrangement = Arrangement.Center,
                verticalAlignment = Alignment.CenterVertically
            ) {
                SyncFrameIcon(ico, fg, palette.isMaterial, Modifier.size(19.dp))
                Spacer(Modifier.width(6.dp))
                Text(lbl, color = fg, fontWeight = FontWeight.Bold, fontSize = 12.sp, maxLines = 1)
            }
        }
    }
}

@Composable
private fun TactileSpringButton(
    modifier: Modifier,
    bg: Color,
    border: Color,
    radius: androidx.compose.ui.unit.Dp,
    onClick: () -> Unit,
    content: @Composable BoxScope.() -> Unit
) {
    val interaction = remember { MutableInteractionSource() }
    val pressed by interaction.collectIsPressedAsState()
    val sc by animateFloatAsState(if (pressed) 0.94f else 1f, spring(Spring.DampingRatioMediumBouncy, Spring.StiffnessMedium), label = "btnScale")
    val shape = RoundedCornerShape(radius)
    Box(
        modifier = modifier
            .scale(sc)
            .clip(shape)
            .background(bg)
            .border(1.dp, border, shape)
            .clickable(interactionSource = interaction, indication = null, onClick = onClick),
        contentAlignment = Alignment.Center,
        content = content
    )
}

@Composable
private fun ConfirmActionTile(
    palette: LuminaPalette,
    iconName: String,
    label: String,
    confirmLabel: String,
    tint: Color,
    modifier: Modifier,
    onAction: () -> Unit
) {
    val haptic = LocalHapticFeedback.current
    var confirmed by remember { mutableStateOf(false) }
    LaunchedEffect(confirmed) { if (confirmed) { delay(1200); confirmed = false } }
    val green = Color(0xFF4ADE80)
    TactileSpringButton(
        modifier = modifier,
        bg = palette.tileFill,
        border = if (confirmed) green else palette.borderColor,
        radius = palette.tileRadius,
        onClick = { haptic.performHapticFeedback(HapticFeedbackType.LongPress); confirmed = true; onAction() }
    ) {
        Column(modifier = Modifier.padding(vertical = 12.dp, horizontal = 6.dp), horizontalAlignment = Alignment.CenterHorizontally) {
            SyncFrameIcon(if (confirmed) "check_done" else iconName, if (confirmed) green else tint, palette.isMaterial, Modifier.size(22.dp))
            Spacer(Modifier.height(6.dp))
            Text(if (confirmed) confirmLabel else label, color = if (confirmed) green else palette.textPrimary, fontSize = 11.2.sp, fontWeight = FontWeight.Bold, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
    }
}

@Composable
private fun AnimatedRingGauge(percent: Int, label: String, suffix: String, color: Color, isMat: Boolean) {
    val target = if (percent < 0) 0f else (percent.coerceIn(0, 100) / 100f)
    val sweep by animateFloatAsState(target * 360f, tween(420), label = "ringSweep")
    Box(modifier = Modifier.size(64.dp), contentAlignment = Alignment.Center) {
        Canvas(modifier = Modifier.fillMaxSize().padding(5.dp)) {
            val st = Stroke(width = if (isMat) 6.dp.toPx() else 5.dp.toPx(), cap = StrokeCap.Round)
            drawArc(Color.White.copy(alpha = 0.16f), 0f, 360f, false, style = st)
            if (percent >= 0) drawArc(color, -90f, sweep, false, style = st)
        }
        Column(horizontalAlignment = Alignment.CenterHorizontally) {
            Text(if (percent >= 0) "$percent$suffix" else "--", color = Color.White, fontWeight = FontWeight.ExtraBold, fontSize = 13.sp)
            Text(label, color = Color(0xFFAAB4CA), fontSize = 9.5.sp)
        }
    }
}

@Composable
private fun AnimatedSpectrumBars(playing: Boolean, color: Color, modifier: Modifier) {
    val inf = rememberInfiniteTransition(label = "eq")
    val phase by inf.animateFloat(0f, 6.28f, infiniteRepeatable(tween(900, easing = LinearEasing)), label = "eqPhase")
    Canvas(modifier = modifier) {
        val bars = 5
        val gap = size.width * 0.12f
        val bw = (size.width - gap * (bars - 1)) / bars
        for (i in 0 until bars) {
            val frac = if (playing) (0.28f + 0.72f * abs(sin(phase * (1.0f + i * 0.25f) + i))).toFloat() else 0.22f
            val bh = maxOf(bw, size.height * frac)
            drawRoundRect(color, topLeft = androidx.compose.ui.geometry.Offset(i * (bw + gap), size.height - bh), size = androidx.compose.ui.geometry.Size(bw, bh), cornerRadius = androidx.compose.ui.geometry.CornerRadius(bw * 0.5f))
        }
    }
}

@Composable
private fun PermRow(palette: LuminaPalette, title: String, sub: String, granted: Boolean, okText: String, askText: String, onClick: () -> Unit) {
    val green = Color(0xFF4ADE80)
    val warn = Color(0xFFFBBF24)
    Row(modifier = Modifier.fillMaxWidth().clickable { onClick() }.padding(vertical = 10.dp), verticalAlignment = Alignment.CenterVertically) {
        Column(modifier = Modifier.weight(1f).padding(end = 10.dp)) {
            Text(title, color = palette.textPrimary, fontWeight = FontWeight.Bold, fontSize = 13.sp)
            Text(sub, color = palette.textMuted, fontSize = 11.sp)
        }
        Box(modifier = Modifier.clip(CircleShape).background(if (granted) green.copy(alpha = 0.16f) else warn.copy(alpha = 0.16f)).padding(horizontal = 10.dp, vertical = 5.dp)) {
            Text(if (granted) okText else askText, color = if (granted) green else warn, fontWeight = FontWeight.Bold, fontSize = 11.sp)
        }
    }
}

@Composable
private fun SkinChip(palette: LuminaPalette, label: String, active: Boolean, modifier: Modifier, onClick: () -> Unit) {
    TactileSpringButton(
        modifier = modifier,
        bg = if (active) palette.accent else palette.tileFill,
        border = if (active) palette.accent else palette.borderColor,
        radius = 13.dp,
        onClick = onClick
    ) {
        Text(label, color = if (active) palette.onAccent else palette.textMuted, fontWeight = FontWeight.Bold, fontSize = 12.sp, modifier = Modifier.padding(vertical = 9.dp))
    }
}

@Composable
private fun ToggleSettingRow(palette: LuminaPalette, label: String, checked: Boolean, onCheckedChange: (Boolean) -> Unit) {
    Row(modifier = Modifier.fillMaxWidth().padding(vertical = 2.dp), verticalAlignment = Alignment.CenterVertically) {
        Text(label, color = palette.textPrimary, fontWeight = FontWeight.SemiBold, fontSize = 12.8.sp, modifier = Modifier.weight(1f).padding(end = 8.dp))
        Switch(
            checked = checked,
            onCheckedChange = onCheckedChange,
            colors = SwitchDefaults.colors(checkedThumbColor = palette.onAccent, checkedTrackColor = palette.accent, uncheckedTrackColor = palette.tileFill)
        )
    }
}
