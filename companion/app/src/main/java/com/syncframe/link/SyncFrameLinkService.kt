package com.syncframe.link

import android.Manifest
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.PackageManager
import android.appwidget.AppWidgetManager
import android.content.pm.ServiceInfo
import android.graphics.Bitmap
import android.graphics.Canvas
import android.content.ComponentName
import android.media.MediaMetadataRetriever
import android.media.MediaScannerConnection
import android.provider.MediaStore
import java.io.RandomAccessFile
import android.util.Base64
import android.os.BatteryManager
import android.os.Build
import android.os.Environment
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import androidx.core.app.NotificationCompat
import androidx.core.app.ServiceCompat
import androidx.core.content.ContextCompat
import java.io.BufferedInputStream
import java.io.BufferedOutputStream
import java.io.ByteArrayOutputStream
import java.io.DataInputStream
import java.io.DataOutputStream
import java.io.File
import java.io.FileInputStream
import java.io.FileOutputStream
import java.net.Inet4Address
import java.net.NetworkInterface
import java.net.ServerSocket
import java.net.Socket
import java.nio.charset.StandardCharsets
import java.util.concurrent.CountDownLatch
import java.util.concurrent.Executors
import java.util.concurrent.TimeUnit

class SyncFrameLinkService : Service() {

    companion object {
        const val PORT = 53560
        const val CHANNEL_ID = "syncframe_link_v2"
        const val ACTION_DISCONNECT = "com.syncframe.link.ACTION_DISCONNECT"
        @Volatile var isRunning = false
        @Volatile var activeClients = 0
        @Volatile var lastEvent = "Waiting for Windows PC on :$PORT"
        @Volatile var lastPcPingMs: Long = 0L
        @Volatile var lastSharedType: String = ""
        @Volatile var lastSharedValue: String = ""
        @Volatile var lastPcIp: String = ""
        fun queueSharedItem(type: String, value: String) { lastSharedType = type; lastSharedValue = value; lastEvent = "Shared $type to PC" }
        fun isPcConnectedNow(): Boolean = lastPcPingMs > 0L && (System.currentTimeMillis() - lastPcPingMs) < 9000L

        fun getLocalWifiIp(): String {
            try {
                val ifaces = NetworkInterface.getNetworkInterfaces()
                while (ifaces.hasMoreElements()) {
                    val iface = ifaces.nextElement()
                    if (!iface.isUp || iface.isLoopback) continue
                    val addrs = iface.inetAddresses
                    while (addrs.hasMoreElements()) {
                        val addr = addrs.nextElement()
                        if (addr is Inet4Address && !addr.isLoopbackAddress) {
                            return addr.hostAddress ?: ""
                        }
                    }
                }
            } catch (_: Throwable) {}
            return ""
        }
    }

    private val pool = Executors.newFixedThreadPool(8)
    private var serverSocket: ServerSocket? = null
    @Volatile private var activeWebcamSocket: Socket? = null
    private lateinit var webcamStreamer: Camera2WebcamStreamer
    private lateinit var widgetBridge: WidgetHostBridge
    private val e2eSession = SyncFrameCryptoSession()
    private val mainHandler = Handler(Looper.getMainLooper())

