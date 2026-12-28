package com.syncframe.link

import android.content.Context
import org.json.JSONObject

object ConfigSyncStore {
    private const val PREF_SYNC = "syncframe_config_sync"

    fun setString(ctx: Context, key: String, value: String, tsMs: Long = System.currentTimeMillis()) {
        ctx.getSharedPreferences(PREF_SYNC, Context.MODE_PRIVATE).edit()
            .putString("v_$key", value)
            .putLong("ts_$key", tsMs)
            .apply()
    }

    fun setBool(ctx: Context, key: String, value: Boolean, tsMs: Long = System.currentTimeMillis()) {
        ctx.getSharedPreferences(PREF_SYNC, Context.MODE_PRIVATE).edit()
            .putBoolean("v_$key", value)
            .putLong("ts_$key", tsMs)
            .apply()
    }

    fun setInt(ctx: Context, key: String, value: Int, tsMs: Long = System.currentTimeMillis()) {
        ctx.getSharedPreferences(PREF_SYNC, Context.MODE_PRIVATE).edit()
            .putInt("v_$key", value)
            .putLong("ts_$key", tsMs)
            .apply()
    }

    fun getString(ctx: Context, key: String, def: String): String {
        return ctx.getSharedPreferences(PREF_SYNC, Context.MODE_PRIVATE).getString("v_$key", def) ?: def
    }

    fun getBool(ctx: Context, key: String, def: Boolean): Boolean {
        return ctx.getSharedPreferences(PREF_SYNC, Context.MODE_PRIVATE).getBoolean("v_$key", def)
    }

    fun getInt(ctx: Context, key: String, def: Int): Int {
        return ctx.getSharedPreferences(PREF_SYNC, Context.MODE_PRIVATE).getInt("v_$key", def)
    }

    fun buildEntriesJson(ctx: Context): JSONObject {
        val prefs = ctx.getSharedPreferences(PREF_SYNC, Context.MODE_PRIVATE)
        val out = JSONObject()
        val strKeys = listOf("AudioRoute", "CallAnswerMode", "KeyboardMode", "EncryptionMode", "ThemeSkin", "GlassBackdropStyle", "DexWallpaper")
        val boolKeys = listOf("ScreenOff", "UseH265", "DeskVdDesktopMode", "MagicInputInDex", "MagicVolumeSlides", "SensitiveClipboardFilter")
        val intKeys = listOf("DexAppDpi", "DexGlassBlurRadius")

        for (k in strKeys) {
            val ts = prefs.getLong("ts_$k", 0L)
            if (ts > 0L) out.put(k, JSONObject().put("v", prefs.getString("v_$k", "") ?: "").put("ts", ts))
        }
        for (k in boolKeys) {
            val ts = prefs.getLong("ts_$k", 0L)
            if (ts > 0L) out.put(k, JSONObject().put("v", prefs.getBoolean("v_$k", false)).put("ts", ts))
        }
        for (k in intKeys) {
            val ts = prefs.getLong("ts_$k", 0L)
            if (ts > 0L) out.put(k, JSONObject().put("v", prefs.getInt("v_$k", 0)).put("ts", ts))
        }
        return out
    }

    fun mergeIncoming(ctx: Context, entries: JSONObject?, immediatePatch: Boolean = false): Int {
        if (entries == null) return 0
        val prefs = ctx.getSharedPreferences(PREF_SYNC, Context.MODE_PRIVATE)
        val ed = prefs.edit()
        var applied = 0
        val it = entries.keys()
        while (it.hasNext()) {
            val k = it.next()
            // PureBlackAmoled is strictly device-local (AMOLED phone independent from IPS PC!)
            if (k == "PureBlackAmoled" || k == "AutoAmoledNightOrLowBattery") continue
            val rec = entries.optJSONObject(k) ?: continue
            val remoteTs = rec.optLong("ts", 0L)
            val localTs = prefs.getLong("ts_$k", 0L)
            if (!immediatePatch && remoteTs <= localTs) continue

            val raw = rec.opt("v") ?: continue
            when (raw) {
                is Boolean -> ed.putBoolean("v_$k", raw)
                is Int -> ed.putInt("v_$k", raw)
                is Number -> ed.putInt("v_$k", raw.toInt())
                else -> ed.putString("v_$k", raw.toString())
            }
            ed.putLong("ts_$k", if (immediatePatch) maxOf(System.currentTimeMillis(), remoteTs) else remoteTs)
            applied++
        }
        if (applied > 0) ed.commit()
        return applied
    }
}
