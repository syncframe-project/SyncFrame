package com.syncframe.link

import android.appwidget.AppWidgetHost
import android.appwidget.AppWidgetHostView
import android.appwidget.AppWidgetManager
import android.appwidget.AppWidgetProviderInfo
import android.content.ComponentName
import android.content.Context
import android.graphics.Bitmap
import android.graphics.Canvas
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import android.util.Base64
import android.view.MotionEvent
import android.view.View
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
    private val appWidgetHost = AppWidgetHost(context, hostId)
    private val mainHandler = Handler(Looper.getMainLooper())
    private val activeViews = ConcurrentHashMap<Int, BoundWidgetEntry>()

    private data class BoundWidgetEntry(
        val clientWidgetId: Int,
        val systemWidgetId: Int,
        val provider: String,
        val view: AppWidgetHostView,
        val widthPx: Int,
        val heightPx: Int
    )

    fun start() {
        try { appWidgetHost.startListening() } catch (_: Throwable) {}
    }

    fun stop() {
        try { appWidgetHost.stopListening() } catch (_: Throwable) {}
        activeViews.clear()
    }

    fun listInstalledWidgetsJson(): JSONObject {
        val arr = JSONArray()
        val providers: List<AppWidgetProviderInfo> = try {
            appWidgetManager.installedProviders
        } catch (_: Throwable) {
            emptyList()
        }
        val pm = context.packageManager
        for (info in providers.take(64)) {
            try {
                val obj = JSONObject()
                obj.put("provider", info.provider.flattenToShortString())
                obj.put("pkg", info.provider.packageName)
                obj.put("label", info.loadLabel(pm) ?: info.provider.shortClassName)
                obj.put("minW", info.minWidth.coerceIn(140, 360))
                obj.put("minH", info.minHeight.coerceIn(80, 260))
                arr.put(obj)
            } catch (_: Throwable) {}
        }
        return JSONObject().apply {
            put("type", "widgets_list")
            put("widgets", arr)
        }
    }

    fun bindWidget(clientWidgetId: Int, providerStr: String, widthPx: Int, heightPx: Int) {
        mainHandler.post {
            try {
                val comp = ComponentName.unflattenFromString(providerStr) ?: return@post
                val info = appWidgetManager.installedProviders.firstOrNull { it.provider == comp } ?: return@post
                val sysId = appWidgetHost.allocateAppWidgetId()
                val bound = appWidgetManager.bindAppWidgetIdIfAllowed(sysId, comp)
                if (!bound) {
                    appWidgetHost.deleteAppWidgetId(sysId)
                    return@post
                }
                val hostView = appWidgetHost.createView(context, sysId, info)
                hostView.setAppWidget(sysId, info)
                val entry = BoundWidgetEntry(clientWidgetId, sysId, providerStr, hostView, widthPx, heightPx)
                activeViews[clientWidgetId] = entry
                renderAndPush(entry)
                // Re-render once more after RemoteViews settles
                mainHandler.postDelayed({ renderAndPush(entry) }, 800)
            } catch (_: Throwable) {}
        }
    }

    fun unbindWidget(clientWidgetId: Int) {
        mainHandler.post {
            val e = activeViews.remove(clientWidgetId) ?: return@post
            try { appWidgetHost.deleteAppWidgetId(e.systemWidgetId) } catch (_: Throwable) {}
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
                mainHandler.postDelayed({ renderAndPush(e) }, 350)
            } catch (_: Throwable) {}
        }
    }

    fun refreshAllFrames() {
        mainHandler.post {
            for (e in activeViews.values) {
                renderAndPush(e)
            }
        }
    }

    private fun renderAndPush(entry: BoundWidgetEntry) {
        try {
            val wSpec = View.MeasureSpec.makeMeasureSpec(entry.widthPx, View.MeasureSpec.EXACTLY)
            val hSpec = View.MeasureSpec.makeMeasureSpec(entry.heightPx, View.MeasureSpec.EXACTLY)
            entry.view.measure(wSpec, hSpec)
            entry.view.layout(0, 0, entry.widthPx, entry.heightPx)

            val bmp = Bitmap.createBitmap(entry.widthPx, entry.heightPx, Bitmap.Config.ARGB_8888)
            val canvas = Canvas(bmp)
            entry.view.draw(canvas)

            val out = ByteArrayOutputStream()
            bmp.compress(Bitmap.CompressFormat.PNG, 90, out)
            bmp.recycle()

            val msg = JSONObject().apply {
                put("type", "widget_frame")
                put("widget_id", entry.clientWidgetId)
                put("provider", entry.provider)
                put("width", entry.widthPx)
                put("height", entry.heightPx)
                put("png", Base64.encodeToString(out.toByteArray(), Base64.NO_WRAP))
            }
            onSendJson(msg)
        } catch (_: Throwable) {}
    }
}
