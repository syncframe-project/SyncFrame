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
import android.view.Gravity
import android.view.MotionEvent
import android.view.View
import android.view.ViewTreeObserver
import android.view.WindowManager
import android.widget.FrameLayout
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
    private val windowManager = context.getSystemService(Context.WINDOW_SERVICE) as WindowManager
    private val mainHandler = Handler(Looper.getMainLooper())
    private val activeViews = ConcurrentHashMap<Int, BoundWidgetEntry>()
    private val sysToClientMap = ConcurrentHashMap<Int, Int>()

    private inner class LiveCaptureWidgetHostView(ctx: Context) : AppWidgetHostView(ctx) {
        var clientWidgetId: Int = 0
        override fun updateAppWidget(remoteViews: RemoteViews?) {
            super.updateAppWidget(remoteViews)
            val entry = activeViews[clientWidgetId] ?: return
            scheduleDebouncedCapture(entry, 180)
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
        val overlayWrapper: FrameLayout?,
        val widthPx: Int,
        val heightPx: Int,
        var pendingCapture: Runnable? = null,
        var preDrawListener: ViewTreeObserver.OnPreDrawListener? = null
    )

    val activeWidgetCount: Int
        get() = activeViews.size

    fun hasOverlayPermission(): Boolean {
        return Build.VERSION.SDK_INT < Build.VERSION_CODES.M || Settings.canDrawOverlays(context)
    }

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
            for (e in activeViews.values) {
                detachEntryOverlay(e)
            }
            try { appWidgetHost?.stopListening() } catch (_: Throwable) {}
            activeViews.clear()
            sysToClientMap.clear()
        }
    }

    private fun detachEntryOverlay(e: BoundWidgetEntry) {
        try { e.pendingCapture?.let { mainHandler.removeCallbacks(it) } } catch (_: Throwable) {}
        try {
            e.preDrawListener?.let { l ->
                if (e.view.viewTreeObserver.isAlive) e.view.viewTreeObserver.removeOnPreDrawListener(l)
            }
        } catch (_: Throwable) {}
        if (e.overlayWrapper != null) {
            try { windowManager.removeViewImmediate(e.overlayWrapper) } catch (_: Throwable) {}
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
     * using thread-safe Drawable preview APIs.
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
                return drawableToThumbnailBase64(prevDraw, 200, 120)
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

    /**
     * Attaches the AppWidgetHostView to a real offscreen, non-touchable TYPE_APPLICATION_OVERLAY window
     * so Android gives it a genuine ViewRootImpl, triggers onAttachedToWindow(), inflates RemoteViews
     * properly, and renders real live pixels instead of an empty box!
     */
    private fun attachToInvisibleOverlayWindow(hostView: AppWidgetHostView, widthPx: Int, heightPx: Int): FrameLayout? {
        if (!hasOverlayPermission()) return null
        return try {
            val wrapper = FrameLayout(context).apply {
                // Ultra-low non-zero alpha at on-screen (0,0) keeps Android 15-17 SurfaceFlinger & ViewRootImpl
                // actively laying out and rendering RemoteViews while staying 100% invisible & pass-through!
                alpha = 0.004f
            }
            wrapper.addView(hostView, FrameLayout.LayoutParams(widthPx, heightPx))

            val winType = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY
            } else {
                @Suppress("DEPRECATION") WindowManager.LayoutParams.TYPE_PHONE
            }
            val lp = WindowManager.LayoutParams(
                widthPx,
                heightPx,
                winType,
                WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE or
                    WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE or
                    WindowManager.LayoutParams.FLAG_NOT_TOUCH_MODAL or
                    WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN,
                PixelFormat.TRANSLUCENT
            ).apply {
                gravity = Gravity.TOP or Gravity.START
                x = 0
                y = 0
            }
            windowManager.addView(wrapper, lp)
            wrapper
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

                // Clean previous binding + overlay window for this clientWidgetId
                activeViews.remove(clientWidgetId)?.let { old ->
                    detachEntryOverlay(old)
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

                // Scale desktop px slightly for crisp high-DPI Android rendering
                val density = context.resources.displayMetrics.density.coerceAtLeast(1.0f)
                val renderW = (widthPx * minOf(density, 2.0f)).toInt().coerceIn(220, 760)
                val renderH = (heightPx * minOf(density, 2.0f)).toInt().coerceIn(110, 560)

                // Attach to real invisible offscreen overlay window (gives ViewRootImpl + live RemoteViews!)
                val wrapper = attachToInvisibleOverlayWindow(hostView, renderW, renderH)

                val wDp = (renderW / density).toInt().coerceAtLeast(110)
                val hDp = (renderH / density).toInt().coerceAtLeast(64)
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

                val entry = BoundWidgetEntry(clientWidgetId, sysId, providerStr, info, hostView, wrapper, renderW, renderH)
                activeViews[clientWidgetId] = entry

                // Live redraw observer when attached to overlay window (debounced 320ms so zero CPU spam!)
                if (wrapper != null) {
                    val preDraw = ViewTreeObserver.OnPreDrawListener {
                        scheduleDebouncedCapture(entry, 320)
                        true
                    }
                    entry.preDrawListener = preDraw
                    try { hostView.viewTreeObserver.addOnPreDrawListener(preDraw) } catch (_: Throwable) {}
                } else {
                    onSendJson(JSONObject().apply {
                        put("type", "widget_status")
                        put("message", "Enable 'Display Over Other Apps' in SyncFrame Link on phone for live phone widgets.")
                    })
                }

                // Multi-stage capture: immediate frame + post-layout live captures (now sent safely via sendExecutor!)
                renderAndPush(entry, allowPreviewFallback = true)
                mainHandler.postDelayed({ renderAndPush(entry, allowPreviewFallback = false) }, 450)
                mainHandler.postDelayed({ renderAndPush(entry, allowPreviewFallback = false) }, 1300)
                mainHandler.postDelayed({ renderAndPush(entry, allowPreviewFallback = false) }, 2800)
            } catch (_: Throwable) {}
        }
    }

    private fun scheduleDebouncedCapture(entry: BoundWidgetEntry, delayMs: Long) {
        try { entry.pendingCapture?.let { mainHandler.removeCallbacks(it) } } catch (_: Throwable) {}
        val r = Runnable { renderAndPush(entry, allowPreviewFallback = false) }
        entry.pendingCapture = r
        mainHandler.postDelayed(r, delayMs)
    }

    fun refreshWidget(clientWidgetId: Int) {
        mainHandler.post {
            val e = activeViews[clientWidgetId] ?: return@post
            renderAndPush(e, allowPreviewFallback = true)
        }
    }

    fun unbindWidget(clientWidgetId: Int) {
        mainHandler.post {
            val e = activeViews.remove(clientWidgetId) ?: return@post
            detachEntryOverlay(e)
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
                scheduleDebouncedCapture(e, 350)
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
            val targetView: View = entry.view
            if (entry.overlayWrapper == null || targetView.width <= 0 || targetView.height <= 0) {
                val wSpec = View.MeasureSpec.makeMeasureSpec(entry.widthPx, View.MeasureSpec.EXACTLY)
                val hSpec = View.MeasureSpec.makeMeasureSpec(entry.heightPx, View.MeasureSpec.EXACTLY)
                targetView.measure(wSpec, hSpec)
                targetView.layout(0, 0, entry.widthPx, entry.heightPx)
            }

            val capW = targetView.width.takeIf { it > 0 } ?: entry.widthPx
            val capH = targetView.height.takeIf { it > 0 } ?: entry.heightPx
            val bmp = Bitmap.createBitmap(capW, capH, Bitmap.Config.ARGB_8888)
            val canvas = Canvas(bmp)
            targetView.draw(canvas)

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
                put("width", capW)
                put("height", capH)
                put("png", pngB64)
            }
            onSendJson(msg)
        } catch (_: Throwable) {}
    }
}
