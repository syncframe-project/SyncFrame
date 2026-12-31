package com.syncframe.link

import android.Manifest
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
import androidx.compose.foundation.background
import androidx.compose.foundation.border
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
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.LayoutDirection
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.content.ContextCompat
import kotlinx.coroutines.delay

class MainActivity : ComponentActivity() {

    private val permLauncher = registerForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) {
        startLinkService()
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        requestCorePermissions()
        startLinkService()

        setContent {
            var isFa by remember { mutableStateOf(true) }
            var serviceOn by remember { mutableStateOf(SyncFrameLinkService.isRunning) }
            var wifiIp by remember { mutableStateOf(SyncFrameLinkService.getLocalWifiIp()) }
            var statusTxt by remember { mutableStateOf(SyncFrameLinkService.lastEvent) }
            var notifOk by remember { mutableStateOf(SyncFrameNotificationListener.isConnectedToSystem) }
            var storageOk by remember { mutableStateOf(hasStoragePerm()) }
            var camOk by remember { mutableStateOf(hasCameraPerm()) }

            LaunchedEffect(Unit) {
                while (true) {
                    serviceOn = SyncFrameLinkService.isRunning
                    wifiIp = SyncFrameLinkService.getLocalWifiIp()
                    statusTxt = SyncFrameLinkService.lastEvent
                    notifOk = SyncFrameNotificationListener.isConnectedToSystem
                    storageOk = hasStoragePerm()
                    camOk = hasCameraPerm()
                    delay(1200)
                }
            }

            val bgBrush = Brush.verticalGradient(listOf(Color(0xFF0A0D18), Color(0xFF131126), Color(0xFF090B14)))
            val accent1 = Color(0xFFF72585)
            val accent2 = Color(0xFF7209B7)

            CompositionLocalProvider(LocalLayoutDirection provides if (isFa) LayoutDirection.Rtl else LayoutDirection.Ltr) {
                MaterialTheme(colorScheme = darkColorScheme(primary = accent1, secondary = accent2, background = Color(0xFF0A0D18))) {
                    Column(
                        modifier = Modifier
                            .fillMaxSize()
                            .background(bgBrush)
                            .statusBarsPadding()
                            .navigationBarsPadding()
                            .verticalScroll(rememberScrollState())
                            .padding(20.dp),
                        verticalArrangement = Arrangement.spacedBy(14.dp)
                    ) {
                        // Top Brand Bar
                        Row(verticalAlignment = Alignment.CenterVertically, modifier = Modifier.fillMaxWidth()) {
                            Box(
                                modifier = Modifier.size(44.dp).clip(RoundedCornerShape(14.dp))
                                    .background(Brush.horizontalGradient(listOf(accent1, accent2))),
                                contentAlignment = Alignment.Center
                            ) {
                                Text("◈", color = Color.White, fontSize = 22.sp, fontWeight = FontWeight.Bold)
                            }
                            Spacer(Modifier.width(12.dp))
                            Column(modifier = Modifier.weight(1f)) {
                                Text("SyncFrame Link", color = Color.White, fontSize = 20.sp, fontWeight = FontWeight.Bold)
                                Text("v2.0.7 • Lumina Frame 2.0", color = Color(0xFF94A3B8), fontSize = 12.sp)
                            }
                            OutlinedButton(
                                onClick = { isFa = !isFa },
                                shape = RoundedCornerShape(50),
                                contentPadding = PaddingValues(horizontal = 14.dp, vertical = 6.dp)
                            ) {
                                Text(if (isFa) "EN" else "فارسی", color = Color.White, fontSize = 12.sp)
                            }
                        }

                        // Frosted Status Card
                        val statusColor by animateColorAsState(if (serviceOn) Color(0xFF10B981) else Color(0xFFF59E0B), label = "st")
                        Column(
                            modifier = Modifier.fillMaxWidth()
                                .clip(RoundedCornerShape(22.dp))
                                .background(Color(0x66161B2E))
                                .border(1.dp, statusColor.copy(alpha = 0.55f), RoundedCornerShape(22.dp))
                                .padding(18.dp),
                            verticalArrangement = Arrangement.spacedBy(8.dp)
                        ) {
                            Row(verticalAlignment = Alignment.CenterVertically) {
                                Box(Modifier.size(10.dp).clip(CircleShape).background(statusColor))
                                Spacer(Modifier.width(8.dp))
                                Text(
                                    if (serviceOn) (if (isFa) "سرویس ارتباطی فعال است" else "Companion Server Active")
                                    else (if (isFa) "سرویس متوقف است" else "Server Stopped"),
                                    color = Color.White, fontSize = 15.sp, fontWeight = FontWeight.Bold
                                )
                            }
                            Text(
                                text = if (wifiIp.isNotEmpty()) "$wifiIp : ${SyncFrameLinkService.PORT}" else (if (isFa) "به Wi-Fi متصل شوید" else "Connect to Wi-Fi"),
                                color = Color(0xFF6EE7B7), fontSize = 18.sp, fontWeight = FontWeight.Bold
                            )
                            Text(statusTxt, color = Color(0xFFB4BFD4), fontSize = 12.sp)
                            Button(
                                onClick = { startLinkService() },
                                modifier = Modifier.fillMaxWidth(),
                                shape = RoundedCornerShape(14.dp),
                                colors = ButtonDefaults.buttonColors(containerColor = accent1)
                            ) {
                                Text(if (isFa) "راه‌اندازی مجدد سرویس پس‌زمینه" else "Restart Background Service", color = Color.White)
                            }
                        }

                        // Permissions Hub (Camera2 Webcam + All Files + Live Notifications)
                        Text(
                            if (isFa) "مجوزهای کلیدی SyncFrame 2.0" else "Core SyncFrame 2.0 Permissions",
                            color = Color(0xFFCBD5E1), fontSize = 13.sp, fontWeight = FontWeight.Bold
                        )

                        PermissionRow(
                            title = if (isFa) "دوربین (وب‌کم واقعی Camera2 H.265)" else "Camera (Raw Camera2 H.265 Webcam)",
                            granted = camOk,
                            btnText = if (isFa) "فعال‌سازی" else "Grant",
                            onClick = { requestCorePermissions() }
                        )

                        PermissionRow(
                            title = if (isFa) "فایل‌ها (فایل‌اکسپلورر فوری و Drag & Drop)" else "All Files (Instant File Explorer & Drag-Drop)",
                            granted = storageOk,
                            btnText = if (isFa) "تنظیمات" else "Open",
                            onClick = { openAllFilesPermission() }
                        )

                        PermissionRow(
                            title = if (isFa) "اعلان‌ها و مدیا (OTP فوری و کنترل موزیک)" else "Notifications & Media (Live OTP & Player)",
                            granted = notifOk,
                            btnText = if (isFa) "تنظیمات" else "Open",
                            onClick = { startActivity(Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS)) }
                        )

                        PermissionRow(
                            title = if (isFa) "حالت سکوت (DND)" else "Do Not Disturb Access",
                            granted = false,
                            btnText = if (isFa) "تنظیمات" else "Open",
                            onClick = { startActivity(Intent(Settings.ACTION_NOTIFICATION_POLICY_ACCESS_SETTINGS)) }
                        )
                    }
                }
            }
        }
    }

    @Composable
    private fun PermissionRow(title: String, granted: Boolean, btnText: String, onClick: () -> Unit) {
        Row(
            modifier = Modifier.fillMaxWidth()
                .clip(RoundedCornerShape(16.dp))
                .background(Color(0x5514192A))
                .border(1.dp, if (granted) Color(0x6610B981) else Color(0x22FFFFFF), RoundedCornerShape(16.dp))
                .padding(horizontal = 14.dp, vertical = 12.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            Text(if (granted) "✓" else "•", color = if (granted) Color(0xFF34D399) else Color(0xFFF59E0B), fontSize = 18.sp, fontWeight = FontWeight.Bold)
            Spacer(Modifier.width(10.dp))
            Text(title, color = Color.White, fontSize = 13.sp, modifier = Modifier.weight(1f))
            if (!granted) {
                Button(
                    onClick = onClick,
                    shape = RoundedCornerShape(50),
                    contentPadding = PaddingValues(horizontal = 14.dp, vertical = 4.dp)
                ) {
                    Text(btnText, fontSize = 12.sp)
                }
            }
        }
    }

    private fun hasCameraPerm(): Boolean =
        ContextCompat.checkSelfPermission(this, Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED

    private fun hasStoragePerm(): Boolean =
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) Environment.isExternalStorageManager()
        else ContextCompat.checkSelfPermission(this, Manifest.permission.READ_EXTERNAL_STORAGE) == PackageManager.PERMISSION_GRANTED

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
}
