package com.syncframe.link

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.Service
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.drawable.BitmapDrawable
import android.graphics.drawable.Drawable
import android.os.Build
import android.os.IBinder
import android.util.Base64
import org.json.JSONArray
import org.json.JSONObject
import java.io.BufferedReader
import java.io.ByteArrayOutputStream
import java.io.InputStreamReader
import java.io.PrintWriter
import java.net.Socket
import java.util.concurrent.Executors

class SyncFrameLinkService : Service() {

    companion object {
        @Volatile var isConnected: Boolean = false
        private const val PORT = 27189
        private const val CH_ID = "syncframe_link_channel"
    }

    @Volatile private var running = true
    private val ioPool = Executors.newSingleThreadExecutor()
    private val writeLock = Any()
    @Volatile private var writer: PrintWriter? = null
    private lateinit var widgetBridge: WidgetHostBridge

    override fun onCreate() {
        super.onCreate()
        startForegroundNotif()
        widgetBridge = WidgetHostBridge(this) { json -> sendJson(json) }
        widgetBridge.start()
        Thread { connectLoop() }.apply { isDaemon = true }.start()
    }

    private fun startForegroundNotif() {
        val nm = getSystemService(NOTIFICATION_SERVICE) as NotificationManager
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            val ch = NotificationChannel(CH_ID, "SyncFrame Link Bridge", NotificationManager.IMPORTANCE_LOW)
            nm.createNotificationChannel(ch)
        }
        val b = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            Notification.Builder(this, CH_ID)
        } else {
            @Suppress("DEPRECATION") Notification.Builder(this)
        }
        val notif = b
            .setContentTitle("SyncFrame Link")
            .setContentText("Connected to SyncFrame Desktop")
            .setSmallIcon(R.drawable.ic_syncframe_link)
            .build()
        startForeground(101, notif)
    }

    private fun connectLoop() {
        while (running) {
            var sock: Socket? = null
            try {
                sock = Socket("127.0.0.1", PORT)
                sock.tcpNoDelay = true
                synchronized(writeLock) {
                    writer = PrintWriter(sock.getOutputStream(), true)
                }
                isConnected = true
                sendJson(JSONObject().put("type", "hello").put("version", "0.1.1"))

                val reader = BufferedReader(InputStreamReader(sock.getInputStream()))
                while (running) {
                    val line = reader.readLine() ?: break
                    handleCommand(line)
                }
            } catch (_: Throwable) {
                // Retry calmly while waiting for PC ADB reverse tunnel
            } finally {
                isConnected = false
                synchronized(writeLock) { writer = null }
                try { sock?.close() } catch (_: Throwable) {}
            }
            try { Thread.sleep(2500) } catch (_: Throwable) {}
        }
    }

    private fun handleCommand(rawLine: String) {
        try {
            val obj = JSONObject(rawLine)
            when (obj.optString("type")) {
                "get_apps_icons" -> ioPool.execute { pushExactAppIconsCatalog() }
                "get_widgets" -> ioPool.execute { sendJson(widgetBridge.listInstalledWidgetsJson()) }
                "bind_widget" -> widgetBridge.bindWidget(
                    obj.optInt("widget_id"),
                    obj.optString("provider"),
                    obj.optInt("width", 280),
                    obj.optInt("height", 160)
                )
                "unbind_widget" -> widgetBridge.unbindWidget(obj.optInt("widget_id"))
                "widget_tap" -> widgetBridge.dispatchTap(
                    obj.optInt("widget_id"),
                    obj.optDouble("x", 0.5),
                    obj.optDouble("y", 0.5)
                )
            }
        } catch (_: Throwable) {}
    }

    private fun pushExactAppIconsCatalog() {
        try {
            val pm = packageManager
            val mainIntent = Intent(Intent.ACTION_MAIN, null).addCategory(Intent.CATEGORY_LAUNCHER)
            val resolved = pm.queryIntentActivities(mainIntent, 0)
            val batch = JSONArray()
            val seen = HashSet<String>()

            for (ri in resolved) {
                val pkg = ri.activityInfo?.packageName ?: continue
                if (!seen.add(pkg)) continue
                val label = ri.loadLabel(pm)?.toString() ?: pkg
                val iconDrawable = try { ri.loadIcon(pm) } catch (_: Throwable) { null } ?: continue
                val pngB64 = drawableToPngBase64(iconDrawable, 96) ?: continue

                batch.put(JSONObject().apply {
                    put("pkg", pkg)
                    put("label", label)
                    put("icon", pngB64)
                })

                // Flush in crisp 20-icon chunks so Windows updates progressively in real time!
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
        return try {
            val bmp = if (drawable is BitmapDrawable && drawable.bitmap != null &&
                drawable.bitmap.width <= sizePx && drawable.bitmap.height <= sizePx
            ) {
                drawable.bitmap
            } else {
                val b = Bitmap.createBitmap(sizePx, sizePx, Bitmap.Config.ARGB_8888)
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
        }
    }

    private fun sendJson(json: JSONObject) {
        val text = json.toString()
        synchronized(writeLock) {
            try { writer?.println(text) } catch (_: Throwable) {}
        }
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int = START_STICKY
    override fun onBind(intent: Intent?): IBinder? = null

    override fun onDestroy() {
        running = false
        widgetBridge.stop()
        ioPool.shutdownNow()
        super.onDestroy()
    }
}
