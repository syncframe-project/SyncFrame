package com.syncframe.link

import android.Manifest
import android.appwidget.AppWidgetHost
import android.appwidget.AppWidgetManager
import android.content.BroadcastReceiver
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.PackageManager
import android.graphics.Color
import android.net.Uri
import android.os.BatteryManager
import android.os.Build
import android.os.Bundle
import android.os.PowerManager
import android.provider.OpenableColumns
import android.provider.Settings
import android.widget.Toast
import androidx.activity.result.contract.ActivityResultContracts
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.core.view.WindowCompat
import com.syncframe.link.ui.PermissionChecklistState
import com.syncframe.link.ui.SyncFrameComposeActions
import com.syncframe.link.ui.SyncFrameComposeApp
import com.syncframe.link.ui.SyncSettingsSnapshot
import java.util.Locale

class MainActivity : ComponentActivity(), SyncFrameComposeActions {

    private var refreshNonce by mutableIntStateOf(0)
    private var isAppResumed by mutableStateOf(true)
    private var isFa: Boolean = false
    private var pendingInstallAfterPerm: Boolean = false
    private var powerSaveReceiverRegistered: Boolean = false
    private val pickFilesToSendLauncher = registerForActivityResult(ActivityResultContracts.OpenMultipleDocuments()) { uris ->
        if (uris.isNullOrEmpty()) return@registerForActivityResult
        sendPickedUrisToPc(uris)
    }
    private val powerSaveReceiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context?, intent: Intent?) {
            runOnUiThread { refreshNonce++ }
        }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)

        WindowCompat.setDecorFitsSystemWindows(window, false)
        @Suppress("DEPRECATION")
        window.statusBarColor = Color.TRANSPARENT
        @Suppress("DEPRECATION")
        window.navigationBarColor = Color.TRANSPARENT

        val prefs = getSharedPreferences(SyncFrameLinkService.PREFS_NAME, MODE_PRIVATE)
        val savedLang = prefs.getString(SyncFrameLinkService.PREF_LANG, null)
        isFa = when (savedLang) {
            "FA" -> true
            "EN" -> false
            else -> Locale.getDefault().language.equals("fa", ignoreCase = true)
        }

        if (!SyncFrameLinkService.isUserDisconnected) {
            val svc = Intent(this, SyncFrameLinkService::class.java).apply { action = SyncFrameLinkService.ACTION_CONNECT }
            try {
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) startForegroundService(svc)
                else startService(svc)
            } catch (_: Throwable) { try { startService(svc) } catch (_: Throwable) {} }
        }

        SyncFrameLinkService.onStateChanged = { runOnUiThread { refreshNonce++ } }
        try {
            registerReceiver(powerSaveReceiver, IntentFilter(PowerManager.ACTION_POWER_SAVE_MODE_CHANGED))
            powerSaveReceiverRegistered = true
        } catch (_: Throwable) {}

        setContent {
            val _tick = refreshNonce
            val settings = readSettingsSnapshot()
            val perms = readPermissionsState()
            SyncFrameComposeApp(settings = settings, perms = perms, isAppResumed = isAppResumed, actions = this)
        }

        handleIncomingUpdateIntent(intent)
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        setIntent(intent)
        handleIncomingUpdateIntent(intent)
    }

    override fun onResume() {
        super.onResume()
        isAppResumed = true
        refreshNonce++
        if (pendingInstallAfterPerm && ApkUpdateHelper.canRequestPackageInstalls(this)) {
            pendingInstallAfterPerm = false
            triggerStagedInPlaceUpdate()
        }
    }

    override fun onPause() {
        isAppResumed = false
        super.onPause()
    }

    override fun onDestroy() {
        if (powerSaveReceiverRegistered) {
            try { unregisterReceiver(powerSaveReceiver) } catch (_: Throwable) {}
            powerSaveReceiverRegistered = false
        }
        if (SyncFrameLinkService.onStateChanged != null) SyncFrameLinkService.onStateChanged = null
        super.onDestroy()
    }

    private fun handleIncomingUpdateIntent(intent: Intent?) {
        if (intent?.getBooleanExtra(ApkUpdateHelper.EXTRA_TRIGGER_UPDATE, false) == true) {
            intent.removeExtra(ApkUpdateHelper.EXTRA_TRIGGER_UPDATE)
            triggerStagedInPlaceUpdate()
        }
    }

    private fun triggerStagedInPlaceUpdate() {
        val info = ApkUpdateHelper.findStagedUpdateApk(this) ?: return
        ApkUpdateHelper.cancelUpdateNotification(this)
        val launched = ApkUpdateHelper.launchInPlaceInstall(this, info.file)
        pendingInstallAfterPerm = !launched
    }

    private fun readSettingsSnapshot(): SyncSettingsSnapshot {
        val prefs = getSharedPreferences(SyncFrameLinkService.PREFS_NAME, MODE_PRIVATE)
        val (batPct, batText) = readBatteryInfo()
        val staged = ApkUpdateHelper.findStagedUpdateApk(this)
        return SyncSettingsSnapshot(
            isFa = isFa,
            themeSkin = ConfigSyncStore.getString(this, "ThemeSkin", "Glass"),
            pureBlackAmoled = prefs.getBoolean("local_pure_black", false),
            autoAmoled = prefs.getBoolean("local_auto_amoled", false),
            powerSavingMode = prefs.getBoolean("local_power_saving", false),
            systemPowerSaveActive = try { (getSystemService(POWER_SERVICE) as? PowerManager)?.isPowerSaveMode == true } catch (_: Throwable) { false },
            dexWallpaper = ConfigSyncStore.getString(this, "DexWallpaper", "dex_wp_logo.png"),
            dexLightMotion = prefs.getBoolean("local_dex_light_motion", true),
            colorSourceMode = prefs.getString("local_color_source", "Cover") ?: "Cover",
            pcLanHost = prefs.getString(SyncFrameLinkService.PREF_PC_LAN_HOST, "") ?: "",
            audioRoute = ConfigSyncStore.getString(this, "AudioRoute", "PC"),
            callAnswerMode = ConfigSyncStore.getString(this, "CallAnswerMode", "Phone"),
            magicInputInDex = ConfigSyncStore.getBool(this, "MagicInputInDex", false),
            sensitiveClipFilter = ConfigSyncStore.getBool(this, "SensitiveClipboardFilter", true),
            autoSleepSec = prefs.getInt(SyncFrameLinkService.PREF_AUTOSLEEP_SEC, 12),
            widgetRefreshSec = prefs.getInt(SyncFrameLinkService.PREF_WIDGET_REFRESH_SEC, 12),
            batterySummary = batText,
            phoneBatteryPct = batPct,
            stagedUpdateVersion = staged?.versionName
        )
    }

    private fun readPermissionsState(): PermissionChecklistState {
        val hasOverlay = Build.VERSION.SDK_INT < Build.VERSION_CODES.M || Settings.canDrawOverlays(this)
        val hasWid = try {
            val awm = AppWidgetManager.getInstance(this)
            val provs = awm.installedProviders
            if (provs.isEmpty()) true else {
                val h = AppWidgetHost(this, 0x5346); val tid = h.allocateAppWidgetId()
                val ok = awm.bindAppWidgetIdIfAllowed(tid, provs[0].provider)
                try { h.deleteAppWidgetId(tid) } catch (_: Throwable) {}
                ok
            }
        } catch (_: Throwable) { false }
        val enabledListeners = Settings.Secure.getString(contentResolver, "enabled_notification_listeners") ?: ""
        val hasMedia = enabledListeners.contains(packageName) || SyncFrameNotificationListener.isBound
        val pm = getSystemService(POWER_SERVICE) as PowerManager
        val hasBat = pm.isIgnoringBatteryOptimizations(packageName)
        val hasPhone = checkSelfPermission(Manifest.permission.READ_PHONE_STATE) == PackageManager.PERMISSION_GRANTED
        val hasAns = Build.VERSION.SDK_INT < Build.VERSION_CODES.O || checkSelfPermission(Manifest.permission.ANSWER_PHONE_CALLS) == PackageManager.PERMISSION_GRANTED
        val hasGallery = CompanionUiHelpers.hasGalleryPermission(this)
        val hasLocalNet = Build.VERSION.SDK_INT < 37 || checkSelfPermission("android.permission.ACCESS_LOCAL_NETWORK") == PackageManager.PERMISSION_GRANTED
        return PermissionChecklistState(hasOverlay, hasWid, hasMedia, hasBat, hasPhone && hasAns, hasGallery, hasLocalNet)
    }

    private fun readBatteryInfo(): Pair<Int, String> {
        return try {
            val bi = registerReceiver(null, IntentFilter(Intent.ACTION_BATTERY_CHANGED))
            val lvl = bi?.getIntExtra(BatteryManager.EXTRA_LEVEL, -1) ?: -1
            val scale = (bi?.getIntExtra(BatteryManager.EXTRA_SCALE, 100) ?: 100).coerceAtLeast(1)
            val pct = if (lvl >= 0) (lvl * 100) / scale else 0
            val tempC = (bi?.getIntExtra(BatteryManager.EXTRA_TEMPERATURE, 0) ?: 0) / 10.0
            val widCnt = SyncFrameLinkService.activeWidgetCount
            val txt = if (isFa) "باتری: $pct% • دما: ${String.format(Locale.US, "%.1f", tempC)}°C • ویجت: $widCnt"
                      else "Battery: $pct% • Temp: ${String.format(Locale.US, "%.1f", tempC)}°C • Widgets: $widCnt"
            pct to txt
        } catch (_: Throwable) {
            100 to (if (isFa) "پل محلی آماده است" else "Local Bridge Ready")
        }
    }

    override fun onConnectToggle() {
        if (SyncFrameLinkService.isConnected) {
            try { startService(Intent(this, SyncFrameLinkService::class.java).apply { action = SyncFrameLinkService.ACTION_DISCONNECT }) } catch (_: Throwable) {}
        } else {
            SyncFrameLinkService.isUserDisconnected = false
            val i = Intent(this, SyncFrameLinkService::class.java).apply { action = SyncFrameLinkService.ACTION_CONNECT }
            try { if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) startForegroundService(i) else startService(i) }
            catch (_: Throwable) { try { startService(i) } catch (_: Throwable) {} }
        }
        refreshNonce++
    }

    override fun onMediaAction(action: String) {
        try {
            startService(Intent(this, SyncFrameLinkService::class.java).apply {
                this.action = SyncFrameLinkService.ACTION_MEDIA_LOCAL
                putExtra(SyncFrameLinkService.EXTRA_MEDIA_ACTION, action)
            })
        } catch (_: Throwable) {}
    }

    override fun onSeekMedia(posMs: Long) = SyncFrameLinkService.seekActiveMedia(posMs)
    override fun onOpenMagicMouse() = startActivity(Intent(this, MagicInputActivity::class.java))
    override fun onLockPc() = SyncFrameLinkService.sendLockPc()
    override fun onTogglePrivacy() = SyncFrameLinkService.sendPrivacyShield(!SyncFrameLinkService.pcPrivacyActive)
    override fun onToggleLaser() = SyncFrameLinkService.sendMagicLaser(!SyncFrameLinkService.isLaserActive)
    override fun onScanDoc() = startActivity(Intent(this, QuickScanActivity::class.java))
    override fun onTriggerStagedUpdate() = triggerStagedInPlaceUpdate()

    override fun onSyncNow() {
        try { startService(Intent(this, SyncFrameLinkService::class.java).apply { action = SyncFrameLinkService.ACTION_SYNC_NOW }) } catch (_: Throwable) {}
    }

    override fun onPushClipboard() {
        try {
            val cm = getSystemService(CLIPBOARD_SERVICE) as ClipboardManager
            val clip = cm.primaryClip
            if (clip != null && SensitiveClipboardFilter.isMarkedSensitive(clip.description)) return
            val txt = if (clip != null && clip.itemCount > 0) clip.getItemAt(0).coerceToText(this)?.toString() ?: "" else ""
            if (txt.isNotEmpty() && !SensitiveClipboardFilter.isSensitiveText(txt)) {
                startService(Intent(this, SyncFrameLinkService::class.java).apply {
                    action = SyncFrameLinkService.ACTION_PUSH_CLIPBOARD
                    putExtra(SyncFrameLinkService.EXTRA_CLIP_TEXT, txt)
                })
            }
        } catch (_: Throwable) {}
    }

    override fun onGrantPermission(key: String) {
        try {
            when (key) {
                "overlay" -> startActivity(Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, Uri.parse("package:$packageName")))
                "widgets" -> {
                    val awm = AppWidgetManager.getInstance(this)
                    val provs = awm.installedProviders
                    if (provs.isNotEmpty()) {
                        val tmpHost = AppWidgetHost(this, 0x5346); val tmpId = tmpHost.allocateAppWidgetId()
                        if (!awm.bindAppWidgetIdIfAllowed(tmpId, provs[0].provider)) {
                            @Suppress("DEPRECATION")
                            startActivityForResult(Intent(AppWidgetManager.ACTION_APPWIDGET_BIND).apply {
                                putExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, tmpId)
                                putExtra(AppWidgetManager.EXTRA_APPWIDGET_PROVIDER, provs[0].provider)
                            }, 305)
                        } else { tmpHost.deleteAppWidgetId(tmpId); refreshNonce++ }
                    }
                }
                "media" -> startActivity(Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS))
                "battery" -> startActivity(Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, Uri.parse("package:$packageName")))
                "calls" -> {
                    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) requestPermissions(arrayOf(Manifest.permission.READ_PHONE_STATE, Manifest.permission.ANSWER_PHONE_CALLS), 204)
                    else requestPermissions(arrayOf(Manifest.permission.READ_PHONE_STATE), 204)
                }
                "gallery" -> {
                    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) requestPermissions(arrayOf(Manifest.permission.READ_MEDIA_IMAGES, Manifest.permission.READ_MEDIA_VIDEO), 206)
                    else requestPermissions(arrayOf(Manifest.permission.READ_EXTERNAL_STORAGE), 206)
                }
                "local_net" -> {
                    if (Build.VERSION.SDK_INT >= 37) requestPermissions(arrayOf("android.permission.ACCESS_LOCAL_NETWORK"), 208)
                    else startActivity(Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:$packageName")))
                }
            }
        } catch (_: Throwable) {}
    }

    override fun onSetSyncedString(key: String, value: String) {
        ConfigSyncStore.setString(this, key, value)
        SyncFrameLinkService.pushConfigSyncNow(this)
        refreshNonce++
    }

    override fun onSetSyncedBool(key: String, value: Boolean) {
        ConfigSyncStore.setBool(this, key, value)
        SyncFrameLinkService.pushConfigSyncNow(this)
        refreshNonce++
    }

    override fun onSetLanguage(isFa: Boolean) {
        this.isFa = isFa
        getSharedPreferences(SyncFrameLinkService.PREFS_NAME, MODE_PRIVATE)
            .edit().putString(SyncFrameLinkService.PREF_LANG, if (isFa) "FA" else "EN").apply()
        refreshNonce++
    }

    override fun onSetAutoSleep(sec: Int) {
        getSharedPreferences(SyncFrameLinkService.PREFS_NAME, MODE_PRIVATE)
            .edit().putInt(SyncFrameLinkService.PREF_AUTOSLEEP_SEC, sec).apply()
        refreshNonce++
    }

    override fun onSetWidgetRate(sec: Int) {
        getSharedPreferences(SyncFrameLinkService.PREFS_NAME, MODE_PRIVATE)
            .edit().putInt(SyncFrameLinkService.PREF_WIDGET_REFRESH_SEC, sec).apply()
        refreshNonce++
    }

    override fun onSetLocalBool(prefKey: String, value: Boolean) {
        getSharedPreferences(SyncFrameLinkService.PREFS_NAME, MODE_PRIVATE)
            .edit().putBoolean(prefKey, value).commit()
        refreshNonce++
    }

    override fun onPickSendFileToPc() {
        try {
            pickFilesToSendLauncher.launch(arrayOf("*/*"))
        } catch (_: Throwable) {}
    }

    override fun onBrowsePcFolder(path: String) {
        SyncFrameLinkService.requestPcDirectoryList(path)
    }

    override fun onDownloadPcFile(item: PcFileItem) {
        if (!SyncFrameLinkService.isConnected) {
            Toast.makeText(this, if (isFa) "ابتدا به SyncFrame کامپیوتر وصل شو" else "Connect to SyncFrame PC first", Toast.LENGTH_SHORT).show()
            return
        }
        Thread {
            val lanHost = getSharedPreferences(SyncFrameLinkService.PREFS_NAME, MODE_PRIVATE)
                .getString(SyncFrameLinkService.PREF_PC_LAN_HOST, "")?.trim() ?: ""
            LinkStateBus.publishTransferProgress(true, "↓ ${item.name}", 0, 0.0)
            val hosts = ArrayList<String>().apply {
                if (lanHost.isNotEmpty() && lanHost != "127.0.0.1") add(lanHost)
                add("127.0.0.1")
            }
            var saved: java.io.File? = null
            for (h in hosts) {
                saved = Stp2TransferClient.downloadPcFileToPhone(item.fullPath, item.name, h, 27190) { pct, mbps ->
                    LinkStateBus.publishTransferProgress(true, "↓ ${item.name}", pct, mbps)
                }
                if (saved != null) break
            }
            LinkStateBus.publishTransferProgress(false, "", 0, 0.0)
            runOnUiThread {
                val msg = if (saved != null) {
                    if (isFa) "✓ ذخیره شد در Downloads/SyncFrame/${saved.name}" else "✓ Saved to Downloads/SyncFrame/${saved.name}"
                } else {
                    if (isFa) "خطا در دانلود فایل از کامپیوتر" else "Could not download file from PC"
                }
                Toast.makeText(this, msg, Toast.LENGTH_LONG).show()
            }
        }.start()
    }

    private fun sendPickedUrisToPc(uris: List<Uri>) {
        if (!SyncFrameLinkService.isConnected) {
            Toast.makeText(this, if (isFa) "ابتدا به SyncFrame کامپیوتر وصل شو" else "Connect to SyncFrame PC first", Toast.LENGTH_SHORT).show()
            return
        }
        Thread {
            val lanHost = getSharedPreferences(SyncFrameLinkService.PREFS_NAME, MODE_PRIVATE)
                .getString(SyncFrameLinkService.PREF_PC_LAN_HOST, "")?.trim() ?: ""
            var sentCount = 0
            for (u in uris) {
                var name = "SyncFrame_File_${System.currentTimeMillis() % 10000}.bin"
                var sz = -1L
                try {
                    contentResolver.query(u, arrayOf(OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE), null, null, null)?.use { c ->
                        if (c.moveToFirst()) {
                            c.getString(0)?.takeIf { it.isNotBlank() }?.let { name = it }
                            if (!c.isNull(1)) sz = c.getLong(1)
                        }
                    }
                } catch (_: Throwable) {}
                val safeName = name.replace(Regex("[\\\\/:*?\"<>|']"), "_")
                val txId = "pk_${Math.abs(safeName.hashCode())}_${sz.coerceAtLeast(0L)}"
                LinkStateBus.publishTransferProgress(true, "↑ $safeName", 0, 0.0)
                val hosts = ArrayList<String>().apply {
                    if (lanHost.isNotEmpty() && lanHost != "127.0.0.1") add(lanHost)
                    add("127.0.0.1")
                }
                var ok = false
                for (h in hosts) {
                    ok = Stp2TransferClient.sendUriResumable(contentResolver, u, safeName, txId, null, h, 27190, sz) { pct, mbps ->
                        LinkStateBus.publishTransferProgress(true, "↑ $safeName", pct, mbps)
                    }
                    if (ok) break
                }
                if (ok) sentCount++
            }
            LinkStateBus.publishTransferProgress(false, "", 0, 0.0)
            runOnUiThread {
                val msg = if (sentCount > 0) {
                    if (isFa) "✓ $sentCount فایل با STP/2 به کامپیوتر ارسال شد!" else "✓ Sent $sentCount file(s) to PC via STP/2!"
                } else {
                    if (isFa) "خطا در ارسال فایل به کامپیوتر" else "Could not send file to PC"
                }
                Toast.makeText(this, msg, Toast.LENGTH_SHORT).show()
            }
        }.start()
    }

    override fun onSetLocalString(prefKey: String, value: String) {
        getSharedPreferences(SyncFrameLinkService.PREFS_NAME, MODE_PRIVATE)
            .edit().putString(prefKey, value).commit()
        refreshNonce++
    }
}
