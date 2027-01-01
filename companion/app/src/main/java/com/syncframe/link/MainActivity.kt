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
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.content.ContextCompat
import kotlinx.coroutines.delay

class MainActivity : ComponentActivity() {
    private val isActivityResumed = mutableStateOf(true)

    override fun onResume() { super.onResume(); isActivityResumed.value = true }
    override fun onPause() { super.onPause(); isActivityResumed.value = false }

    private val permLauncher = registerForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) {
        startLinkService()
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        ThemeBridge.load(this)
        requestCorePermissions()
        startLinkService()

        setContent {
            val isFa = ThemeBridge.language.value != "EN"
            var serviceOn by remember { mutableStateOf(SyncFrameLinkService.isRunning) }
            var wifiIp by remember { mutableStateOf(SyncFrameLinkService.getLocalWifiIp()) }
            var statusTxt by remember { mutableStateOf(SyncFrameLinkService.lastEvent) }
            var notifOk by remember { mutableStateOf(SyncFrameNotificationListener.isConnectedToSystem) }
            var storageOk by remember { mutableStateOf(hasStoragePerm()) }
            var camOk by remember { mutableStateOf(hasCameraPerm()) }
            var dndOk by remember { mutableStateOf(hasDndPerm()) }

            val isGlass = ThemeBridge.designMode.value != "Material3"
            val pColor by animateColorAsState(ThemeBridge.primaryColor.value, tween(380), label = "p")
            val sColor by animateColorAsState(ThemeBridge.secondaryColor.value, tween(380), label = "s")

            LaunchedEffect(isActivityResumed.value) {
                while (isActivityResumed.value) {
                    serviceOn = SyncFrameLinkService.isRunning
                    wifiIp = SyncFrameLinkService.getLocalWifiIp()
                    statusTxt = SyncFrameLinkService.lastEvent
                    notifOk = SyncFrameNotificationListener.isConnectedToSystem
                    storageOk = hasStoragePerm()
                    camOk = hasCameraPerm()
                    dndOk = hasDndPerm()
                    delay(1800)
                }
            }

            val surfaceBg = if (isGlass) Color(0xFF070912) else Color(
                red = 0.075f + pColor.red * 0.045f,
                green = 0.072f + pColor.green * 0.045f,
                blue = 0.095f + pColor.blue * 0.045f,
                alpha = 1.0f
            )
            val cardBg = if (isGlass) Color(
                red = 0.06f + pColor.red * 0.05f,
                green = 0.08f + pColor.green * 0.05f,
                blue = 0.14f + pColor.blue * 0.05f,
                alpha = 0.36f
            ) else Color(
                red = 0.115f + pColor.red * 0.085f,
                green = 0.110f + pColor.green * 0.085f,
                blue = 0.145f + pColor.blue * 0.085f,
                alpha = 1.0f
            )
            val cardRadius = if (isGlass) 20.dp else 28.dp
            val cardBorder = if (isGlass) pColor.copy(alpha = 0.26f) else pColor.copy(alpha = 0.38f)

            CompositionLocalProvider(LocalLayoutDirection provides if (isFa) LayoutDirection.Rtl else LayoutDirection.Ltr) {
                MaterialTheme(colorScheme = darkColorScheme(primary = pColor, secondary = sColor, background = surfaceBg)) {
                    Box(modifier = Modifier.fillMaxSize().background(surfaceBg)) {
                        // Ambient Dual-Tone Monet Glow Orbs (Glass mode signature!)
                        if (isGlass) {
                            Canvas(modifier = Modifier.fillMaxSize()) {
                                drawCircle(
                                    brush = Brush.radialGradient(
                                        colors = listOf(pColor.copy(alpha = 0.26f), Color.Transparent),
                                        center = Offset(size.width * 0.18f, size.height * 0.12f),
                                        radius = size.width * 0.72f
                                    )
                                )
                                drawCircle(
                                    brush = Brush.radialGradient(
                                        colors = listOf(sColor.copy(alpha = 0.22f), Color.Transparent),
                                        center = Offset(size.width * 0.85f, size.height * 0.78f),
                                        radius = size.width * 0.76f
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
                            // TOP BRAND HEADER with Official SyncFrame Logo!
                            Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth()) {
                                Box(
                                    modifier = Modifier
                                        .size(46.dp)
                                        .clip(RoundedCornerShape(14.dp))
                                        .background(Brush.linearGradient(listOf(pColor.copy(alpha = 0.25f), sColor.copy(alpha = 0.25f))))
                                        .border(1.dp, pColor.copy(alpha = 0.55f), RoundedCornerShape(14.dp)),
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
                                        Text("SyncFrame Link", color = Color.White, fontSize = 19.sp, fontWeight = FontWeight.Bold)
                                        Spacer(Modifier.width(8.dp))
                                        Box(
                                            modifier = Modifier.clip(RoundedCornerShape(50))
                                                .background(pColor.copy(alpha = 0.26f))
                                                .padding(horizontal = 8.dp, vertical = 2.dp)
                                        ) {
                                            Text("2.0.9", color = Color.White, fontSize = 10.sp, fontWeight = FontWeight.Bold)
                                        }
                                    }
                                    Text(
                                        if (isGlass) (if (isFa) "پوسته Frosty Glass • سینک رنگ با ویندوز" else "Frosty Glass • Synced with PC")
                                        else (if (isFa) "پوسته Material 3 Expressive" else "Material 3 Expressive"),
                                        color = Color(0xFFB4BFD4), fontSize = 11.sp
                                    )
                                }
                                Box(
                                    modifier = Modifier
                                        .clip(RoundedCornerShape(50))
                                        .background(cardBg)
                                        .border(1.dp, cardBorder, RoundedCornerShape(50))
                                        .clickable { ThemeBridge.apply(this@MainActivity, ThemeBridge.designMode.value, ThemeBridge.primaryHex.value, ThemeBridge.secondaryHex.value, if (isFa) "EN" else "FA", true) }
                                        .padding(horizontal = 13.dp, vertical = 7.dp)
                                ) {
                                    Text(if (isFa) "EN" else "فارسی", color = Color.White, fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                                }
                            }

                            // HERO CONNECTION & DISCONNECT CARD
                            val statusColor by animateColorAsState(if (serviceOn) pColor else Color(0xFFF59E0B), label = "st")
                            Column(
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .clip(RoundedCornerShape(cardRadius))
                                    .background(cardBg)
                                    .border(1.dp, if (serviceOn) statusColor.copy(alpha = 0.50f) else cardBorder, RoundedCornerShape(cardRadius))
                                    .padding(18.dp),
                                verticalArrangement = Arrangement.spacedBy(10.dp)
                            ) {
                                Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth()) {
                                    Box(Modifier.size(10.dp).clip(CircleShape).background(statusColor))
                                    Spacer(Modifier.width(8.dp))
                                    Text(
                                        if (serviceOn) (if (isFa) "آماده اتصال به SyncFrame ویندوز" else "Ready for Windows SyncFrame")
                                        else (if (isFa) "سرویس متوقف شده" else "Companion Service Stopped"),
                                        color = Color.White, fontSize = 14.sp, fontWeight = FontWeight.Bold,
                                        modifier = Modifier.weight(1f)
                                    )
                                    Box(
                                        modifier = Modifier.clip(RoundedCornerShape(50))
                                            .background(statusColor.copy(alpha = 0.22f))
                                            .padding(horizontal = 10.dp, vertical = 3.dp)
                                    ) {
                                        Text(if (serviceOn) "ONLINE" else "OFFLINE", color = statusColor, fontSize = 10.sp, fontWeight = FontWeight.Bold)
                                    }
                                }

                                Box(
                                    modifier = Modifier.fillMaxWidth()
                                        .clip(RoundedCornerShape(14.dp))
                                        .background(Color(0x55000000))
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
                                        containerColor = pColor,
                                        isGlass = isGlass,
                                        modifier = Modifier.weight(1f),
                                        onClick = { startLinkService() }
                                    )
                                    if (serviceOn) {
                                        JellyActionButton(
                                            text = if (isFa) "قطع سرویس" else "Disconnect",
                                            containerColor = Color(0xFFDC2626),
                                            isGlass = isGlass,
                                            modifier = Modifier.weight(0.75f),
                                            onClick = { stopLinkService() }
                                        )
                                    }
                                }
                            }

                            // PERMISSIONS HUB WITH BESPOKE VECTOR ICONS
                            Text(
                                if (isFa) "مجوزها و سرویس‌های فعال" else "Permissions & Active Capabilities",
                                color = Color(0xFFCBD5E1), fontSize = 13.sp, fontWeight = FontWeight.Bold
                            )

                            PermissionCard(
                                iconType = "camera",
                                title = if (isFa) "دوربین سنسور خام (Camera2 H.265)" else "Raw Sensor Webcam (Camera2 H.265)",
                                subtitle = if (camOk) (if (isFa) "فعال — آماده استریم تمیز OBS و Meet" else "Active — ready for OBS & Meet") else (if (isFa) "برای وب‌کم واقعی مجوز دوربین بده" else "Grant camera permission for webcam"),
                                granted = camOk,
                                btnText = if (isFa) "فعال‌سازی" else "Grant",
                                accent = pColor, cardBg = cardBg, cardBorder = cardBorder, cardRadius = cardRadius,
                                onClick = { requestCorePermissions() }
                            )

                            PermissionCard(
                                iconType = "files",
                                title = if (isFa) "مدیریت کامل فایل‌ها (Drag & Drop)" else "All Files Access (Drag & Drop)",
                                subtitle = if (storageOk) (if (isFa) "فعال — انتقال آنی روی پورت ۵۳۵۶۰" else "Active — instant transfer on :53560") else (if (isFa) "برای مرور و کشیدن فایل‌ها فعال کن" else "Enable for instant file explorer"),
                                granted = storageOk,
                                btnText = if (isFa) "تنظیمات" else "Open",
                                accent = pColor, cardBg = cardBg, cardBorder = cardBorder, cardRadius = cardRadius,
                                onClick = { openAllFilesPermission() }
                            )

                            PermissionCard(
                                iconType = "notif",
                                title = if (isFa) "اعلان‌های زنده، کد OTP و مدیاپلیر" else "Live Notifications, OTP & Media",
                                subtitle = if (notifOk) (if (isFa) "متصل به سرویس اعلان اندروید" else "Connected to Android notification stream") else (if (isFa) "دسترسی اعلان را برای نمایش OTP فعال کن" else "Enable notification access for OTP & media"),
                                granted = notifOk,
                                btnText = if (isFa) "تنظیمات" else "Open",
                                accent = pColor, cardBg = cardBg, cardBorder = cardBorder, cardRadius = cardRadius,
                                onClick = { startActivity(Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS)) }
                            )

                            PermissionCard(
                                iconType = "dnd",
                                title = if (isFa) "کنترل حالت سکوت (DND)" else "Do Not Disturb Control",
                                subtitle = if (dndOk) (if (isFa) "فعال — کنترل از Sync Hub ویندوز" else "Active — controllable from Windows") else (if (isFa) "اختیاری برای کلید DND در سینک" else "Optional for Sync Hub DND toggle"),
                                granted = dndOk,
                                btnText = if (isFa) "تنظیمات" else "Open",
                                accent = pColor, cardBg = cardBg, cardBorder = cardBorder, cardRadius = cardRadius,
                                onClick = { startActivity(Intent(Settings.ACTION_NOTIFICATION_POLICY_ACCESS_SETTINGS)) }
                            )
                        }
                    }
                }
            }
        }
    }

    @Composable
    private fun JellyActionButton(text: String, containerColor: Color, isGlass: Boolean, modifier: Modifier, onClick: () -> Unit) {
        val interaction = remember { MutableInteractionSource() }
        val pressed by interaction.collectIsPressedAsState()
        val scale by animateFloatAsState(
            targetValue = if (pressed) 0.94f else 1.0f,
            animationSpec = spring(dampingRatio = 0.42f, stiffness = Spring.StiffnessMedium),
            label = "btnScale"
        )
        Box(
            modifier = modifier
                .scale(scale)
                .clip(RoundedCornerShape(if (isGlass) 50 else if (pressed) 10 else 16))
                .background(containerColor)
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
        accent: Color, cardBg: Color, cardBorder: Color, cardRadius: androidx.compose.ui.unit.Dp,
        onClick: () -> Unit
    ) {
        val interaction = remember { MutableInteractionSource() }
        val pressed by interaction.collectIsPressedAsState()
        val scale by animateFloatAsState(if (pressed) 0.97f else 1.0f, spring(dampingRatio = 0.45f), label = "cScale")

        Row(
            modifier = Modifier
                .fillMaxWidth()
                .scale(scale)
                .clip(RoundedCornerShape(cardRadius))
                .background(cardBg)
                .border(1.dp, if (granted) accent.copy(alpha = 0.55f) else cardBorder, RoundedCornerShape(cardRadius))
                .clickable(interactionSource = interaction, indication = null) { if (!granted) onClick() }
                .padding(14.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            Box(
                modifier = Modifier.size(40.dp).clip(RoundedCornerShape(13.dp))
                    .background(if (granted) accent.copy(alpha = 0.22f) else accent.copy(alpha = 0.20f)),
                contentAlignment = Alignment.Center
            ) {
                VectorBadgeIcon(iconType, if (granted) accent else accent)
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
                    modifier = Modifier.clip(RoundedCornerShape(50)).background(accent.copy(alpha = 0.22f)).padding(horizontal = 10.dp, vertical = 4.dp)
                ) {
                    Text("✓", color = accent, fontSize = 13.sp, fontWeight = FontWeight.Bold)
                }
            } else {
                Box(
                    modifier = Modifier.clip(RoundedCornerShape(50)).background(accent).clickable(onClick = onClick)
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
            val w = size.width
            val h = size.height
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

    private fun hasDndPerm(): Boolean {
        val nm = getSystemService(Context.NOTIFICATION_SERVICE) as? NotificationManager
        return nm?.isNotificationPolicyAccessGranted == true
    }

    private fun requestCorePermissions() {
        val perms = mutableListOf(Manifest.permission.CAMERA)
        if (Build.VERSION.SDK_INT >= 33) perms.add(Manifest.permission.POST_NOTIFICATIONS)
        if (Build.VERSION.SDK_INT < 30) perms.add(Manifest.permission.READ_EXTERNAL_STORAGE)
        permLauncher.launch(perms.toTypedArray())
    }

    private fun openAllFilesPermission() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            try {
                startActivity(Intent(Settings.ACTION_MANAGE_APP_ALL_FILES_ACCESS_PERMISSION, Uri.parse("package:$packageName")))
            } catch (_: Throwable) {
                startActivity(Intent(Settings.ACTION_MANAGE_ALL_FILES_ACCESS_PERMISSION))
            }
        }
    }

    private fun startLinkService() {
        val intent = Intent(this, SyncFrameLinkService::class.java)
        ContextCompat.startForegroundService(this, intent)
    }

    private fun stopLinkService() {
        stopService(Intent(this, SyncFrameLinkService::class.java))
    }
}
