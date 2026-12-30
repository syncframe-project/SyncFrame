package com.syncframe.link

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.BroadcastReceiver
import android.content.ClipboardManager
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.ServiceInfo
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.drawable.BitmapDrawable
import android.graphics.drawable.Drawable
import android.media.AudioAttributes
import android.media.AudioManager
import android.media.Ringtone
import android.media.RingtoneManager
import android.os.BatteryManager
import android.telecom.TelecomManager
import android.telephony.TelephonyManager
import android.media.MediaMetadata
import android.media.session.MediaController
import android.media.session.MediaSessionManager
import android.media.session.PlaybackState
import android.os.Build
import android.os.FileObserver
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.os.PowerManager
import android.os.SystemClock
import android.content.ContentUris
import android.provider.MediaStore
import android.util.Size
import android.provider.Settings
import android.webkit.MimeTypeMap
import androidx.core.content.FileProvider
import java.io.File
import android.util.Base64
import android.view.KeyEvent
import org.json.JSONArray
import org.json.JSONObject
import java.io.BufferedReader
import java.io.ByteArrayOutputStream
import java.io.InputStreamReader
import java.io.PrintWriter
import java.net.Socket
import java.util.concurrent.Executors
import java.util.concurrent.atomic.AtomicBoolean

class SyncFrameLinkService : Service() {

    companion object {
        const val ACTION_CONNECT = "com.syncframe.link.ACTION_CONNECT"
        const val ACTION_DISCONNECT = "com.syncframe.link.ACTION_DISCONNECT"
        const val ACTION_PC_STOP = "com.syncframe.link.ACTION_PC_STOP"
        const val ACTION_SYNC_NOW = "com.syncframe.link.ACTION_SYNC_NOW"
        const val ACTION_PUSH_CLIPBOARD = "com.syncframe.link.ACTION_PUSH_CLIPBOARD"
        const val ACTION_MEDIA_LOCAL = "com.syncframe.link.ACTION_MEDIA_LOCAL"
        const val EXTRA_MEDIA_ACTION = "media_action"
        const val EXTRA_CLIP_TEXT = "clip_text"

        const val PREFS_NAME = "syncframe_link_prefs"
        const val PREF_LANG = "lang"
        const val PREF_PC_LAN_HOST = "pc_lan_host"
        const val PREF_LAST_MEDIA_PKG = "last_media_pkg"
        const val CUSTOM_WALLPAPER_FILE = "custom_dex_wallpaper.jpg"
        @Volatile var activePcLanIp: String = ""
        @Volatile var activeUdpMagicPort: Int = 27191
        private val udpMagicSeq = java.util.concurrent.atomic.AtomicLong(0L)
        private val udpMagicSocket: java.net.DatagramSocket? by lazy { try { java.net.DatagramSocket() } catch (_: Throwable) { null } }
        @Volatile var customWallpaperRevision: Int = 0
        @Volatile var syncedDexWallpaperKey: String = "DEFAULT"
        const val PREF_AUTOSLEEP_SEC = "autosleep_sec"
        const val PREF_WIDGET_REFRESH_SEC = "widget_refresh_sec"

        @Volatile var isConnected: Boolean = false
        @Volatile private var activeInstance: SyncFrameLinkService? = null

        private fun trySendUdpMagic(obj: JSONObject): Boolean {
            val host = activePcLanIp.trim()
            if (host.isEmpty() || host == "127.0.0.1") return false
            val sock = udpMagicSocket ?: return false
            return try {
                obj.put("seq", udpMagicSeq.incrementAndGet())
                val bytes = obj.toString().toByteArray(Charsets.UTF_8)
                val pkt = java.net.DatagramPacket(bytes, bytes.size, java.net.InetAddress.getByName(host), activeUdpMagicPort)
                sock.send(pkt)
                true
            } catch (_: Throwable) { false }
        }

        fun sendMagicMove(dx: Double, dy: Double) {
            val svc = activeInstance ?: return
            if (!isConnected) return
            val obj = JSONObject().put("type", "magic_input").put("kind", "move").put("dx", dx).put("dy", dy)
            svc.ioPool.execute { if (!trySendUdpMagic(obj)) svc.sendJson(obj) }
        }

        fun sendMagicClick(button: String, action: String) {
            val svc = activeInstance ?: return
            if (!isConnected) return
            svc.sendJson(JSONObject().put("type", "magic_input").put("kind", "click").put("button", button).put("action", action))
        }

        fun sendMagicScroll(dy: Int, dx: Int) {
            val svc = activeInstance ?: return
            if (!isConnected) return
            svc.sendJson(JSONObject().put("type", "magic_input").put("kind", "scroll").put("dy", dy).put("dx", dx))
        }

        fun sendMagicShortcut(name: String) {
            val svc = activeInstance ?: return
            if (!isConnected) return
            svc.sendJson(JSONObject().put("type", "magic_input").put("kind", "shortcut").put("name", name))
        }

        fun sendMagicText(text: String) {
            val svc = activeInstance ?: return
            if (!isConnected || text.isEmpty()) return
            svc.sendJson(JSONObject().put("type", "magic_input").put("kind", "text").put("text", text))
        }

        fun sendMagicQuat(qx: Double, qy: Double, qz: Double, qw: Double, tsMs: Long = System.currentTimeMillis()) {
            val svc = activeInstance ?: return
            if (!isConnected) return
            val obj = JSONObject().put("type", "magic_input").put("kind", "quat").put("qx", qx).put("qy", qy).put("qz", qz).put("qw", qw).put("ts", tsMs)
            svc.ioPool.execute { if (!trySendUdpMagic(obj)) svc.sendJson(obj) }
        }

        fun sendMagicCalStart() {
            val svc = activeInstance ?: return
            if (!isConnected) return
            svc.sendJson(JSONObject().put("type", "magic_input").put("kind", "cal_start"))
        }

        fun sendMagicCalCancel() {
            val svc = activeInstance ?: return
            if (!isConnected) return
            svc.sendJson(JSONObject().put("type", "magic_input").put("kind", "cal_cancel"))
        }

        fun sendMagicCalRecenter(qx: Double, qy: Double, qz: Double, qw: Double) {
            val svc = activeInstance ?: return
            if (!isConnected) return
            svc.sendJson(JSONObject().put("type", "magic_input").put("kind", "cal_recenter").put("qx", qx).put("qy", qy).put("qz", qz).put("qw", qw))
        }

        fun sendMagicCalToggle(enabled: Boolean) {
            val svc = activeInstance ?: return
            if (!isConnected) return
            svc.sendJson(JSONObject().put("type", "magic_input").put("kind", "cal_toggle").put("active", enabled))
        }

        fun sendMagicCalCapture(qx: Double, qy: Double, qz: Double, qw: Double) {
            val svc = activeInstance ?: return
            if (!isConnected) return
            svc.sendJson(JSONObject().put("type", "magic_input").put("kind", "cal_capture").put("qx", qx).put("qy", qy).put("qz", qz).put("qw", qw))
        }

        @Volatile var isLaserActive: Boolean = false

        fun sendMagicLaser(active: Boolean) {
            isLaserActive = active
            LinkStateBus.publishLaserState(active)
            val svc = activeInstance ?: return
            if (!isConnected) return
            svc.sendJson(JSONObject().put("type", "magic_input").put("kind", "laser").put("active", active))
        }

        fun requestPcDirectoryList(path: String) {
            val svc = activeInstance ?: return
            if (!isConnected) return
            LinkStateBus.publishPcDirLoading(true)
            svc.sendJson(JSONObject().put("type", "pc_list_dir").put("path", path))
        }

        fun sendLockPc() {
            val svc = activeInstance ?: return
            if (!isConnected) return
            svc.sendJson(JSONObject().put("type", "lock_pc"))
        }

        fun sendShareFilePullToPc(displayName: String, remotePath: String, sizeBytes: Long): Boolean {
            val svc = activeInstance ?: return false
            if (!isConnected) return false
            svc.sendJson(JSONObject().apply {
                put("type", "share_to_pc")
                put("kind", "file_pull")
                put("name", displayName)
                put("remote_path", remotePath)
                put("size", sizeBytes)
            })
            return true
        }

        fun seekActiveMedia(posMs: Long) {
            val svc = activeInstance ?: return
            activeMediaPosMs = posMs.coerceAtLeast(0L)
            svc.ioPool.execute {
                try {
                    val c = svc.getPrimaryMediaController() ?: return@execute
                    c.transportControls.seekTo(posMs.coerceAtLeast(0L))
                    Thread.sleep(150)
                    svc.pushActiveMediaState(forceArt = false)
                } catch (_: Throwable) {}
            }
        }

        fun queueScanForPc(fileName: String, dataB64: String): Boolean {
            if (isConnected && sendShareToPc("file", fileName, dataB64)) return true
            synchronized(pendingScanLock) {
                pendingScanName = fileName
                pendingScanB64 = dataB64
            }
            return true
        }

        fun exportActiveGcmKey(): ByteArray? = activeInstance?.cryptoSession?.exportGcmKeyCopy()

        fun sendPrivacyShield(active: Boolean) {
            val svc = activeInstance ?: return
            if (!isConnected) return
            pcPrivacyActive = active
            lastManualPrivacyToggleMs = System.currentTimeMillis()
            svc.sendJson(JSONObject().put("type", "privacy_shield").put("active", active))
            // CRITICAL FIX: Publish to LinkStateBus StateFlow immediately (0ms UI update, zero telemetry delay!)
            svc.notifyUi()
        }

        fun pushConfigSyncNow(ctx: Context) {
            val svc = activeInstance ?: return
            if (!isConnected) return
            svc.sendJson(JSONObject().put("type", "config_patch").put("immediate", true).put("entries", ConfigSyncStore.buildEntriesJson(ctx)))
        }

        fun sendShareToPc(kind: String, textOrName: String, dataB64: String): Boolean {
            val svc = activeInstance ?: return false
            if (!isConnected) return false
            val obj = JSONObject().apply {
                put("type", "share_to_pc")
                put("kind", kind)
                if (kind == "file") {
                    put("name", textOrName)
                    put("data", dataB64)
                } else {
                    put("text", textOrName)
                }
            }
            svc.sendJson(obj)
            return true
        }
        @Volatile var isUserDisconnected: Boolean = false
        @Volatile var activeWidgetCount: Int = 0
        @Volatile var configSyncRevision: Int = 0
        @Volatile var pcRamPct: Int = -1
        @Volatile var pcBatPct: Int = -1
        @Volatile var pcOnAc: Boolean = true
        @Volatile var pcPrivacyActive: Boolean = false
        @Volatile var lastManualPrivacyToggleMs: Long = 0L
        @Volatile var activeMediaTitle: String = ""
        @Volatile var activeMediaArtist: String = ""
        @Volatile var isMediaPlaying: Boolean = false
        @Volatile var activeMediaPosMs: Long = 0L
        @Volatile var activeMediaDurMs: Long = 0L
        @Volatile var activeMediaArtBytes: ByteArray? = null
        @Volatile var activeMediaAccentColor: Int = Color.parseColor("#38BDF8")
        private val pendingScanLock = Any()
        private var pendingScanName: String? = null
        private var pendingScanB64: String? = null
        @Volatile var connectedSinceMs: Long = 0L
        @Volatile var lastHeartbeatMs: Long = 0L
        @Volatile var onStateChanged: (() -> Unit)? = null

        private const val PORT = 27189
        private const val CH_STATUS = "syncframe_link_status"
        private const val CH_ALERT = "syncframe_link_alert"

        fun stopFromPc(context: Context) {
            val inst = activeInstance
            if (inst != null) {
                inst.performSafeDisconnect("PC session closed", notifyPc = false)
            } else {
                isConnected = false
                try { context.stopService(Intent(context, SyncFrameLinkService::class.java)) } catch (_: Throwable) {}
                LinkStateBus.publishFromService(
                    connected = false,
                    encrypted = false,
                    peerFp = "",
                    sasCode = "",
                    widgetCount = 0,
                    pcRam = -1,
                    pcBat = -1,
                    pcAc = true,
                    pcPrivacy = false,
                    mTitle = activeMediaTitle,
                    mArtist = activeMediaArtist,
                    mPlaying = isMediaPlaying,
                    mPosMs = activeMediaPosMs,
                    mDurMs = activeMediaDurMs,
                    mArtBytes = activeMediaArtBytes,
                    accent = activeMediaAccentColor,
                    cfgRev = configSyncRevision
                )
                try { onStateChanged?.invoke() } catch (_: Throwable) {}
            }
        }
    }