    override fun onCreate() {
        super.onCreate()
        ThemeBridge.load(this)
        webcamStreamer = Camera2WebcamStreamer(this)
        widgetBridge = WidgetHostBridge(this)
        widgetBridge.start()
        ApkUpdateHelper.findStagedUpdateApk(this)?.let { upd ->
            ApkUpdateHelper.postUpdateReadyNotification(this, upd.versionName)
        }
        createNotificationChannel()
        val hasCam = ContextCompat.checkSelfPermission(this, Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED
        val fgType = if (Build.VERSION.SDK_INT >= 30 && hasCam) {
            ServiceInfo.FOREGROUND_SERVICE_TYPE_DATA_SYNC or ServiceInfo.FOREGROUND_SERVICE_TYPE_CAMERA
        } else if (Build.VERSION.SDK_INT >= 29) {
            ServiceInfo.FOREGROUND_SERVICE_TYPE_DATA_SYNC
        } else 0
        ServiceCompat.startForeground(this, 1002, buildNotification("SyncFrame Link 2.0 active on :$PORT"), fgType)
        startServer()
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (intent?.action == ACTION_DISCONNECT) {
            lastEvent = "Disconnected by user"
            stopSelf()
            return START_NOT_STICKY
        }
        return START_STICKY
    }

    override fun onDestroy() {
        isRunning = false
        webcamStreamer.stop()
        try { widgetBridge.stop() } catch (_: Throwable) {}
        try { activeWebcamSocket?.close() } catch (_: Throwable) {}
        activeWebcamSocket = null
        try { serverSocket?.close() } catch (_: Throwable) {}
        pool.shutdownNow()
        super.onDestroy()
    }

    override fun onBind(intent: Intent?): IBinder? = null

    private fun createNotificationChannel() {
        val ch = NotificationChannel(CHANNEL_ID, "SyncFrame Link 2.0", NotificationManager.IMPORTANCE_LOW)
        val nm = getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
        nm.createNotificationChannel(ch)
    }

    private fun buildNotification(text: String): Notification {
        val pi = PendingIntent.getActivity(
            this, 0, Intent(this, MainActivity::class.java),
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
        )
        val discIntent = Intent(this, SyncFrameLinkService::class.java).apply { action = ACTION_DISCONNECT }
        val discPi = PendingIntent.getService(this, 1, discIntent, PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT)
        return NotificationCompat.Builder(this, CHANNEL_ID)
            .setContentTitle("SyncFrame Link 2.0")
            .setContentText(text)
            .setSmallIcon(R.drawable.ic_stat_syncframe)
            .setContentIntent(pi)
            .addAction(0, "Disconnect", discPi)
            .setOngoing(true)
            .build()
    }

    private fun startServer() {
        if (isRunning) return
        isRunning = true
        pool.execute {
            try {
                val ss = ServerSocket(PORT)
                ss.reuseAddress = true
                serverSocket = ss
                lastEvent = "Listening on ${getLocalWifiIp()}:$PORT"
                while (isRunning) {
                    val sock = ss.accept()
                    sock.tcpNoDelay = true
                    sock.sendBufferSize = 1048576
                    sock.receiveBufferSize = 1048576
                    sock.soTimeout = 15000
                    pool.execute { handleClient(sock) }
                }
            } catch (t: Throwable) {
                lastEvent = "Server stopped: ${t.message}"
                isRunning = false
            }
        }
    }

    private fun readLineUtf8(dis: DataInputStream): String? {
        val baos = ByteArrayOutputStream(128)
        while (true) {
            val b = dis.read()
            if (b == -1) return if (baos.size() == 0) null else baos.toString(StandardCharsets.UTF_8.name())
            if (b == '\n'.code) break
            if (b != '\r'.code) baos.write(b)
            if (baos.size() > 65536) break
        }
        return baos.toString(StandardCharsets.UTF_8.name())
    }

    private fun writeLineUtf8(dos: DataOutputStream, line: String) {
        val bytes = (line + "\n").toByteArray(StandardCharsets.UTF_8)
        dos.write(bytes)
        dos.flush()
    }

    private fun handleInnerCommand(cmd: String): String {
        return when {
            cmd == "PING" -> """{"ok":true,"pong":true,"e2e":true}"""
            cmd == "HELLO" -> """{"ok":true,"version":"1.0.0","e2e":${e2eSession.isEstablished()},"sas":"${e2eSession.sasCode}","notifsReady":${SyncFrameNotificationListener.isConnectedToSystem}}"""
            cmd == "HEARTBEAT" -> {
                val st = lastSharedType; val sv = lastSharedValue
                if (sv.isNotEmpty()) { lastSharedType = ""; lastSharedValue = "" }
                """{"ok":true,"alive":true,"e2e":true,"sharedType":"${esc(st)}","sharedValue":"${esc(sv)}"}"""
            }
            cmd.startsWith("SYNC_THEME ") -> {
                val parts = cmd.substring(11).trim().split(" ")
                val dm = parts.getOrNull(0) ?: "FrostyGlass"
                val ph = parts.getOrNull(1) ?: "#F72585"
                val sh = parts.getOrNull(2) ?: "#7209B7"
                val lg = parts.getOrNull(3) ?: ThemeBridge.language.value
                val bl = parts.getOrNull(4)?.toFloatOrNull() ?: ThemeBridge.blurLevel.value
                mainHandler.post { ThemeBridge.apply(this, dm, ph, sh, lg, bl, persist = true) }
                """{"ok":true,"synced":true}"""
            }
            cmd == "CLIP_GET_B64" -> {
                var clipText = ""
                val latch = CountDownLatch(1)
                mainHandler.post {
                    try {
                        val cm = getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
                        clipText = cm.primaryClip?.getItemAt(0)?.coerceToText(this)?.toString() ?: ""
                    } catch (_: Throwable) {}
                    latch.countDown()
                }
                latch.await(1200, TimeUnit.MILLISECONDS)
                val b64 = Base64.encodeToString(clipText.toByteArray(StandardCharsets.UTF_8), Base64.NO_WRAP)
                """{"ok":true,"b64":"$b64"}"""
            }
            cmd.startsWith("CLIP_SET_B64 ") -> {
                val txt = String(Base64.decode(cmd.substring(13).trim(), Base64.DEFAULT), StandardCharsets.UTF_8)
                mainHandler.post {
                    try {
                        val cm = getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
                        cm.setPrimaryClip(ClipData.newPlainText("SyncFrame", txt))
                    } catch (_: Throwable) {}
                }
                """{"ok":true}"""
            }
            cmd == "NOTIFS" -> {
                SyncFrameNotificationListener.activeInstance?.refreshSnapshot()
                val sb = StringBuilder("""{"ok":true,"items":[""")
                SyncFrameNotificationListener.recentNotifications.take(25).forEachIndexed { i, n ->
                    if (i > 0) sb.append(',')
                    sb.append("""{"key":"${esc(n.key)}","pkg":"${esc(n.pkg)}","title":"${esc(n.title)}","text":"${esc(n.text)}","canReply":${n.canReply}}""")
                }
                sb.append("]}")
                sb.toString()
            }
            cmd.startsWith("DISMISS_NOTIF ") -> """{"ok":${SyncFrameNotificationListener.dismissByKey(cmd.substring(14).trim())}}"""
            cmd.startsWith("REPLY_NOTIF ") -> {
                val rest = cmd.substring(12); val sp = rest.indexOf(' ')
                val ok = if (sp > 0) SyncFrameNotificationListener.replyByKey(rest.substring(0, sp), String(Base64.decode(rest.substring(sp + 1).trim(), Base64.DEFAULT), StandardCharsets.UTF_8)) else false
                """{"ok":$ok}"""
            }
            cmd.startsWith("DND ") -> {
                val enable = cmd.substring(4).trim() == "1"
                val nm = getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
                val ok = if (nm.isNotificationPolicyAccessGranted) {
                    nm.setInterruptionFilter(if (enable) NotificationManager.INTERRUPTION_FILTER_PRIORITY else NotificationManager.INTERRUPTION_FILTER_ALL); true
                } else false
                """{"ok":$ok,"dnd":$enable}"""
            }
            cmd.startsWith("MKDIR ") -> { val f = File(cmd.substring(6).trim()); """{"ok":${f.exists() || f.mkdirs()}}""" }
            cmd.startsWith("DELETE ") -> { val f = File(cmd.substring(7).trim()); """{"ok":${if (f.exists()) f.deleteRecursively() else false}}""" }
            cmd.startsWith("WIDGET_BIND ") -> {
                val p = cmd.substring(12).trim().split(" ", limit = 4)
                val cid = p.getOrNull(0)?.toIntOrNull() ?: 0
                val r = widgetBridge.bindWidgetBlocking(cid, p.getOrNull(3).orEmpty().trim(), p.getOrNull(1)?.toIntOrNull() ?: 280, p.getOrNull(2)?.toIntOrNull() ?: 170)
                """{"ok":${r.first},"status":"${esc(r.second)}","overlay":${widgetBridge.hasOverlayPermission()},"b64":"${widgetBridge.getLatestFrameBase64(cid)}"}"""
            }
            cmd.startsWith("WIDGET_TAP ") -> {
                val p = cmd.substring(11).trim().split(" ")
                val ok = widgetBridge.dispatchTap(p.getOrNull(0)?.toIntOrNull() ?: 0, p.getOrNull(1)?.toDoubleOrNull() ?: 0.5, p.getOrNull(2)?.toDoubleOrNull() ?: 0.5)
                """{"ok":$ok}"""
            }
            cmd.startsWith("WIDGET_UNBIND ") -> {
                widgetBridge.unbindWidget(cmd.substring(14).trim().toIntOrNull() ?: 0)
                """{"ok":true}"""
            }
            cmd == "CHECK_STAGED_UPDATE" -> {
                val upd = ApkUpdateHelper.findStagedUpdateApk(this)
                if (upd != null) ApkUpdateHelper.postUpdateReadyNotification(this, upd.versionName)
                """{"ok":true,"available":${upd != null},"versionCode":${upd?.versionCode ?: 0},"versionName":"${esc(upd?.versionName.orEmpty())}"}"""
            }
            else -> """{"ok":false,"error":"unsupported_e2e_cmd"}"""
        }
    }

    private fun esc(s: String): String =
        s.replace("\\", "\\\\").replace("\"", "\\\"").replace("\n", " ").replace("\r", "")

    private fun handleClient(sock: Socket) {
        activeClients++
        try {
            val dis = DataInputStream(BufferedInputStream(sock.getInputStream(), 524288))
            val dos = DataOutputStream(BufferedOutputStream(sock.getOutputStream(), 524288))

            val reqLine = readLineUtf8(dis)?.trim() ?: return
            val remoteIp = sock.inetAddress?.hostAddress.orEmpty()
            if (remoteIp.isNotEmpty() && !remoteIp.startsWith("127.")) lastPcIp = remoteIp
            if (reqLine != "PC_BYE") {
                lastPcPingMs = System.currentTimeMillis()
                mainHandler.post { ThemeBridge.pcConnected.value = true }
            }
            when {
                reqLine.startsWith("E2E_HELLO ") -> {
                    val peerB64 = reqLine.substring(10).trim()
                    val ok = e2eSession.establishWithPeerBase64(peerB64)
                    val pubB64 = e2eSession.getLocalPublicKeyBase64()
                    lastEvent = if (ok) "E2E AES-256-GCM Active (SAS: ${e2eSession.sasCode})" else "E2E Handshake Failed"
                    writeLineUtf8(dos, """{"ok":$ok,"pub":"$pubB64","sas":"${e2eSession.sasCode}"}""")
                }
                reqLine.startsWith("E2E_REQ ") -> {
                    val parts = reqLine.substring(8).trim().split(" ")
                    val dec = if (parts.size >= 3) e2eSession.decryptText(parts[0], parts[1], parts[2]) else null
                    if (dec == null) {
                        writeLineUtf8(dos, """{"ok":false,"error":"e2e_decrypt_failed"}""")
                    } else {
                        val plainJson = handleInnerCommand(dec)
                        val enc = e2eSession.encryptText(plainJson)
                        if (enc != null) writeLineUtf8(dos, """{"ok":true,"e2e":true,"n":"${enc.first}","t":"${enc.second}","c":"${enc.third}"}""")
                        else writeLineUtf8(dos, plainJson)
                    }
                }
                reqLine == "HEARTBEAT" -> {
                    writeLineUtf8(dos, """{"ok":true,"alive":true,"e2e":${e2eSession.isEstablished()},"sharedType":"${esc(lastSharedType)}","sharedValue":"${esc(lastSharedValue)}"}""")
                    if (lastSharedValue.isNotEmpty()) { lastSharedType = ""; lastSharedValue = "" }
                }
                reqLine == "PC_BYE" -> {
                    lastPcPingMs = 0L
                    webcamStreamer.stop()
                    try { activeWebcamSocket?.close() } catch (_: Throwable) {}
                    activeWebcamSocket = null
                    lastEvent = "Disconnected from Windows PC"
                    mainHandler.post { ThemeBridge.pcConnected.value = false }
                    writeLineUtf8(dos, """{"ok":true,"bye":true}""")
                }
                reqLine == "HELLO" -> {
                    val bm = registerReceiver(null, IntentFilter(Intent.ACTION_BATTERY_CHANGED))
                    val lvl = bm?.getIntExtra(BatteryManager.EXTRA_LEVEL, -1) ?: -1
                    val temp = (bm?.getIntExtra(BatteryManager.EXTRA_TEMPERATURE, 0) ?: 0) / 10.0
                    val media = SyncFrameNotificationListener.queryActiveMedia(this)
                    val json = """{"ok":true,"version":"1.0.0","model":"${esc(Build.MODEL)}","sdk":${Build.VERSION.SDK_INT},"battery":$lvl,"tempC":$temp,"notifsReady":${SyncFrameNotificationListener.isConnectedToSystem},"mediaTitle":"${esc(media.title)}","mediaArtist":"${esc(media.artist)}","mediaPlaying":${media.isPlaying}}"""
                    writeLineUtf8(dos, json)
                }

                reqLine.startsWith("LIST_DIR ") -> {
                    val path = reqLine.substring(9).trim().ifEmpty { Environment.getExternalStorageDirectory().absolutePath }
                    val dir = File(path)
                    val items = dir.listFiles()?.sortedWith(compareByDescending<File> { it.isDirectory }.thenBy { it.name.lowercase() }) ?: emptyList()
                    val sb = StringBuilder()
                    sb.append("""{"ok":true,"path":"${esc(dir.absolutePath)}","entries":[""")
                    items.forEachIndexed { i, f ->
                        if (i > 0) sb.append(',')
                        sb.append("""{"name":"${esc(f.name)}","fullPath":"${esc(f.absolutePath)}","isDir":${f.isDirectory},"size":${if (f.isDirectory) 0L else f.length()}}""")
                    }
                    sb.append("]}")
                    writeLineUtf8(dos, sb.toString())
                }

                reqLine.startsWith("PULL_FILE ") -> {
                    val path = reqLine.substring(10).trim()
                    val f = File(path)
                    if (!f.exists() || !f.isFile) {
                        writeLineUtf8(dos, """{"ok":false,"error":"not_found"}""")
                    } else {
                        writeLineUtf8(dos, """{"ok":true,"size":${f.length()},"name":"${esc(f.name)}"}""")
                        FileInputStream(f).use { fis ->
                            val buf = ByteArray(524288)
                            while (true) {
                                val n = fis.read(buf)
                                if (n <= 0) break
                                dos.write(buf, 0, n)
                            }
                            dos.flush()
                        }
                    }
                }

                reqLine.startsWith("PUSH_FILE ") -> {
                    // Format: PUSH_FILE <sizeBytes> <remotePath>
                    val rest = reqLine.substring(10).trim()
                    val sp = rest.indexOf(' ')
                    if (sp <= 0) {
                        writeLineUtf8(dos, """{"ok":false,"error":"bad_args"}""")
                    } else {
                        val size = rest.substring(0, sp).toLongOrNull() ?: 0L
                        val destPath = rest.substring(sp + 1).trim()
                        val outFile = File(destPath)
                        outFile.parentFile?.mkdirs()
                        writeLineUtf8(dos, """{"ok":true,"ready":true}""")
                        FileOutputStream(outFile).use { fos ->
                            val buf = ByteArray(524288)
                            var rem = size
                            while (rem > 0) {
                                val want = minOf(buf.size.toLong(), rem).toInt()
                                val n = dis.read(buf, 0, want)
                                if (n <= 0) break
                                fos.write(buf, 0, n)
                                rem -= n
                            }
                        }
                        MediaScannerConnection.scanFile(this, arrayOf(outFile.absolutePath), null, null)
                        writeLineUtf8(dos, """{"ok":true,"saved":"${esc(outFile.absolutePath)}"}""")
                    }
                }

                reqLine.startsWith("MKDIR ") -> {
                    val path = reqLine.substring(6).trim()
                    val f = File(path)
                    val ok = f.exists() || f.mkdirs()
                    writeLineUtf8(dos, """{"ok":$ok}""")
                }

                reqLine.startsWith("DELETE ") -> {
                    val path = reqLine.substring(7).trim()
                    val f = File(path)
                    val ok = if (f.exists()) f.deleteRecursively() else false
                    writeLineUtf8(dos, """{"ok":$ok}""")
                }

                reqLine == "CLIP_GET_B64" -> {
                    var clipText = ""
                    val latch = CountDownLatch(1)
                    mainHandler.post {
                        try {
                            val cm = getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
                            clipText = cm.primaryClip?.getItemAt(0)?.coerceToText(this)?.toString() ?: ""
                        } catch (_: Throwable) {}
                        latch.countDown()
                    }
                    latch.await(1500, TimeUnit.MILLISECONDS)
                    val b64 = Base64.encodeToString(clipText.toByteArray(StandardCharsets.UTF_8), Base64.NO_WRAP)
                    writeLineUtf8(dos, """{"ok":true,"b64":"$b64"}""")
                }

                reqLine.startsWith("CLIP_SET_B64 ") -> {
                    val raw = Base64.decode(reqLine.substring(13).trim(), Base64.DEFAULT)
                    val txt = String(raw, StandardCharsets.UTF_8)
                    mainHandler.post {
                        try {
                            val cm = getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
                            cm.setPrimaryClip(ClipData.newPlainText("SyncFrame", txt))
                        } catch (_: Throwable) {}
                    }
                    writeLineUtf8(dos, """{"ok":true}""")
                }

                reqLine == "CLIP_GET" -> {
                    var clipText = ""
                    val latch = CountDownLatch(1)
                    mainHandler.post {
                        try {
                            val cm = getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
                            clipText = cm.primaryClip?.getItemAt(0)?.coerceToText(this)?.toString() ?: ""
                        } catch (_: Throwable) {}
                        latch.countDown()
                    }
                    latch.await(1500, TimeUnit.MILLISECONDS)
                    writeLineUtf8(dos, """{"ok":true,"text":"${esc(clipText)}"}""")
                }

                reqLine.startsWith("CLIP_SET ") -> {
                    val txt = reqLine.substring(9)
                    mainHandler.post {
                        try {
                            val cm = getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
                            cm.setPrimaryClip(ClipData.newPlainText("SyncFrame", txt))
                        } catch (_: Throwable) {}
                    }
                    writeLineUtf8(dos, """{"ok":true}""")
                }

                reqLine == "LATEST_SCREENSHOT" -> {
                    val dirs = listOf(
                        File(Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_PICTURES), "Screenshots"),
                        File(Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_DCIM), "Screenshots")
                    )
                    val newest = dirs.flatMap { d -> d.listFiles()?.filter { it.isFile && (it.name.endsWith(".png", true) || it.name.endsWith(".jpg", true)) } ?: emptyList() }
                        .maxByOrNull { it.lastModified() }
                    if (newest == null) {
                        writeLineUtf8(dos, """{"ok":false,"error":"no_screenshot"}""")
                    } else {
                        writeLineUtf8(dos, """{"ok":true,"size":${newest.length()},"name":"${esc(newest.name)}"}""")
                        FileInputStream(newest).use { fis ->
                            val buf = ByteArray(524288)
                            while (true) {
                                val n = fis.read(buf)
                                if (n <= 0) break
                                dos.write(buf, 0, n)
                            }
                            dos.flush()
                        }
                    }
                }

                reqLine == "LIST_APPS" -> {
                    val pm = packageManager
                    val intent = Intent(Intent.ACTION_MAIN, null).addCategory(Intent.CATEGORY_LAUNCHER)
                    val resolves = pm.queryIntentActivities(intent, 0)
                        .distinctBy { it.activityInfo.packageName }
                        .sortedBy { it.loadLabel(pm).toString().lowercase() }
                    val sb = StringBuilder("""{"ok":true,"apps":[""")
                    resolves.forEachIndexed { idx, ri ->
                        if (idx > 0) sb.append(',')
                        val pkg = ri.activityInfo.packageName
                        val lbl = ri.loadLabel(pm).toString().trim()
                        sb.append("""{"pkg":"${esc(pkg)}","label":"${esc(lbl)}"}""")
                    }
                    sb.append("]}")
                    writeLineUtf8(dos, sb.toString())
                }

                reqLine.startsWith("APP_ICON ") -> {
                    val pkg = reqLine.substring(9).trim()
                    val b64 = try {
                        val drawable = packageManager.getApplicationIcon(pkg)
                        val bmp = Bitmap.createBitmap(96, 96, Bitmap.Config.ARGB_8888)
                        val cv = Canvas(bmp)
                        drawable.setBounds(0, 0, 96, 96)
                        drawable.draw(cv)
                        val baos = ByteArrayOutputStream()
                        bmp.compress(Bitmap.CompressFormat.PNG, 90, baos)
                        bmp.recycle()
                        Base64.encodeToString(baos.toByteArray(), Base64.NO_WRAP)
                    } catch (_: Throwable) { "" }
                    writeLineUtf8(dos, """{"ok":${b64.isNotEmpty()},"b64":"$b64"}""")
                }

                reqLine == "LIST_WIDGETS" -> {
                    val awm = AppWidgetManager.getInstance(this)
                    val providers = awm.installedProviders.sortedBy { try { it.loadLabel(packageManager).lowercase() } catch (_: Throwable) { it.provider.packageName } }
                    val pm = packageManager
                    val sb = StringBuilder("""{"ok":true,"widgets":[""")
                    providers.forEachIndexed { idx, info ->
                        if (idx > 0) sb.append(',')
                        val pkg = info.provider.packageName
                        val lbl = try { info.loadLabel(pm) } catch (_: Throwable) { pkg }
                        sb.append("""{"pkg":"${esc(pkg)}","provider":"${esc(info.provider.flattenToShortString())}","label":"${esc(lbl)}","minW":${info.minWidth},"minH":${info.minHeight}}""")
                    }
                    sb.append("]}")
                    writeLineUtf8(dos, sb.toString())
                }

                reqLine.startsWith("WIDGET_BIND ") -> {
                    val parts = reqLine.substring(12).trim().split(" ", limit = 4)
                    val cid = parts.getOrNull(0)?.toIntOrNull() ?: 0
                    val wDp = parts.getOrNull(1)?.toIntOrNull() ?: 280
                    val hDp = parts.getOrNull(2)?.toIntOrNull() ?: 170
                    val prov = parts.getOrNull(3).orEmpty().trim()
                    val res = widgetBridge.bindWidgetBlocking(cid, prov, wDp, hDp)
                    val b64 = widgetBridge.getLatestFrameBase64(cid)
                    writeLineUtf8(dos, """{"ok":${res.first},"status":"${esc(res.second)}","overlay":${widgetBridge.hasOverlayPermission()},"b64":"$b64"}""")
                }

                reqLine.startsWith("WIDGET_FRAME ") -> {
                    val cid = reqLine.substring(13).trim().toIntOrNull() ?: 0
                    val b64 = widgetBridge.refreshWidgetSync(cid)
                    writeLineUtf8(dos, """{"ok":${b64.isNotEmpty()},"b64":"$b64","status":"${esc(widgetBridge.getLatestStatus(cid))}"}""")
                }

                reqLine.startsWith("WIDGET_TAP ") -> {
                    val parts = reqLine.substring(11).trim().split(" ")
                    val cid = parts.getOrNull(0)?.toIntOrNull() ?: 0
                    val xn = parts.getOrNull(1)?.toDoubleOrNull() ?: 0.5
                    val yn = parts.getOrNull(2)?.toDoubleOrNull() ?: 0.5
                    val ok = widgetBridge.dispatchTap(cid, xn, yn)
                    writeLineUtf8(dos, """{"ok":$ok}""")
                }

                reqLine.startsWith("WIDGET_UNBIND ") -> {
                    val cid = reqLine.substring(14).trim().toIntOrNull() ?: 0
                    widgetBridge.unbindWidget(cid)
                    writeLineUtf8(dos, """{"ok":true}""")
                }

                reqLine == "CHECK_STAGED_UPDATE" -> {
                    val upd = ApkUpdateHelper.findStagedUpdateApk(this)
                    if (upd != null) ApkUpdateHelper.postUpdateReadyNotification(this, upd.versionName)
                    writeLineUtf8(dos, """{"ok":true,"available":${upd != null},"versionCode":${upd?.versionCode ?: 0},"versionName":"${esc(upd?.versionName.orEmpty())}"}""")
                }

                reqLine.startsWith("WIDGET_PREVIEW ") -> {
                    val provStr = reqLine.substring(15).trim()
                    val b64 = try {
                        val awm = AppWidgetManager.getInstance(this)
                        val comp = ComponentName.unflattenFromString(provStr)
                        val info = awm.installedProviders.firstOrNull { it.provider == comp }
                        if (info != null) {
                            val d = try { info.loadPreviewImage(this, 0) } catch (_: Throwable) { null }
                                ?: try { info.loadIcon(this, 0) } catch (_: Throwable) { null }
                                ?: try { packageManager.getApplicationIcon(info.provider.packageName) } catch (_: Throwable) { null }
                            if (d != null) {
                                val w = d.intrinsicWidth.coerceIn(96, 360)
                                val h = d.intrinsicHeight.coerceIn(96, 240)
                                val bmp = Bitmap.createBitmap(w, h, Bitmap.Config.ARGB_8888)
                                val cv = Canvas(bmp)
                                d.setBounds(0, 0, w, h)
                                d.draw(cv)
                                val baos = ByteArrayOutputStream()
                                bmp.compress(Bitmap.CompressFormat.PNG, 88, baos)
                                bmp.recycle()
                                Base64.encodeToString(baos.toByteArray(), Base64.NO_WRAP)
                            } else ""
                        } else ""
                    } catch (_: Throwable) { "" }
                    writeLineUtf8(dos, """{"ok":${b64.isNotEmpty()},"b64":"$b64"}""")
                }

                reqLine == "AUDIO_SCAN" -> {
                    val sb = StringBuilder("""{"ok":true,"tracks":[""")
                    var count = 0
                    val seen = HashSet<String>()
                    try {
                        val cols = arrayOf(
                            MediaStore.Audio.Media.DATA,
                            MediaStore.Audio.Media.TITLE,
                            MediaStore.Audio.Media.ARTIST,
                            MediaStore.Audio.Media.ALBUM,
                            MediaStore.Audio.Media.DURATION,
                            MediaStore.Audio.Media.SIZE
                        )
                        contentResolver.query(
                            MediaStore.Audio.Media.EXTERNAL_CONTENT_URI,
                            cols,
                            "${MediaStore.Audio.Media.IS_MUSIC} != 0 OR ${MediaStore.Audio.Media.DATA} LIKE '%.flac' OR ${MediaStore.Audio.Media.DATA} LIKE '%.wav'",
                            null,
                            "${MediaStore.Audio.Media.TITLE} ASC"
                        )?.use { cur ->
                            while (cur.moveToNext() && count < 1500) {
                                val path = cur.getString(0) ?: continue
                                val f = File(path)
                                if (!f.exists() || !f.isFile || !seen.add(path)) continue
                                val title = cur.getString(1)?.takeIf { it.isNotBlank() } ?: f.nameWithoutExtension
                                val artist = cur.getString(2)?.takeIf { it.isNotBlank() && it != "<unknown>" } ?: "Unknown Artist"
                                val album = cur.getString(3)?.takeIf { it.isNotBlank() } ?: (f.parentFile?.name ?: "Music")
                                val durMs = cur.getLong(4)
                                val sz = cur.getLong(5)
                                val ext = f.extension.uppercase()
                                if (count > 0) sb.append(',')
                                sb.append("""{"path":"${esc(path)}","title":"${esc(title)}","artist":"${esc(artist)}","album":"${esc(album)}","folder":"${esc(f.parentFile?.name ?: "Music")}","ext":"${esc(ext)}","durationMs":$durMs,"size":$sz}""")
                                count++
                            }
                        }
                    } catch (_: Throwable) {}
                    sb.append("]}")
                    writeLineUtf8(dos, sb.toString())
                }

                reqLine.startsWith("AUDIO_COVER ") -> {
                    val path = reqLine.substring(12).trim()
                    var b64 = ""
                    try {
                        val mmr = MediaMetadataRetriever()
                        mmr.setDataSource(path)
                        val pic = mmr.embeddedPicture
                        mmr.release()
                        if (pic != null && pic.size > 64) {
                            b64 = Base64.encodeToString(pic, Base64.NO_WRAP)
                        } else {
                            val dir = File(path).parentFile
                            val sidecar = listOf("cover.jpg", "cover.png", "folder.jpg", "folder.png", "front.jpg")
                                .mapNotNull { n -> dir?.let { File(it, n) } }
                                .firstOrNull { it.exists() && it.isFile && it.length() in 65..2_500_000 }
                            if (sidecar != null) b64 = Base64.encodeToString(sidecar.readBytes(), Base64.NO_WRAP)
                        }
                    } catch (_: Throwable) {}
                    writeLineUtf8(dos, """{"ok":${b64.isNotEmpty()},"b64":"$b64"}""")
                }

                reqLine.startsWith("AUDIO_LYRICS ") -> {
                    val path = reqLine.substring(13).trim()
                    var lrcText = ""
                    try {
                        val f = File(path)
                        val base = f.nameWithoutExtension
                        val lrcFile = f.parentFile?.let { dir ->
                            listOf("$base.lrc", "$base.LRC", "$base.fa.lrc").map { File(dir, it) }.firstOrNull { it.exists() && it.isFile }
                        }
                        if (lrcFile != null) {
                            val raw = lrcFile.readBytes()
                            lrcText = if (raw.size >= 2 && raw[0] == 0xFF.toByte() && raw[1] == 0xFE.toByte()) {
                                String(raw, 2, raw.size - 2, Charsets.UTF_16LE)
                            } else if (raw.size >= 2 && raw[0] == 0xFE.toByte() && raw[1] == 0xFF.toByte()) {
                                String(raw, 2, raw.size - 2, Charsets.UTF_16BE)
                            } else {
                                String(raw, StandardCharsets.UTF_8).removePrefix("﻿")
                            }
                        }
                    } catch (_: Throwable) {}
                    val b64 = Base64.encodeToString(lrcText.toByteArray(StandardCharsets.UTF_8), Base64.NO_WRAP)
                    writeLineUtf8(dos, """{"ok":${lrcText.isNotEmpty()},"b64":"$b64"}""")
                }

                reqLine.startsWith("AUDIO_STREAM ") -> {
                    val rest = reqLine.substring(13).trim()
                    val sp = rest.indexOf(' ')
                    val offset = if (sp > 0) (rest.substring(0, sp).toLongOrNull() ?: 0L) else 0L
                    val path = if (sp > 0) rest.substring(sp + 1).trim() else rest
                    val f = File(path)
                    if (!f.exists() || !f.isFile) {
                        writeLineUtf8(dos, """{"ok":false,"error":"not_found"}""")
                    } else {
                        val len = f.length()
                        val start = offset.coerceIn(0L, len)
                        sock.soTimeout = 0
                        writeLineUtf8(dos, """{"ok":true,"size":$len,"offset":$start,"name":"${esc(f.name)}"}""")
                        RandomAccessFile(f, "r").use { raf ->
                            raf.seek(start)
                            val buf = ByteArray(262144)
                            while (isRunning) {
                                val n = raf.read(buf)
                                if (n <= 0) break
                                dos.write(buf, 0, n)
                            }
                            dos.flush()
                        }
                    }
                }

                reqLine.startsWith("DISMISS_NOTIF ") -> {
                    val key = reqLine.substring(14).trim()
                    val ok = SyncFrameNotificationListener.dismissByKey(key)
                    writeLineUtf8(dos, """{"ok":$ok}""")
                }

                reqLine.startsWith("REPLY_NOTIF ") -> {
                    val rest = reqLine.substring(12)
                    val sp = rest.indexOf(' ')
                    val ok = if (sp > 0) {
                        val key = rest.substring(0, sp)
                        val txt = String(Base64.decode(rest.substring(sp + 1).trim(), Base64.DEFAULT), StandardCharsets.UTF_8)
                        SyncFrameNotificationListener.replyByKey(key, txt)
                    } else false
                    writeLineUtf8(dos, """{"ok":$ok}""")
                }

                reqLine == "PLAYER_LIST" -> {
                    val intent = Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_APP_MUSIC)
                    val found = packageManager.queryIntentActivities(intent, 0).distinctBy { it.activityInfo.packageName }
                    val sb = StringBuilder("""{"ok":true,"players":[""")
                    found.forEachIndexed { idx, ri ->
                        if (idx > 0) sb.append(',')
                        sb.append("""{"pkg":"${esc(ri.activityInfo.packageName)}","label":"${esc(ri.loadLabel(packageManager).toString())}"}""")
                    }
                    sb.append("]}")
                    writeLineUtf8(dos, sb.toString())
                }

                reqLine.startsWith("PLAYER_LAUNCH ") -> {
                    val pkg = reqLine.substring(14).trim()
                    val ok = try {
                        val li = packageManager.getLaunchIntentForPackage(pkg)
                        if (li != null) { li.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK); startActivity(li); true } else false
                    } catch (_: Throwable) { false }
                    writeLineUtf8(dos, """{"ok":$ok}""")
                }

