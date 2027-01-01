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
import android.graphics.PixelFormat
import android.graphics.drawable.Drawable
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import android.provider.Settings
import android.util.Base64
import android.util.DisplayMetrics
import android.view.ContextThemeWrapper
import android.view.Gravity
import android.view.MotionEvent
import android.view.View
import android.view.ViewTreeObserver
import android.view.WindowManager
import android.widget.FrameLayout
import android.widget.RemoteViews
import org.json.JSONObject
import java.io.ByteArrayOutputStream
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit

class WidgetHostBridge(
    private val context: Context,
    private val onEvent: (JSONObject) -> Unit = {}
) {
    private val hostId = 0x5346
    private val themedContext: Context = ContextThemeWrapper(context, android.R.style.Theme_DeviceDefault_NoActionBar)
    private val appWidgetManager = AppWidgetManager.getInstance(context)
    private val windowManager = context.getSystemService(Context.WINDOW_SERVICE) as WindowManager
    private val mainHandler = Handler(Looper.getMainLooper())
    private val activeViews = ConcurrentHashMap<Int, BoundWidgetEntry>()
    private val sysToClientMap = ConcurrentHashMap<Int, Int>()
    private val latestFrames = ConcurrentHashMap<Int, String>()
    private val latestStatuses = ConcurrentHashMap<Int, String>()

    private inner class LiveWidgetHostView(ctx: Context) : AppWidgetHostView(ctx) {
        var clientWidgetId: Int = 0
        override fun updateAppWidget(remoteViews: RemoteViews?) {
            super.updateAppWidget(remoteViews)
            val entry = activeViews[clientWidgetId] ?: return
            scheduleCapture(entry, 180)
        }
    }

    private inner class LuminaAppWidgetHost(ctx: Context, id: Int) : AppWidgetHost(ctx, id) {
        override fun onCreateView(context: Context, appWidgetId: Int, appWidget: AppWidgetProviderInfo?): AppWidgetHostView {
            return LiveWidgetHostView(themedContext).apply {
                clientWidgetId = sysToClientMap[appWidgetId] ?: 0
            }
        }
    }

    private var appWidgetHost: LuminaAppWidgetHost? = null

    private data class BoundWidgetEntry(
        val clientWidgetId: Int,
        val systemWidgetId: Int,
        val provider: String,
        val info: AppWidgetProviderInfo,
        val view: AppWidgetHostView,
        val overlayWrapper: FrameLayout?,
        val widthPx: Int,
        val heightPx: Int,
        var pendingCapture: Runnable? = null,
        var preDrawListener: ViewTreeObserver.OnPreDrawListener? = null,
        var lastFrameHash: Int = 0
    )

    val activeWidgetCount: Int get() = activeViews.size

    fun hasOverlayPermission(): Boolean =
        Build.VERSION.SDK_INT < Build.VERSION_CODES.M || Settings.canDrawOverlays(context)

    fun start() {
        mainHandler.post {
            try {
                if (appWidgetHost == null) appWidgetHost = LuminaAppWidgetHost(themedContext, hostId)
                appWidgetHost?.startListening()
            } catch (_: Throwable) {}
        }
    }

    fun stop() {
        mainHandler.post {
            activeViews.values.forEach { detachOverlay(it) }
            try { appWidgetHost?.stopListening() } catch (_: Throwable) {}
            activeViews.clear()
            sysToClientMap.clear()
            latestFrames.clear()
            latestStatuses.clear()
        }
    }

    fun canBindAnyWidget(): Boolean {
        return try {
            val providers = appWidgetManager.installedProviders
            if (providers.isEmpty()) return true
            val host = appWidgetHost ?: LuminaAppWidgetHost(themedContext, hostId)
            val testId = host.allocateAppWidgetId()
            val ok = appWidgetManager.bindAppWidgetIdIfAllowed(testId, providers[0].provider)
            try { host.deleteAppWidgetId(testId) } catch (_: Throwable) {}
            ok
        } catch (_: Throwable) { false }
    }

    fun getLatestFrameBase64(clientWidgetId: Int): String = latestFrames[clientWidgetId].orEmpty()
    fun getLatestStatus(clientWidgetId: Int): String = latestStatuses[clientWidgetId].orEmpty()

    fun bindWidgetBlocking(clientWidgetId: Int, providerStr: String, widthDp: Int, heightDp: Int): Pair<Boolean, String> {
        val latch = CountDownLatch(1)
        var boundOk = false
        var msg = ""
        mainHandler.post {
            try {
                if (appWidgetHost == null) {
                    appWidgetHost = LuminaAppWidgetHost(themedContext, hostId)
                    appWidgetHost?.startListening()
                }
                val host = appWidgetHost
                val comp = ComponentName.unflattenFromString(providerStr)
                val info = if (comp != null) appWidgetManager.installedProviders.firstOrNull { it.provider == comp } else null
                if (host == null || comp == null || info == null) {
                    msg = "provider_not_found"
                    latch.countDown()
                    return@post
                }

                activeViews.remove(clientWidgetId)?.let { old ->
                    detachOverlay(old)
                    sysToClientMap.remove(old.systemWidgetId)
                    try { host.deleteAppWidgetId(old.systemWidgetId) } catch (_: Throwable) {}
                }

                val sysId = host.allocateAppWidgetId()
                if (!appWidgetManager.bindAppWidgetIdIfAllowed(sysId, comp)) {
                    host.deleteAppWidgetId(sysId)
                    captureSafePreviewBase64(info)?.let { latestFrames[clientWidgetId] = it }
                    msg = "bind_denied"
                    latestStatuses[clientWidgetId] = msg
                    onEvent(JSONObject().put("type", "widget_bind_denied").put("widget_id", clientWidgetId).put("provider", providerStr))
                    latch.countDown()
                    return@post
                }

                sysToClientMap[sysId] = clientWidgetId
                val hostView = host.createView(themedContext, sysId, info)
                if (hostView is LiveWidgetHostView) hostView.clientWidgetId = clientWidgetId
                hostView.setAppWidget(sysId, info)

                val density = context.resources.displayMetrics.density.coerceAtLeast(1.0f)
                val wDp = widthDp.coerceIn(120, 420)
                val hDp = heightDp.coerceIn(64, 340)
                val renderW = (wDp * density).toInt().coerceIn(220, 1280)
                val renderH = (hDp * density).toInt().coerceIn(110, 960)
                val wrapper = attachInvisibleOverlay(hostView, renderW, renderH)

                val opts = Bundle().apply {
                    putInt(AppWidgetManager.OPTION_APPWIDGET_MIN_WIDTH, wDp)
                    putInt(AppWidgetManager.OPTION_APPWIDGET_MAX_WIDTH, wDp)
                    putInt(AppWidgetManager.OPTION_APPWIDGET_MIN_HEIGHT, hDp)
                    putInt(AppWidgetManager.OPTION_APPWIDGET_MAX_HEIGHT, hDp)
                }
                try { @Suppress("DEPRECATION") hostView.updateAppWidgetSize(opts, wDp, hDp, wDp, hDp) } catch (_: Throwable) {}
                try {
                    context.sendBroadcast(Intent(AppWidgetManager.ACTION_APPWIDGET_UPDATE).apply {
                        component = comp
                        putExtra(AppWidgetManager.EXTRA_APPWIDGET_IDS, intArrayOf(sysId))
                    })
                } catch (_: Throwable) {}

                val entry = BoundWidgetEntry(clientWidgetId, sysId, providerStr, info, hostView, wrapper, renderW, renderH)
                activeViews[clientWidgetId] = entry

                if (wrapper != null) {
                    val preDraw = ViewTreeObserver.OnPreDrawListener {
                        scheduleCapture(entry, 320)
                        true
                    }
                    entry.preDrawListener = preDraw
                    try { hostView.viewTreeObserver.addOnPreDrawListener(preDraw) } catch (_: Throwable) {}
                    msg = "live"
                } else {
                    msg = "no_overlay_permission"
                }
                latestStatuses[clientWidgetId] = msg

                renderAndCache(entry, allowPreviewFallback = true)
                mainHandler.postDelayed({ renderAndCache(entry, allowPreviewFallback = false) }, 500)
                mainHandler.postDelayed({ renderAndCache(entry, allowPreviewFallback = false) }, 1600)
                boundOk = true
            } catch (ex: Throwable) {
                msg = ex.javaClass.simpleName
                latestStatuses[clientWidgetId] = msg
            } finally {
                latch.countDown()
            }
        }
        try { latch.await(2000, TimeUnit.MILLISECONDS) } catch (_: Throwable) {}
        return Pair(boundOk, msg)
    }

    fun refreshWidgetSync(clientWidgetId: Int): String {
        val entry = activeViews[clientWidgetId] ?: return latestFrames[clientWidgetId].orEmpty()
        val latch = CountDownLatch(1)
        mainHandler.post {
            try { renderAndCache(entry, allowPreviewFallback = true) } finally { latch.countDown() }
        }
        try { latch.await(1200, TimeUnit.MILLISECONDS) } catch (_: Throwable) {}
        return latestFrames[clientWidgetId].orEmpty()
    }

    fun unbindWidget(clientWidgetId: Int) {
        mainHandler.post {
            val e = activeViews.remove(clientWidgetId)
            latestFrames.remove(clientWidgetId)
            latestStatuses.remove(clientWidgetId)
            if (e != null) {
                detachOverlay(e)
                sysToClientMap.remove(e.systemWidgetId)
                try { appWidgetHost?.deleteAppWidgetId(e.systemWidgetId) } catch (_: Throwable) {}
            }
        }
    }

    fun dispatchTap(clientWidgetId: Int, xNorm: Double, yNorm: Double): Boolean {
        val e = activeViews[clientWidgetId] ?: return false
        mainHandler.post {
            try {
                val x = (xNorm.coerceIn(0.0, 1.0) * e.widthPx).toFloat()
                val y = (yNorm.coerceIn(0.0, 1.0) * e.heightPx).toFloat()
                val now = SystemClock.uptimeMillis()
                val down = MotionEvent.obtain(now, now, MotionEvent.ACTION_DOWN, x, y, 0)
                val up = MotionEvent.obtain(now, now + 45, MotionEvent.ACTION_UP, x, y, 0)
                e.view.dispatchTouchEvent(down)
                e.view.dispatchTouchEvent(up)
                down.recycle(); up.recycle()
                scheduleCapture(e, 320)
            } catch (_: Throwable) {}
        }
        return true
    }

    fun refreshAllFrames() {
        mainHandler.post { activeViews.values.forEach { renderAndCache(it, allowPreviewFallback = false) } }
    }

    private fun attachInvisibleOverlay(hostView: AppWidgetHostView, widthPx: Int, heightPx: Int): FrameLayout? {
        if (!hasOverlayPermission()) return null
        return try {
            val wrapper = FrameLayout(themedContext).apply { alpha = 0.004f }
            wrapper.addView(hostView, FrameLayout.LayoutParams(widthPx, heightPx))
            val winType = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY
            else @Suppress("DEPRECATION") WindowManager.LayoutParams.TYPE_PHONE
            val lp = WindowManager.LayoutParams(
                widthPx, heightPx, winType,
                WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or
                    WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE or
                    WindowManager.LayoutParams.FLAG_NOT_TOUCH_MODAL or
                    WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN,
                PixelFormat.TRANSLUCENT
            ).apply { gravity = Gravity.TOP or Gravity.START; x = 0; y = 0 }
            windowManager.addView(wrapper, lp)
            wrapper
        } catch (_: Throwable) { null }
    }

    private fun detachOverlay(e: BoundWidgetEntry) {
        try { e.pendingCapture?.let { mainHandler.removeCallbacks(it) } } catch (_: Throwable) {}
        try { e.preDrawListener?.let { if (e.view.viewTreeObserver.isAlive) e.view.viewTreeObserver.removeOnPreDrawListener(it) } } catch (_: Throwable) {}
        e.overlayWrapper?.let { try { windowManager.removeViewImmediate(it) } catch (_: Throwable) {} }
    }

    private fun scheduleCapture(entry: BoundWidgetEntry, delayMs: Long) {
        try { entry.pendingCapture?.let { mainHandler.removeCallbacks(it) } } catch (_: Throwable) {}
        val r = Runnable { renderAndCache(entry, allowPreviewFallback = false) }
        entry.pendingCapture = r
        mainHandler.postDelayed(r, delayMs)
    }

    private fun renderAndCache(entry: BoundWidgetEntry, allowPreviewFallback: Boolean) {
        try {
            val v: View = entry.view
            if (entry.overlayWrapper == null || v.width <= 0 || v.height <= 0) {
                v.measure(View.MeasureSpec.makeMeasureSpec(entry.widthPx, View.MeasureSpec.EXACTLY), View.MeasureSpec.makeMeasureSpec(entry.heightPx, View.MeasureSpec.EXACTLY))
                v.layout(0, 0, entry.widthPx, entry.heightPx)
            }
            val capW = v.width.takeIf { it > 0 } ?: entry.widthPx
            val capH = v.height.takeIf { it > 0 } ?: entry.heightPx
            val bmp = Bitmap.createBitmap(capW, capH, Bitmap.Config.ARGB_8888)
            var pngB64: String? = null
            try {
                v.draw(Canvas(bmp))
                if (hasVisiblePixels(bmp)) {
                    val maxOutW = 580
                    val sendBmp = if (bmp.width > maxOutW) {
                        val sc = maxOutW.toFloat() / bmp.width.toFloat()
                        Bitmap.createScaledBitmap(bmp, maxOutW, (bmp.height * sc).toInt().coerceAtLeast(48), true)
                    } else bmp
                    try {
                        val out = ByteArrayOutputStream()
                        sendBmp.compress(Bitmap.CompressFormat.PNG, 90, out)
                        pngB64 = Base64.encodeToString(out.toByteArray(), Base64.NO_WRAP)
                    } finally {
                        if (sendBmp !== bmp) sendBmp.recycle()
                    }
                }
            } finally {
                bmp.recycle()
            }

            if (pngB64 == null && allowPreviewFallback) pngB64 = captureSafePreviewBase64(entry.info)
            if (pngB64 == null) return
            val h = pngB64.hashCode()
            if (!allowPreviewFallback && h == entry.lastFrameHash) return
            entry.lastFrameHash = h
            latestFrames[entry.clientWidgetId] = pngB64

            onEvent(JSONObject()
                .put("type", "widget_frame")
                .put("widget_id", entry.clientWidgetId)
                .put("provider", entry.provider)
                .put("width", capW)
                .put("height", capH))
        } catch (_: Throwable) {}
    }

    private fun hasVisiblePixels(bmp: Bitmap): Boolean {
        val sx = maxOf(1, bmp.width / 16)
        val sy = maxOf(1, bmp.height / 16)
        var y = 0
        while (y < bmp.height) {
            var x = 0
            while (x < bmp.width) {
                if (Color.alpha(bmp.getPixel(x, y)) > 16) return true
                x += sx
            }
            y += sy
        }
        return false
    }

    private fun captureSafePreviewBase64(info: AppWidgetProviderInfo): String? {
        try {
            val d: Drawable = try { info.loadPreviewImage(context, DisplayMetrics.DENSITY_MEDIUM) } catch (_: Throwable) { null }
                ?: try { info.loadIcon(context, DisplayMetrics.DENSITY_MEDIUM) } catch (_: Throwable) { null }
                ?: return null
            val iw = d.intrinsicWidth.takeIf { it > 0 } ?: 180
            val ih = d.intrinsicHeight.takeIf { it > 0 } ?: 110
            val sc = minOf(240f / iw, 160f / ih, 1f)
            val tw = (iw * sc).toInt().coerceIn(36, 240)
            val th = (ih * sc).toInt().coerceIn(36, 160)
            val bmp = Bitmap.createBitmap(tw, th, Bitmap.Config.ARGB_8888)
            d.setBounds(0, 0, tw, th)
            d.draw(Canvas(bmp))
            val out = ByteArrayOutputStream()
            bmp.compress(Bitmap.CompressFormat.PNG, 86, out)
            bmp.recycle()
            return Base64.encodeToString(out.toByteArray(), Base64.NO_WRAP)
        } catch (_: Throwable) { return null }
    }
}