    private val running = AtomicBoolean(true)
    @Volatile private var everConnectedInRun = false
    @Volatile private var activeSocket: Socket? = null
    private val mainHandler = Handler(Looper.getMainLooper())
    private val ioPool = Executors.newFixedThreadPool(3)
    private val sendExecutor = Executors.newSingleThreadExecutor()
    private val writeLock = Any()
    @Volatile private var writer: PrintWriter? = null
    private lateinit var widgetBridge: WidgetHostBridge

    private var lastArtTrackKey: String = ""
    private var lastMediaJsonSig: String = ""
    private var lastSentVol: Int = -1
    private var volumeReceiverRegistered: Boolean = false
    private var telemetryReceiverRegistered: Boolean = false
    private var lastPushedBatSig: String = ""
    private var lastPushedNotifsHash: Int = 0
    private var activeFindRingtone: Ringtone? = null
    private var sharedDropObserver: FileObserver? = null
    private var lastObservedDropName: String = ""
    private var lastObservedDropMs: Long = 0L
    private val cryptoSession = SyncFrameCryptoSession()
    private var sessionWakeLock: PowerManager.WakeLock? = null

    private val volumeReceiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context?, intent: Intent?) {
            if (!isConnected) return
            try {
                val am = getSystemService(AUDIO_SERVICE) as AudioManager
                val cur = am.getStreamVolume(AudioManager.STREAM_MUSIC)
                val max = am.getStreamMaxVolume(AudioManager.STREAM_MUSIC).coerceAtLeast(1)
                if (cur != lastSentVol) {
                    lastSentVol = cur
                    ioPool.execute {
                        sendJson(JSONObject().apply {
                            put("type", "phone_volume_changed")
                            put("level", cur)
                            put("max", max)
                        })
                    }
                }
            } catch (_: Throwable) {}
        }
    }

    override fun onCreate() {
        super.onCreate()
        activeInstance = this
        running.set(true)
        isUserDisconnected = false
        createChannels()
        try {
            val notif = buildStatusNotification(false)
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE) {
                startForeground(101, notif, ServiceInfo.FOREGROUND_SERVICE_TYPE_DATA_SYNC)
            } else {
                startForeground(101, notif)
            }
        } catch (_: Throwable) {}
        widgetBridge = WidgetHostBridge(this) { json -> sendJson(json) }
        widgetBridge.start()
        try {
            val f = IntentFilter("android.media.VOLUME_CHANGED_ACTION")
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                registerReceiver(volumeReceiver, f, RECEIVER_NOT_EXPORTED)
            } else {
                registerReceiver(volumeReceiver, f)
            }
            volumeReceiverRegistered = true
        } catch (_: Throwable) {}
        Thread({ connectLoop() }, "SF-ConnectLoop").apply { isDaemon = true }.start()
        Thread({ mediaAndWidgetLoop() }, "SF-MediaWidgetLoop").apply { isDaemon = true }.start()
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        when (intent?.action) {
            ACTION_DISCONNECT -> {
                performSafeDisconnect("User disconnected safely from phone", notifyPc = true)
                return START_NOT_STICKY
            }
            ACTION_PC_STOP -> {
                performSafeDisconnect("PC session closed", notifyPc = false)
                return START_NOT_STICKY
            }
            ACTION_SYNC_NOW -> {
                if (isConnected) {
                    ioPool.execute {
                        pushExactAppIconsCatalog()
                        widgetBridge.streamInstalledWidgetsInBatches()
                        widgetBridge.refreshAllFrames()
                        pushActiveMediaState(forceArt = true)
                    }
                }
            }
            ACTION_PUSH_CLIPBOARD -> {
                val explicit = intent.getStringExtra(EXTRA_CLIP_TEXT)
                pushPhoneClipboardToPc(explicit)
            }
            ACTION_MEDIA_LOCAL -> {
                val act = intent.getStringExtra(EXTRA_MEDIA_ACTION) ?: "play_pause"
                ioPool.execute {
                    executeMediaControl(act)
                    try { Thread.sleep(200) } catch (_: Throwable) {}
                    pushActiveMediaState(forceArt = false)
                }
            }
            ACTION_CONNECT, null -> {
                running.set(true)
                isUserDisconnected = false
                notifyUi()
                updateStatusNotification(isConnected)
            }
        }
        return START_NOT_STICKY
    }

    private fun pushPhoneClipboardToPc(explicitText: String?) {
        if (!isConnected) return
        val txt = explicitText ?: try {
            val cm = getSystemService(CLIPBOARD_SERVICE) as ClipboardManager
            val clip = cm.primaryClip
            if (clip != null && SensitiveClipboardFilter.isMarkedSensitive(clip.description)) return
            clip?.takeIf { it.itemCount > 0 }?.getItemAt(0)?.coerceToText(this)?.toString()
        } catch (_: Throwable) { null }
        if (!txt.isNullOrEmpty() && !SensitiveClipboardFilter.isSensitiveText(txt)) {
            sendJson(JSONObject().apply {
                put("type", "phone_clipboard")
                put("text", txt.take(32000))
            })
        }
    }

    fun performSafeDisconnect(reason: String, notifyPc: Boolean) {
        if (!running.getAndSet(false) && isUserDisconnected) return
        isUserDisconnected = true
        isConnected = false
        activeWidgetCount = 0
        activeMediaTitle = ""
        activeMediaArtist = ""
        isMediaPlaying = false
        connectedSinceMs = 0L
        notifyUi()

        Thread {
            if (notifyPc) {
                try {
                    sendJsonNow(JSONObject().put("type", "client_disconnect").put("reason", reason))
                    Thread.sleep(160)
                } catch (_: Throwable) {}
            }
            try { activeSocket?.close() } catch (_: Throwable) {}
            activeSocket = null
            synchronized(writeLock) { writer = null }

            mainHandler.post {
                if (notifyPc) postConnectionAlert("SyncFrame Disconnected", "Safely disconnected from your PC.")
                try {
                    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.N) stopForeground(STOP_FOREGROUND_REMOVE)
                    else @Suppress("DEPRECATION") stopForeground(true)
                } catch (_: Throwable) {}
                try {
                    val nm = getSystemService(NOTIFICATION_SERVICE) as NotificationManager
                    nm.cancel(101)
                } catch (_: Throwable) {}
                stopSelf()
            }
        }.apply { isDaemon = true }.start()
    }

    private fun createChannels() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            val nm = getSystemService(NOTIFICATION_SERVICE) as NotificationManager
            nm.createNotificationChannel(
                NotificationChannel(CH_STATUS, "SyncFrame Connection Status", NotificationManager.IMPORTANCE_LOW).apply {
                    setShowBadge(false)
                }
            )
            nm.createNotificationChannel(
                NotificationChannel(CH_ALERT, "SyncFrame Connection Alerts", NotificationManager.IMPORTANCE_DEFAULT)
            )
        }
    }

    private fun buildStatusNotification(connected: Boolean): Notification {
        val openPi = PendingIntent.getActivity(
            this, 0,
            Intent(this, MainActivity::class.java),
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
        )
        val discPi = PendingIntent.getService(
            this, 1,
            Intent(this, SyncFrameLinkService::class.java).apply { action = ACTION_DISCONNECT },
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
        )
        val syncPi = PendingIntent.getService(
            this, 2,
            Intent(this, SyncFrameLinkService::class.java).apply { action = ACTION_SYNC_NOW },
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
        )

        val b = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            Notification.Builder(this, CH_STATUS)
        } else {
            @Suppress("DEPRECATION") Notification.Builder(this)
        }

        b.setSmallIcon(R.drawable.ic_stat_syncframe)
            .setColor(Color.parseColor("#38BDF8"))
            .setContentIntent(openPi)
            .setOngoing(true)

        if (connected) {
            val mediaHint = if (activeMediaTitle.isNotEmpty()) " • ♪ ${activeMediaTitle.take(24)}" else ""
            b.setContentTitle("SyncFrame Connected to PC")
                .setContentText("Live icons, widgets & media bridge active$mediaHint")
            @Suppress("DEPRECATION")
            b.addAction(0, "Sync Now", syncPi)
            @Suppress("DEPRECATION")
            b.addAction(0, "Disconnect", discPi)
        } else {
            b.setContentTitle("SyncFrame Link Ready")
                .setContentText(if (isUserDisconnected) "Disconnected by user" else "Waiting for SyncFrame PC...")
        }
        return b.build()
    }

    private fun updateStatusNotification(connected: Boolean) {
        try {
            val nm = getSystemService(NOTIFICATION_SERVICE) as NotificationManager
            nm.notify(101, buildStatusNotification(connected))
        } catch (_: Throwable) {}
    }

    private fun postConnectionAlert(title: String, body: String) {
        try {
            val nm = getSystemService(NOTIFICATION_SERVICE) as NotificationManager
            val b = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                Notification.Builder(this, CH_ALERT)
            } else {
                @Suppress("DEPRECATION") Notification.Builder(this)
            }
            val n = b.setSmallIcon(R.drawable.ic_stat_syncframe)
                .setColor(Color.parseColor("#38BDF8"))
                .setContentTitle(title)
                .setContentText(body)
                .setAutoCancel(true)
                .build()
            nm.notify(102, n)
        } catch (_: Throwable) {}
    }

    private fun notifyUi() {
        try {
            LinkStateBus.publishFromService(
                connected = isConnected,
                encrypted = cryptoSession.isEstablished,
                peerFp = cryptoSession.peerFingerprint,
                sasCode = cryptoSession.sixDigitSas,
                widgetCount = activeWidgetCount,
                pcRam = pcRamPct,
                pcBat = pcBatPct,
                pcAc = pcOnAc,
                pcPrivacy = pcPrivacyActive,
                mTitle = activeMediaTitle,
                mArtist = activeMediaArtist,
                mPlaying = isMediaPlaying,
                mPosMs = activeMediaPosMs,
                mDurMs = activeMediaDurMs,
                mArtBytes = activeMediaArtBytes,
                accent = activeMediaAccentColor,
                cfgRev = configSyncRevision,
                wpRev = customWallpaperRevision,
                wpKey = syncedDexWallpaperKey
            )
        } catch (_: Throwable) {}
        try { onStateChanged?.invoke() } catch (_: Throwable) {}
    }

    private fun hasNotificationListenerPerm(): Boolean {
        val enabled = Settings.Secure.getString(contentResolver, "enabled_notification_listeners") ?: ""
        return enabled.contains(packageName) || SyncFrameNotificationListener.isBound
    }

    private fun getAutoSleepSeconds(): Int {
        return try {
            getSharedPreferences(PREFS_NAME, MODE_PRIVATE).getInt(PREF_AUTOSLEEP_SEC, 12).coerceIn(12, 120)
        } catch (_: Throwable) { 12 }
    }

    private fun getWidgetRefreshTicks(): Int {
        return try {
            val sec = getSharedPreferences(PREFS_NAME, MODE_PRIVATE).getInt(PREF_WIDGET_REFRESH_SEC, 12).coerceIn(4, 30)
            maxOf(3, sec)
        } catch (_: Throwable) { 12 }
    }

    private fun connectLoop() {
        var failedRetriesAfterDrop = 0
        while (running.get() && !isUserDisconnected) {
            var sock: Socket? = null
            try {
                val savedLanHost = getSharedPreferences(PREFS_NAME, MODE_PRIVATE).getString(PREF_PC_LAN_HOST, "")?.trim() ?: ""
                val candidates = ArrayList<String>().apply {
                    add("127.0.0.1")
                    if (savedLanHost.isNotEmpty() && savedLanHost != "127.0.0.1") add(savedLanHost)
                }
                for (hostCandidate in candidates) {
                    try {
                        val s = Socket()
                        s.tcpNoDelay = true
                        s.connect(java.net.InetSocketAddress(hostCandidate, PORT), 1400)
                        sock = s
                        break
                    } catch (_: Throwable) {
                        sock = null
                    }
                }
                if (sock == null) throw java.io.IOException("Bridge unreachable on 127.0.0.1 or LAN")
                sock.tcpNoDelay = true
                sock.soTimeout = 16000
                activeSocket = sock
                synchronized(writeLock) {
                    writer = PrintWriter(sock.getOutputStream(), true)
                }
                isConnected = true
                everConnectedInRun = true
                connectedSinceMs = System.currentTimeMillis()
                lastHeartbeatMs = connectedSinceMs
                failedRetriesAfterDrop = 0
                lastArtTrackKey = ""
                lastMediaJsonSig = ""
                acquireSessionWakeLock()
                activeInstance = this
                registerTelemetryAndCallReceiver()
                startSharedDropObserver()
                SyncFrameNotificationListener.onChangedCallback = {
                    if (isConnected) ioPool.execute { pushActiveNotificationsSnapshot(force = false) }
                }
                updateStatusNotification(true)
                notifyUi()

                val verCode = try {
                    val pi = packageManager.getPackageInfo(packageName, 0)
                    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) pi.longVersionCode.toInt()
                    else @Suppress("DEPRECATION") pi.versionCode
                } catch (_: Throwable) { 23 }
                cryptoSession.regenerate()
                sendJson(JSONObject().apply {
                    put("type", "hello")
                    put("version", "0.5.1")
                    put("ecdh_pub", cryptoSession.getLocalPublicKeyBase64())
                    put("version_code", verCode)
                    put("media_perm", hasNotificationListenerPerm())
                    put("overlay_perm", widgetBridge.hasOverlayPermission())
                    put("widget_perm", widgetBridge.canBindAnyWidget())
                    put("gallery_perm", CompanionUiHelpers.hasGalleryPermission(applicationContext))
                })

                val reader = BufferedReader(InputStreamReader(sock.getInputStream()))
                while (running.get() && !isUserDisconnected) {
                    val line = reader.readLine() ?: break
                    handleCommand(line)
                }
            } catch (_: Throwable) {
            } finally {
                val wasConn = isConnected
                isConnected = false
                connectedSinceMs = 0L
                activeSocket = null
                synchronized(writeLock) {
                    writer = null
                    cryptoSession.regenerate()
                }
                try { sock?.close() } catch (_: Throwable) {}
                releaseSessionWakeLock()
                SyncFrameNotificationListener.onChangedCallback = null
                stopFindMyPhoneRing()
                stopSharedDropObserver()
                unregisterTelemetryAndCallReceiver()
                resetAudioScoSilently()
                if (wasConn) {
                    updateStatusNotification(false)
                    notifyUi()
                }
            }

            if (!running.get() || isUserDisconnected) break

            if (everConnectedInRun) {
                failedRetriesAfterDrop++
                val maxRetries = maxOf(5, getAutoSleepSeconds() / 2)
                if (failedRetriesAfterDrop >= maxRetries) {
                    performSafeDisconnect("PC connection ended (auto-sleep)", notifyPc = false)
                    break
                }
            }
            try { Thread.sleep(2200) } catch (_: Throwable) {}
        }
    }

    private fun mediaAndWidgetLoop() {
        var tick = 0
        while (running.get()) {
            try {
                Thread.sleep(1100)
                if (!isConnected) continue
                tick++
                activeWidgetCount = widgetBridge.activeWidgetCount
                pushActiveMediaState(forceArt = false)
                val refreshEvery = getWidgetRefreshTicks()
                if (tick % refreshEvery == 0 && activeWidgetCount > 0) {
                    widgetBridge.refreshAllFrames()
                }
            } catch (_: Throwable) {}
        }
    }

    private fun dispatchMediaKeyFallback(keyCode: Int) {
        try {
            val am = getSystemService(AUDIO_SERVICE) as AudioManager
            val now = SystemClock.uptimeMillis()
            am.dispatchMediaKeyEvent(KeyEvent(now, now, KeyEvent.ACTION_DOWN, keyCode, 0))
            am.dispatchMediaKeyEvent(KeyEvent(now, now + 20, KeyEvent.ACTION_UP, keyCode, 0))
        } catch (_: Throwable) {}
    }

    private fun executeMediaControl(act: String) {
        val c = getPrimaryMediaController()
        if (c != null) {
            when (act) {
                "play" -> c.transportControls.play()
                "pause" -> c.transportControls.pause()
                "next" -> c.transportControls.skipToNext()
                "prev" -> c.transportControls.skipToPrevious()
                else -> {
                    val playing = c.playbackState?.state == PlaybackState.STATE_PLAYING
                    if (playing) c.transportControls.pause() else c.transportControls.play()
                }
            }
        } else {
            val keyCode = when (act) {
                "play" -> KeyEvent.KEYCODE_MEDIA_PLAY
                "pause" -> KeyEvent.KEYCODE_MEDIA_PAUSE
                "next" -> KeyEvent.KEYCODE_MEDIA_NEXT
                "prev" -> KeyEvent.KEYCODE_MEDIA_PREVIOUS
                else -> KeyEvent.KEYCODE_MEDIA_PLAY_PAUSE
            }
            val lastPkg = getSharedPreferences(PREFS_NAME, MODE_PRIVATE).getString(PREF_LAST_MEDIA_PKG, "")?.trim() ?: ""
            if (lastPkg.isNotEmpty() && (act == "play" || act == "play_pause")) {
                try {
                    val now = System.currentTimeMillis()
                    sendBroadcast(Intent(Intent.ACTION_MEDIA_BUTTON).apply {
                        setPackage(lastPkg)
                        putExtra(Intent.EXTRA_KEY_EVENT, KeyEvent(now, now, KeyEvent.ACTION_DOWN, keyCode, 0))
                    })
                    sendBroadcast(Intent(Intent.ACTION_MEDIA_BUTTON).apply {
                        setPackage(lastPkg)
                        putExtra(Intent.EXTRA_KEY_EVENT, KeyEvent(now, now + 20, KeyEvent.ACTION_UP, keyCode, 0))
                    })
                    return
                } catch (_: Throwable) {}
            }
            dispatchMediaKeyFallback(keyCode)
        }
    }

    private fun handleCommand(rawLine: String) {
        try {
            val obj = JSONObject(rawLine)
            when (obj.optString("type")) {
                "enc_gcm" -> {
                    val dec = cryptoSession.decryptGcmFrame(obj.optString("data", ""), "ctrl")
                    if (!dec.isNullOrEmpty()) handleCommand(dec)
                }
                "enc_frame" -> {
                    val dec = cryptoSession.decryptFrame(obj.optString("data", ""))
                    if (!dec.isNullOrEmpty()) handleCommand(dec)
                }
                "pc_dir_list" -> {
                    val path = obj.optString("path", "")
                    val parent = obj.optString("parent", "")
                    val arr = obj.optJSONArray("items")
                    val list = ArrayList<PcFileItem>()
                    if (arr != null) {
                        for (i in 0 until arr.length()) {
                            val it = arr.optJSONObject(i) ?: continue
                            list.add(
                                PcFileItem(
                                    name = it.optString("name", ""),
                                    fullPath = it.optString("path", ""),
                                    isDir = it.optBoolean("is_dir", false),
                                    sizeBytes = it.optLong("size", 0L)
                                )
                            )
                        }
                    }
                    LinkStateBus.publishPcDirList(path, parent, list)
                }
                "pc_clipboard" -> {
                    val clipTxt = obj.optString("text", "")
                    if (clipTxt.isNotEmpty() && !SensitiveClipboardFilter.isSensitiveText(clipTxt)) {
                        mainHandler.post {
                            try {
                                val cm = getSystemService(CLIPBOARD_SERVICE) as? android.content.ClipboardManager
                                cm?.setPrimaryClip(android.content.ClipData.newPlainText("SyncFrame PC", clipTxt))
                            } catch (_: Throwable) {}
                        }
                    }
                }
                "dex_wallpaper_sync" -> {
                    val mode = obj.optString("mode", "preset")
                    val key = obj.optString("key", "DEFAULT")
                    val customFile = java.io.File(filesDir, CUSTOM_WALLPAPER_FILE)
                    if (mode == "custom") {
                        val b64 = obj.optString("img", "")
                        if (b64.length > 64) {
                            try {
                                val bytes = android.util.Base64.decode(b64, android.util.Base64.DEFAULT)
                                customFile.writeBytes(bytes)
                                syncedDexWallpaperKey = "CUSTOM"
                                customWallpaperRevision++
                                ConfigSyncStore.setString(applicationContext, "DexWallpaper", "CUSTOM")
                                notifyUi()
                            } catch (_: Throwable) {}
                        }
                    } else {
                        try { if (customFile.exists()) customFile.delete() } catch (_: Throwable) {}
                        syncedDexWallpaperKey = key
                        customWallpaperRevision++
                        ConfigSyncStore.setString(applicationContext, "DexWallpaper", key)
                        notifyUi()
                    }
                }
                "sec_handshake" -> {
                    val peerPub = obj.optString("ecdh_pub", "")
                    val protoVer = obj.optInt("proto_ver", 1)
                    val pcLan = obj.optString("pc_lan_ip", "").trim()
                    val udpP = obj.optInt("udp_magic_port", 27191)
                    if (pcLan.isNotEmpty() && pcLan != "127.0.0.1") {
                        activePcLanIp = pcLan
                        activeUdpMagicPort = udpP
                        getSharedPreferences(PREFS_NAME, MODE_PRIVATE).edit().putString(PREF_PC_LAN_HOST, pcLan).apply()
                    }
                    if (peerPub.isNotEmpty()) {
                        val established = cryptoSession.establishWithPeerBase64(peerPub, preferGcm = protoVer >= 2, salt = if (protoVer >= 2) "SyncFrame-Bridge-v5" else "SyncFrame-Bridge-v4")
                        notifyUi()
                        if (established) {
                            ioPool.execute {
                                sendJson(JSONObject()
                                    .put("type", "config_sync_hello")
                                    .put("now_ms", System.currentTimeMillis())
                                    .put("entries", ConfigSyncStore.buildEntriesJson(applicationContext)))
                                pushPhoneMonetPalette()
                                pushActiveNotificationsSnapshot(force = true)
                                pushActiveMediaState(forceArt = true)
                                flushPendingScanIfAny()
                            }
                        }
                    }
                }
                "pong" -> {
                    lastHeartbeatMs = System.currentTimeMillis()
                }
                "ping" -> {
                    lastHeartbeatMs = System.currentTimeMillis()
                    val pong = JSONObject().put("type", "pong")
                    if (obj.has("ts")) pong.put("ts", obj.optLong("ts"))
                    sendJson(pong)
                }
                "prompt_apk_update" -> {
                    val verLabel = obj.optString("version", "")
                    val staged = ApkUpdateHelper.findStagedUpdateApk(this)
                    ApkUpdateHelper.postUpdateReadyNotification(this, staged?.versionName ?: verLabel)
                    notifyUi()
                }
                "pc_disconnect" -> {
                    performSafeDisconnect("PC disconnected cleanly", notifyPc = false)
                }
                "get_apps_icons" -> ioPool.execute {
                    val skipSet = HashSet<String>()
                    val arr = obj.optJSONArray("known_pkgs")
                    if (arr != null) {
                        for (i in 0 until arr.length()) {
                            val p = arr.optString(i)
                            if (p.isNotEmpty()) skipSet.add(p)
                        }
                    }
                    pushExactAppIconsCatalog(skipSet)
                }
                "get_widgets" -> ioPool.execute { widgetBridge.streamInstalledWidgetsInBatches() }
                "get_media" -> ioPool.execute { pushActiveMediaState(forceArt = true) }
                "bind_widget" -> {
                    widgetBridge.bindWidget(
                        obj.optInt("widget_id"),
                        obj.optString("provider"),
                        obj.optInt("width", 280),
                        obj.optInt("height", 160)
                    )
                    mainHandler.postDelayed({ activeWidgetCount = widgetBridge.activeWidgetCount; notifyUi() }, 300)
                }
                "refresh_widget" -> widgetBridge.refreshWidget(obj.optInt("widget_id"))
                "unbind_widget" -> {
                    widgetBridge.unbindWidget(obj.optInt("widget_id"))
                    mainHandler.postDelayed({ activeWidgetCount = widgetBridge.activeWidgetCount; notifyUi() }, 200)
                }
                "widget_tap" -> widgetBridge.dispatchTap(
                    obj.optInt("widget_id"),
                    obj.optDouble("x", 0.5),
                    obj.optDouble("y", 0.5)
                )
                "media_seek" -> {
                    val posMs = obj.optLong("pos_ms", 0L).coerceAtLeast(0L)
                    getPrimaryMediaController()?.transportControls?.seekTo(posMs)
                    ioPool.execute {
                        try { Thread.sleep(160) } catch (_: Throwable) {}
                        pushActiveMediaState(forceArt = false)
                    }
                }
                "dismiss_notification" -> {
                    val key = obj.optString("key", "")
                    if (key.isNotEmpty()) {
                        SyncFrameNotificationListener.dismissByKey(key)
                        ioPool.execute {
                            try { Thread.sleep(160) } catch (_: Throwable) {}
                            pushActiveNotificationsSnapshot(force = true)
                        }
                    }
                }
                "reply_notification" -> {
                    val key = obj.optString("key", "")
                    val txt = obj.optString("text", "")
                    if (key.isNotEmpty() && txt.isNotEmpty()) {
                        SyncFrameNotificationListener.replyByKey(key, txt)
                    }
                }
                "find_my_phone" -> {
                    if (obj.optBoolean("active", true)) startFindMyPhoneRing() else stopFindMyPhoneRing()
                }
                "get_thumbs_batch" -> {
                    val arr = obj.optJSONArray("paths")
                    if (arr != null && arr.length() > 0) {
                        val paths = ArrayList<String>()
                        for (i in 0 until minOf(24, arr.length())) {
                            val p = arr.optString(i)
                            if (p.isNotEmpty()) paths.add(p)
                        }
                        ioPool.execute { sendThumbnailsBatch(paths) }
                    }
                }
                "get_recent_photos" -> {
                    val maxCnt = obj.optInt("max", 20).coerceIn(6, 36)
                    ioPool.execute { sendRecentPhotos(maxCnt) }
                }
                "config_sync_hello", "config_patch" -> {
                    val entries = obj.optJSONObject("entries")
                    val isImm = (obj.optString("type") == "config_patch") || obj.optBoolean("immediate", false)
                    if (entries != null) {
                        val merged = ConfigSyncStore.mergeIncoming(applicationContext, entries, immediatePatch = isImm)
                        if (merged > 0) {
                            configSyncRevision++
                            notifyUi()
                        }
                    }
                }
                "privacy_shield_state" -> {
                    pcPrivacyActive = obj.optBoolean("active", false)
                    lastManualPrivacyToggleMs = 0L
                    notifyUi()
                }
                "pc_telemetry" -> {
                    pcRamPct = obj.optInt("ram_pct", -1)
                    pcBatPct = obj.optInt("bat_pct", -1)
                    pcOnAc = obj.optBoolean("on_ac", true)
                    // Do not let an in-flight stale telemetry packet revert a manual tap within 2.5s!
                    if (System.currentTimeMillis() - lastManualPrivacyToggleMs > 2500L) {
                        pcPrivacyActive = obj.optBoolean("privacy", false)
                    }
                    notifyUi()
                }
                "start_doc_scan" -> {
                    mainHandler.post {
                        try {
                            val scanIntent = Intent(applicationContext, QuickScanActivity::class.java).apply {
                                addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
                            }
                            startActivity(scanIntent)
                        } catch (_: Throwable) {}
                    }
                }
                "share_file_to_app" -> {
                    val remotePath = obj.optString("path", "")
                    val targetPkg = obj.optString("target_pkg", "")
                    if (remotePath.isNotEmpty()) {
                        ioPool.execute { sharePhoneFileToApp(remotePath, targetPkg) }
                    }
                }
                "call_control" -> {
                    executeCallControl(obj.optString("action", "answer"), obj.optString("route", "Phone"))
                }
                "media_control" -> {
                    executeMediaControl(obj.optString("action"))
                    ioPool.execute {
                        try { Thread.sleep(220) } catch (_: Throwable) {}
                        pushActiveMediaState(forceArt = true)
                    }
                }
                "set_volume" -> {
                    try {
                        val am = getSystemService(AUDIO_SERVICE) as AudioManager
                        val maxV = am.getStreamMaxVolume(AudioManager.STREAM_MUSIC)
                        val lv = obj.optInt("level", 5).coerceIn(0, maxV)
                        lastSentVol = lv
                        am.setStreamVolume(AudioManager.STREAM_MUSIC, lv, 0)
                    } catch (_: Throwable) {}
                }
            }
        } catch (_: Throwable) {}
    }

    private fun getPrimaryMediaController(): MediaController? {
        return try {
            val msm = getSystemService(MEDIA_SESSION_SERVICE) as MediaSessionManager
            val comp = ComponentName(this, SyncFrameNotificationListener::class.java)
            val list = msm.getActiveSessions(comp)
            if (list.isEmpty()) return null
            list.firstOrNull { it.playbackState?.state == PlaybackState.STATE_PLAYING } ?: list.firstOrNull()
        } catch (_: Throwable) {
            null
        }
    }

    private fun pushActiveMediaState(forceArt: Boolean) {
        val c = getPrimaryMediaController() ?: return
        try {
            val pkg = c.packageName?.trim() ?: ""
            if (pkg.isNotEmpty() && pkg != packageName) {
                getSharedPreferences(PREFS_NAME, MODE_PRIVATE).edit().putString(PREF_LAST_MEDIA_PKG, pkg).apply()
            }
        } catch (_: Throwable) {}
        try {
            val meta = c.metadata ?: return
            val st = c.playbackState
            val title = meta.getString(MediaMetadata.METADATA_KEY_TITLE)
                ?: meta.getString(MediaMetadata.METADATA_KEY_DISPLAY_TITLE)
                ?: return
            val artist = meta.getString(MediaMetadata.METADATA_KEY_ARTIST)
                ?: meta.getString(MediaMetadata.METADATA_KEY_ALBUM_ARTIST)
                ?: meta.getString(MediaMetadata.METADATA_KEY_DISPLAY_SUBTITLE)
                ?: ""
            val durMs = meta.getLong(MediaMetadata.METADATA_KEY_DURATION).coerceAtLeast(0L)
            val posMs = (st?.position ?: 0L).coerceAtLeast(0L)
            val playing = (st?.state == PlaybackState.STATE_PLAYING)
            val canSeek = ((st?.actions ?: 0L) and PlaybackState.ACTION_SEEK_TO) != 0L

            val posChanged = kotlin.math.abs(activeMediaPosMs - posMs) >= 1200L || activeMediaDurMs != durMs
            activeMediaPosMs = posMs
            activeMediaDurMs = durMs
            if (activeMediaTitle != title || activeMediaArtist != artist || isMediaPlaying != playing || posChanged) {
                activeMediaTitle = title
                activeMediaArtist = artist
                isMediaPlaying = playing
                notifyUi()
            }

            val trackKey = "${c.packageName}|$title|$artist"
            val needArt = forceArt || (trackKey != lastArtTrackKey)
            val sig = "$trackKey|$playing|${posMs / 1000}|$durMs|$needArt"
            if (!needArt && sig == lastMediaJsonSig) return
            lastMediaJsonSig = sig

            val msg = JSONObject().apply {
                put("type", "media_state")
                put("active", true)
                put("playing", playing)
                put("title", title)
                put("artist", artist)
                put("pkg", c.packageName ?: "")
                put("pos_ms", posMs)
                put("dur_ms", durMs)
                put("can_seek", canSeek)
            }

            if (needArt) {
                val bmp: Bitmap? = meta.getBitmap(MediaMetadata.METADATA_KEY_ALBUM_ART)
                    ?: meta.getBitmap(MediaMetadata.METADATA_KEY_ART)
                    ?: meta.getBitmap(MediaMetadata.METADATA_KEY_DISPLAY_ICON)
                if (bmp != null) {
                    val artB64 = compressArtworkBase64(bmp, 320)
                    if (artB64 != null) {
                        msg.put("art", artB64)
                        lastArtTrackKey = trackKey
                        try {
                            activeMediaArtBytes = Base64.decode(artB64, Base64.DEFAULT)
                            activeMediaAccentColor = CompanionUiHelpers.extractVibrantAccent(bmp)
                            notifyUi()
                        } catch (_: Throwable) {}
                    }
                }
            }
            sendJson(msg)
        } catch (_: Throwable) {}
    }

    private fun compressArtworkBase64(src: Bitmap, maxDim: Int): String? {
        return try {
            if (src.isRecycled || src.width <= 0 || src.height <= 0) return null
            val scale = minOf(maxDim.toFloat() / src.width.toFloat(), maxDim.toFloat() / src.height.toFloat(), 1.0f)
            val w = (src.width * scale).toInt().coerceAtLeast(64)
            val h = (src.height * scale).toInt().coerceAtLeast(64)
            val scaled = if (scale < 0.99f) Bitmap.createScaledBitmap(src, w, h, true) else src
            try {
                val out = ByteArrayOutputStream()
                scaled.compress(Bitmap.CompressFormat.JPEG, 86, out)
                Base64.encodeToString(out.toByteArray(), Base64.NO_WRAP)
            } finally {
                if (scaled !== src) scaled.recycle()
            }
        } catch (_: Throwable) {
            null
        }
    }

    private fun pushPhoneMonetPalette() {
        try {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                val c = getColor(android.R.color.system_accent1_500)
                val hex = String.format("#%06X", 0xFFFFFF and c)
                sendJson(JSONObject().apply {
                    put("type", "monet_palette")
                    put("primary_hex", hex)
                })
            }
        } catch (_: Throwable) {}
    }

    private fun pushExactAppIconsCatalog(skipCachedPkgs: Set<String> = emptySet()) {
        try {
            val pm = packageManager
            val mainIntent = Intent(Intent.ACTION_MAIN, null).addCategory(Intent.CATEGORY_LAUNCHER)
            val resolved = pm.queryIntentActivities(mainIntent, 0)
            val batch = JSONArray()
            val seen = HashSet<String>()

            for (ri in resolved) {
                if (!running.get() || !isConnected) break
                val pkg = ri.activityInfo?.packageName ?: continue
                if (skipCachedPkgs.contains(pkg)) continue
                if (!seen.add(pkg)) continue
                val label = ri.loadLabel(pm)?.toString() ?: pkg
                val iconDrawable = try { ri.loadIcon(pm) } catch (_: Throwable) { null } ?: continue
                val pngB64 = drawableToPngBase64(iconDrawable, 96) ?: continue

                batch.put(JSONObject().apply {
                    put("pkg", pkg)
                    put("label", label)
                    put("icon", pngB64)
                })

                if (batch.length() >= 20) {
                    sendJson(JSONObject().put("type", "apps_icons").put("apps", batch))
                    while (batch.length() > 0) batch.remove(0)
                }
            }
            if (batch.length() > 0) {
                sendJson(JSONObject().put("type", "apps_icons").put("apps", batch))
            }
        } catch (_: Throwable) {}
    }

    private fun drawableToPngBase64(drawable: Drawable, sizePx: Int): String? {
        var createdBmp: Bitmap? = null
        return try {
            val bmp = if (drawable is BitmapDrawable && drawable.bitmap != null && !drawable.bitmap.isRecycled &&
                drawable.bitmap.width <= sizePx && drawable.bitmap.height <= sizePx
            ) {
                drawable.bitmap
            } else {
                val b = Bitmap.createBitmap(sizePx, sizePx, Bitmap.Config.ARGB_8888)
                createdBmp = b
                val c = Canvas(b)
                drawable.setBounds(0, 0, sizePx, sizePx)
                drawable.draw(c)
                b
            }
            val out = ByteArrayOutputStream()
            bmp.compress(Bitmap.CompressFormat.PNG, 90, out)
            Base64.encodeToString(out.toByteArray(), Base64.NO_WRAP)
        } catch (_: Throwable) {
            null
        } finally {
            try { createdBmp?.recycle() } catch (_: Throwable) {}
        }
    }

    private fun sendJsonNow(json: JSONObject) {
        val text = json.toString()
        synchronized(writeLock) {
            try { writer?.println(text) } catch (_: Throwable) {}
        }
    }

    private fun sendJson(json: JSONObject) {
        val msgType = json.optString("type", "")
        val rawText = json.toString()
        try {
            if (!sendExecutor.isShutdown) {
                sendExecutor.execute {
                    synchronized(writeLock) {
                        val wireText = if (cryptoSession.isEstablished && msgType != "hello" && msgType != "sec_handshake" && msgType != "ping" && msgType != "pong") {
                            if (cryptoSession.useGcmMode) {
                                val enc = cryptoSession.encryptGcmFrame(rawText, "ctrl")
                                if (enc != null) JSONObject().put("type", "enc_gcm").put("data", enc).toString() else rawText
                            } else {
                                val enc = cryptoSession.encryptFrame(rawText)
                                if (enc != null) JSONObject().put("type", "enc_frame").put("data", enc).toString() else rawText
                            }
                        } else rawText
                        try { writer?.println(wireText) } catch (_: Throwable) {}
                    }
                }
            }
        } catch (_: Throwable) {}
    }

    override fun onBind(intent: Intent?): IBinder? = null

    private fun acquireSessionWakeLock() {
        try {
            if (sessionWakeLock?.isHeld == true) return
            val pm = getSystemService(POWER_SERVICE) as PowerManager
            // Strictly PARTIAL_WAKE_LOCK (CPU/Wi-Fi bridge only — NEVER keeps physical screen lit!)
            sessionWakeLock = pm.newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "SyncFrameLink::ActiveBridge").apply {
                setReferenceCounted(false)
                acquire(15L * 60L * 1000L)
            }
        } catch (_: Throwable) {}
    }

    private fun releaseSessionWakeLock() {
        try {
            if (sessionWakeLock?.isHeld == true) sessionWakeLock?.release()
        } catch (_: Throwable) {}
        sessionWakeLock = null
    }

    private val telemetryAndCallReceiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context?, intent: Intent?) {
            if (!isConnected || intent == null) return
            when (intent.action) {
                Intent.ACTION_BATTERY_CHANGED -> {
                    val lvl = intent.getIntExtra(BatteryManager.EXTRA_LEVEL, -1)
                    val scale = intent.getIntExtra(BatteryManager.EXTRA_SCALE, 100).coerceAtLeast(1)
                    val pct = if (lvl >= 0) (lvl * 100) / scale else 0
                    val tempC = intent.getIntExtra(BatteryManager.EXTRA_TEMPERATURE, 0) / 10.0
                    val volt = intent.getIntExtra(BatteryManager.EXTRA_VOLTAGE, 0)
                    val plugged = intent.getIntExtra(BatteryManager.EXTRA_PLUGGED, 0)
                    val src = when (plugged) {
                        BatteryManager.BATTERY_PLUGGED_AC -> "AC"
                        BatteryManager.BATTERY_PLUGGED_USB -> "USB"
                        BatteryManager.BATTERY_PLUGGED_WIRELESS -> "Wireless"
                        else -> "Battery"
                    }
                    val sig = "$pct|$src|${tempC.toInt()}"
                    if (sig != lastPushedBatSig) {
                        lastPushedBatSig = sig
                        sendJson(JSONObject().apply {
                            put("type", "telemetry_push")
                            put("level", pct)
                            put("temp_c", tempC)
                            put("voltage_mv", volt)
                            put("source", src)
                            put("charging", plugged != 0)
                        })
                    }
                }
                TelephonyManager.ACTION_PHONE_STATE_CHANGED -> {
                    val st = intent.getStringExtra(TelephonyManager.EXTRA_STATE) ?: "IDLE"
                    @Suppress("DEPRECATION")
                    val num = intent.getStringExtra(TelephonyManager.EXTRA_INCOMING_NUMBER) ?: ""
                    val am = getSystemService(AUDIO_SERVICE) as? AudioManager
                    @Suppress("DEPRECATION")
                    val btOn = am?.isBluetoothScoOn == true
                    sendJson(JSONObject().apply {
                        put("type", "call_state")
                        put("state", st)
                        put("number", num)
                        put("caller", num)
                        put("bt_hfp", btOn)
                    })
                }
            }
        }
    }

    private fun registerTelemetryAndCallReceiver() {
        if (telemetryReceiverRegistered) return
        try {
            val f = IntentFilter().apply {
                addAction(Intent.ACTION_BATTERY_CHANGED)
                addAction(TelephonyManager.ACTION_PHONE_STATE_CHANGED)
            }
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                registerReceiver(telemetryAndCallReceiver, f, RECEIVER_NOT_EXPORTED)
            } else {
                registerReceiver(telemetryAndCallReceiver, f)
            }
            telemetryReceiverRegistered = true
        } catch (_: Throwable) {}
    }

    private fun unregisterTelemetryAndCallReceiver() {
        if (!telemetryReceiverRegistered) return
        try { unregisterReceiver(telemetryAndCallReceiver) } catch (_: Throwable) {}
        telemetryReceiverRegistered = false
        lastPushedBatSig = ""
    }

    @android.annotation.SuppressLint("MissingPermission")
    @Suppress("DEPRECATION")
    private fun executeCallControl(action: String, route: String) {
        try {
            val tm = getSystemService(TELECOM_SERVICE) as? TelecomManager
            val am = getSystemService(AUDIO_SERVICE) as? AudioManager
            when (action.lowercase()) {
                "answer" -> {
                    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                        try { tm?.acceptRingingCall() } catch (_: SecurityException) {}
                    }
                    if (am != null) {
                        if (route.equals("PC", ignoreCase = true)) {
                            am.isSpeakerphoneOn = false
                            try { am.startBluetoothSco(); am.isBluetoothScoOn = true } catch (_: Throwable) {}
                        } else {
                            try { am.isBluetoothScoOn = false; am.stopBluetoothSco() } catch (_: Throwable) {}
                        }
                    }
                }
                "decline" -> {
                    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) {
                        try { tm?.endCall() } catch (_: SecurityException) {}
                    }
                }
                "silence" -> {
                    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.M) {
                        try { tm?.silenceRinger() } catch (_: SecurityException) {}
                    }
                }
            }
        } catch (_: Throwable) {}
    }

    @Suppress("DEPRECATION")
    private fun resetAudioScoSilently() {
        try {
            val am = getSystemService(AUDIO_SERVICE) as? AudioManager
            if (am != null && am.isBluetoothScoOn) {
                am.isBluetoothScoOn = false
                am.stopBluetoothSco()
            }
        } catch (_: Throwable) {}
    }

    private fun pushActiveNotificationsSnapshot(force: Boolean) {
        if (!isConnected || !SyncFrameNotificationListener.isBound) return
        try {
            val arr = SyncFrameNotificationListener.collectActiveNotificationsJson()
            val h = arr.toString().hashCode()
            if (!force && h == lastPushedNotifsHash) return
            lastPushedNotifsHash = h
            sendJson(JSONObject().apply {
                put("type", "notifications_push")
                put("items", arr)
            })
        } catch (_: Throwable) {}
    }

    private fun startFindMyPhoneRing() {
        mainHandler.post {
            try {
                stopFindMyPhoneRing()
                val uri = RingtoneManager.getDefaultUri(RingtoneManager.TYPE_ALARM)
                    ?: RingtoneManager.getDefaultUri(RingtoneManager.TYPE_RINGTONE)
                val rt = RingtoneManager.getRingtone(applicationContext, uri)
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) {
                    rt.isLooping = true
                }
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.LOLLIPOP) {
                    rt.audioAttributes = AudioAttributes.Builder()
                        .setUsage(AudioAttributes.USAGE_ALARM)
                        .setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION)
                        .build()
                }
                rt.play()
                activeFindRingtone = rt
                mainHandler.postDelayed({ stopFindMyPhoneRing() }, 10000L)
            } catch (_: Throwable) {}
        }
    }

    private fun encodeTinyThumbBase64(file: File, targetSize: Int = 96): String? {
        return try {
            if (!file.exists() || !file.isFile || !file.canRead()) return null
            val opts = BitmapFactory.Options().apply { inJustDecodeBounds = true }
            BitmapFactory.decodeFile(file.absolutePath, opts)
            if (opts.outWidth <= 0 || opts.outHeight <= 0) return null
            var sample = 1
            val minDim = minOf(opts.outWidth, opts.outHeight)
            while (minDim / (sample * 2) >= targetSize) sample *= 2
            val decOpts = BitmapFactory.Options().apply {
                inSampleSize = sample
                inPreferredConfig = Bitmap.Config.RGB_565
            }
            val bmp = BitmapFactory.decodeFile(file.absolutePath, decOpts) ?: return null
            val bos = ByteArrayOutputStream()
            val fmt = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) Bitmap.CompressFormat.WEBP_LOSSY else Bitmap.CompressFormat.JPEG
            bmp.compress(fmt, 68, bos)
            bmp.recycle()
            Base64.encodeToString(bos.toByteArray(), Base64.NO_WRAP)
        } catch (_: Throwable) {
            null
        }
    }

    private fun flushPendingScanIfAny() {
        var name: String? = null
        var b64: String? = null
        synchronized(pendingScanLock) {
            name = pendingScanName
            b64 = pendingScanB64
            pendingScanName = null
            pendingScanB64 = null
        }
        if (!name.isNullOrEmpty() && !b64.isNullOrEmpty() && isConnected) {
            sendShareToPc("file", name!!, b64!!)
        }
    }

    private fun compressThumbBitmap(bmp: Bitmap?): String? {
        if (bmp == null || bmp.isRecycled) return null
        return try {
            val bos = ByteArrayOutputStream()
            val fmt = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) Bitmap.CompressFormat.WEBP_LOSSY else Bitmap.CompressFormat.JPEG
            bmp.compress(fmt, 68, bos)
            bmp.recycle()
            Base64.encodeToString(bos.toByteArray(), Base64.NO_WRAP)
        } catch (_: Throwable) {
            null
        }
    }

    private fun loadMediaStoreThumbByPath(rawPath: String): String? {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.Q) return null
        return try {
            val normPath = if (rawPath.startsWith("/sdcard/")) "/storage/emulated/0/" + rawPath.removePrefix("/sdcard/") else rawPath
            @Suppress("DEPRECATION")
            val proj = arrayOf(MediaStore.Images.Media._ID)
            @Suppress("DEPRECATION")
            val sel = "${MediaStore.Images.Media.DATA}=? OR ${MediaStore.Images.Media.DISPLAY_NAME}=?"
            val fname = File(normPath).name
            contentResolver.query(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, proj, sel, arrayOf(normPath, fname), null)?.use { c ->
                if (c.moveToFirst()) {
                    val id = c.getLong(0)
                    val uri = ContentUris.withAppendedId(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, id)
                    val tb = contentResolver.loadThumbnail(uri, Size(96, 96), null)
                    return compressThumbBitmap(tb)
                }
            }
            null
        } catch (_: Throwable) {
            null
        }
    }

    private fun sendThumbnailsBatch(paths: List<String>) {
        if (!isConnected || paths.isEmpty()) return
        val items = JSONObject()
        var count = 0
        for (p in paths) {
            var f = File(p)
            if (!f.exists() && p.startsWith("/sdcard/")) f = File("/storage/emulated/0/" + p.removePrefix("/sdcard/"))
            val b64 = encodeTinyThumbBase64(f, 96) ?: loadMediaStoreThumbByPath(p)
            if (!b64.isNullOrEmpty()) {
                items.put(p, b64)
                count++
            }
        }
        if (count > 0) {
            sendJson(JSONObject().put("type", "thumbs_batch").put("items", items))
        }
    }

    private fun sendRecentPhotos(maxCount: Int) {
        if (!isConnected) return
        val arr = JSONArray()
        try {
            @Suppress("DEPRECATION")
            val proj = arrayOf(MediaStore.Images.Media._ID, MediaStore.Images.Media.DATA, MediaStore.Images.Media.DISPLAY_NAME, MediaStore.Images.Media.SIZE)
            val sort = "${MediaStore.Images.Media.DATE_MODIFIED} DESC"
            contentResolver.query(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, proj, null, null, sort)?.use { c ->
                while (c.moveToNext() && arr.length() < maxCount) {
                    val id = c.getLong(0)
                    val path = c.getString(1) ?: continue
                    val name = c.getString(2) ?: File(path).name
                    val size = c.getLong(3)
                    val b64 = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                        try {
                            val uri = ContentUris.withAppendedId(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, id)
                            compressThumbBitmap(contentResolver.loadThumbnail(uri, Size(96, 96), null))
                        } catch (_: Throwable) { encodeTinyThumbBase64(File(path), 96) }
                    } else {
                        encodeTinyThumbBase64(File(path), 96)
                    } ?: ""
                    arr.put(JSONObject().apply {
                        put("path", path)
                        put("name", name)
                        put("size", size)
                        put("thumb", b64)
                    })
                }
            }
        } catch (_: Throwable) {}
        sendJson(JSONObject().put("type", "recent_photos").put("items", arr))
    }

    private fun sharePhoneFileToApp(remotePath: String, targetPkg: String) {
        try {
            var f = File(remotePath)
            if (!f.exists() && remotePath.startsWith("/sdcard/")) {
                f = File("/storage/emulated/0/" + remotePath.removePrefix("/sdcard/"))
            }
            if (!f.exists() || !f.isFile) return

            val ext = f.extension.lowercase()
            val mime = MimeTypeMap.getSingleton().getMimeTypeFromExtension(ext)
                ?: when (ext) {
                    "jpg", "jpeg", "png", "webp", "gif" -> "image/*"
                    "mp4", "mkv", "mov", "webm" -> "video/*"
                    "mp3", "flac", "wav", "m4a", "ogg" -> "audio/*"
                    "pdf" -> "application/pdf"
                    else -> "*/*"
                }

            val uri = try {
                FileProvider.getUriForFile(this, "$packageName.fileprovider", f)
            } catch (_: Throwable) {
                val cacheDirShared = File(cacheDir, "shared")
                if (!cacheDirShared.exists()) cacheDirShared.mkdirs()
                val copyDst = File(cacheDirShared, f.name)
                f.inputStream().use { ins -> copyDst.outputStream().use { outs -> ins.copyTo(outs) } }
                FileProvider.getUriForFile(this, "$packageName.fileprovider", copyDst)
            }

            mainHandler.post {
                try {
                    val sendIntent = Intent(Intent.ACTION_SEND).apply {
                        type = mime
                        putExtra(Intent.EXTRA_STREAM, uri)
                        addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK)
                    }
                    if (targetPkg.isNotBlank()) {
                        try {
                            sendIntent.`package` = targetPkg
                            grantUriPermission(targetPkg, uri, Intent.FLAG_GRANT_READ_URI_PERMISSION)
                            startActivity(sendIntent)
                            return@post
                        } catch (_: Throwable) {
                            sendIntent.`package` = null
                        }
                    }
                    val chooser = Intent.createChooser(sendIntent, "Share via SyncFrame").apply {
                        addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_GRANT_READ_URI_PERMISSION)
                    }
                    startActivity(chooser)
                } catch (_: Throwable) {}
            }
        } catch (_: Throwable) {}
    }

    private fun startSharedDropObserver() {
        stopSharedDropObserver()
        try {
            val dir = getExternalFilesDir("shared") ?: return
            if (!dir.exists()) dir.mkdirs()
            val mask = FileObserver.CLOSE_WRITE or FileObserver.MOVED_TO
            val obs: FileObserver = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                object : FileObserver(dir, mask) {
                    override fun onEvent(event: Int, path: String?) { onSharedFileDropped(path) }
                }
            } else {
                @Suppress("DEPRECATION")
                object : FileObserver(dir.absolutePath, mask) {
                    override fun onEvent(event: Int, path: String?) { onSharedFileDropped(path) }
                }
            }
            obs.startWatching()
            sharedDropObserver = obs
        } catch (_: Throwable) {}
    }

    private fun stopSharedDropObserver() {
        try { sharedDropObserver?.stopWatching() } catch (_: Throwable) {}
        sharedDropObserver = null
    }

    private fun onSharedFileDropped(fileName: String?) {
        if (!isConnected || fileName.isNullOrBlank() || fileName.startsWith(".")) return
        val now = System.currentTimeMillis()
        if (fileName == lastObservedDropName && (now - lastObservedDropMs) < 2500L) return
        lastObservedDropName = fileName
        lastObservedDropMs = now
        sendJson(JSONObject().put("type", "scrcpy_drop_file").put("name", fileName))
    }

    private fun stopFindMyPhoneRing() {
        try {
            activeFindRingtone?.stop()
        } catch (_: Throwable) {}
        activeFindRingtone = null
    }

    override fun onDestroy() {
        stopSharedDropObserver()
        activeInstance = null
        SyncFrameNotificationListener.onChangedCallback = null
        stopFindMyPhoneRing()
        unregisterTelemetryAndCallReceiver()
        resetAudioScoSilently()
        releaseSessionWakeLock()
        running.set(false)
        isConnected = false
        if (activeInstance === this) activeInstance = null
        if (volumeReceiverRegistered) {
            try { unregisterReceiver(volumeReceiver) } catch (_: Throwable) {}
            volumeReceiverRegistered = false
        }
        try { activeSocket?.close() } catch (_: Throwable) {}
        widgetBridge.stop()
        ioPool.shutdownNow()
        sendExecutor.shutdownNow()
        super.onDestroy()
    }
}
