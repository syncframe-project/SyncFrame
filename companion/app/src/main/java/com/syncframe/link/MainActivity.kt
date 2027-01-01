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
import androidx.compose.animation.core.animateDpAsState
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
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.content.ContextCompat
import kotlinx.coroutines.delay

class MainActivity : ComponentActivity() {
    private val isActivityResumed = mutableStateOf(true)
    private var pendingStagedInstall: StagedApkInfo? = null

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
    override fun onPause() { super.onPause(); isActivityResumed.value = false }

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

    private val permLauncher = registerForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) {
        startLinkService()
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
            var notifOk by remember { mutableStateOf(SyncFrameNotificationListener.isConnectedToSystem) }
            var storageOk by remember { mutableStateOf(hasStoragePerm()) }
            var camOk by remember { mutableStateOf(hasCameraPerm()) }
            var dndOk by remember { mutableStateOf(hasDndPerm()) }
            var overlayOk by remember { mutableStateOf(hasOverlayPerm()) }
            var stagedApk by remember { mutableStateOf(ApkUpdateHelper.findStagedUpdateApk(this@MainActivity)) }
            var activeTab by remember { mutableIntStateOf(0) }

            LaunchedEffect(isActivityResumed.value) {
                while (isActivityResumed.value) {
                    serviceOn = SyncFrameLinkService.isRunning
                    val livePc = SyncFrameLinkService.isPcConnectedNow()
                    pcOnline = livePc
                    ThemeBridge.pcConnected.value = livePc
                    wifiIp = SyncFrameLinkService.getLocalWifiIp()
                    statusTxt = SyncFrameLinkService.lastEvent
                    notifOk = SyncFrameNotificationListener.isConnectedToSystem
                    storageOk = hasStoragePerm()
                    camOk = hasCameraPerm()
                    dndOk = hasDndPerm()
                    overlayOk = hasOverlayPerm()
                    stagedApk = ApkUpdateHelper.findStagedUpdateApk(this@MainActivity)
                    delay(800)
                }
            }

            val surfaceBg by animateColorAsState(
                if (isGlass) Color(0xFF04050A)
                else Color(0.072f + pColor.red * 0.048f, 0.070f + pColor.green * 0.048f, 0.094f + pColor.blue * 0.048f, 1f),
                tween(300), label = "sbg"
            )
            val cardBg by animateColorAsState(
                if (isGlass) Color(0.065f + pColor.red * 0.04f, 0.078f + pColor.green * 0.04f, 0.125f + pColor.blue * 0.04f, 0.28f + blurLvl * 0.26f)
                else Color(0.115f + pColor.red * 0.088f, 0.110f + pColor.green * 0.088f, 0.145f + pColor.blue * 0.088f, 1f),
                tween(300), label = "cbg"
            )
            val cardRadius by animateDpAsState(if (isGlass) 20.dp else 28.dp, spring(dampingRatio = 0.55f), label = "crad")

            CompositionLocalProvider(LocalLayoutDirection provides if (isFa) LayoutDirection.Rtl else LayoutDirection.Ltr) {
                MaterialTheme(colorScheme = darkColorScheme(primary = pColor, secondary = sColor, background = surfaceBg)) {
                    Box(modifier = Modifier.fillMaxSize().background(surfaceBg)) {
                        if (isGlass) {
                            Canvas(modifier = Modifier.fillMaxSize()) {
                                drawCircle(
                                    brush = Brush.radialGradient(
                                        colors = listOf(pColor.copy(alpha = 0.32f), Color.Transparent),
                                        center = Offset(size.width * 0.16f, size.height * 0.10f),
                                        radius = size.width * 0.78f
                                    )
                                )
                                drawCircle(
                                    brush = Brush.radialGradient(
                                        colors = listOf(sColor.copy(alpha = 0.28f), Color.Transparent),
                                        center = Offset(size.width * 0.86f, size.height * 0.76f),
                                        radius = size.width * 0.82f
                                    )
                                )
                            }
                        }

                        Column(
                            modifier = Modifier
                                .fillMaxSize()
                                .statusBarsPadding()
                                .navigationBarsPadding()
                                .verticalScroll(rememberScrollState())
                                .padding(horizontal = 18.dp, vertical = 16.dp),
                            verticalArrangement = Arrangement.spacedBy(14.dp)
                        ) {
                            Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth()) {
                                Box(
                                    modifier = Modifier
                                        .size(46.dp)
                                        .clip(RoundedCornerShape(if (isGlass) 15.dp else 18.dp))
                                        .background(if (isGlass) Brush.linearGradient(listOf(pColor.copy(alpha = 0.26f), sColor.copy(alpha = 0.26f))) else Brush.linearGradient(listOf(pColor, sColor)))
                                        .border(1.dp, pColor.copy(alpha = 0.60f), RoundedCornerShape(if (isGlass) 15.dp else 18.dp)),
                                    contentAlignment = Alignment.Center
                                ) {
                                    Image(
                                        painter = painterResource(id = R.drawable.ic_syncframe_logo),
                                        contentDescription = "SyncFrame Logo",
                                        modifier = Modifier.size(34.dp)
                                    )
                                }
                                Spacer(Modifier.width(12.dp))
                                Column(modifier = Modifier.weight(1f)) {
                                    Row(verticalAlignment = Alignment.CenterVertically) {
                                        Text("SyncFrame Link", color = Color.White, fontSize = 18.sp, fontWeight = FontWeight.Bold)
                                        Spacer(Modifier.width(7.dp))
                                        Box(
                                            modifier = Modifier.clip(RoundedCornerShape(50))
                                                .background(pColor.copy(alpha = 0.28f))
                                                .padding(horizontal = 8.dp, vertical = 2.dp)
                                        ) {
                                            Text("1.0.0", color = Color.White, fontSize = 10.sp, fontWeight = FontWeight.Bold)
                                        }
                                    }
                                    Text(
                                        if (isGlass) (if (isFa) "فراستی گلس (Frosty Glass)" else "Frosty Glass • Synced")
                                        else (if (isFa) "متریال ۳ اکسپرسیو (Material 3)" else "Material 3 Expressive"),
                                        color = pColor, fontSize = 11.sp, fontWeight = FontWeight.Medium
                                    )
                                }
                                Box(
                                    modifier = Modifier
                                        .clip(RoundedCornerShape(50))
                                        .background(cardBg)
                                        .border(1.dp, pColor.copy(alpha = 0.45f), RoundedCornerShape(50))
                                        .clickable {
                                            val nextMode = if (isGlass) "Material3" else "FrostyGlass"
                                            ThemeBridge.apply(this@MainActivity, nextMode, ThemeBridge.primaryHex.value, ThemeBridge.secondaryHex.value, ThemeBridge.language.value, blurLvl, true)
                                        }
                                        .padding(horizontal = 10.dp, vertical = 7.dp)
                                ) {
                                    Text(if (isGlass) "Glass" else "M3", color = Color.White, fontSize = 11.sp, fontWeight = FontWeight.Bold)
                                }
                                Spacer(Modifier.width(6.dp))
                                Box(
                                    modifier = Modifier
                                        .clip(RoundedCornerShape(50))
                                        .background(cardBg)
                                        .border(1.dp, pColor.copy(alpha = 0.35f), RoundedCornerShape(50))
                                        .clickable {
                                            ThemeBridge.apply(this@MainActivity, ThemeBridge.designMode.value, ThemeBridge.primaryHex.value, ThemeBridge.secondaryHex.value, if (isFa) "EN" else "FA", blurLvl, true)
                                        }
                                        .padding(horizontal = 11.dp, vertical = 7.dp)
                                ) {
                                    Text(if (isFa) "EN" else "FA", color = Color.White, fontSize = 11.sp, fontWeight = FontWeight.SemiBold)
                                }
                            }

                            val liveDotColor by animateColorAsState(
                                if (pcOnline) Color(0xFF10B981) else (if (serviceOn) pColor else Color(0xFFEF4444)),
                                tween(240), label = "dot"
                            )
                            val updInfo = stagedApk
                            if (updInfo != null) {
                                GlassOrM3Card(isGlass = isGlass, cardBg = cardBg, radius = cardRadius, primary = pColor, secondary = sColor, highlighted = true) {
                                    Text(
                                        if (isFa) "آپدیت جدید آماده است (${updInfo.versionName})" else "New Update Ready (${updInfo.versionName})",
                                        color = Color.White, fontSize = 14.sp, fontWeight = FontWeight.Bold
                                    )
                                    Text(
                                        if (isFa) "نصب مستقیم روی نسخه فعلی بدون پاک شدن مجوزها" else "1-tap in-place install preserving all granted permissions",
                                        color = Color(0xFFB4BFD4), fontSize = 11.sp
                                    )
                                    JellyActionButton(
                                        text = if (isFa) "نصب فوری آپدیت" else "Install Update Now",
                                        containerColor = Color(0xFF10B981), isGlass = isGlass,
                                        modifier = Modifier.fillMaxWidth(),
                                        onClick = { triggerStagedUpdateInstall() }
                                    )
                                }
                            }

                            Row(
                                modifier = Modifier.fillMaxWidth().clip(RoundedCornerShape(50)).background(cardBg).border(1.dp, pColor.copy(alpha = 0.25f), RoundedCornerShape(50)).padding(4.dp),
                                horizontalArrangement = Arrangement.spacedBy(4.dp)
                            ) {
                                val tabs = if (isFa) listOf("خانه", "ابزارها", "مجوزها", "تنظیمات") else listOf("Home", "Tools", "Perms", "Settings")
                                tabs.forEachIndexed { idx, lbl ->
                                    Box(
                                        modifier = Modifier.weight(1f).clip(RoundedCornerShape(50))
                                            .background(if (activeTab == idx) pColor else Color.Transparent)
                                            .clickable { activeTab = idx }
                                            .padding(vertical = 8.dp),
                                        contentAlignment = Alignment.Center
                                    ) {
                                        Text(lbl, color = Color.White, fontSize = 11.sp, fontWeight = if (activeTab == idx) FontWeight.Bold else FontWeight.Medium)
                                    }
                                }
                            }

                            if (activeTab == 0 || activeTab == 1) {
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

                            if (activeTab == 3) {
                                GlassOrM3Card(isGlass = isGlass, cardBg = cardBg, radius = cardRadius, primary = pColor, secondary = sColor, highlighted = false) {
                                    Text(if (isFa) "تنظیمات SyncFrame Link 1.0.0" else "SyncFrame Link 1.0.0 Settings", color = Color.White, fontSize = 14.sp, fontWeight = FontWeight.Bold)
                                    Text(if (isFa) "رمزنگاری: ECDH-P256 + HKDF-SHA256 + AES-256-GCM\nپورت سرویس: ۵۳۵۶۰ • مجیک موس: UDP ۵۳۵۵۵" else "Encryption: ECDH-P256 + HKDF-SHA256 + AES-256-GCM\nService Port: 53560 • MagicUDP: 53555", color = Color(0xFFB4BFD4), fontSize = 11.sp)
                                }
                            }

                            GlassOrM3Card(
                                isGlass = isGlass, cardBg = cardBg, radius = cardRadius,
                                primary = pColor, secondary = sColor, highlighted = pcOnline
                            ) {
                                Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth()) {
                                    Box(Modifier.size(10.dp).clip(CircleShape).background(liveDotColor))
                                    Spacer(Modifier.width(8.dp))
                                    Text(
                                        if (pcOnline) (if (isFa) "متصل به SyncFrame ویندوز" else "Connected to Windows PC")
                                        else if (serviceOn) (if (isFa) "آماده — در انتظار اتصال ویندوز" else "Waiting for Windows PC")
                                        else (if (isFa) "سرویس متوقف شده" else "Service Stopped"),
                                        color = Color.White, fontSize = 14.sp, fontWeight = FontWeight.Bold,
                                        modifier = Modifier.weight(1f)
                                    )
                                    Box(
                                        modifier = Modifier.clip(RoundedCornerShape(50))
                                            .background(liveDotColor.copy(alpha = 0.22f))
                                            .padding(horizontal = 10.dp, vertical = 3.dp)
                                    ) {
                                        Text(
                                            if (pcOnline) (if (isFa) "متصل" else "CONNECTED")
                                            else if (serviceOn) (if (isFa) "آماده" else "READY")
                                            else (if (isFa) "خاموش" else "OFF"),
                                            color = liveDotColor, fontSize = 10.sp, fontWeight = FontWeight.Bold
                                        )
                                    }
                                }

                                Box(
                                    modifier = Modifier.fillMaxWidth()
                                        .clip(RoundedCornerShape(if (isGlass) 13.dp else 18.dp))
                                        .background(Color(0x44000000))
                                        .padding(horizontal = 14.dp, vertical = 10.dp)
                                ) {
                                    Column {
                                        Text(
                                            if (wifiIp.isNotEmpty()) "$wifiIp : ${SyncFrameLinkService.PORT}" else (if (isFa) "به Wi-Fi متصل شوید" else "Connect to Wi-Fi"),
                                            color = pColor, fontSize = 17.sp, fontWeight = FontWeight.Bold
                                        )
                                        Spacer(Modifier.height(2.dp))
                                        Text(statusTxt, color = Color(0xFFB4BFD4), fontSize = 11.sp)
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
                                            text = if (isFa) "قطع سرویس" else "Disconnect",
                                            containerColor = Color(0xFFDC2626), isGlass = isGlass,
                                            modifier = Modifier.weight(0.75f),
                                            onClick = { stopLinkService() }
                                        )
                                    }
                                }
                            }

                            Text(
                                if (isFa) "مجوزها و سرویس‌های فعال" else "Permissions & Active Capabilities",
                                color = Color(0xFFCBD5E1), fontSize = 13.sp, fontWeight = FontWeight.Bold
                            )

                            PermissionCard(
                                iconType = "camera",
                                title = if (isFa) "دوربین سنسور خام (Camera2 1080p)" else "Raw Sensor Webcam (Camera2 1080p)",
                                subtitle = if (camOk) (if (isFa) "فعال — آماده استریم 720p/1080p و فلاش" else "Active — ready for 720p/1080p & Torch") else (if (isFa) "برای وب‌کم واقعی مجوز دوربین بده" else "Grant camera permission"),
                                granted = camOk, btnText = if (isFa) "فعال‌سازی" else "Grant",
                                isGlass = isGlass, primary = pColor, secondary = sColor, cardBg = cardBg, cardRadius = cardRadius,
                                onClick = { requestCorePermissions() }
                            )

                            PermissionCard(
                                iconType = "files",
                                title = if (isFa) "مدیریت فایل پرسرعت (Drag & Drop)" else "High-Speed Files (Drag & Drop)",
                                subtitle = if (storageOk) (if (isFa) "فعال — بافر ۱ مگابایتی پورت ۵۳۵۶۰" else "Active — 1MB buffered :53560") else (if (isFa) "برای انتقال پرسرعت فایل‌ها فعال کن" else "Enable All Files access"),
                                granted = storageOk, btnText = if (isFa) "تنظیمات" else "Open",
                                isGlass = isGlass, primary = pColor, secondary = sColor, cardBg = cardBg, cardRadius = cardRadius,
                                onClick = { openAllFilesPermission() }
                            )

                            PermissionCard(
                                iconType = "notif",
                                title = if (isFa) "اعلان‌های زنده، OTP و مدیاپلیر" else "Live Notifications, OTP & Media",
                                subtitle = if (notifOk) (if (isFa) "متصل به سرویس اعلان اندروید" else "Connected to Android notifications") else (if (isFa) "دسترسی اعلان را فعال کن" else "Enable notification access"),
                                granted = notifOk, btnText = if (isFa) "تنظیمات" else "Open",
                                isGlass = isGlass, primary = pColor, secondary = sColor, cardBg = cardBg, cardRadius = cardRadius,
                                onClick = { startActivity(Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS)) }
                            )

                            PermissionCard(
                                iconType = "overlay",
                                title = if (isFa) "میزبانی ویجت زنده گوشی (Overlay)" else "Live Phone Widgets (Overlay)",
                                subtitle = if (overlayOk) (if (isFa) "فعال — WidgetHostBridge آماده نمایش و لمس زنده" else "Active — WidgetHostBridge live render & tap ready") else (if (isFa) "برای نمایش زنده ویجت‌های گوشی روی DeX فعال کن" else "Enable Display Over Other Apps for live DeX widgets"),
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
        val rimBrush = if (isGlass) {
            Brush.linearGradient(
                listOf(
                    Color.White.copy(alpha = 0.34f),
                    primary.copy(alpha = if (highlighted) 0.72f else 0.42f),
                    secondary.copy(alpha = 0.32f)
                )
            )
        } else {
            Brush.linearGradient(listOf(primary.copy(alpha = if (highlighted) 0.65f else 0.30f), primary.copy(alpha = 0.25f)))
        }
        Box(
            modifier = Modifier
                .fillMaxWidth()
                .clip(RoundedCornerShape(radius))
                .background(cardBg)
                .border(if (isGlass) 1.2.dp else 1.dp, rimBrush, RoundedCornerShape(radius))
        ) {
            if (isGlass) {
                Box(
                    modifier = Modifier.fillMaxWidth().height(42.dp)
                        .background(Brush.verticalGradient(listOf(Color.White.copy(alpha = 0.10f), Color.Transparent)))
                )
            }
            Column(
                modifier = Modifier.fillMaxWidth().padding(16.dp),
                verticalArrangement = Arrangement.spacedBy(10.dp),
                content = content
            )
        }
    }

    @Composable
    private fun JellyActionButton(text: String, containerColor: Color, isGlass: Boolean, modifier: Modifier, onClick: () -> Unit) {
        val interaction = remember { MutableInteractionSource() }
        val pressed by interaction.collectIsPressedAsState()
        val scale by animateFloatAsState(
            targetValue = if (pressed) (if (isGlass) 0.94f else 0.92f) else 1.0f,
            animationSpec = spring(dampingRatio = if (isGlass) 0.42f else 0.30f, stiffness = if (isGlass) Spring.StiffnessMedium else 460f),
            label = "btnScale"
        )
        val corner by animateDpAsState(
            targetValue = if (isGlass) 50.dp else (if (pressed) 10.dp else 22.dp),
            animationSpec = spring(dampingRatio = 0.45f),
            label = "btnRad"
        )
        Box(
            modifier = modifier
                .scale(scale)
                .clip(RoundedCornerShape(corner))
                .background(if (isGlass) containerColor.copy(alpha = 0.85f) else containerColor)
                .border(if (isGlass) 1.dp else 0.dp, Color.White.copy(alpha = if (isGlass) 0.28f else 0f), RoundedCornerShape(corner))
                .clickable(interactionSource = interaction, indication = null, onClick = onClick)
                .padding(vertical = 11.dp),
            contentAlignment = Alignment.Center
        ) {
            Text(text, color = Color.White, fontSize = 13.sp, fontWeight = FontWeight.SemiBold)
        }
    }

    @Composable
    private fun PermissionCard(
        iconType: String, title: String, subtitle: String, granted: Boolean, btnText: String,
        isGlass: Boolean, primary: Color, secondary: Color, cardBg: Color, cardRadius: Dp,
        onClick: () -> Unit
    ) {
        val interaction = remember { MutableInteractionSource() }
        val pressed by interaction.collectIsPressedAsState()
        val scale by animateFloatAsState(
            if (pressed) 0.97f else 1.0f,
            spring(dampingRatio = if (isGlass) 0.45f else 0.32f),
            label = "cScale"
        )
        val borderBrush = if (isGlass) {
            Brush.linearGradient(listOf(Color.White.copy(alpha = 0.26f), primary.copy(alpha = if (granted) 0.65f else 0.30f), secondary.copy(alpha = 0.24f)))
        } else {
            Brush.linearGradient(listOf(primary.copy(alpha = if (granted) 0.60f else 0.26f), primary.copy(alpha = 0.24f)))
        }

        Row(
            modifier = Modifier
                .fillMaxWidth()
                .scale(scale)
                .clip(RoundedCornerShape(cardRadius))
                .background(cardBg)
                .border(1.dp, borderBrush, RoundedCornerShape(cardRadius))
                .clickable(interactionSource = interaction, indication = null) { if (!granted) onClick() }
                .padding(14.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            Box(
                modifier = Modifier.size(40.dp).clip(RoundedCornerShape(if (isGlass) 13.dp else 18.dp))
                    .background(primary.copy(alpha = if (granted) 0.28f else 0.16f)),
                contentAlignment = Alignment.Center
            ) {
                VectorBadgeIcon(iconType, primary)
            }
            Spacer(Modifier.width(12.dp))
            Column(modifier = Modifier.weight(1f)) {
                Text(title, color = Color.White, fontSize = 13.sp, fontWeight = FontWeight.SemiBold)
                Spacer(Modifier.height(2.dp))
                Text(subtitle, color = Color(0xFF94A3B8), fontSize = 11.sp)
            }
            Spacer(Modifier.width(8.dp))
            if (granted) {
                Box(
                    modifier = Modifier.clip(RoundedCornerShape(50)).background(primary.copy(alpha = 0.24f)).padding(horizontal = 10.dp, vertical = 4.dp)
                ) {
                    Text("✓", color = primary, fontSize = 13.sp, fontWeight = FontWeight.Bold)
                }
            } else {
                Box(
                    modifier = Modifier.clip(RoundedCornerShape(50)).background(primary).clickable(onClick = onClick)
                        .padding(horizontal = 12.dp, vertical = 6.dp)
                ) {
                    Text(btnText, color = Color.White, fontSize = 11.sp, fontWeight = FontWeight.Bold)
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
                    drawLine(tint, Offset(w * 0.3f, h * 0.88f), Offset(w * 0.7f, h * 0.88f), strokeWidth = 2.dp.toPx(), cap = StrokeCap.Round)
                }
                "files" -> {
                    drawRoundRect(color = tint, topLeft = Offset(w * 0.12f, h * 0.24f), size = Size(w * 0.76f, h * 0.58f), cornerRadius = CornerRadius(4.dp.toPx()), style = st)
                    drawLine(tint, Offset(w * 0.16f, h * 0.24f), Offset(w * 0.45f, h * 0.24f), strokeWidth = 2.4.dp.toPx(), cap = StrokeCap.Round)
                }
                "notif" -> {
                    drawCircle(color = tint, radius = w * 0.32f, center = Offset(w * 0.5f, h * 0.45f), style = st)
                    drawLine(tint, Offset(w * 0.32f, h * 0.85f), Offset(w * 0.68f, h * 0.85f), strokeWidth = 2.dp.toPx(), cap = StrokeCap.Round)
                }
                else -> {
                    drawCircle(color = tint, radius = w * 0.36f, center = Offset(w * 0.5f, h * 0.5f), style = st)
                    drawLine(tint, Offset(w * 0.32f, h * 0.5f), Offset(w * 0.68f, h * 0.5f), strokeWidth = 2.dp.toPx(), cap = StrokeCap.Round)
                }
            }
        }
    }

    private fun hasCameraPerm(): Boolean =
        ContextCompat.checkSelfPermission(this, Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED

    private fun hasStoragePerm(): Boolean =
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) Environment.isExternalStorageManager()
        else ContextCompat.checkSelfPermission(this, Manifest.permission.READ_EXTERNAL_STORAGE) == PackageManager.PERMISSION_GRANTED

    private fun hasOverlayPerm(): Boolean =
        Build.VERSION.SDK_INT < Build.VERSION_CODES.M || Settings.canDrawOverlays(this)

    private fun openOverlayPermission() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.M) {
            try { startActivity(Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, Uri.parse("package:$packageName"))) }
            catch (_: Throwable) {}
        }
    }

    private fun hasDndPerm(): Boolean {
        val nm = getSystemService(Context.NOTIFICATION_SERVICE) as? NotificationManager
        return nm?.isNotificationPolicyAccessGranted == true
    }

    private fun requestCorePermissions() {
        val perms = mutableListOf(Manifest.permission.CAMERA)
        if (Build.VERSION.SDK_INT >= 33) { perms.add(Manifest.permission.POST_NOTIFICATIONS); perms.add(Manifest.permission.READ_MEDIA_AUDIO) }
        if (Build.VERSION.SDK_INT < 30) perms.add(Manifest.permission.READ_EXTERNAL_STORAGE)
        permLauncher.launch(perms.toTypedArray())
    }

    private fun openAllFilesPermission() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            try { startActivity(Intent(Settings.ACTION_MANAGE_APP_ALL_FILES_ACCESS_PERMISSION, Uri.parse("package:$packageName"))) }
            catch (_: Throwable) { startActivity(Intent(Settings.ACTION_MANAGE_ALL_FILES_ACCESS_PERMISSION)) }
        }
    }

    private fun startLinkService() { ContextCompat.startForegroundService(this, Intent(this, SyncFrameLinkService::class.java)) }

    private fun stopLinkService() {
        SyncFrameLinkService.lastPcPingMs = 0L
        ThemeBridge.pcConnected.value = false
        stopService(Intent(this, SyncFrameLinkService::class.java))
    }
}
