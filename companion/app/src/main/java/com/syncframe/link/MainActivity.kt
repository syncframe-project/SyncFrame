package com.syncframe.link

import android.Manifest
import android.app.Activity
import android.appwidget.AppWidgetHost
import android.appwidget.AppWidgetManager
import android.content.ClipboardManager
import android.content.ComponentName
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.PackageManager
import android.graphics.Color
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.net.Uri
import android.os.BatteryManager
import android.os.Build
import android.os.Bundle
import android.os.PowerManager
import android.provider.Settings
import android.view.Gravity
import android.view.MotionEvent
import android.view.View
import android.view.animation.DecelerateInterpolator
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.Switch
import android.widget.TextView
import java.util.Locale

class MainActivity : Activity() {

    private lateinit var rootLayout: LinearLayout
    private lateinit var statusDot: View
    private lateinit var statusPillTxt: TextView
    private lateinit var statusPillBox: LinearLayout
    private lateinit var telemetryTxt: TextView
    private lateinit var primaryActionBtn: TextView
    private lateinit var mediaCard: LinearLayout
    private lateinit var mediaTitleTxt: TextView
    private lateinit var mediaArtistTxt: TextView
    private lateinit var mediaPlayBtn: TextView
    private lateinit var overlayPermBadge: TextView
    private lateinit var widPermBadge: TextView
    private lateinit var mediaPermBadge: TextView
    private lateinit var batPermBadge: TextView
    private lateinit var callPermBadge: TextView
    private lateinit var syncNowBtn: TextView
    private lateinit var pushClipBtn: TextView
    private lateinit var sleepChip12: TextView
    private lateinit var sleepChip30: TextView
    private lateinit var sleepChip60: TextView
    private lateinit var widRateEco: TextView
    private lateinit var widRateBal: TextView
    private lateinit var widRateFast: TextView

    private lateinit var updateBannerCard: LinearLayout
    private lateinit var updateBannerTitle: TextView
    private lateinit var updateBannerSub: TextView
    private var stagedApk: StagedApkInfo? = null
    private var pendingInstallAfterPerm: Boolean = false
    private var isFa: Boolean = false

    private fun dp(v: Int): Int = (v * resources.displayMetrics.density).toInt()
    private fun tr(en: String, fa: String): String = if (isFa) fa else en

    private fun attachTouchSpring(v: View) {
        v.setOnTouchListener { view, ev ->
            when (ev.action) {
                MotionEvent.ACTION_DOWN -> view.animate().scaleX(0.965f).scaleY(0.965f).setDuration(85).start()
                MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> view.animate().scaleX(1.0f).scaleY(1.0f).setDuration(140).setInterpolator(DecelerateInterpolator()).start()
            }
            false
        }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)