                reqLine == "NOTIFS" -> {
                    SyncFrameNotificationListener.activeInstance?.refreshSnapshot()
                    val sb = StringBuilder("""{"ok":true,"items":[""")
                    SyncFrameNotificationListener.recentNotifications.take(25).forEachIndexed { i, n ->
                        if (i > 0) sb.append(',')
                        sb.append("""{"key":"${esc(n.key)}","pkg":"${esc(n.pkg)}","title":"${esc(n.title)}","text":"${esc(n.text)}","canReply":${n.canReply}}""")
                    }
                    sb.append("]}")
                    writeLineUtf8(dos, sb.toString())
                }

                reqLine.startsWith("MEDIA ") -> {
                    val act = reqLine.substring(6).trim()
                    val ok = SyncFrameNotificationListener.sendMediaAction(this, act)
                    val media = SyncFrameNotificationListener.queryActiveMedia(this)
                    writeLineUtf8(dos, """{"ok":$ok,"title":"${esc(media.title)}","artist":"${esc(media.artist)}","playing":${media.isPlaying}}""")
                }

                reqLine.startsWith("DND ") -> {
                    val on = reqLine.substring(4).trim() == "1"
                    val ok = try {
                        val nm = getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
                        if (nm.isNotificationPolicyAccessGranted) {
                            nm.setInterruptionFilter(if (on) NotificationManager.INTERRUPTION_FILTER_PRIORITY else NotificationManager.INTERRUPTION_FILTER_ALL)
                            true
                        } else false
                    } catch (_: Throwable) { false }
                    writeLineUtf8(dos, """{"ok":$ok,"dnd":$on}""")
                }

