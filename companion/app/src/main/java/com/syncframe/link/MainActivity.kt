package com.syncframe.link

import android.Manifest
import android.app.NotificationManager
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.Environment
import android.provider.Settings
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.animation.animateColorAsState
import androidx.compose.animation.core.Spring
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.spring
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.scale
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.content.ContextCompat
import kotlinx.coroutines.delay

class MainActivity : ComponentActivity() {

    private val isActivityResumed = mutableStateOf(true)
    private var pendingStagedInstall: StagedApkInfo? = null

    private val permLauncher = registerForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) {}

    private val pickShareLauncher = registerForActivityResult(ActivityResultContracts.GetContent()) { uri: Uri? ->
        if (uri != null) {
            SyncFrameLinkService.queueSharedItem("uri", uri.toString())
        }
    }

    override fun onResume() {
        super.onResume()
        isActivityResumed.value = true
        pendingStagedInstall?.let { staged ->
            if (ApkUpdateHelper.canRequestPackageInstalls(this)) {
                pendingStagedInstall = null
                ApkUpdateHelper.launchInPlaceInstall(this, staged.file)
            }
        }
    }

    override fun onPause() {
        super.onPause()
        isActivityResumed.value = false
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        setIntent(intent)
        if (intent.getBooleanExtra(ApkUpdateHelper.EXTRA_TRIGGER_UPDATE, false)) {
            triggerStagedUpdateInstall()
        }
    }

    private fun triggerStagedUpdateInstall() {
        val staged = ApkUpdateHelper.findStagedUpdateApk(this) ?: return
        ApkUpdateHelper.cancelUpdateNotification(this)
        if (!ApkUpdateHelper.launchInPlaceInstall(this, staged.file)) {
            pendingStagedInstall = staged
        }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        ThemeBridge.load(this)
        requestCorePermissions()
        startLinkService()
        if (intent?.getBooleanExtra(ApkUpdateHelper.EXTRA_TRIGGER_UPDATE, false) == true) {
            triggerStagedUpdateInstall()
        }

        setContent {
            val isFa = ThemeBridge.language.value != "EN"
            val isGlass = ThemeBridge.designMode.value != "Material3"
            val pColor by animateColorAsState(ThemeBridge.primaryColor.value, tween(340), label = "p")
            val sColor by animateColorAsState(ThemeBridge.secondaryColor.value, tween(340), label = "s")
            val blurLvl = ThemeBridge.blurLevel.value

            var serviceOn by remember { mutableStateOf(SyncFrameLinkService.isRunning) }
            var pcOnline by remember { mutableStateOf(SyncFrameLinkService.isPcConnectedNow()) }
            var wifiIp by remember { mutableStateOf(SyncFrameLinkService.getLocalWifiIp()) }
            var statusTxt by remember { mutableStateOf(SyncFrameLinkService.lastEvent) }
            var mediaInfo by remember { mutableStateOf(LiveMediaInfo()) }
            var notifOk by remember { mutableStateOf(SyncFrameNotificationListener.isConnectedToSystem) }
            var storageOk by remember { mutableStateOf(hasStoragePerm()) }
            var camOk by remember { mutableStateOf(hasCameraPerm()) }
            var overlayOk by remember { mutableStateOf(hasOverlayPerm()) }
            var dndOk by remember { mutableStateOf(hasDndPerm()) }
            var stagedApk by remember { mutableStateOf(ApkUpdateHelper.findStagedUpdateApk(this@MainActivity)) }
            var activeTab by remember { mutableIntStateOf(0) }

            val readyPerms = listOf(camOk, storageOk, notifOk, overlayOk, dndOk).count { it }

            LaunchedEffect(isActivityResumed.value) {
                while (isActivityResumed.value) {
                    serviceOn = SyncFrameLinkService.isRunning
                    pcOnline = SyncFrameLinkService.isPcConnectedNow()
                    wifiIp = SyncFrameLinkService.getLocalWifiIp()
                    statusTxt = SyncFrameLinkService.lastEvent
                    mediaInfo = SyncFrameNotificationListener.queryActiveMedia(this@MainActivity)
                    notifOk = SyncFrameNotificationListener.isConnectedToSystem
                    storageOk = hasStoragePerm()
                    camOk = hasCameraPerm()
                    overlayOk = hasOverlayPerm()
                    dndOk = hasDndPerm()
                    stagedApk = ApkUpdateHelper.findStagedUpdateApk(this@MainActivity)
                    delay(900)
                }
            }

            val cardRadius = if (isGlass) 20.dp else 26.dp
            val bgColor = if (isGlass) Color(0xFF04060B) else Color(0xFF0D1018)
            val cardBg = if (isGlass) Color(0xFF141826).copy(alpha = 0.62f) else Color(0xFF171B27)
            val liveDotColor by animateColorAsState(
                if (pcOnline) Color(0xFF10B981) else (if (serviceOn) pColor else Color(0xFFEF4444)),
                tween(240), label = "dot"
            )

            CompositionLocalProvider(LocalLayoutDirection provides (if (isFa) LayoutDirection.Rtl else LayoutDirection.Ltr)) {
                Box(modifier = Modifier.fillMaxSize().background(bgColor)) {
                    Canvas(modifier = Modifier.fillMaxSize()) {
                        drawCircle(
                            brush = Brush.radialGradient(
                                colors = listOf(pColor.copy(alpha = if (isGlass) 0.28f else 0.16f), Color.Transparent),
                                center = Offset(size.width * 0.18f, size.height * 0.10f),
                                radius = size.width * 0.90f
                            )
                        )
                        drawCircle(
                            brush = Brush.radialGradient(
                                colors = listOf(sColor.copy(alpha = if (isGlass) 0.22f else 0.12f), Color.Transparent),
                                center = Offset(size.width * 0.85f, size.height * 0.82f),
                                radius = size.width * 0.82f
                            )
                        )
                    }

                    Scaffold(
                        containerColor = Color.Transparent,
                        bottomBar = {
                            FloatingPillBottomDock(
                                activeTab = activeTab,
                                isFa = isFa,
                                isGlass = isGlass,
                                primary = pColor,
                                readyPerms = readyPerms,
                                onSelect = { activeTab = it }
                            )
                        }
                    ) { innerPad ->
                        Column(
                            modifier = Modifier
                                .fillMaxSize()
                                .padding(innerPad)
                                .statusBarsPadding()
                                .verticalScroll(rememberScrollState())
                                .padding(horizontal = 16.dp, vertical = 12.dp),
                            verticalArrangement = Arrangement.spacedBy(12.dp)
                        ) {
                            Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth()) {
                                Image(
                                    painter = painterResource(id = R.drawable.ic_syncframe_logo),
                                    contentDescription = "SyncFrame",
                                    modifier = Modifier.size(36.dp).clip(RoundedCornerShape(10.dp))
                                )
                                Spacer(Modifier.width(10.dp))
                                Column(modifier = Modifier.weight(1f)) {
                                    Text("SyncFrame Link", color = Color.White, fontSize = 18.sp, fontWeight = FontWeight.Bold)
                                    Text(
                                        if (pcOnline) (if (isFa) "متصل به ویندوز • v1.0.0" else "Connected to PC • v1.0.0")
                                        else (if (isFa) "آماده اتصال • v1.0.0" else "Ready to Connect • v1.0.0"),
                                        color = if (pcOnline) Color(0xFF6EE7B7) else Color(0xFF94A3B8),
                                        fontSize = 11.sp
                                    )
                                }
                                Box(
                                    modifier = Modifier.clip(RoundedCornerShape(50))
                                        .background(liveDotColor.copy(alpha = 0.20f))
                                        .border(1.dp, liveDotColor.copy(alpha = 0.55f), RoundedCornerShape(50))
                                        .padding(horizontal = 10.dp, vertical = 4.dp)
                                ) {
                                    Row(verticalAlignment = Alignment.CenterVertically) {
                                        Box(Modifier.size(7.dp).clip(CircleShape).background(liveDotColor))
                                        Spacer(Modifier.width(6.dp))
                                        Text(
                                            if (pcOnline) (if (isFa) "آنلاین" else "ONLINE") else (if (serviceOn) (if (isFa) "آماده" else "READY") else "OFF"),
                                            color = Color.White, fontSize = 10.sp, fontWeight = FontWeight.Bold
                                        )
                                    }
                                }
                            }

                            val updInfo = stagedApk
                            if (updInfo != null) {
                                GlassOrM3Card(isGlass = isGlass, cardBg = cardBg, radius = cardRadius, primary = Color(0xFF10B981), secondary = sColor, highlighted = true) {
                                    Text(if (isFa) "آپدیت جدید آماده است (${updInfo.versionName})" else "Update Ready (${updInfo.versionName})", color = Color.White, fontSize = 14.sp, fontWeight = FontWeight.Bold)
                                    Text(if (isFa) "نصب مستقیم درجا با حفظ ۱۰۰٪ مجوزها" else "1-tap in-place update preserving all permissions", color = Color(0xFFB4BFD4), fontSize = 11.sp)
                                    JellyActionButton(
                                        text = if (isFa) "نصب فوری آپدیت" else "Install Update Now",
                                        containerColor = Color(0xFF10B981), isGlass = isGlass,
                                        modifier = Modifier.fillMaxWidth(),
                                        onClick = { triggerStagedUpdateInstall() }
                                    )
                                }
                            }

                            if (activeTab == 0) {
                                GlassOrM3Card(isGlass = isGlass, cardBg = cardBg, radius = cardRadius, primary = pColor, secondary = sColor, highlighted = pcOnline) {
                                    Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth()) {
                                        Text(if (isFa) "آدرس اتصال سرویس همراه" else "Companion Bridge Endpoint", color = Color(0xFFCBD5E1), fontSize = 12.sp, fontWeight = FontWeight.SemiBold, modifier = Modifier.weight(1f))
                                        Text("E2E AES-256", color = Color(0xFF6EE7B7), fontSize = 10.sp, fontWeight = FontWeight.Bold)
                                    }
                                    Box(
                                        modifier = Modifier.fillMaxWidth()
                                            .clip(RoundedCornerShape(if (isGlass) 14.dp else 18.dp))
                                            .background(Color(0x44000000))
                                            .padding(horizontal = 14.dp, vertical = 12.dp)
                                    ) {
                                        Column {
                                            Text(
                                                if (wifiIp.isNotEmpty()) "$wifiIp : ${SyncFrameLinkService.PORT}" else (if (isFa) "به Wi-Fi متصل شوید" else "Connect to Wi-Fi"),
                                                color = pColor, fontSize = 18.sp, fontWeight = FontWeight.Bold
                                            )
                                            Spacer(Modifier.height(3.dp))
                                            Text(statusTxt, color = Color(0xFFB4BFD4), fontSize = 11.sp, maxLines = 2, overflow = TextOverflow.Ellipsis)
                                        }
                                    }
                                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
                                        JellyActionButton(
                                            text = if (isFa) "شروع / بروزرسانی" else "Start / Refresh",
                                            containerColor = pColor, isGlass = isGlass,
                                            modifier = Modifier.weight(1f),
                                            onClick = { startLinkService() }
                                        )
                                        if (serviceOn) {
                                            JellyActionButton(
                                                text = if (isFa) "توقف" else "Stop",
                                                containerColor = Color(0xFFDC2626), isGlass = isGlass,
                                                modifier = Modifier.weight(0.55f),
                                                onClick = { stopLinkService() }
                                            )
                                        }
                                    }
                                }

                                GlassOrM3Card(isGlass = isGlass, cardBg = cardBg, radius = cardRadius, primary = pColor, secondary = sColor, highlighted = mediaInfo.isPlaying) {
                                    Text(if (isFa) "پخش‌کننده زنده مدیا" else "Live Media Bridge", color = Color(0xFF94A3B8), fontSize = 11.sp, fontWeight = FontWeight.SemiBold)
                                    Text(
                                        mediaInfo.title.ifBlank { if (isFa) "آهنگی در حال پخش نیست" else "No active media session" },
                                        color = Color.White, fontSize = 15.sp, fontWeight = FontWeight.Bold, maxLines = 1, overflow = TextOverflow.Ellipsis
                                    )
                                    if (mediaInfo.artist.isNotBlank()) {
                                        Text(mediaInfo.artist, color = pColor, fontSize = 12.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                                    }
                                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
                                        JellyActionButton(
                                            text = "⏮", containerColor = Color(0xFF252B3D), isGlass = isGlass,
                                            modifier = Modifier.weight(0.7f),
                                            onClick = { SyncFrameNotificationListener.sendMediaAction(this@MainActivity, "PREV") }
                                        )
                                        JellyActionButton(
                                            text = if (mediaInfo.isPlaying) (if (isFa) "⏸ مکث" else "⏸ Pause") else (if (isFa) "▶ پخش" else "▶ Play"),
                                            containerColor = pColor, isGlass = isGlass,
                                            modifier = Modifier.weight(1.4f),
                                            onClick = { SyncFrameNotificationListener.sendMediaAction(this@MainActivity, "PLAY_PAUSE") }
                                        )
                                        JellyActionButton(
                                            text = "⏭", containerColor = Color(0xFF252B3D), isGlass = isGlass,
                                            modifier = Modifier.weight(0.7f),
                                            onClick = { SyncFrameNotificationListener.sendMediaAction(this@MainActivity, "NEXT") }
                                        )
                                    }
                                }

                                Row(horizontalArrangement = Arrangement.spacedBy(10.dp), modifier = Modifier.fillMaxWidth()) {
                                    JellyActionButton(
                                        text = if (isFa) "مجیک موس و لیزر" else "Magic Mouse",
                                        containerColor = pColor, isGlass = isGlass,
                                        modifier = Modifier.weight(1f),
                                        onClick = { startActivity(Intent(this@MainActivity, MagicInputActivity::class.java)) }
                                    )
                                    JellyActionButton(
                                        text = if (isFa) "اسکن سریع سند" else "Quick Scan",
                                        containerColor = sColor, isGlass = isGlass,
                                        modifier = Modifier.weight(1f),
                                        onClick = { startActivity(Intent(this@MainActivity, QuickScanActivity::class.java)) }
                                    )
                                }
                            }

                            if (activeTab == 1) {
                                GlassOrM3Card(isGlass = isGlass, cardBg = cardBg, radius = cardRadius, primary = pColor, secondary = sColor, highlighted = false) {
                                    Text(if (isFa) "ارسال سریع فایل و اسکن به ویندوز" else "High-Speed Share to Windows PC", color = Color.White, fontSize = 15.sp, fontWeight = FontWeight.Bold)
                                    Text(
                                        if (isFa) "انتقال مستقیم با بافر ۱ مگابایتی روی پورت ۵۳۵۶۰ بدون کاهش کیفیت و بدون نیاز به کابل." else "Direct 1MB buffered LAN transfer over :53560 with zero compression.",
                                        color = Color(0xFFB4BFD4), fontSize = 11.sp
                                    )
                                    JellyActionButton(
                                        text = if (isFa) "انتخاب فایل / عکس برای ارسال به PC" else "Pick File / Photo to Send to PC",
                                        containerColor = pColor, isGlass = isGlass,
                                        modifier = Modifier.fillMaxWidth(),
                                        onClick = { pickShareLauncher.launch("*/*") }
                                    )
                                    JellyActionButton(
                                        text = if (isFa) "اسکن سند با دوربین (QuickScan)" else "Scan Document to PC (QuickScan)",
                                        containerColor = sColor, isGlass = isGlass,
                                        modifier = Modifier.fillMaxWidth(),
                                        onClick = { startActivity(Intent(this@MainActivity, QuickScanActivity::class.java)) }
                                    )
                                }

                                GlassOrM3Card(isGlass = isGlass, cardBg = cardBg, radius = cardRadius, primary = pColor, secondary = sColor, highlighted = false) {
                                    Text(if (isFa) "وضعیت انتقال و اشتراک‌گذاری" else "Transfer & Share Activity", color = Color(0xFFCBD5E1), fontSize = 13.sp, fontWeight = FontWeight.Bold)
                                    Text(statusTxt, color = pColor, fontSize = 12.sp)
                                    Text(
                                        if (isFa) "نکته: از هر برنامه‌ای (گالری، تلگرام، مرورگر) گزینه Share -> SyncFrame PC را بزن تا فوری روی ویندوز دریافت شود." else "Tip: Use Android's Share Sheet -> SyncFrame PC from any app.",
                                        color = Color(0xFF94A3B8), fontSize = 11.sp
                                    )
                                }
                            }

                            if (activeTab == 2) {
                                Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth()) {
                                    Text(if (isFa) "وضعیت مجوزهای سیستم" else "System Permissions", color = Color.White, fontSize = 15.sp, fontWeight = FontWeight.Bold, modifier = Modifier.weight(1f))
                                    Text("$readyPerms / 5", color = if (readyPerms == 5) Color(0xFF6EE7B7) else pColor, fontSize = 13.sp, fontWeight = FontWeight.Bold)
                                }

                                PermissionCard(
                                    iconType = "camera",
                                    title = if (isFa) "دوربین سنسور خام (4K Camera2)" else "Raw Sensor Webcam (4K Camera2)",
                                    subtitle = if (camOk) (if (isFa) "فعال — آماده استریم 4K/1080p و فلاش" else "Active — 4K/1080p & Torch ready") else (if (isFa) "برای وب‌کم واقعی مجوز دوربین بده" else "Grant camera permission"),
                                    granted = camOk, btnText = if (isFa) "فعال‌سازی" else "Grant",
                                    isGlass = isGlass, primary = pColor, secondary = sColor, cardBg = cardBg, cardRadius = cardRadius,
                                    onClick = { requestCorePermissions() }
                                )
                                PermissionCard(
                                    iconType = "files",
                                    title = if (isFa) "دسترسی کامل فایل‌ها و موزیک" else "All Files & Bit-Perfect Audio",
                                    subtitle = if (storageOk) (if (isFa) "فعال — استریم FLAC و Drag & Drop" else "Active — FLAC streaming & Drag & Drop") else (if (isFa) "برای فایل‌ها و آرشیو FLAC فعال کن" else "Enable All Files access"),
                                    granted = storageOk, btnText = if (isFa) "تنظیمات" else "Open",
                                    isGlass = isGlass, primary = pColor, secondary = sColor, cardBg = cardBg, cardRadius = cardRadius,
                                    onClick = { openAllFilesPermission() }
                                )
                                PermissionCard(
                                    iconType = "notif",
                                    title = if (isFa) "اعلان‌های دوطرفه، OTP و مدیا" else "2-Way Notifications, OTP & Media",
                                    subtitle = if (notifOk) (if (isFa) "متصل به سرویس اعلان اندروید" else "Connected to Android notifications") else (if (isFa) "دسترسی اعلان را فعال کن" else "Enable notification access"),
                                    granted = notifOk, btnText = if (isFa) "تنظیمات" else "Open",
                                    isGlass = isGlass, primary = pColor, secondary = sColor, cardBg = cardBg, cardRadius = cardRadius,
                                    onClick = { startActivity(Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS)) }
                                )
                                PermissionCard(
                                    iconType = "overlay",
                                    title = if (isFa) "ویجت‌های زنده روی دسکتاپ (Overlay)" else "Live Phone Widgets (Overlay)",
                                    subtitle = if (overlayOk) (if (isFa) "فعال — WidgetHostBridge آماده نمایش و لمس" else "Active — WidgetHostBridge live render & tap") else (if (isFa) "برای نمایش زنده ویجت‌های گوشی روی DeX" else "Enable Display Over Other Apps"),
                                    granted = overlayOk, btnText = if (isFa) "تنظیمات" else "Open",
                                    isGlass = isGlass, primary = pColor, secondary = sColor, cardBg = cardBg, cardRadius = cardRadius,
                                    onClick = { openOverlayPermission() }
                                )
                                PermissionCard(
                                    iconType = "dnd",
                                    title = if (isFa) "کنترل حالت سکوت (DND)" else "Do Not Disturb Control",
                                    subtitle = if (dndOk) (if (isFa) "فعال — کنترل مستقیم از ویندوز" else "Active — controllable from PC") else (if (isFa) "اختیاری برای دکمه DND" else "Optional for Sync DND toggle"),
                                    granted = dndOk, btnText = if (isFa) "تنظیمات" else "Open",
                                    isGlass = isGlass, primary = pColor, secondary = sColor, cardBg = cardBg, cardRadius = cardRadius,
                                    onClick = { startActivity(Intent(Settings.ACTION_NOTIFICATION_POLICY_ACCESS_SETTINGS)) }
                                )
                            }

                            if (activeTab == 3) {
                                GlassOrM3Card(isGlass = isGlass, cardBg = cardBg, radius = cardRadius, primary = pColor, secondary = sColor, highlighted = false) {
                                    Text(if (isFa) "ظاهر و زبان (همگام با ویندوز)" else "Appearance & Language (PC Synced)", color = Color.White, fontSize = 14.sp, fontWeight = FontWeight.Bold)
                                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
                                        JellyActionButton(
                                            text = if (isFa) "فراستی گلس" else "Frosty Glass",
                                            containerColor = if (isGlass) pColor else Color(0xFF252B3D), isGlass = isGlass,
                                            modifier = Modifier.weight(1f),
                                            onClick = { ThemeBridge.apply(this@MainActivity, "FrostyGlass", ThemeBridge.primaryHex.value, ThemeBridge.secondaryHex.value, ThemeBridge.language.value, blurLvl, true) }
                                        )
                                        JellyActionButton(
                                            text = if (isFa) "متریال ۳" else "Material 3",
                                            containerColor = if (!isGlass) pColor else Color(0xFF252B3D), isGlass = isGlass,
                                            modifier = Modifier.weight(1f),
                                            onClick = { ThemeBridge.apply(this@MainActivity, "Material3", ThemeBridge.primaryHex.value, ThemeBridge.secondaryHex.value, ThemeBridge.language.value, blurLvl, true) }
                                        )
                                    }
                                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
                                        JellyActionButton(
                                            text = "فارسی (FA)",
                                            containerColor = if (isFa) sColor else Color(0xFF252B3D), isGlass = isGlass,
                                            modifier = Modifier.weight(1f),
                                            onClick = { ThemeBridge.apply(this@MainActivity, ThemeBridge.designMode.value, ThemeBridge.primaryHex.value, ThemeBridge.secondaryHex.value, "FA", blurLvl, true) }
                                        )
                                        JellyActionButton(
                                            text = "English (EN)",
                                            containerColor = if (!isFa) sColor else Color(0xFF252B3D), isGlass = isGlass,
                                            modifier = Modifier.weight(1f),
                                            onClick = { ThemeBridge.apply(this@MainActivity, ThemeBridge.designMode.value, ThemeBridge.primaryHex.value, ThemeBridge.secondaryHex.value, "EN", blurLvl, true) }
                                        )
                                    }
                                }

                                GlassOrM3Card(isGlass = isGlass, cardBg = cardBg, radius = cardRadius, primary = pColor, secondary = sColor, highlighted = false) {
                                    Text(if (isFa) "امنیت و اطلاعات نسخه" else "Security & Version", color = Color.White, fontSize = 14.sp, fontWeight = FontWeight.Bold)
                                    Text(
                                        if (isFa) "نسخه: SyncFrame Link 1.0.0\nرمزنگاری: ECDH-P256 + HKDF-SHA256 + AES-256-GCM\nپورت سرویس: ۵۳۵۶۰ • پورت مجیک موس: UDP ۵۳۵۵۵" else "Version: SyncFrame Link 1.0.0\nCrypto: ECDH-P256 + HKDF-SHA256 + AES-256-GCM\nService Port: 53560 • MagicUDP: 53555",
                                        color = Color(0xFFB4BFD4), fontSize = 11.sp
                                    )
                                    JellyActionButton(
                                        text = if (isFa) "بررسی فایل آپدیت آماده (APK)" else "Check Staged In-Place Update",
                                        containerColor = pColor, isGlass = isGlass,
                                        modifier = Modifier.fillMaxWidth(),
                                        onClick = {
                                            stagedApk = ApkUpdateHelper.findStagedUpdateApk(this@MainActivity)
                                            if (stagedApk != null) triggerStagedUpdateInstall()
                                        }
                                    )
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
        activeTab: Int, isFa: Boolean, isGlass: Boolean, primary: Color, readyPerms: Int,
        onSelect: (Int) -> Unit
    ) {
        val tabs = if (isFa) listOf("خانه", "فایل‌ها", "مجوز ($readyPerms/5)", "تنظیمات")
                   else listOf("Home", "Files", "Perms ($readyPerms/5)", "Settings")
        Box(
            modifier = Modifier.fillMaxWidth().navigationBarsPadding().padding(horizontal = 16.dp, vertical = 10.dp),
            contentAlignment = Alignment.Center
        ) {
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(50))
                    .background(if (isGlass) Color(0xCC111522) else Color(0xFF1A1F2E))
                    .border(1.dp, primary.copy(alpha = 0.35f), RoundedCornerShape(50))
                    .padding(5.dp),
                horizontalArrangement = Arrangement.spacedBy(4.dp)
            ) {
                tabs.forEachIndexed { idx, label ->
                    val sel = activeTab == idx
                    Box(
                        modifier = Modifier
                            .weight(1f)
                            .clip(RoundedCornerShape(50))
                            .background(if (sel) primary else Color.Transparent)
                            .clickable { onSelect(idx) }
                            .padding(vertical = 10.dp),
                        contentAlignment = Alignment.Center
                    ) {
                        Text(
                            label,
                            color = if (sel) Color.White else Color(0xFF94A3B8),
                            fontSize = 11.sp,
                            fontWeight = if (sel) FontWeight.Bold else FontWeight.Medium,
                            maxLines = 1, overflow = TextOverflow.Ellipsis
                        )
                    }
                }
            }
        }
    }

    @Composable
    private fun GlassOrM3Card(
        isGlass: Boolean, cardBg: Color, radius: Dp, primary: Color, secondary: Color,
        highlighted: Boolean, content: @Composable ColumnScope.() -> Unit
    ) {
        val borderBrush = if (highlighted) {
            Brush.linearGradient(listOf(primary.copy(alpha = 0.85f), secondary.copy(alpha = 0.65f)))
        } else if (isGlass) {
            Brush.linearGradient(listOf(Color.White.copy(alpha = 0.24f), primary.copy(alpha = 0.22f)))
        } else {
            Brush.linearGradient(listOf(Color.White.copy(alpha = 0.08f), Color.White.copy(alpha = 0.06f)))
        }
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .clip(RoundedCornerShape(radius))
                .background(cardBg)
                .border(1.dp, borderBrush, RoundedCornerShape(radius))
                .padding(14.dp),
            verticalArrangement = Arrangement.spacedBy(10.dp),
            content = content
        )
    }

    @Composable
    private fun JellyActionButton(
        text: String, containerColor: Color, isGlass: Boolean,
        modifier: Modifier = Modifier, onClick: () -> Unit
    ) {
        val inter = remember { MutableInteractionSource() }
        val pressed by inter.collectIsPressedAsState()
        val sc by animateFloatAsState(if (pressed) 0.96f else 1f, spring(Spring.DampingRatioMediumBouncy, Spring.StiffnessMedium), label = "btn")
        Box(
            modifier = modifier
                .scale(sc)
                .clip(RoundedCornerShape(if (isGlass) 14.dp else 50.dp))
                .background(containerColor)
                .clickable(interactionSource = inter, indication = null, onClick = onClick)
                .padding(horizontal = 12.dp, vertical = 11.dp),
            contentAlignment = Alignment.Center
        ) {
            Text(text, color = Color.White, fontSize = 12.sp, fontWeight = FontWeight.Bold, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
    }

    @Composable
    private fun PermissionCard(
        iconType: String, title: String, subtitle: String, granted: Boolean, btnText: String,
        isGlass: Boolean, primary: Color, secondary: Color, cardBg: Color, cardRadius: Dp, onClick: () -> Unit
    ) {
        GlassOrM3Card(isGlass = isGlass, cardBg = cardBg, radius = cardRadius, primary = primary, secondary = secondary, highlighted = granted) {
            Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth()) {
                Box(
                    modifier = Modifier.size(38.dp).clip(RoundedCornerShape(12.dp))
                        .background((if (granted) Color(0xFF10B981) else primary).copy(alpha = 0.22f)),
                    contentAlignment = Alignment.Center
                ) {
                    VectorBadgeIcon(iconType, if (granted) Color(0xFF6EE7B7) else primary)
                }
                Spacer(Modifier.width(10.dp))
                Column(modifier = Modifier.weight(1f)) {
                    Text(title, color = Color.White, fontSize = 13.sp, fontWeight = FontWeight.Bold)
                    Text(subtitle, color = Color(0xFF94A3B8), fontSize = 10.sp)
                }
                Spacer(Modifier.width(8.dp))
                if (granted) {
                    Text("✓", color = Color(0xFF10B981), fontSize = 18.sp, fontWeight = FontWeight.Bold)
                } else {
                    JellyActionButton(text = btnText, containerColor = primary, isGlass = isGlass, onClick = onClick)
                }
            }
        }
    }

    @Composable
    private fun VectorBadgeIcon(type: String, tint: Color) {
        Canvas(modifier = Modifier.size(20.dp)) {
            val w = size.width; val h = size.height
            val st = Stroke(width = 2.dp.toPx(), cap = StrokeCap.Round)
            when (type) {
                "camera" -> {
                    drawCircle(color = tint, radius = w * 0.36f, center = Offset(w * 0.5f, h * 0.45f), style = st)
                    drawCircle(color = tint, radius = w * 0.14f, center = Offset(w * 0.5f, h * 0.45f), style = st)
                }
                "files" -> {
                    drawRoundRect(color = tint, topLeft = Offset(w * 0.12f, h * 0.24f), size = Size(w * 0.76f, h * 0.58f), cornerRadius = CornerRadius(4.dp.toPx()), style = st)
                }
                "notif" -> {
                    drawCircle(color = tint, radius = w * 0.30f, center = Offset(w * 0.5f, h * 0.45f), style = st)
                    drawLine(tint, Offset(w * 0.25f, h * 0.80f), Offset(w * 0.75f, h * 0.80f), strokeWidth = 2.dp.toPx(), cap = StrokeCap.Round)
                }
                "overlay" -> {
                    drawRoundRect(color = tint, topLeft = Offset(w * 0.12f, h * 0.14f), size = Size(w * 0.54f, h * 0.54f), cornerRadius = CornerRadius(4.dp.toPx()), style = st)
                    drawRoundRect(color = tint, topLeft = Offset(w * 0.34f, h * 0.34f), size = Size(w * 0.54f, h * 0.54f), cornerRadius = CornerRadius(4.dp.toPx()), style = st)
                }
                else -> {
                    drawCircle(color = tint, radius = w * 0.36f, center = Offset(w * 0.5f, h * 0.5f), style = st)
                    drawLine(tint, Offset(w * 0.30f, h * 0.5f), Offset(w * 0.70f, h * 0.5f), strokeWidth = 2.dp.toPx(), cap = StrokeCap.Round)
                }
            }
        }
    }

    private fun startLinkService() {
        val intent = Intent(this, SyncFrameLinkService::class.java)
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) startForegroundService(intent) else startService(intent)
    }

    private fun stopLinkService() {
        stopService(Intent(this, SyncFrameLinkService::class.java))
    }

    private fun requestCorePermissions() {
        val list = mutableListOf(Manifest.permission.CAMERA)
        if (Build.VERSION.SDK_INT >= 33) {
            list.add(Manifest.permission.POST_NOTIFICATIONS)
            list.add(Manifest.permission.READ_MEDIA_AUDIO)
        } else {
            list.add(Manifest.permission.READ_EXTERNAL_STORAGE)
        }
        val missing = list.filter { ContextCompat.checkSelfPermission(this, it) != PackageManager.PERMISSION_GRANTED }
        if (missing.isNotEmpty()) permLauncher.launch(missing.toTypedArray())
    }

    private fun hasCameraPerm(): Boolean =
        ContextCompat.checkSelfPermission(this, Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED

    private fun hasStoragePerm(): Boolean =
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) Environment.isExternalStorageManager()
        else ContextCompat.checkSelfPermission(this, Manifest.permission.READ_EXTERNAL_STORAGE) == PackageManager.PERMISSION_GRANTED

    private fun openAllFilesPermission() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            try { startActivity(Intent(Settings.ACTION_MANAGE_APP_ALL_FILES_ACCESS_PERMISSION, Uri.parse("package:$packageName"))) }
            catch (_: Throwable) { startActivity(Intent(Settings.ACTION_MANAGE_ALL_FILES_ACCESS_PERMISSION)) }
        }
    }

    private fun hasOverlayPerm(): Boolean =
        Build.VERSION.SDK_INT < Build.VERSION_CODES.M || Settings.canDrawOverlays(this)

    private fun openOverlayPermission() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.M) {
            try { startActivity(Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, Uri.parse("package:$packageName"))) }
            catch (_: Throwable) {}
        }
    }

    private fun hasDndPerm(): Boolean {
        val nm = getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
        return nm.isNotificationPolicyAccessGranted
    }
}
