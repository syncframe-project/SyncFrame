package com.syncframe.link

import android.content.Context
import android.graphics.Color as AndroidColor
import androidx.compose.runtime.mutableStateOf
import androidx.compose.ui.graphics.Color

object ThemeBridge {
    val designMode = mutableStateOf("FrostyGlass")
    val language = mutableStateOf("FA")
    val primaryColor = mutableStateOf(Color(0xFFF72585))
    val secondaryColor = mutableStateOf(Color(0xFF7209B7))
    val primaryHex = mutableStateOf("#F72585")
    val secondaryHex = mutableStateOf("#7209B7")
    val blurLevel = mutableStateOf(0.55f)
    val pcConnected = mutableStateOf(false)

    private const val PREFS = "syncframe_theme_prefs"

    private fun parseHex(hex: String, fallback: Color): Color {
        return try {
            val clean = if (hex.startsWith("#")) hex else "#$hex"
            Color(AndroidColor.parseColor(clean))
        } catch (_: Throwable) { fallback }
    }

    fun load(context: Context) {
        val sp = context.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
        val dm = sp.getString("designMode", "FrostyGlass") ?: "FrostyGlass"
        val p = sp.getString("primaryHex", "#F72585") ?: "#F72585"
        val s = sp.getString("secondaryHex", "#7209B7") ?: "#7209B7"
        val lang = sp.getString("language", "FA") ?: "FA"
        val bl = sp.getFloat("blurLevel", 0.55f)
        apply(context, dm, p, s, lang, bl, persist = false)
    }

    fun apply(context: Context, mode: String, pHex: String, sHex: String, lang: String = language.value, bl: Float = blurLevel.value, persist: Boolean = true) {
        val normMode = if (mode.equals("Material3", ignoreCase = true)) "Material3" else "FrostyGlass"
        val normLang = if (lang.equals("EN", ignoreCase = true)) "EN" else "FA"
        designMode.value = normMode
        language.value = normLang
        primaryHex.value = pHex
        secondaryHex.value = sHex
        blurLevel.value = bl.coerceIn(0f, 1f)
        primaryColor.value = parseHex(pHex, Color(0xFFF72585))
        secondaryColor.value = parseHex(sHex, Color(0xFF7209B7))
        if (persist) {
            context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).edit()
                .putString("designMode", normMode)
                .putString("language", normLang)
                .putString("primaryHex", pHex)
                .putString("secondaryHex", sHex)
                .putFloat("blurLevel", blurLevel.value)
                .apply()
        }
    }
}
