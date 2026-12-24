package com.syncframe.link

import android.appwidget.AppWidgetHost
import android.appwidget.AppWidgetHostView
import android.appwidget.AppWidgetManager
import android.appwidget.AppWidgetProviderInfo
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.drawable.Drawable
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import android.util.Base64
import android.util.DisplayMetrics
import android.view.MotionEvent
import android.view.View
import android.widget.RemoteViews
import org.json.JSONArray
import org.json.JSONObject
import java.io.ByteArrayOutputStream
import java.util.concurrent.ConcurrentHashMap

class WidgetHostBridge(
    private val context: Context,
    private val onSendJson: (JSONObject) -> Unit
) {
    private val hostId = 0x5346 // "SF"
    private val appWidgetManager = AppWidgetManager.getInstance(context)
    private val mainHandler = Handler(Looper.getMainLooper())
    private val activeViews = ConcurrentHashMap<Int, BoundWidgetEntry>()
    private val sysToClientMap = ConcurrentHashMap<Int, Int>()

    private inner class LiveCaptureWidgetHostView(ctx: Context) : AppWidgetHostView(ctx) {
        var clientWidgetId: Int = 0
        override fun updateAppWidget(remoteViews: RemoteViews?) {
            super.updateAppWidget(remoteViews)
            val entry = activeViews[clientWidgetId] ?: return
            mainHandler.postDelayed({ renderAndPush(entry, allowPreviewFallback = false) }, 140)
        }
    }

    private inner class LuminaAppWidgetHost(ctx: Context, id: Int) : AppWidgetHost(ctx, id) {
        override fun onCreateView(
            context: Context,
            appWidgetId: Int,
            appWidget: AppWidgetProviderInfo?
        ): AppWidgetHostView {
            val v = LiveCaptureWidgetHostView(context)
            v.clientWidgetId = sysToClientMap[appWidgetId] ?: 0
            return v
        }
    }

    private var appWidgetHost: LuminaAppWidgetHost? = null

    private data class BoundWidgetEntry(
        val clientWidgetId: Int,
        val systemWidgetId: Int,
        val provider: String,
        val info: AppWidgetProviderInfo,
        val view: AppWidgetHostView,
        val widthPx: Int,
        val heightPx: Int
    )

    fun start() {
        mainHandler.post {
            try {
                if (appWidgetHost == null) {
                    appWidgetHost = LuminaAppWidgetHost(context, hostId)
                }
                appWidgetHost?.startListening()
            } catch (_: Throwable) {}
        }
    }

    fun stop() {
        mainHandler.post {
            try { appWidgetHost?.stopListening() } catch (_: Throwable) {}
            activeViews.clear()
            sysToClientMap.clear()
        }
    }

    fun canBindAnyWidget(): Boolean {
        return try {
            val providers = appWidgetManager.installedProviders
            if (providers.isEmpty()) return true
            val host = appWidgetHost ?: LuminaAppWidgetHost(context, hostId)
            val testId = host.allocateAppWidgetId()
            val ok = appWidgetManager.bindAppWidgetIdIfAllowed(testId, providers[0].provider)
            try { host.deleteAppWidgetId(testId) } catch (_: Throwable) {}
            ok
        } catch (_: Throwable) {
            false
        }
    }

    /**
     * Streams installed Android phone widgets in fast progressive batches of 10
     * using thread-safe Drawable preview APIs (NEVER inflating Views off the UI thread!).
     */
    fun streamInstalledWidgetsInBatches() {
        val pm = context.packageManager
        val providers: List<AppWidgetProviderInfo> = try {
            appWidgetManager.installedProviders.sortedWith(
                compareBy(
                    { try { pm.getApplicationLabel(pm.getApplicationInfo(it.provider.packageName, 0)).toString().lowercase() } catch (_: Throwable) { it.provider.packageName } },
                    { (try { it.loadLabel(pm) } catch (_: Throwable) { "" } ?: "").lowercase() }
                )
            )
        } catch (_: Throwable) {
            emptyList()
        }

        if (providers.isEmpty()) {
            onSendJson(JSONObject().apply {
                put("type", "widgets_list")
                put("append", false)
                put("widgets", JSONArray())
            })
            return
        }

        val batchSize = 10
        var chunkIdx = 0
        var idx = 0
        while (idx < providers.size) {
            val end = minOf(idx + batchSize, providers.size)
            val arr = JSONArray()
            for (i in idx until end) {
                val info = providers[i]
                try {
                    val appName = try {
                        pm.getApplicationLabel(pm.getApplicationInfo(info.provider.packageName, 0)).toString()
                    } catch (_: Throwable) {
                        info.provider.packageName
                    }
                    val label = info.loadLabel(pm)?.takeIf { it.isNotBlank() } ?: info.provider.shortClassName
                    val previewB64 = captureSafePreviewBase64(info)

                    val obj = JSONObject()
                    obj.put("provider", info.provider.flattenToShortString())
                    obj.put("pkg", info.provider.packageName)
                    obj.put("app", appName)
                    obj.put("label", label)
                    obj.put("minW", info.minWidth.coerceIn(140, 360))
                    obj.put("minH", info.minHeight.coerceIn(80, 260))
                    if (previewB64 != null) obj.put("preview", previewB64)
                    arr.put(obj)
                } catch (_: Throwable) {}
            }
            onSendJson(JSONObject().apply {
                put("type", "widgets_list")
                put("append", chunkIdx > 0)
                put("widgets", arr)
            })
            chunkIdx++
            idx = end
        }
    }

    private fun captureSafePreviewBase64(info: AppWidgetProviderInfo): String? {
        try {
            val prevDraw: Drawable? = try {
                info.loadPreviewImage(context, DisplayMetrics.DENSITY_MEDIUM)
            } catch (_: Throwable) { null }
            if (prevDraw != null) {
                return drawableToThumbnailBase64(prevDraw, 180, 110)
            }
            val iconDraw: Drawable? = try {
                info.loadIcon(context, DisplayMetrics.DENSITY_MEDIUM)
            } catch (_: Throwable) { null }
            if (iconDraw != null) {
                return drawableToThumbnailBase64(iconDraw, 96, 96)
            }
        } catch (_: Throwable) {}
        return null
    }

    private fun drawableToThumbnailBase64(drawable: Drawable, maxW: Int, maxH: Int): String? {
        return try {
            val iw = drawable.intrinsicWidth.takeIf { it > 0 } ?: maxW
            val ih = drawable.intrinsicHeight.takeIf { it > 0 } ?: maxH
            val scale = minOf(maxW.toFloat() / iw.toFloat(), maxH.toFloat() / ih.toFloat(), 1.0f)
            val tw = (iw * scale).toInt().coerceIn(36, maxW)
            val th = (ih * scale).toInt().coerceIn(36, maxH)
            val bmp = Bitmap.createBitmap(tw, th, Bitmap.Config.ARGB_8888)
            val c = Canvas(bmp)
            drawable.setBounds(0, 0, tw, th)
            drawable.draw(c)
            val out = ByteArrayOutputStream()
            bmp.compress(Bitmap.CompressFormat.PNG, 85, out)
            bmp.recycle()
            Base64.encodeToString(out.toByteArray(), Base64.NO_WRAP)
        } catch (_: Throwable) {
            null
        }
    }

    fun bindWidget(clientWidgetId: Int, providerStr: String, widthPx: Int, heightPx: Int) {
        mainHandler.post {
            try {
                if (appWidgetHost == null) {
                    appWidgetHost = LuminaAppWidgetHost(context, hostId)
                    appWidgetHost?.startListening()
                }
                val host = appWidgetHost ?: return@post
                val comp = ComponentName.unflattenFromString(providerStr) ?: return@post
                val info = appWidgetManager.installedProviders.firstOrNull { it.provider == comp } ?: return@post

                activeViews.remove(clientWidgetId)?.let { old ->
                    sysToClientMap.remove(old.systemWidgetId)
                    try { host.deleteAppWidgetId(old.systemWidgetId) } catch (_: Throwable) {}
                }

                val sysId = host.allocateAppWidgetId()
                val bound = appWidgetManager.bindAppWidgetIdIfAllowed(sysId, comp)
                if (!bound) {
                    host.deleteAppWidgetId(sysId)
                    onSendJson(JSONObject().apply {
                        put("type", "widget_bind_denied")
                        put("widget_id", clientWidgetId)
                        put("provider", providerStr)
                        put("width", widthPx)
                        put("height", heightPx)
                    })
                    return@post
                }

                sysToClientMap[sysId] = clientWidgetId
                val hostView = host.createView(context, sysId, info)
                if (hostView is LiveCaptureWidgetHostView) hostView.clientWidgetId = clientWidgetId
                hostView.setAppWidget(sysId, info)

                // Notify widget provider of dimensions + send explicit APPWIDGET_UPDATE wake broadcast!
                val density = context.resources.displayMetrics.density.coerceAtLeast(1.0f)
                val wDp = (widthPx / density).toInt().coerceAtLeast(110)
                val hDp = (heightPx / density).toInt().coerceAtLeast(64)
                val opts = Bundle().apply {
                    putInt(AppWidgetManager.OPTION_APPWIDGET_MIN_WIDTH, wDp)
                    putInt(AppWidgetManager.OPTION_APPWIDGET_MAX_WIDTH, wDp)
                    putInt(AppWidgetManager.OPTION_APPWIDGET_MIN_HEIGHT, hDp)
                    putInt(AppWidgetManager.OPTION_APPWIDGET_MAX_HEIGHT, hDp)
                }
                try {
                    @Suppress("DEPRECATION")
                    hostView.updateAppWidgetSize(opts, wDp, hDp, wDp, hDp)
                } catch (_: Throwable) {}
                try {
                    val upd = Intent(AppWidgetManager.ACTION_APPWIDGET_UPDATE).apply {
                        component = comp
                        putExtra(AppWidgetManager.EXTRA_APPWIDGET_IDS, intArrayOf(sysId))
                    }
                    context.sendBroadcast(upd)
                } catch (_: Throwable) {}

                val entry = BoundWidgetEntry(clientWidgetId, sysId, providerStr, info, hostView, widthPx, heightPx)
                activeViews[clientWidgetId] = entry

                // Multi-stage capture: immediate (with preview fallback if empty), then live RemoteViews refreshes!
                renderAndPush(entry, allowPreviewFallback = true)
                mainHandler.postDelayed({ renderAndPush(entry, allowPreviewFallback = false) }, 650)
                mainHandler.postDelayed({ renderAndPush(entry, allowPreviewFallback = false) }, 2000)
            } catch (_: Throwable) {}
        }
    }

    fun unbindWidget(clientWidgetId: Int) {
        mainHandler.post {
            val e = activeViews.remove(clientWidgetId) ?: return@post
            sysToClientMap.remove(e.systemWidgetId)
            try { appWidgetHost?.deleteAppWidgetId(e.systemWidgetId) } catch (_: Throwable) {}
        }
    }

    fun dispatchTap(clientWidgetId: Int, xNorm: Double, yNorm: Double) {
        mainHandler.post {
            val e = activeViews[clientWidgetId] ?: return@post
            try {
                val x = (xNorm * e.widthPx).toFloat()
                val y = (yNorm * e.heightPx).toFloat()
                val now = SystemClock.uptimeMillis()
                val down = MotionEvent.obtain(now, now, MotionEvent.ACTION_DOWN, x, y, 0)
                val up = MotionEvent.obtain(now, now + 45, MotionEvent.ACTION_UP, x, y, 0)
                e.view.dispatchTouchEvent(down)
                e.view.dispatchTouchEvent(up)
                down.recycle()
                up.recycle()
                mainHandler.postDelayed({ renderAndPush(e, allowPreviewFallback = false) }, 350)
            } catch (_: Throwable) {}
        }
    }

    fun refreshAllFrames() {
        mainHandler.post {
            for (e in activeViews.values) {
                renderAndPush(e, allowPreviewFallback = false)
            }
        }
    }

    private fun hasVisiblePixels(bmp: Bitmap): Boolean {
        val stepX = maxOf(1, bmp.width / 16)
        val stepY = maxOf(1, bmp.height / 16)
        var y = 0
        while (y < bmp.height) {
            var x = 0
            while (x < bmp.width) {
                if (Color.alpha(bmp.getPixel(x, y)) > 16) return true
                x += stepX
            }
            y += stepY
        }
        return false
    }

    private fun renderAndPush(entry: BoundWidgetEntry, allowPreviewFallback: Boolean) {
        try {
            val wSpec = View.MeasureSpec.makeMeasureSpec(entry.widthPx, View.MeasureSpec.EXACTLY)
            val hSpec = View.MeasureSpec.makeMeasureSpec(entry.heightPx, View.MeasureSpec.EXACTLY)
            entry.view.measure(wSpec, hSpec)
            entry.view.layout(0, 0, entry.widthPx, entry.heightPx)

            val bmp = Bitmap.createBitmap(entry.widthPx, entry.heightPx, Bitmap.Config.ARGB_8888)
            val canvas = Canvas(bmp)
            entry.view.draw(canvas)

            val visible = hasVisiblePixels(bmp)
            var pngB64: String? = null
            if (visible) {
                val out = ByteArrayOutputStream()
                bmp.compress(Bitmap.CompressFormat.PNG, 90, out)
                pngB64 = Base64.encodeToString(out.toByteArray(), Base64.NO_WRAP)
            }
            bmp.recycle()

            if (pngB64 == null && allowPreviewFallback) {
                pngB64 = captureSafePreviewBase64(entry.info)
            }
            if (pngB64 == null) return

            val msg = JSONObject().apply {
                put("type", "widget_frame")
                put("widget_id", entry.clientWidgetId)
                put("provider", entry.provider)
                put("width", entry.widthPx)
                put("height", entry.heightPx)
                put("png", pngB64)
            }
            onSendJson(msg)
        } catch (_: Throwable) {}
    }
}