                reqLine.startsWith("WEBCAM_START ") -> {
                    // Format: WEBCAM_START <front|rear> <width> <height> <torch 0|1>
                    val parts = reqLine.substring(13).trim().split(" ")
                    val front = parts.getOrNull(0)?.equals("front", true) == true
                    val w = parts.getOrNull(1)?.toIntOrNull() ?: 1920
                    val h = parts.getOrNull(2)?.toIntOrNull() ?: 1080
                    val fps = if (parts.size >= 5) (parts.getOrNull(3)?.toIntOrNull() ?: 30) else 30
                    val torch = if (parts.size >= 5) (parts.getOrNull(4) == "1") else (parts.getOrNull(3) == "1")
                    sock.soTimeout = 0
                    try { activeWebcamSocket?.close() } catch (_: Throwable) {}
                    activeWebcamSocket = sock
                    lastEvent = "Streaming Camera2 (${if (front) "Front" else "Rear"} ${w}x${h}@${fps})"
                    try { webcamStreamer.streamBlocking(dos, front, w, h, fps, torch) } finally { if (activeWebcamSocket === sock) activeWebcamSocket = null }
                }

                reqLine.startsWith("WEBCAM_CTRL ") -> {
                    val parts = reqLine.substring(12).trim().split(" ")
                    val front = parts.getOrNull(0)?.equals("front", true) == true
                    val torch = parts.getOrNull(1) == "1"
                    val zoom = parts.getOrNull(2)?.toFloatOrNull() ?: 1.0f
                    webcamStreamer.updateControls(front, torch, zoom)
                    writeLineUtf8(dos, """{"ok":true}""")
                }