        val prefs = getSharedPreferences(SyncFrameLinkService.PREFS_NAME, MODE_PRIVATE)
        val savedLang = prefs.getString(SyncFrameLinkService.PREF_LANG, null)
        isFa = when (savedLang) {
            "FA" -> true
            "EN" -> false
            else -> Locale.getDefault().language.equals("fa", ignoreCase = true)
        }

        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            if (checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) {
                requestPermissions(arrayOf(Manifest.permission.POST_NOTIFICATIONS), 201)
            }
        }

        buildUi()

        SyncFrameLinkService.onStateChanged = { runOnUiThread { refreshUiState() } }

        if (!SyncFrameLinkService.isUserDisconnected) {
            val svc = Intent(this, SyncFrameLinkService::class.java).apply { action = SyncFrameLinkService.ACTION_CONNECT }
            try {
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) startForegroundService(svc) else startService(svc)
            } catch (_: Throwable) {
                try { startService(svc) } catch (_: Throwable) {}
            }
        }
        refreshUiState()
        handleIncomingUpdateIntent(intent)
    }

    override fun onNewIntent(intent: Intent?) {
        super.onNewIntent(intent)
        if (intent != null) {
            setIntent(intent)
            handleIncomingUpdateIntent(intent)
        }
    }

    private fun handleIncomingUpdateIntent(intent: Intent?) {
        if (intent?.getBooleanExtra(ApkUpdateHelper.EXTRA_TRIGGER_UPDATE, false) == true) {
            intent.removeExtra(ApkUpdateHelper.EXTRA_TRIGGER_UPDATE)
            triggerStagedInPlaceUpdate()
        }
    }

    private fun triggerStagedInPlaceUpdate() {
        val info = ApkUpdateHelper.findStagedUpdateApk(this) ?: return
        stagedApk = info
        ApkUpdateHelper.cancelUpdateNotification(this)
        val launched = ApkUpdateHelper.launchInPlaceInstall(this, info.file)
        pendingInstallAfterPerm = !launched
    }

    private fun buildUi() {
        val pageBg = GradientDrawable(
            GradientDrawable.Orientation.TL_BR,
            intArrayOf(Color.parseColor("#050914"), Color.parseColor("#0B1428"), Color.parseColor("#070C18"))
        )

        rootLayout = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            background = pageBg
            setPadding(dp(18), dp(36), dp(18), dp(28))
            layoutDirection = if (isFa) View.LAYOUT_DIRECTION_RTL else View.LAYOUT_DIRECTION_LTR
        }

        // 1-Tap In-Place Update Banner (visible automatically whenever a newer APK is staged!)
        updateBannerCard = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            visibility = View.GONE
            background = GradientDrawable(
                GradientDrawable.Orientation.LEFT_RIGHT,
                intArrayOf(Color.parseColor("#1E3A5F"), Color.parseColor("#10324A"))
            ).apply {
                cornerRadius = dp(20).toFloat()
                setStroke(dp(1), Color.parseColor("#8838BDF8"))
            }
            setPadding(dp(14), dp(12), dp(14), dp(12))
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { bottomMargin = dp(12) }
            setOnClickListener { triggerStagedInPlaceUpdate() }
        }
        val updTxtCol = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply { marginEnd = dp(10) }
        }
        updateBannerTitle = TextView(this).apply {
            text = tr("Update Ready to Install", "آپدیت جدید آماده نصب است")
            textSize = 13.4f
            setTypeface(null, Typeface.BOLD)
            setTextColor(Color.WHITE)
        }
        updateBannerSub = TextView(this).apply {
            text = tr("Tap to update in-place — zero uninstall, permissions kept", "یک لمس برای آپدیت مستقیم روی نسخه فعلی (بدون حذف مجوزها)")
            textSize = 10.8f
            setTextColor(Color.parseColor("#BAE6FD"))
        }
        updTxtCol.addView(updateBannerTitle)
        updTxtCol.addView(updateBannerSub)
        val updPill = TextView(this).apply {
            text = tr("Update", "آپدیت")
            textSize = 11.8f
            setTypeface(null, Typeface.BOLD)
            setTextColor(Color.parseColor("#06101E"))
            setPadding(dp(12), dp(6), dp(12), dp(6))
            background = GradientDrawable().apply {
                cornerRadius = dp(12).toFloat()
                setColor(Color.parseColor("#38BDF8"))
            }
        }
        updateBannerCard.addView(updTxtCol)
        updateBannerCard.addView(updPill)
        attachTouchSpring(updateBannerCard)
        rootLayout.addView(updateBannerCard)

        val heroBg = GradientDrawable(
            GradientDrawable.Orientation.TL_BR,
            intArrayOf(Color.parseColor("#182848"), Color.parseColor("#0E172C"))
        ).apply {
            cornerRadius = dp(26).toFloat()
            setStroke(dp(1), Color.parseColor("#4838BDF8"))
        }

        val hero = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            background = heroBg
            setPadding(dp(18), dp(18), dp(18), dp(18))
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { bottomMargin = dp(16) }
        }

        val brandRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
        }

        val logoWrap = LinearLayout(this).apply {
            gravity = Gravity.CENTER
            background = GradientDrawable().apply {
                setColor(Color.parseColor("#0A0E1E"))
                cornerRadius = dp(16).toFloat()
                setStroke(dp(1), Color.parseColor("#6638BDF8"))
            }
            layoutParams = LinearLayout.LayoutParams(dp(52), dp(52)).apply { marginEnd = dp(13) }
            addView(ImageView(this@MainActivity).apply {
                setImageResource(R.drawable.ic_syncframe_logo)
                layoutParams = LinearLayout.LayoutParams(dp(38), dp(38))
            })
        }
        brandRow.addView(logoWrap)

        val titleCol = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        }
        titleCol.addView(TextView(this).apply {
            text = "SyncFrame Link"
            textSize = 20.5f
            setTypeface(null, Typeface.BOLD)
            setTextColor(Color.WHITE)
        })
        titleCol.addView(TextView(this).apply {
            text = tr("Lumina Frame Companion • v0.3.0-p4", "همراه لومینا فریم • نسخه 0.3.0-p4")
            textSize = 11.5f
            setTextColor(Color.parseColor("#94A3B8"))
        })
        brandRow.addView(titleCol)

        val langBtn = TextView(this).apply {
            text = if (isFa) "EN" else "فا"
            textSize = 12f
            setTypeface(null, Typeface.BOLD)
            setTextColor(Color.parseColor("#E2E8F0"))
            gravity = Gravity.CENTER
            setPadding(dp(12), dp(7), dp(12), dp(7))
            background = GradientDrawable().apply {
                cornerRadius = dp(14).toFloat()
                setColor(Color.parseColor("#24FFFFFF"))
                setStroke(dp(1), Color.parseColor("#38FFFFFF"))
            }
            setOnClickListener {
                isFa = !isFa
                getSharedPreferences(SyncFrameLinkService.PREFS_NAME, MODE_PRIVATE)
                    .edit().putString(SyncFrameLinkService.PREF_LANG, if (isFa) "FA" else "EN").apply()
                buildUi()
                refreshUiState()
            }
        }
        attachTouchSpring(langBtn)
        brandRow.addView(langBtn)
        hero.addView(brandRow)

        statusDot = View(this).apply {
            layoutParams = LinearLayout.LayoutParams(dp(9), dp(9)).apply { marginEnd = dp(8) }
        }
        statusPillTxt = TextView(this).apply {
            textSize = 12.2f
            setTypeface(null, Typeface.BOLD)
        }
        statusPillBox = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(dp(12), dp(6), dp(14), dp(6))
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.WRAP_CONTENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply {
                topMargin = dp(14)
                bottomMargin = dp(8)
            }
            addView(statusDot)
            addView(statusPillTxt)
        }
        hero.addView(statusPillBox)

        telemetryTxt = TextView(this).apply {
            textSize = 11.4f
            setTextColor(Color.parseColor("#B8CBD5E1"))
            setPadding(dp(2), 0, dp(2), dp(14))
        }
        hero.addView(telemetryTxt)

        primaryActionBtn = TextView(this).apply {
            gravity = Gravity.CENTER
            textSize = 13.8f
            setTypeface(null, Typeface.BOLD)
            setPadding(dp(16), dp(13), dp(16), dp(13))
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            )
            setOnClickListener {
                if (SyncFrameLinkService.isConnected) {
                    startService(Intent(this@MainActivity, SyncFrameLinkService::class.java).apply {
                        action = SyncFrameLinkService.ACTION_DISCONNECT
                    })
                } else {
                    SyncFrameLinkService.isUserDisconnected = false
                    val i = Intent(this@MainActivity, SyncFrameLinkService::class.java).apply {
                        action = SyncFrameLinkService.ACTION_CONNECT
                    }
                    try {
                        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) startForegroundService(i) else startService(i)
                    } catch (_: Throwable) {
                        try { startService(i) } catch (_: Throwable) {}
                    }
                }
                rootLayout.postDelayed({ refreshUiState() }, 320)
            }
        }
        attachTouchSpring(primaryActionBtn)
        hero.addView(primaryActionBtn)
        rootLayout.addView(hero)

        rootLayout.addView(makeSectionHeader(tr("QUICK PC REMOTE & SYNC", "کنترل سریع و همگام‌سازی")))

        val toolsCard = makeGlassCard()

        val actionRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { bottomMargin = dp(10) }
        }

        syncNowBtn = TextView(this).apply {
            text = tr("↻  Sync All Now", "↻  همگام‌سازی فوری")
            gravity = Gravity.CENTER
            textSize = 12.2f
            setTypeface(null, Typeface.BOLD)
            setTextColor(Color.WHITE)
            setPadding(dp(10), dp(11), dp(10), dp(11))
            background = GradientDrawable().apply {
                cornerRadius = dp(15).toFloat()
                setColor(Color.parseColor("#2A38BDF8"))
                setStroke(dp(1), Color.parseColor("#5538BDF8"))
            }
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply { marginEnd = dp(8) }
            setOnClickListener {
                if (SyncFrameLinkService.isConnected) {
                    startService(Intent(this@MainActivity, SyncFrameLinkService::class.java).apply { action = SyncFrameLinkService.ACTION_SYNC_NOW })
                    text = tr("✓  Synced!", "✓  همگام شد!")
                    postDelayed({ text = tr("↻  Sync All Now", "↻  همگام‌سازی فوری") }, 1600)
                }
            }
        }
        attachTouchSpring(syncNowBtn)

        pushClipBtn = TextView(this).apply {
            text = tr("⬆  Send Clipboard", "⬆  ارسال کلیپ‌بورد")
            gravity = Gravity.CENTER
            textSize = 12.2f
            setTypeface(null, Typeface.BOLD)
            setTextColor(Color.WHITE)
            setPadding(dp(10), dp(11), dp(10), dp(11))
            background = GradientDrawable().apply {
                cornerRadius = dp(15).toFloat()
                setColor(Color.parseColor("#2A8B5CF6"))
                setStroke(dp(1), Color.parseColor("#558B5CF6"))
            }
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
            setOnClickListener {
                if (SyncFrameLinkService.isConnected) {
                    val clipTxt = try {
                        val cm = getSystemService(CLIPBOARD_SERVICE) as ClipboardManager
                        cm.primaryClip?.takeIf { it.itemCount > 0 }?.getItemAt(0)?.coerceToText(this@MainActivity)?.toString()
                    } catch (_: Throwable) { null }
                    if (!clipTxt.isNullOrEmpty()) {
                        startService(Intent(this@MainActivity, SyncFrameLinkService::class.java).apply {
                            action = SyncFrameLinkService.ACTION_PUSH_CLIPBOARD
                            putExtra(SyncFrameLinkService.EXTRA_CLIP_TEXT, clipTxt)
                        })
                        text = tr("✓  Sent to PC!", "✓  ارسال شد!")
                    } else {
                        text = tr("Clipboard Empty", "کلیپ‌بورد خالی است")
                    }
                    postDelayed({ text = tr("⬆  Send Clipboard", "⬆  ارسال کلیپ‌بورد") }, 1600)
                }
            }
        }
        attachTouchSpring(pushClipBtn)

        actionRow.addView(syncNowBtn)
        actionRow.addView(pushClipBtn)
        toolsCard.addView(actionRow)

        mediaCard = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(dp(12), dp(10), dp(12), dp(10))
            background = GradientDrawable().apply {
                cornerRadius = dp(16).toFloat()
                setColor(Color.parseColor("#1A2742"))
                setStroke(dp(1), Color.parseColor("#30FFFFFF"))
            }
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { bottomMargin = dp(8) }
        }
        val mInfoCol = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply { marginEnd = dp(8) }
        }
        mediaTitleTxt = TextView(this).apply {
            text = tr("No active media", "موزیک فعالی نیست")
            textSize = 12.6f
            setTypeface(null, Typeface.BOLD)
            setTextColor(Color.WHITE)
            maxLines = 1
        }
        mediaArtistTxt = TextView(this).apply {
            text = tr("Media bridge ready", "پل مدیا آماده است")
            textSize = 10.6f
            setTextColor(Color.parseColor("#94A3B8"))
            maxLines = 1
        }
        mInfoCol.addView(mediaTitleTxt)
        mInfoCol.addView(mediaArtistTxt)
        mediaCard.addView(mInfoCol)

        val btnPrev = makeMediaPill("⏮") { sendLocalMedia("prev") }
        mediaPlayBtn = makeMediaPill("▶", true) { sendLocalMedia("play_pause") }
        val btnNext = makeMediaPill("⏭") { sendLocalMedia("next") }
        mediaCard.addView(btnPrev)
        mediaCard.addView(mediaPlayBtn)
        mediaCard.addView(btnNext)
        toolsCard.addView(mediaCard)

        toolsCard.addView(TextView(this).apply {
            text = tr(
                "Zero-Battery Guard: automatically stops after PC disconnects so background drain is 0%.",
                "محافظ باتری هوشمند: پس از قطع اتصال از کامپیوتر سرویس خودکار متوقف می‌شود تا مصرف باتری صفر بماند."
            )
            textSize = 11f
            setTextColor(Color.parseColor("#94A3B8"))
            setPadding(dp(2), dp(2), dp(2), dp(0))
        })
        rootLayout.addView(toolsCard)

        rootLayout.addView(makeSectionHeader(tr("LIVE WIDGETS, MEDIA & PERMISSIONS", "مجوزهای ویجت زنده و مدیا")))

        val permCard = makeGlassCard()

        overlayPermBadge = makeStatusChip()
        permCard.addView(makeActionRow(
            tr("Display Over Other Apps", "نمایش روی سایر برنامه‌ها"),
            tr("Required by Android to render live Phone Widgets on DeX", "برای نمایش زنده ویجت‌های گوشی روی دسکتاپ DeX ضروری است"),
            overlayPermBadge
        ) {
            try {
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.M) {
                    startActivity(Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, Uri.parse("package:$packageName")))
                }
            } catch (_: Throwable) {}
        })
        permCard.addView(makeDivider())

        widPermBadge = makeStatusChip()
        permCard.addView(makeActionRow(
            tr("Desktop Phone Widgets Binding", "اتصال ویجت‌های گوشی به دسکتاپ"),
            tr("Allows binding installed phone widgets directly to DeX", "اجازه اتصال مستقیم ویجت‌های نصب‌شده روی گوشی به دسکتاپ"),
            widPermBadge
        ) {
            try {
                val awm = AppWidgetManager.getInstance(this@MainActivity)
                val provs = awm.installedProviders
                if (provs.isNotEmpty()) {
                    val tmpHost = AppWidgetHost(this@MainActivity, 0x5346)
                    val tmpId = tmpHost.allocateAppWidgetId()
                    if (!awm.bindAppWidgetIdIfAllowed(tmpId, provs[0].provider)) {
                        val bindIntent = Intent(AppWidgetManager.ACTION_APPWIDGET_BIND).apply {
                            putExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, tmpId)
                            putExtra(AppWidgetManager.EXTRA_APPWIDGET_PROVIDER, provs[0].provider)
                        }
                        startActivityForResult(bindIntent, 305)
                    } else {
                        tmpHost.deleteAppWidgetId(tmpId)
                        refreshUiState()
                    }
                }
            } catch (_: Throwable) {}
        })
        permCard.addView(makeDivider())

        mediaPermBadge = makeStatusChip()
        permCard.addView(makeActionRow(
            tr("Live SeekBar & Cover Art Access", "دسترسی به کاور و سیک‌بار زنده"),
            tr("Enables YouTube/Deezer cover art, seek bar & lyric-tap jump", "فعال‌سازی کاور یوتیوب/دیزر، سیک‌بار زنده و پرش روی متن آهنگ"),
            mediaPermBadge
        ) {
            try { startActivity(Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS)) } catch (_: Throwable) {}
        })
        permCard.addView(makeDivider())

        batPermBadge = makeStatusChip()
        permCard.addView(makeActionRow(
            tr("Unrestricted Background Bridge", "اجرای بدون محدودیت در پس‌زمینه"),
            tr("Prevents Android/HyperOS from pausing the bridge while linked", "جلوگیری از توقف خودکار سرویس توسط HyperOS هنگام اتصال به PC"),
            batPermBadge
        ) {
            try {
                val i = Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS)
                i.data = Uri.parse("package:$packageName")
                startActivity(i)
            } catch (_: Throwable) {
                try { startActivity(Intent(Settings.ACTION_IGNORE_BATTERY_OPTIMIZATION_SETTINGS)) } catch (_: Throwable) {}
            }
        })
        permCard.addView(makeDivider())

        callPermBadge = makeStatusChip()
        permCard.addView(makeActionRow(
            tr("Incoming Call Banner & PC Routing", "بنر تماس ورودی و پاسخ روی سیستم"),
            tr("Shows live caller on Dynamic Bar & answers via Phone or PC Bluetooth HFP", "نمایش تماس روی داینامیک بار و پاسخ از گوشی یا سیستم (بلوتوث HFP)"),
            callPermBadge
        ) {
            try {
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                    requestPermissions(arrayOf(Manifest.permission.READ_PHONE_STATE, Manifest.permission.ANSWER_PHONE_CALLS), 204)
                } else {
                    requestPermissions(arrayOf(Manifest.permission.READ_PHONE_STATE), 204)
                }
            } catch (_: Throwable) {}
        })
        rootLayout.addView(permCard)

        rootLayout.addView(makeSectionHeader(tr("PERFORMANCE & PRIVACY", "بهینه‌سازی و حریم خصوصی")))

        val prefCard = makeGlassCard()

        prefCard.addView(TextView(this).apply {
            text = tr("Auto-Sleep After PC Disconnect", "توقف خودکار پس از قطع اتصال PC")
            textSize = 13.2f
            setTypeface(null, Typeface.BOLD)
            setTextColor(Color.WHITE)
            setPadding(dp(2), 0, dp(2), dp(8))
        })
        val sleepRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = dp(12) }
        }
        sleepChip12 = makeSelectChip(tr("12s (Eco)", "۱۲ ثانیه (اکو)")) { saveAutoSleep(12) }
        sleepChip30 = makeSelectChip(tr("30s", "۳۰ ثانیه")) { saveAutoSleep(30) }
        sleepChip60 = makeSelectChip(tr("60s", "۶۰ ثانیه")) { saveAutoSleep(60) }
        sleepRow.addView(sleepChip12); sleepRow.addView(sleepChip30); sleepRow.addView(sleepChip60)
        prefCard.addView(sleepRow)

        prefCard.addView(TextView(this).apply {
            text = tr("Live Widget Refresh Rate", "نرخ تازه‌سازی ویجت‌های زنده")
            textSize = 13.2f
            setTypeface(null, Typeface.BOLD)
            setTextColor(Color.WHITE)
            setPadding(dp(2), 0, dp(2), dp(8))
        })
        val widRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = dp(12) }
        }
        widRateEco = makeSelectChip(tr("Eco (20s)", "اکو (۲۰ ثانیه)")) { saveWidgetRate(20) }
        widRateBal = makeSelectChip(tr("Balanced (12s)", "متعادل (۱۲ ثانیه)")) { saveWidgetRate(12) }
        widRateFast = makeSelectChip(tr("Smooth (6s)", "روان (۶ ثانیه)")) { saveWidgetRate(6) }
        widRow.addView(widRateEco); widRow.addView(widRateBal); widRow.addView(widRateFast)
        prefCard.addView(widRow)

        prefCard.addView(makeDivider())

        val swRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(dp(2), dp(2), dp(2), dp(2))
        }
        val swTxtCol = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply { marginEnd = dp(8) }
        }
        swTxtCol.addView(TextView(this).apply {
            text = tr("Show Icon in Phone App Drawer", "نمایش آیکون در منوی برنامه‌های گوشی")
            textSize = 13.5f
            setTypeface(null, Typeface.BOLD)
            setTextColor(Color.WHITE)
        })
        swTxtCol.addView(TextView(this).apply {
            text = tr("Hide from launcher while keeping ADB bridge ready", "مخفی‌سازی از لانچر گوشی بدون اختلال در اتصال ADB")
            textSize = 11.2f
            setTextColor(Color.parseColor("#94A3B8"))
        })
        val swDrawer = Switch(this).apply {
            isChecked = packageManager.getComponentEnabledSetting(ComponentName(this@MainActivity, MainActivity::class.java)) != PackageManager.COMPONENT_ENABLED_STATE_DISABLED
            setOnCheckedChangeListener { _, checked ->
                val state = if (checked) PackageManager.COMPONENT_ENABLED_STATE_ENABLED else PackageManager.COMPONENT_ENABLED_STATE_DISABLED
                packageManager.setComponentEnabledSetting(
                    ComponentName(this@MainActivity, MainActivity::class.java),
                    state,
                    PackageManager.DONT_KILL_APP
                )
            }
        }
        swRow.addView(swTxtCol)
        swRow.addView(swDrawer)
        prefCard.addView(swRow)
        rootLayout.addView(prefCard)

        rootLayout.addView(TextView(this).apply {
            text = tr("100% Local ADB Bridge • Zero Cloud • SyncFrame Lumina v0.3.0-p4", "پل کاملاً محلی ADB • بدون سرور ابری • SyncFrame Lumina v0.3.0-p4")
            textSize = 10.8f
            setTextColor(Color.parseColor("#64748B"))
            gravity = Gravity.CENTER
            setPadding(0, dp(4), 0, dp(8))
        })

        val scroll = ScrollView(this).apply {
            isFillViewport = true
            addView(rootLayout)
        }
        setContentView(scroll)

        rootLayout.alpha = 0f
        rootLayout.translationY = dp(12).toFloat()
        rootLayout.animate().alpha(1f).translationY(0f).setDuration(260).setInterpolator(DecelerateInterpolator()).start()
    }

    private fun sendLocalMedia(action: String) {
        startService(Intent(this, SyncFrameLinkService::class.java).apply {
            this.action = SyncFrameLinkService.ACTION_MEDIA_LOCAL
            putExtra(SyncFrameLinkService.EXTRA_MEDIA_ACTION, action)
        })
    }

    private fun saveAutoSleep(sec: Int) {
        getSharedPreferences(SyncFrameLinkService.PREFS_NAME, MODE_PRIVATE)
            .edit().putInt(SyncFrameLinkService.PREF_AUTOSLEEP_SEC, sec).apply()
        refreshUiState()
    }

    private fun saveWidgetRate(sec: Int) {
        getSharedPreferences(SyncFrameLinkService.PREFS_NAME, MODE_PRIVATE)
            .edit().putInt(SyncFrameLinkService.PREF_WIDGET_REFRESH_SEC, sec).apply()
        refreshUiState()
    }

    override fun onResume() {
        super.onResume()
        refreshUiState()
        if (pendingInstallAfterPerm && ApkUpdateHelper.canRequestPackageInstalls(this)) {
            pendingInstallAfterPerm = false
            triggerStagedInPlaceUpdate()
        }
    }

    override fun onDestroy() {
        SyncFrameLinkService.onStateChanged = null
        super.onDestroy()
    }

    private fun readBatterySummary(): String {
        return try {
            val st = registerReceiver(null, IntentFilter(Intent.ACTION_BATTERY_CHANGED))
            val lv = st?.getIntExtra(BatteryManager.EXTRA_LEVEL, -1) ?: -1
            val temp = (st?.getIntExtra(BatteryManager.EXTRA_TEMPERATURE, 0) ?: 0) / 10.0
            if (lv >= 0) "$lv% • ${"%.1f".format(temp)}°C" else ""
        } catch (_: Throwable) { "" }
    }

    private fun refreshUiState() {
        stagedApk = ApkUpdateHelper.findStagedUpdateApk(this)
        val sInfo = stagedApk
        if (sInfo != null) {
            updateBannerTitle.text = tr("SyncFrame Link ${sInfo.versionName} Ready", "آپدیت SyncFrame Link (${sInfo.versionName}) آماده است")
            updateBannerSub.text = tr("Tap once to update in-place — all permissions preserved", "لمس کنید تا بدون حذف نسخه قبلی و مجوزها آپدیت شود")
            updateBannerCard.visibility = View.VISIBLE
        } else {
            updateBannerCard.visibility = View.GONE
        }
        val conn = SyncFrameLinkService.isConnected
        val discByUser = SyncFrameLinkService.isUserDisconnected

        statusDot.background = GradientDrawable().apply {
            shape = GradientDrawable.OVAL
            setColor(Color.parseColor(if (conn) "#4ADE80" else (if (discByUser) "#F87171" else "#38BDF8")))
        }
        statusPillBox.background = GradientDrawable().apply {
            cornerRadius = dp(18).toFloat()
            setColor(Color.parseColor(if (conn) "#244ADE80" else (if (discByUser) "#24F87171" else "#2238BDF8")))
            setStroke(dp(1), Color.parseColor(if (conn) "#664ADE80" else (if (discByUser) "#55F87171" else "#5538BDF8")))
        }
        statusPillTxt.text = when {
            conn -> tr("Connected to SyncFrame Desktop", "متصل به دسکتاپ SyncFrame")
            discByUser -> tr("Disconnected Safely", "قطع اتصال امن انجام شد")
            else -> tr("Waiting for SyncFrame PC...", "در انتظار اتصال به کامپیوتر...")
        }
        statusPillTxt.setTextColor(Color.parseColor(if (conn) "#86EFAC" else (if (discByUser) "#FCA5A5" else "#7DD3FC")))

        val bat = readBatterySummary()
        val widCnt = SyncFrameLinkService.activeWidgetCount
        telemetryTxt.text = buildString {
            if (bat.isNotEmpty()) append(bat)
            if (conn) {
                append("  •  $widCnt ${tr("widgets", "ویجت")}")
                append("  •  Port 27189")
            }
        }

        syncNowBtn.alpha = if (conn) 1.0f else 0.45f
        pushClipBtn.alpha = if (conn) 1.0f else 0.45f

        val medTitle = SyncFrameLinkService.activeMediaTitle
        if (medTitle.isNotEmpty()) {
            mediaTitleTxt.text = medTitle
            mediaArtistTxt.text = SyncFrameLinkService.activeMediaArtist.ifEmpty { tr("Live Audio", "پخش زنده") }
            mediaPlayBtn.text = if (SyncFrameLinkService.isMediaPlaying) "⏸" else "▶"
            mediaCard.visibility = View.VISIBLE
        } else {
            mediaCard.visibility = if (conn) View.VISIBLE else View.GONE
            mediaTitleTxt.text = tr("No active media", "موزیک فعالی در حال پخش نیست")
            mediaArtistTxt.text = tr("Play audio on phone to control", "برای کنترل، موزیکی روی گوشی پخش کن")
            mediaPlayBtn.text = "▶"
        }

        if (conn) {
            primaryActionBtn.text = tr("Disconnect Safely from PC", "قطع اتصال امن از کامپیوتر")
            primaryActionBtn.setTextColor(Color.parseColor("#FFE4E6"))
            primaryActionBtn.background = GradientDrawable().apply {
                cornerRadius = dp(16).toFloat()
                setColor(Color.parseColor("#96BE123C"))
                setStroke(dp(1), Color.parseColor("#BBFB7185"))
            }
        } else {
            primaryActionBtn.text = tr("Connect to SyncFrame Desktop", "اتصال به دسکتاپ SyncFrame")
            primaryActionBtn.setTextColor(Color.parseColor("#06101E"))
            primaryActionBtn.background = GradientDrawable().apply {
                cornerRadius = dp(16).toFloat()
                setColor(Color.parseColor("#38BDF8"))
            }
        }

        val hasOverlay = Build.VERSION.SDK_INT < Build.VERSION_CODES.M || Settings.canDrawOverlays(this)
        styleChip(overlayPermBadge, hasOverlay, if (hasOverlay) tr("Granted", "فعال") else tr("Grant", "اعطا"))

        val hasWid = try {
            val awm = AppWidgetManager.getInstance(this)
            val provs = awm.installedProviders
            if (provs.isEmpty()) true else {
                val h = AppWidgetHost(this, 0x5346)
                val tid = h.allocateAppWidgetId()
                val ok = awm.bindAppWidgetIdIfAllowed(tid, provs[0].provider)
                try { h.deleteAppWidgetId(tid) } catch (_: Throwable) {}
                ok
            }
        } catch (_: Throwable) { false }
        styleChip(widPermBadge, hasWid, if (hasWid) tr("Granted", "فعال") else tr("Grant", "اعطا"))

        val enabledListeners = Settings.Secure.getString(contentResolver, "enabled_notification_listeners") ?: ""
        val hasMedia = enabledListeners.contains(packageName) || SyncFrameNotificationListener.isBound
        styleChip(mediaPermBadge, hasMedia, if (hasMedia) tr("Active", "فعال") else tr("Enable", "فعال‌سازی"))

        val pm = getSystemService(POWER_SERVICE) as PowerManager
        val hasBat = pm.isIgnoringBatteryOptimizations(packageName)
        styleChip(batPermBadge, hasBat, if (hasBat) tr("Optimal", "بهینه") else tr("Allow", "مجاز"))

        val hasPhoneState = checkSelfPermission(Manifest.permission.READ_PHONE_STATE) == PackageManager.PERMISSION_GRANTED
        val hasAnswer = Build.VERSION.SDK_INT < Build.VERSION_CODES.O ||
            checkSelfPermission(Manifest.permission.ANSWER_PHONE_CALLS) == PackageManager.PERMISSION_GRANTED
        val hasCall = hasPhoneState && hasAnswer
        styleChip(callPermBadge, hasCall, if (hasCall) tr("Granted", "فعال") else tr("Grant", "اعطا"))

        val prefs = getSharedPreferences(SyncFrameLinkService.PREFS_NAME, MODE_PRIVATE)
        val curSleep = prefs.getInt(SyncFrameLinkService.PREF_AUTOSLEEP_SEC, 12)
        styleSelectChip(sleepChip12, curSleep == 12)
        styleSelectChip(sleepChip30, curSleep == 30)
        styleSelectChip(sleepChip60, curSleep == 60)

        val curRate = prefs.getInt(SyncFrameLinkService.PREF_WIDGET_REFRESH_SEC, 12)
        styleSelectChip(widRateEco, curRate == 20)
        styleSelectChip(widRateBal, curRate == 12)
        styleSelectChip(widRateFast, curRate == 6)
    }

    private fun makeMediaPill(glyph: String, primary: Boolean = false, onClick: () -> Unit): TextView {
        val tv = TextView(this).apply {
            text = glyph
            gravity = Gravity.CENTER
            textSize = if (primary) 14f else 12.5f
            setTextColor(if (primary) Color.parseColor("#06101E") else Color.WHITE)
            background = GradientDrawable().apply {
                shape = GradientDrawable.OVAL
                setColor(Color.parseColor(if (primary) "#38BDF8" else "#26FFFFFF"))
            }
            layoutParams = LinearLayout.LayoutParams(dp(if (primary) 36 else 32), dp(if (primary) 36 else 32)).apply {
                marginStart = dp(5)
            }
            setOnClickListener { onClick() }
        }
        attachTouchSpring(tv)
        return tv
    }

    private fun makeSelectChip(label: String, onClick: () -> Unit): TextView {
        val tv = TextView(this).apply {
            text = label
            gravity = Gravity.CENTER
            textSize = 11.4f
            setTypeface(null, Typeface.BOLD)
            setPadding(dp(8), dp(8), dp(8), dp(8))
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply { marginEnd = dp(6) }
            setOnClickListener { onClick() }
        }
        attachTouchSpring(tv)
        return tv
    }

    private fun styleSelectChip(tv: TextView, selected: Boolean) {
        tv.setTextColor(Color.parseColor(if (selected) "#06101E" else "#CBD5E1"))
        tv.background = GradientDrawable().apply {
            cornerRadius = dp(12).toFloat()
            setColor(Color.parseColor(if (selected) "#38BDF8" else "#1E293B"))
            setStroke(dp(1), Color.parseColor(if (selected) "#7DD3FC" else "#28FFFFFF"))
        }
    }

    private fun makeSectionHeader(label: String): TextView = TextView(this).apply {
        text = label
        textSize = 10.8f
        setTypeface(null, Typeface.BOLD)
        letterSpacing = 0.08f
        setTextColor(Color.parseColor("#7DD3FC"))
        setPadding(dp(6), dp(2), dp(6), dp(8))
    }

    private fun makeGlassCard(): LinearLayout = LinearLayout(this).apply {
        orientation = LinearLayout.VERTICAL
        background = GradientDrawable().apply {
            setColor(Color.parseColor("#111B30"))
            cornerRadius = dp(22).toFloat()
            setStroke(dp(1), Color.parseColor("#2EFFFFFF"))
        }
        setPadding(dp(16), dp(14), dp(16), dp(14))
        layoutParams = LinearLayout.LayoutParams(
            LinearLayout.LayoutParams.MATCH_PARENT,
            LinearLayout.LayoutParams.WRAP_CONTENT
        ).apply { bottomMargin = dp(15) }
    }

    private fun makeDivider(): View = View(this).apply {
        setBackgroundColor(Color.parseColor("#1FFFFFFF"))
        layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, dp(1)).apply {
            topMargin = dp(10); bottomMargin = dp(10)
        }
    }

    private fun makeStatusChip(): TextView = TextView(this).apply {
        textSize = 11f
        setTypeface(null, Typeface.BOLD)
        setPadding(dp(10), dp(4), dp(10), dp(4))
    }

    private fun styleChip(tv: TextView, ok: Boolean, txt: String) {
        tv.text = txt
        tv.setTextColor(Color.parseColor(if (ok) "#86EFAC" else "#FDE68A"))
        tv.background = GradientDrawable().apply {
            cornerRadius = dp(12).toFloat()
            setColor(Color.parseColor(if (ok) "#244ADE80" else "#24F59E0B"))
        }
    }

    private fun makeActionRow(title: String, sub: String, badge: TextView, onClick: () -> Unit): LinearLayout {
        val row = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(dp(4), dp(4), dp(4), dp(4))
            setOnClickListener { onClick() }
            addView(LinearLayout(this@MainActivity).apply {
                orientation = LinearLayout.VERTICAL
                layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply { marginEnd = dp(10) }
                addView(TextView(this@MainActivity).apply {
                    text = title
                    textSize = 13.5f
                    setTypeface(null, Typeface.BOLD)
                    setTextColor(Color.WHITE)
                })
                addView(TextView(this@MainActivity).apply {
                    text = sub
                    textSize = 11f
                    setTextColor(Color.parseColor("#94A3B8"))
                })
            })
            addView(badge)
        }
        attachTouchSpring(row)
        return row
    }
}