                reqLine.startsWith("SYNC_THEME ") -> {
                    val parts = reqLine.substring(11).trim().split(" ")
                    val dm = parts.getOrNull(0) ?: "FrostyGlass"
                    val ph = parts.getOrNull(1) ?: "#F72585"
                    val sh = parts.getOrNull(2) ?: "#7209B7"
                    val lg = parts.getOrNull(3) ?: ThemeBridge.language.value
                    val bl = parts.getOrNull(4)?.toFloatOrNull() ?: ThemeBridge.blurLevel.value
                    mainHandler.post { ThemeBridge.apply(this, dm, ph, sh, lg, bl, persist = true) }
                    lastEvent = "Theme synced ($dm • $ph)"
                    writeLineUtf8(dos, """{"ok":true,"synced":true}""")
                }

                reqLine == "WEBCAM_STOP" -> {
                    webcamStreamer.stop()
                    try { activeWebcamSocket?.close() } catch (_: Throwable) {}
                    activeWebcamSocket = null
                    writeLineUtf8(dos, """{"ok":true}""")
                }

                else -> writeLineUtf8(dos, """{"ok":false,"error":"unknown"}""")
            }
        } catch (_: Throwable) {
        } finally {
            activeClients = maxOf(0, activeClients - 1)
            try { sock.close() } catch (_: Throwable) {}
        }
    }
}
