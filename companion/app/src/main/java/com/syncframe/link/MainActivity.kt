package com.syncframe.link

import android.Manifest
import android.app.Activity
import android.appwidget.AppWidgetHost
import android.appwidget.AppWidgetManager
import android.content.ClipboardManager
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.PackageManager
import android.graphics.Canvas
import android.graphics.BitmapFactory
import android.graphics.Color
import android.widget.SeekBar
import android.graphics.Paint
import android.graphics.Path
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.net.Uri
import android.os.BatteryManager
import android.os.Build
import android.os.Bundle
import android.os.PowerManager
import android.provider.Settings
import android.text.TextUtils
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
    private lateinit var pcStatusTxt: TextView
    private lateinit var privacyBtn: TextView
    private lateinit var primaryActionBtn: TextView

    // 3-Tab Segmented Navigation
    private lateinit var tabBtnHome: TextView
    private lateinit var tabBtnPerms: TextView
    private lateinit var tabBtnSettings: TextView
    private lateinit var paneHome: LinearLayout
    private lateinit var panePerms: LinearLayout
    private lateinit var paneSettings: LinearLayout
    private lateinit var permsSummaryChip: TextView
    private var activeTabIndex: Int = 0

    // Modern Lumina Vector Music Player
    private lateinit var mediaCard: LinearLayout
    private lateinit var mediaStateBadge: TextView
    private lateinit var mediaTitleTxt: TextView
    private lateinit var mediaArtistTxt: TextView
    private lateinit var mediaPlayBtn: VectorTransportButton

    // Permissions & Actions
    private lateinit var overlayPermBadge: TextView
    private lateinit var widPermBadge: TextView
    private lateinit var mediaPermBadge: TextView
    private lateinit var batPermBadge: TextView
    private lateinit var callPermBadge: TextView
    private lateinit var galleryPermBadge: TextView
    private lateinit var mediaArtImg: ImageView
    private lateinit var mediaSeekBar: SeekBar
    private lateinit var mediaPosTxt: TextView
    private lateinit var mediaDurTxt: TextView
    private var userSeekingMedia: Boolean = false
    private var lastRenderedArtHash: Int = 0
    private var lastAppliedAccent: Int = Color.parseColor("#38BDF8")
    private var lastRenderedConfigRev: Int = 0
    private lateinit var syncNowBtn: TextView
    private lateinit var pushClipBtn: TextView

    // Settings Chips
    private lateinit var sleepChip12: TextView
    private lateinit var sleepChip30: TextView
    private lateinit var sleepChip60: TextView
    private lateinit var widRateEco: TextView
    private lateinit var widRateBal: TextView
    private lateinit var widRateFast: TextView

    // In-Place Update Banner
    private lateinit var updateBannerCard: LinearLayout
    private lateinit var updateBannerTitle: TextView
    private lateinit var updateBannerSub: TextView
    private var stagedApk: StagedApkInfo? = null
    private var pendingInstallAfterPerm: Boolean = false
    private var isFa: Boolean = false

    private var colAccent = Color.parseColor("#38BDF8")
    private val colAccentSoft = Color.parseColor("#2638BDF8")
    private val colOnAccent = Color.parseColor("#05070C")
    private val colGlassFill = Color.parseColor("#14FFFFFF")
    private val colGlassElevated = Color.parseColor("#1CFFFFFF")
    private val colGlassStroke = Color.parseColor("#2BFFFFFF")
    private val colTextPrimary = Color.parseColor("#F8FAFC")
    private val colTextMuted = Color.parseColor("#A1A8B8")
    private val colGreen = Color.parseColor("#4ADE80")
    private val colGreenBg = Color.parseColor("#224ADE80")
    private val colDanger = Color.parseColor("#FB7185")
    private val colDangerBg = Color.parseColor("#28FB7185")

    private fun dp(v: Int): Int = (v * resources.displayMetrics.density).toInt()
    private fun dpf(v: Float): Float = v * resources.displayMetrics.density
    private fun tr(en: String, fa: String): String = if (isFa) fa else en

    /**
     * Crisp hardware-rendered geometric media transport button (Zero ugly Unicode glyphs or emojis!).
     */
    private class VectorTransportButton(
        context: Context,
        private val kind: String,
        private val primary: Boolean
    ) : View(context) {
        var isPlayingState: Boolean = false
            set(value) {
                if (field != value) {
                    field = value
                    invalidate()
                }
            }

        private val paint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
            style = Paint.Style.FILL
            color = if (primary) Color.parseColor("#05070C") else Color.parseColor("#F1F5F9")
        }
        private val path = Path()

        init {
            isClickable = true
            isFocusable = true
            background = GradientDrawable().apply {
                shape = GradientDrawable.OVAL
                if (primary) {
                    setColor(Color.parseColor("#38BDF8"))
                    setStroke((1.2f * context.resources.displayMetrics.density).toInt(), Color.parseColor("#99E0F2FE"))
                } else {
                    setColor(Color.parseColor("#1AFFFFFF"))
                    setStroke((1f * context.resources.displayMetrics.density).toInt(), Color.parseColor("#2CFFFFFF"))
                }
            }
        }

        override fun onDraw(canvas: Canvas) {
            super.onDraw(canvas)
            val cx = width * 0.5f
            val cy = height * 0.5f
            val r = minOf(width, height) * 0.22f
            path.reset()

            when (kind) {
                "play_pause" -> {
                    if (isPlayingState) {
                        val barW = r * 0.52f
                        val gap = r * 0.36f
                        val h = r * 1.15f
                        val rad = barW * 0.35f
                        canvas.drawRoundRect(cx - gap - barW, cy - h, cx - gap, cy + h, rad, rad, paint)
                        canvas.drawRoundRect(cx + gap, cy - h, cx + gap + barW, cy + h, rad, rad, paint)
                    } else {
                        val ox = r * 0.14f
                        path.moveTo(cx - r * 0.72f + ox, cy - r * 1.05f)
                        path.lineTo(cx + r * 1.05f + ox, cy)
                        path.lineTo(cx - r * 0.72f + ox, cy + r * 1.05f)
                        path.close()
                        canvas.drawPath(path, paint)
                    }
                }
                "prev" -> {
                    val barW = r * 0.34f
                    val h = r * 0.92f
                    canvas.drawRoundRect(cx - r * 0.98f, cy - h, cx - r * 0.98f + barW, cy + h, barW * 0.4f, barW * 0.4f, paint)
                    path.moveTo(cx + r * 0.92f, cy - h)
                    path.lineTo(cx - r * 0.48f, cy)
                    path.lineTo(cx + r * 0.92f, cy + h)
                    path.close()
                    canvas.drawPath(path, paint)
                }
                "next" -> {
                    val barW = r * 0.34f
                    val h = r * 0.92f
                    canvas.drawRoundRect(cx + r * 0.98f - barW, cy - h, cx + r * 0.98f, cy + h, barW * 0.4f, barW * 0.4f, paint)
                    path.moveTo(cx - r * 0.92f, cy - h)
                    path.lineTo(cx + r * 0.48f, cy)
                    path.lineTo(cx - r * 0.92f, cy + h)
                    path.close()
                    canvas.drawPath(path, paint)
                }
            }
        }
    }

    private fun attachTouchSpring(v: View) {
        v.setOnTouchListener { view, ev ->
            when (ev.action) {
                MotionEvent.ACTION_DOWN -> view.animate().scaleX(0.96f).scaleY(0.96f).setDuration(80).start()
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

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        setIntent(intent)
        handleIncomingUpdateIntent(intent)
    }

    override fun onResume() {
        super.onResume()
        refreshUiState()
        if (pendingInstallAfterPerm && ApkUpdateHelper.canRequestPackageInstalls(this)) {
            pendingInstallAfterPerm = false
            triggerStagedInPlaceUpdate()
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
        val isMatSkin = ConfigSyncStore.getString(this, "ThemeSkin", "Glass").equals("Material", ignoreCase = true)
        colAccent = SyncFrameLinkService.activeMediaAccentColor
        val pageBg = CompanionUiHelpers.buildRootBackdrop(colAccent, isMatSkin)

        rootLayout = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            background = pageBg
            setPadding(dp(18), dp(38), dp(18), dp(26))
            layoutDirection = if (isFa) View.LAYOUT_DIRECTION_RTL else View.LAYOUT_DIRECTION_LTR
        }

        // 1. Optional 1-Tap Staged APK Update Banner
        updateBannerCard = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            visibility = View.GONE
            background = GradientDrawable(
                GradientDrawable.Orientation.LEFT_RIGHT,
                intArrayOf(Color.parseColor("#2238BDF8"), Color.parseColor("#1814B8A6"))
            ).apply {
                cornerRadius = dpf(20f)
                setStroke(dp(1), Color.parseColor("#6638BDF8"))
            }
            setPadding(dp(14), dp(12), dp(14), dp(12))
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { bottomMargin = dp(12) }
        }
        val updTxtCol = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply { marginEnd = dp(10) }
        }
        updateBannerTitle = TextView(this).apply {
            text = tr("SyncFrame Link Update Ready", "آپدیت SyncFrame Link آماده است")
            textSize = 13.5f
            setTypeface(null, Typeface.BOLD)
            setTextColor(colTextPrimary)
        }
        updateBannerSub = TextView(this).apply {
            text = tr("Tap to update in-place", "برای نصب فوری ضربه بزن")
            textSize = 11.2f
            setTextColor(colTextMuted)
        }
        updTxtCol.addView(updateBannerTitle)
        updTxtCol.addView(updateBannerSub)
        val updBtn = TextView(this).apply {
            text = tr("Update", "نصب")
            textSize = 12f
            setTypeface(null, Typeface.BOLD)
            setTextColor(colOnAccent)
            setPadding(dp(14), dp(8), dp(14), dp(8))
            background = GradientDrawable().apply { cornerRadius = dpf(14f); setColor(colAccent) }
            setOnClickListener { triggerStagedInPlaceUpdate() }
        }
        attachTouchSpring(updBtn)
        updateBannerCard.addView(updTxtCol)
        updateBannerCard.addView(updBtn)
        rootLayout.addView(updateBannerCard)

        // 2. Compact Lumina Brand Header + Status Pill
        val header = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { bottomMargin = dp(14) }
        }
        val logoWrap = LinearLayout(this).apply {
            gravity = Gravity.CENTER
            background = GradientDrawable().apply {
                cornerRadius = dpf(16f)
                setColor(colGlassElevated)
                setStroke(dp(1), colGlassStroke)
            }
            layoutParams = LinearLayout.LayoutParams(dp(46), dp(46)).apply { marginEnd = dp(12) }
        }
        logoWrap.addView(ImageView(this).apply {
            setImageResource(R.drawable.ic_syncframe_logo)
            scaleType = ImageView.ScaleType.FIT_CENTER
            layoutParams = LinearLayout.LayoutParams(dp(28), dp(28))
        })
        header.addView(logoWrap)

        val brandCol = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        }
        brandCol.addView(TextView(this).apply {
            text = "SyncFrame Link"
            textSize = 18.5f
            setTypeface(null, Typeface.BOLD)
            setTextColor(colTextPrimary)
        })
        brandCol.addView(TextView(this).apply {
            text = tr("Lumina Companion • v0.5.0-p2", "همراه لومینا • نسخه 0.5.0-p2")
            textSize = 11.2f
            setTextColor(colTextMuted)
        })
        header.addView(brandCol)

        statusPillBox = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(dp(11), dp(6), dp(12), dp(6))
            background = GradientDrawable().apply {
                cornerRadius = dpf(99f)
                setColor(colGlassFill)
                setStroke(dp(1), colGlassStroke)
            }
        }
        statusDot = View(this).apply {
            layoutParams = LinearLayout.LayoutParams(dp(8), dp(8)).apply { marginEnd = dp(6) }
            background = GradientDrawable().apply { shape = GradientDrawable.OVAL; setColor(colTextMuted) }
        }
        statusPillTxt = TextView(this).apply {
            text = tr("Waiting", "در انتظار")
            textSize = 11.2f
            setTypeface(null, Typeface.BOLD)
            setTextColor(colTextPrimary)
        }
        statusPillBox.addView(statusDot)
        statusPillBox.addView(statusPillTxt)
        header.addView(statusPillBox)
        rootLayout.addView(header)

        // 3. Clean 3-Tab Lumina Segmented Navigation Bar
        val tabBar = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            background = GradientDrawable().apply {
                cornerRadius = dpf(16f)
                setColor(Color.parseColor("#0DFFFFFF"))
                setStroke(dp(1), colGlassStroke)
            }
            setPadding(dp(4), dp(4), dp(4), dp(4))
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { bottomMargin = dp(14) }
        }
        tabBtnHome = makeNavTab(tr("Home", "خانه")) { selectTab(0) }
        tabBtnPerms = makeNavTab(tr("Permissions", "مجوزها")) { selectTab(1) }
        tabBtnSettings = makeNavTab(tr("Settings", "تنظیمات")) { selectTab(2) }
        tabBar.addView(tabBtnHome)
        tabBar.addView(tabBtnPerms)
        tabBar.addView(tabBtnSettings)
        rootLayout.addView(tabBar)

        // =================================================================
        // PANE 0: HOME (Bridge Control + Modern Vector Music Player + Quick Actions)
        // =================================================================
        paneHome = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL }

        // Hero Bridge Action Card
        val heroCard = makeGlassCard()
        telemetryTxt = TextView(this).apply {
            text = readBatterySummary()
            textSize = 12f
            setTextColor(colTextMuted)
            setPadding(dp(2), 0, dp(2), dp(12))
        }
        heroCard.addView(telemetryTxt)

        primaryActionBtn = TextView(this).apply {
            text = tr("Disconnect Safely from PC", "قطع ایمن اتصال از کامپیوتر")
            textSize = 13.8f
            setTypeface(null, Typeface.BOLD)
            gravity = Gravity.CENTER
            setTextColor(colOnAccent)
            setPadding(dp(16), dp(13), dp(16), dp(13))
            background = GradientDrawable().apply { cornerRadius = dpf(16f); setColor(colAccent) }
            setOnClickListener {
                if (SyncFrameLinkService.isConnected) {
                    val i = Intent(this@MainActivity, SyncFrameLinkService::class.java).apply {
                        action = SyncFrameLinkService.ACTION_DISCONNECT
                    }
                    try { startService(i) } catch (_: Throwable) {}
                } else {
                    SyncFrameLinkService.isUserDisconnected = false
                    val i = Intent(this@MainActivity, SyncFrameLinkService::class.java).apply {
                        action = SyncFrameLinkService.ACTION_CONNECT
                    }
                    try {
                        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) startForegroundService(i) else startService(i)
                    } catch (_: Throwable) {}
                }
                refreshUiState()
            }
        }
        attachTouchSpring(primaryActionBtn)
        heroCard.addView(primaryActionBtn)
        paneHome.addView(heroCard)

        // Modern Lumina Vector Music Player Card
        mediaCard = makeGlassCard()
        val mediaHeader = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { bottomMargin = dp(14) }
        }
        val mediaArtBadge = LinearLayout(this).apply {
            gravity = Gravity.CENTER
            background = GradientDrawable(
                GradientDrawable.Orientation.TL_BR,
                intArrayOf(Color.parseColor("#3838BDF8"), Color.parseColor("#248B5CF6"))
            ).apply {
                cornerRadius = dpf(14f)
                setStroke(dp(1), Color.parseColor("#4438BDF8"))
            }
            layoutParams = LinearLayout.LayoutParams(dp(46), dp(46)).apply { marginEnd = dp(12) }
        }
        mediaArtImg = ImageView(this).apply {
            setImageResource(R.drawable.ic_stat_syncframe)
            setColorFilter(colAccent)
            scaleType = ImageView.ScaleType.CENTER_CROP
            clipToOutline = true
            layoutParams = LinearLayout.LayoutParams(dp(46), dp(46))
        }
        mediaArtBadge.clipToOutline = true
        mediaArtBadge.addView(mediaArtImg)
        mediaHeader.addView(mediaArtBadge)

        val mediaMeta = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        }
        mediaTitleTxt = TextView(this).apply {
            text = tr("No active media", "موزیکی در حال پخش نیست")
            textSize = 14.5f
            setTypeface(null, Typeface.BOLD)
            setTextColor(colTextPrimary)
            maxLines = 1
            ellipsize = TextUtils.TruncateAt.END
        }
        mediaArtistTxt = TextView(this).apply {
            text = tr("Play music to sync live controls & cover art", "برای همگام‌سازی کاور و کنترل زنده، موزیک پخش کن")
            textSize = 11.4f
            setTextColor(colTextMuted)
            maxLines = 1
            ellipsize = TextUtils.TruncateAt.END
        }
        mediaMeta.addView(mediaTitleTxt)
        mediaMeta.addView(mediaArtistTxt)
        mediaHeader.addView(mediaMeta)

        mediaStateBadge = TextView(this).apply {
            text = tr("IDLE", "آماده")
            textSize = 10f
            setTypeface(null, Typeface.BOLD)
            setTextColor(colAccent)
            setPadding(dp(9), dp(4), dp(9), dp(4))
            background = GradientDrawable().apply { cornerRadius = dpf(99f); setColor(colAccentSoft) }
        }
        mediaHeader.addView(mediaStateBadge)
        mediaCard.addView(mediaHeader)

        mediaSeekBar = SeekBar(this).apply {
            max = 1000
            progress = 0
            layoutDirection = View.LAYOUT_DIRECTION_LTR
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply {
                bottomMargin = dp(2)
            }
            setOnSeekBarChangeListener(object : SeekBar.OnSeekBarChangeListener {
                override fun onProgressChanged(sb: SeekBar?, prog: Int, fromUser: Boolean) {
                    if (fromUser && SyncFrameLinkService.activeMediaDurMs > 0L) {
                        val targetMs = (prog.toLong() * SyncFrameLinkService.activeMediaDurMs) / 1000L
                        mediaPosTxt.text = CompanionUiHelpers.formatMmSs(targetMs)
                    }
                }
                override fun onStartTrackingTouch(sb: SeekBar?) { userSeekingMedia = true }
                override fun onStopTrackingTouch(sb: SeekBar?) {
                    userSeekingMedia = false
                    val dur = SyncFrameLinkService.activeMediaDurMs
                    if (dur > 0L && sb != null) {
                        val targetMs = (sb.progress.toLong() * dur) / 1000L
                        SyncFrameLinkService.seekActiveMedia(targetMs)
                    }
                }
            })
        }
        mediaCard.addView(mediaSeekBar)

        val timeRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            layoutDirection = View.LAYOUT_DIRECTION_LTR
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply {
                bottomMargin = dp(10)
            }
        }
        mediaPosTxt = TextView(this).apply {
            text = "00:00"; textSize = 10.2f; setTextColor(colTextMuted)
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        }
        mediaDurTxt = TextView(this).apply {
            text = "00:00"; textSize = 10.2f; setTextColor(colTextMuted); gravity = Gravity.END
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        }
        timeRow.addView(mediaPosTxt); timeRow.addView(mediaDurTxt)
        mediaCard.addView(timeRow)

        // Centered Modern Vector Transport Deck (Always LTR so Prev <- Play/Pause -> Next feels natural!)
        val transportRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER
            layoutDirection = View.LAYOUT_DIRECTION_LTR
            background = GradientDrawable().apply {
                cornerRadius = dpf(18f)
                setColor(Color.parseColor("#0CFFFFFF"))
                setStroke(dp(1), Color.parseColor("#1EFFFFFF"))
            }
            setPadding(dp(14), dp(10), dp(14), dp(10))
        }
        val btnPrev = VectorTransportButton(this, "prev", false).apply {
            layoutParams = LinearLayout.LayoutParams(dp(44), dp(44))
            setOnClickListener { sendLocalMediaAction("prev") }
        }
        mediaPlayBtn = VectorTransportButton(this, "play_pause", true).apply {
            layoutParams = LinearLayout.LayoutParams(dp(54), dp(54)).apply {
                marginStart = dp(20)
                marginEnd = dp(20)
            }
            setOnClickListener { sendLocalMediaAction("play_pause") }
        }
        val btnNext = VectorTransportButton(this, "next", false).apply {
            layoutParams = LinearLayout.LayoutParams(dp(44), dp(44))
            setOnClickListener { sendLocalMediaAction("next") }
        }
        attachTouchSpring(btnPrev)
        attachTouchSpring(mediaPlayBtn)
        attachTouchSpring(btnNext)
        transportRow.addView(btnPrev)
        transportRow.addView(mediaPlayBtn)
        transportRow.addView(btnNext)
        mediaCard.addView(transportRow)
        paneHome.addView(mediaCard)

        // Quick Actions 2-Column Row
        val quickRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { bottomMargin = dp(12) }
        }
        syncNowBtn = makeQuickTile(tr("Sync Now", "همگام‌سازی فوری")) {
            val i = Intent(this, SyncFrameLinkService::class.java).apply { action = SyncFrameLinkService.ACTION_SYNC_NOW }
            try { startService(i) } catch (_: Throwable) {}
        }
        pushClipBtn = makeQuickTile(tr("Push Clipboard", "ارسال کلیپ‌بورد")) { pushCurrentClipboardToPc() }
        quickRow.addView(syncNowBtn, LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply { marginEnd = dp(6) })
        quickRow.addView(pushClipBtn, LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply { marginStart = dp(6) })
        paneHome.addView(quickRow)

        val magicCardBtn = TextView(this).apply {
            text = tr("Magic Mouse, Presenter & Virtual Keyboard", "موس جادویی، پرزنتر و کیبورد مجازی ویندوز")
            textSize = 13f
            setTypeface(null, Typeface.BOLD)
            gravity = Gravity.CENTER
            setTextColor(colTextPrimary)
            setPadding(dp(14), dp(13), dp(14), dp(13))
            background = GradientDrawable(
                GradientDrawable.Orientation.LEFT_RIGHT,
                intArrayOf(Color.parseColor("#2A8B5CF6"), Color.parseColor("#2438BDF8"))
            ).apply {
                cornerRadius = dpf(18f)
                setStroke(dp(1), Color.parseColor("#66A855F7"))
            }
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { bottomMargin = dp(12) }
            setOnClickListener {
                startActivity(Intent(this@MainActivity, MagicInputActivity::class.java))
            }
        }
        attachTouchSpring(magicCardBtn)
        paneHome.addView(magicCardBtn)

        // Phase 3 Live PC Telemetry & Remote Controls Card (Lock PC + Privacy Shield + Quick Doc Scan!)
        val pcCard = makeGlassCard()
        pcStatusTxt = TextView(this).apply {
            text = tr("PC Telemetry: Waiting for SyncFrame Desktop...", "وضعیت کامپیوتر: در انتظار اتصال به SyncFrame...")
            textSize = 11.6f
            setTypeface(null, Typeface.BOLD)
            setTextColor(colAccent)
            setPadding(dp(2), 0, dp(2), dp(10))
        }
        pcCard.addView(pcStatusTxt)

        val pcCtrlRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT)
        }
        val bLockPc = makeQuickTile(tr("Lock PC", "قفل سیستم")) { SyncFrameLinkService.sendLockPc() }
        privacyBtn = makeQuickTile(tr("Privacy", "حریم خصوصی")) {
            SyncFrameLinkService.sendPrivacyShield(!SyncFrameLinkService.pcPrivacyActive)
        }
        val bScanDoc = makeQuickTile(tr("Scan Doc", "اسکن سند")) {
            startActivity(Intent(this@MainActivity, QuickScanActivity::class.java))
        }
        pcCtrlRow.addView(bLockPc, LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply { marginEnd = dp(5) })
        pcCtrlRow.addView(privacyBtn, LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply { marginEnd = dp(5) })
        pcCtrlRow.addView(bScanDoc, LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f))
        pcCard.addView(pcCtrlRow)
        paneHome.addView(pcCard)

        val shareTip = makeGlassCard()
        shareTip.addView(TextView(this).apply {
            text = tr("Tip: Use Android's Share menu -> SyncFrame PC to send links, photos (EXIF stripped) & files straight to Lumina SuperHub.", "نکته: از منوی Share گوشی روی «SyncFrame PC» بزن تا لینک، عکس (بدون اطلاعات مکان) و فایل مستقیم به سینی SuperHub کامپیوتر برود.")
            textSize = 11.4f
            setTextColor(colTextMuted)
            setLineSpacing(dpf(2f), 1.08f)
        })
        paneHome.addView(shareTip)
        rootLayout.addView(paneHome)

        // =================================================================
        // PANE 1: PERMISSIONS (Organized 5-Item Readiness Checklist)
        // =================================================================
        panePerms = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            visibility = View.GONE
        }
        val permHeader = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { bottomMargin = dp(10) }
        }
        permHeader.addView(TextView(this).apply {
            text = tr("BRIDGE PERMISSIONS", "مجوزهای پل ارتباطی")
            textSize = 11.4f
            setTypeface(null, Typeface.BOLD)
            setTextColor(colTextMuted)
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        })
        permsSummaryChip = makeStatusChip()
        permHeader.addView(permsSummaryChip)
        panePerms.addView(permHeader)

        val permCard = makeGlassCard()

        overlayPermBadge = makeStatusChip()
        permCard.addView(makeActionRow(
            tr("Display Over Other Apps", "نمایش روی برنامه‌های دیگر"),
            tr("Required for live Android phone widgets on DeX", "لازم برای نمایش ویجت‌های زنده گوشی روی میزکار DeX"),
            overlayPermBadge
        ) {
            try {
                val i = Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, Uri.parse("package:$packageName"))
                startActivity(i)
            } catch (_: Throwable) {}
        })
        permCard.addView(makeDivider())

        widPermBadge = makeStatusChip()
        permCard.addView(makeActionRow(
            tr("Desktop Phone Widgets Binding", "اتصال ویجت‌های گوشی به دسکتاپ"),
            tr("Allows pinning native phone widgets onto Lumina DeX", "امکان سنجاق ویجت‌های اصلی گوشی روی دسکتاپ ویندوز"),
            widPermBadge
        ) {
            try {
                val awm = AppWidgetManager.getInstance(this)
                val provs = awm.installedProviders
                if (provs.isNotEmpty()) {
                    val tmpHost = AppWidgetHost(this, 0x5346)
                    val tmpId = tmpHost.allocateAppWidgetId()
                    if (!awm.bindAppWidgetIdIfAllowed(tmpId, provs[0].provider)) {
                        val bindIntent = Intent(AppWidgetManager.ACTION_APPWIDGET_BIND).apply {
                            putExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, tmpId)
                            putExtra(AppWidgetManager.EXTRA_APPWIDGET_PROVIDER, provs[0].provider)
                        }
                        @Suppress("DEPRECATION")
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
            tr("Live SeekBar, Cover & 2-Way Notifications", "کاور زنده، سیک‌بار و اعلان دوطرفه"),
            tr("Enables album art, inline quick reply & 2-way dismiss", "فعال‌سازی کاور آهنگ، پاسخ سریع پیام و بستن دوطرفه اعلان"),
            mediaPermBadge
        ) {
            try { startActivity(Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS)) } catch (_: Throwable) {}
        })
        permCard.addView(makeDivider())

        batPermBadge = makeStatusChip()
        permCard.addView(makeActionRow(
            tr("Unrestricted Background Bridge", "اجرای بدون محدودیت در پس‌زمینه"),
            tr("Prevents Android/HyperOS from pausing the bridge", "جلوگیری از توقف خودکار سرویس توسط HyperOS"),
            batPermBadge
        ) {
            try {
                val i = Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, Uri.parse("package:$packageName"))
                startActivity(i)
            } catch (_: Throwable) {
                try { startActivity(Intent(Settings.ACTION_IGNORE_BATTERY_OPTIMIZATION_SETTINGS)) } catch (_: Throwable) {}
            }
        })
        permCard.addView(makeDivider())

        callPermBadge = makeStatusChip()
        permCard.addView(makeActionRow(
            tr("Incoming Call Banner & PC Routing", "بنر تماس ورودی و پاسخ روی سیستم"),
            tr("Shows caller on Dynamic Bar & answers via Phone or PC HFP", "نمایش تماس روی داینامیک بار و پاسخ روی گوشی یا سیستم"),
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
        permCard.addView(makeDivider())

        galleryPermBadge = makeStatusChip()
        permCard.addView(makeActionRow(
            tr("Gallery & Image Previews (File Explorer)", "گالری و پیش‌نمایش تصاویر فایل‌منیجر"),
            tr("Required for instant thumbnails & Quick Recent Photos strip on PC", "لازم برای نمایش فوری تامبنیل عکس‌ها و نوار عکس‌های اخیر در ویندوز"),
            galleryPermBadge
        ) {
            try {
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                    requestPermissions(arrayOf(Manifest.permission.READ_MEDIA_IMAGES, Manifest.permission.READ_MEDIA_VIDEO), 206)
                } else {
                    requestPermissions(arrayOf(Manifest.permission.READ_EXTERNAL_STORAGE), 206)
                }
            } catch (_: Throwable) {}
        })
        panePerms.addView(permCard)
        rootLayout.addView(panePerms)

        // =================================================================
        // PANE 2: SETTINGS (Language, Auto-Sleep, Widget Rate & Privacy)
        // =================================================================
        paneSettings = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            visibility = View.GONE
        }

        val prefCard = makeGlassCard()

        // Language Toggle Row
        val langRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { bottomMargin = dp(12) }
        }
        langRow.addView(TextView(this).apply {
            text = tr("App Language", "زبان برنامه")
            textSize = 13.4f
            setTypeface(null, Typeface.BOLD)
            setTextColor(colTextPrimary)
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        })
        val langToggle = TextView(this).apply {
            text = if (isFa) "English" else "فارسی"
            textSize = 12f
            setTypeface(null, Typeface.BOLD)
            setTextColor(colAccent)
            setPadding(dp(14), dp(7), dp(14), dp(7))
            background = GradientDrawable().apply {
                cornerRadius = dpf(12f)
                setColor(colAccentSoft)
                setStroke(dp(1), Color.parseColor("#5538BDF8"))
            }
            setOnClickListener {
                isFa = !isFa
                getSharedPreferences(SyncFrameLinkService.PREFS_NAME, MODE_PRIVATE)
                    .edit().putString(SyncFrameLinkService.PREF_LANG, if (isFa) "FA" else "EN").apply()
                buildUi()
                selectTab(2)
                refreshUiState()
            }
        }
        attachTouchSpring(langToggle)
        langRow.addView(langToggle)
        prefCard.addView(langRow)
        prefCard.addView(makeDivider())

        prefCard.addView(TextView(this).apply {
            text = tr("Auto-Sleep After PC Disconnect", "توقف خودکار پس از قطع اتصال PC")
            textSize = 13f
            setTypeface(null, Typeface.BOLD)
            setTextColor(colTextPrimary)
            setPadding(dp(2), dp(4), dp(2), dp(8))
        })
        val sleepRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = dp(12) }
        }
        sleepChip12 = makeSelectChip(tr("12s (Eco)", "۱۲ ثانیه")) { saveAutoSleep(12) }
        sleepChip30 = makeSelectChip(tr("30s", "۳۰ ثانیه")) { saveAutoSleep(30) }
        sleepChip60 = makeSelectChip(tr("60s", "۶۰ ثانیه")) { saveAutoSleep(60) }
        sleepRow.addView(sleepChip12); sleepRow.addView(sleepChip30); sleepRow.addView(sleepChip60)
        prefCard.addView(sleepRow)

        prefCard.addView(TextView(this).apply {
            text = tr("Live Widget Refresh Rate", "نرخ تازه‌سازی ویجت‌های زنده")
            textSize = 13f
            setTypeface(null, Typeface.BOLD)
            setTextColor(colTextPrimary)
            setPadding(dp(2), 0, dp(2), dp(8))
        })
        val widRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = dp(12) }
        }
        widRateEco = makeSelectChip(tr("Eco (20s)", "اکو (۲۰ث)")) { saveWidgetRate(20) }
        widRateBal = makeSelectChip(tr("Balanced (12s)", "متعادل (۱۲ث)")) { saveWidgetRate(12) }
        widRateFast = makeSelectChip(tr("Smooth (6s)", "روان (۶ث)")) { saveWidgetRate(6) }
        widRow.addView(widRateEco); widRow.addView(widRateBal); widRow.addView(widRateFast)
        prefCard.addView(widRow)

        prefCard.addView(makeDivider())

        val swRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(dp(2), dp(4), dp(2), dp(2))
        }
        val swTxtCol = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply { marginEnd = dp(8) }
        }
        swTxtCol.addView(TextView(this).apply {
            text = tr("Show Icon in Phone App Drawer", "نمایش آیکون در منوی برنامه‌ها")
            textSize = 13.2f
            setTypeface(null, Typeface.BOLD)
            setTextColor(colTextPrimary)
        })
        swTxtCol.addView(TextView(this).apply {
            text = tr("Hide from launcher while keeping ADB bridge ready", "مخفی‌سازی از لانچر بدون اختلال در اتصال ADB")
            textSize = 11f
            setTextColor(colTextMuted)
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
        paneSettings.addView(prefCard)

        val dexSyncCard = makeGlassCard()
        dexSyncCard.addView(TextView(this).apply {
            text = tr("Default DeX & PC Settings (2-Way Sync)", "تنظیمات پیش‌فرض DeX و اتصال (سینک دوطرفه با PC)")
            textSize = 13.2f
            setTypeface(null, Typeface.BOLD)
            setTextColor(colAccent)
            setPadding(dp(2), 0, dp(2), dp(10))
        })

        dexSyncCard.addView(TextView(this).apply {
            text = tr("Default DeX Audio Route", "مسیر پیش‌فرض پخش صدا")
            textSize = 12f; setTextColor(colTextMuted); setPadding(dp(2), 0, dp(2), dp(6))
        })
        val curAud = ConfigSyncStore.getString(this, "AudioRoute", "PC")
        val audRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = dp(10) }
        }
        for ((k, lbl) in listOf("PC" to tr("PC", "سیستم"), "Phone" to tr("Phone", "گوشی"), "Both" to tr("Both", "هر دو"))) {
            val ch = makeSelectChip(lbl) {
                ConfigSyncStore.setString(this, "AudioRoute", k)
                SyncFrameLinkService.pushConfigSyncNow(this)
                buildUi(); selectTab(2); refreshUiState()
            }
            styleSelectChip(ch, curAud == k)
            audRow.addView(ch)
        }
        dexSyncCard.addView(audRow)

        dexSyncCard.addView(TextView(this).apply {
            text = tr("Lumina Design Style (PC & Phone)", "سبک ظاهری لومینا (ویندوز و گوشی)")
            textSize = 12f; setTextColor(colTextMuted); setPadding(dp(2), 0, dp(2), dp(6))
        })
        val curSkin = ConfigSyncStore.getString(this, "ThemeSkin", "Glass")
        val skinRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = dp(10) }
        }
        for ((sk, lbl) in listOf("Glass" to tr("Frosty Glass", "فراستی گلس"), "Material" to tr("Material 3", "متریال ۳"))) {
            val ch = makeSelectChip(lbl) {
                ConfigSyncStore.setString(this, "ThemeSkin", sk)
                SyncFrameLinkService.pushConfigSyncNow(this)
                buildUi(); selectTab(2); refreshUiState()
            }
            styleSelectChip(ch, curSkin.equals(sk, ignoreCase = true))
            skinRow.addView(ch)
        }
        dexSyncCard.addView(skinRow)

        dexSyncCard.addView(TextView(this).apply {
            text = tr("Incoming Call Answer Route", "شیوه پاسخ به تماس ورودی")
            textSize = 12f; setTextColor(colTextMuted); setPadding(dp(2), 0, dp(2), dp(6))
        })
        val curCall = ConfigSyncStore.getString(this, "CallAnswerMode", "Phone")
        val callRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = dp(10) }
        }
        for ((k, lbl) in listOf("Phone" to tr("On Phone", "روی گوشی"), "PC" to tr("On PC (HFP)", "روی سیستم"))) {
            val ch = makeSelectChip(lbl) {
                ConfigSyncStore.setString(this, "CallAnswerMode", k)
                SyncFrameLinkService.pushConfigSyncNow(this)
                buildUi(); selectTab(2); refreshUiState()
            }
            styleSelectChip(ch, curCall == k)
            callRow.addView(ch)
        }
        dexSyncCard.addView(callRow)

        val magicDexRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(dp(2), dp(4), dp(2), dp(4))
        }
        magicDexRow.addView(TextView(this).apply {
            text = tr("Enable Magic Mouse inside DeX", "فعال‌سازی موس جادویی در حالت DeX")
            textSize = 12.6f; setTypeface(null, Typeface.BOLD); setTextColor(colTextPrimary)
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        })
        magicDexRow.addView(Switch(this).apply {
            isChecked = ConfigSyncStore.getBool(this@MainActivity, "MagicInputInDex", false)
            setOnCheckedChangeListener { _, chk ->
                ConfigSyncStore.setBool(this@MainActivity, "MagicInputInDex", chk)
                SyncFrameLinkService.pushConfigSyncNow(this@MainActivity)
            }
        })
        dexSyncCard.addView(magicDexRow)

        val clipFiltRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(dp(2), dp(4), dp(2), dp(2))
        }
        clipFiltRow.addView(TextView(this).apply {
            text = tr("Sensitive Clipboard Filter", "فیلتر کلیپ‌بورد حساس (رمز و کارت)")
            textSize = 12.6f; setTypeface(null, Typeface.BOLD); setTextColor(colTextPrimary)
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        })
        clipFiltRow.addView(Switch(this).apply {
            isChecked = ConfigSyncStore.getBool(this@MainActivity, "SensitiveClipboardFilter", true)
            setOnCheckedChangeListener { _, chk ->
                ConfigSyncStore.setBool(this@MainActivity, "SensitiveClipboardFilter", chk)
                SyncFrameLinkService.pushConfigSyncNow(this@MainActivity)
            }
        })
        dexSyncCard.addView(clipFiltRow)
        paneSettings.addView(dexSyncCard)

        paneSettings.addView(TextView(this).apply {
            text = tr("SyncFrame v0.5.0-p2 • Dual License (GNU AGPLv3 / Commercial) • Zero Cloud E2E Encrypted", "SyncFrame نسخه 0.5.0-p2 • لایسنس دوگانه (AGPLv3 / تجاری) • رمزنگاری محلی E2E")
            textSize = 10.6f
            setTextColor(Color.parseColor("#64748B"))
            gravity = Gravity.CENTER
            setPadding(0, dp(4), 0, dp(8))
        })
        rootLayout.addView(paneSettings)

        selectTab(activeTabIndex)

        val scroll = ScrollView(this).apply {
            isFillViewport = true
            addView(rootLayout)
        }
        setContentView(scroll)
    }

    private fun selectTab(idx: Int) {
        activeTabIndex = idx.coerceIn(0, 2)
        paneHome.visibility = if (activeTabIndex == 0) View.VISIBLE else View.GONE
        panePerms.visibility = if (activeTabIndex == 1) View.VISIBLE else View.GONE
        paneSettings.visibility = if (activeTabIndex == 2) View.VISIBLE else View.GONE

        styleNavTab(tabBtnHome, activeTabIndex == 0)
        styleNavTab(tabBtnPerms, activeTabIndex == 1)
        styleNavTab(tabBtnSettings, activeTabIndex == 2)
    }

    private fun makeNavTab(label: String, onClick: () -> Unit): TextView {
        return TextView(this).apply {
            text = label
            textSize = 12.2f
            gravity = Gravity.CENTER
            setTypeface(null, Typeface.BOLD)
            setPadding(dp(8), dp(9), dp(8), dp(9))
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
            setOnClickListener { onClick() }
        }.also { attachTouchSpring(it) }
    }

    private fun styleNavTab(tv: TextView, active: Boolean) {
        tv.setTextColor(if (active) colOnAccent else colTextMuted)
        tv.background = GradientDrawable().apply {
            cornerRadius = dpf(12f)
            setColor(if (active) colAccent else Color.TRANSPARENT)
        }
    }

    private fun makeGlassCard(): LinearLayout {
        return LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            background = GradientDrawable().apply {
                cornerRadius = dpf(22f)
                setColor(colGlassFill)
                setStroke(dp(1), colGlassStroke)
            }
            setPadding(dp(16), dp(14), dp(16), dp(14))
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { bottomMargin = dp(12) }
        }
    }

    private fun makeQuickTile(label: String, onClick: () -> Unit): TextView {
        return TextView(this).apply {
            text = label
            textSize = 12.6f
            setTypeface(null, Typeface.BOLD)
            gravity = Gravity.CENTER
            setTextColor(colTextPrimary)
            setPadding(dp(12), dp(13), dp(12), dp(13))
            background = GradientDrawable().apply {
                cornerRadius = dpf(16f)
                setColor(colGlassElevated)
                setStroke(dp(1), colGlassStroke)
            }
            setOnClickListener { onClick() }
        }.also { attachTouchSpring(it) }
    }

    private fun makeStatusChip(): TextView {
        return TextView(this).apply {
            textSize = 11f
            setTypeface(null, Typeface.BOLD)
            setPadding(dp(11), dp(5), dp(11), dp(5))
        }
    }

    private fun styleChip(chip: TextView, ok: Boolean, label: String) {
        chip.text = label
        chip.setTextColor(if (ok) colGreen else colAccent)
        chip.background = GradientDrawable().apply {
            cornerRadius = dpf(99f)
            setColor(if (ok) colGreenBg else colAccentSoft)
            setStroke(dp(1), if (ok) Color.parseColor("#444ADE80") else Color.parseColor("#4438BDF8"))
        }
    }

    private fun makeSelectChip(label: String, onClick: () -> Unit): TextView {
        return TextView(this).apply {
            text = label
            textSize = 11.4f
            setTypeface(null, Typeface.BOLD)
            gravity = Gravity.CENTER
            setPadding(dp(8), dp(8), dp(8), dp(8))
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply {
                marginEnd = dp(5)
            }
            setOnClickListener { onClick() }
        }.also { attachTouchSpring(it) }
    }

    private fun styleSelectChip(chip: TextView, selected: Boolean) {
        chip.setTextColor(if (selected) colOnAccent else colTextMuted)
        chip.background = GradientDrawable().apply {
            cornerRadius = dpf(12f)
            setColor(if (selected) colAccent else Color.parseColor("#12FFFFFF"))
            setStroke(dp(1), if (selected) colAccent else Color.parseColor("#22FFFFFF"))
        }
    }

    private fun makeDivider(): View {
        return View(this).apply {
            setBackgroundColor(Color.parseColor("#1CFFFFFF"))
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, dp(1)).apply {
                topMargin = dp(10)
                bottomMargin = dp(10)
            }
        }
    }

    private fun makeActionRow(title: String, sub: String, badge: TextView, onClick: () -> Unit): LinearLayout {
        val row = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(dp(2), dp(2), dp(2), dp(2))
            setOnClickListener { onClick() }
        }
        val col = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply { marginEnd = dp(10) }
        }
        col.addView(TextView(this).apply {
            text = title
            textSize = 13.2f
            setTypeface(null, Typeface.BOLD)
            setTextColor(colTextPrimary)
        })
        col.addView(TextView(this).apply {
            text = sub
            textSize = 11f
            setTextColor(colTextMuted)
        })
        row.addView(col)
        row.addView(badge)
        attachTouchSpring(row)
        return row
    }

    private fun sendLocalMediaAction(action: String) {
        val i = Intent(this, SyncFrameLinkService::class.java).apply {
            this.action = SyncFrameLinkService.ACTION_MEDIA_LOCAL
            putExtra(SyncFrameLinkService.EXTRA_MEDIA_ACTION, action)
        }
        try { startService(i) } catch (_: Throwable) {}
    }

    private fun pushCurrentClipboardToPc() {
        try {
            val cm = getSystemService(CLIPBOARD_SERVICE) as ClipboardManager
            val clip = cm.primaryClip
            if (clip != null && SensitiveClipboardFilter.isMarkedSensitive(clip.description)) return
            val txt = if (clip != null && clip.itemCount > 0) clip.getItemAt(0).coerceToText(this)?.toString() ?: "" else ""
            if (txt.isNotEmpty() && !SensitiveClipboardFilter.isSensitiveText(txt)) {
                val i = Intent(this, SyncFrameLinkService::class.java).apply {
                    action = SyncFrameLinkService.ACTION_PUSH_CLIPBOARD
                    putExtra(SyncFrameLinkService.EXTRA_CLIP_TEXT, txt)
                }
                startService(i)
            }
        } catch (_: Throwable) {}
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

    private fun readBatterySummary(): String {
        return try {
            val bi = registerReceiver(null, IntentFilter(Intent.ACTION_BATTERY_CHANGED))
            val lvl = bi?.getIntExtra(BatteryManager.EXTRA_LEVEL, -1) ?: -1
            val scale = (bi?.getIntExtra(BatteryManager.EXTRA_SCALE, 100) ?: 100).coerceAtLeast(1)
            val pct = if (lvl >= 0) (lvl * 100) / scale else 0
            val tempC = (bi?.getIntExtra(BatteryManager.EXTRA_TEMPERATURE, 0) ?: 0) / 10.0
            val widCnt = SyncFrameLinkService.activeWidgetCount
            if (isFa) {
                "باتری: $pct%  •  دما: ${String.format(Locale.US, "%.1f", tempC)}°C  •  ویجت فعال: $widCnt"
            } else {
                "Battery: $pct%  •  Temp: ${String.format(Locale.US, "%.1f", tempC)}°C  •  Active Widgets: $widCnt"
            }
        } catch (_: Throwable) {
            tr("Local ADB Bridge Ready", "پل محلی ADB آماده است")
        }
    }

    private fun refreshUiState() {
        val curCfgRev = SyncFrameLinkService.configSyncRevision
        if (curCfgRev != lastRenderedConfigRev) {
            lastRenderedConfigRev = curCfgRev
            val curTab = activeTabIndex
            buildUi()
            selectTab(curTab)
        }
        val sInfo = ApkUpdateHelper.findStagedUpdateApk(this)
        stagedApk = sInfo
        if (sInfo != null) {
            updateBannerCard.visibility = View.VISIBLE
            updateBannerTitle.text = tr("SyncFrame Link ${sInfo.versionName} Ready", "آپدیت SyncFrame Link (${sInfo.versionName}) آماده است")
            updateBannerSub.text = tr("Tap Update to install in-place without losing settings", "برای نصب فوری بدون حذف تنظیمات ضربه بزن")
        } else {
            updateBannerCard.visibility = View.GONE
        }

        val connected = SyncFrameLinkService.isConnected
        statusPillTxt.text = if (connected) tr("Connected", "متصل به PC") else tr("Standby", "آماده‌باش")
        statusDot.background = GradientDrawable().apply {
            shape = GradientDrawable.OVAL
            setColor(if (connected) colGreen else colTextMuted)
        }
        statusPillBox.background = GradientDrawable().apply {
            cornerRadius = dpf(99f)
            setColor(if (connected) colGreenBg else colGlassFill)
            setStroke(dp(1), if (connected) Color.parseColor("#554ADE80") else colGlassStroke)
        }

        telemetryTxt.text = readBatterySummary()
        if (connected && SyncFrameLinkService.pcRamPct >= 0) {
            val batStr = if (SyncFrameLinkService.pcBatPct >= 0) {
                val acTag = if (SyncFrameLinkService.pcOnAc) "⚡" else ""
                "  •  " + tr("Battery", "باتری") + ": ${SyncFrameLinkService.pcBatPct}%$acTag"
            } else ""
            pcStatusTxt.text = tr("PC RAM", "رم سیستم") + ": ${SyncFrameLinkService.pcRamPct}%$batStr"
        } else {
            pcStatusTxt.text = tr("PC Telemetry: Waiting for SyncFrame Desktop...", "وضعیت کامپیوتر: در انتظار اتصال به SyncFrame...")
        }
        privacyBtn.text = if (SyncFrameLinkService.pcPrivacyActive) tr("Privacy: ON", "حریم: روشن") else tr("Privacy", "حریم خصوصی")

        if (connected) {
            primaryActionBtn.text = tr("Disconnect Safely from PC", "قطع ایمن اتصال از کامپیوتر")
            primaryActionBtn.setTextColor(colDanger)
            primaryActionBtn.background = GradientDrawable().apply {
                cornerRadius = dpf(16f)
                setColor(colDangerBg)
                setStroke(dp(1), Color.parseColor("#66FB7185"))
            }
        } else {
            primaryActionBtn.text = tr("Connect to SyncFrame PC", "اتصال به SyncFrame کامپیوتر")
            primaryActionBtn.setTextColor(colOnAccent)
            primaryActionBtn.background = GradientDrawable().apply {
                cornerRadius = dpf(16f)
                setColor(colAccent)
            }
        }

        // Update Modern Vector Music Player Card
        val title = SyncFrameLinkService.activeMediaTitle
        val artist = SyncFrameLinkService.activeMediaArtist
        val playing = SyncFrameLinkService.isMediaPlaying
        if (title.isNotBlank()) {
            mediaTitleTxt.text = title
            mediaArtistTxt.text = if (artist.isNotBlank()) artist else tr("Playing on phone", "در حال پخش روی گوشی")
            mediaStateBadge.text = if (playing) tr("PLAYING", "در حال پخش") else tr("PAUSED", "متوقف")
            mediaStateBadge.setTextColor(if (playing) colGreen else colAccent)
            mediaStateBadge.background = GradientDrawable().apply {
                cornerRadius = dpf(99f)
                setColor(if (playing) colGreenBg else colAccentSoft)
            }
        } else {
            mediaTitleTxt.text = tr("No active media", "موزیکی در حال پخش نیست")
            mediaArtistTxt.text = tr("Play music to sync live controls & cover art", "برای همگام‌سازی کاور و کنترل زنده، موزیک پخش کن")
            mediaStateBadge.text = tr("IDLE", "آماده")
            mediaStateBadge.setTextColor(colTextMuted)
            mediaStateBadge.background = GradientDrawable().apply {
                cornerRadius = dpf(99f)
                setColor(Color.parseColor("#18FFFFFF"))
            }
        }
        mediaPlayBtn.isPlayingState = playing

        val artBytes = SyncFrameLinkService.activeMediaArtBytes
        val artHash = artBytes?.contentHashCode() ?: 0
        if (artHash != lastRenderedArtHash) {
            lastRenderedArtHash = artHash
            if (artBytes != null && artBytes.size > 64) {
                try {
                    val bmp = BitmapFactory.decodeByteArray(artBytes, 0, artBytes.size)
                    if (bmp != null) {
                        mediaArtImg.clearColorFilter()
                        mediaArtImg.setImageBitmap(bmp)
                    }
                } catch (_: Throwable) {}
            } else {
                mediaArtImg.setImageResource(R.drawable.ic_stat_syncframe)
                mediaArtImg.setColorFilter(colAccent)
            }
        }
        val liveAcc = SyncFrameLinkService.activeMediaAccentColor
        if (liveAcc != lastAppliedAccent) {
            lastAppliedAccent = liveAcc
            colAccent = liveAcc
            val isMatNow = ConfigSyncStore.getString(this, "ThemeSkin", "Glass").equals("Material", ignoreCase = true)
            rootLayout.background = CompanionUiHelpers.buildRootBackdrop(liveAcc, isMatNow)
            selectTab(activeTabIndex)
        }
        val durMs = SyncFrameLinkService.activeMediaDurMs
        val posMs = SyncFrameLinkService.activeMediaPosMs
        if (!userSeekingMedia) {
            mediaPosTxt.text = CompanionUiHelpers.formatMmSs(posMs)
            mediaDurTxt.text = CompanionUiHelpers.formatMmSs(durMs)
            mediaSeekBar.progress = if (durMs > 0L) ((posMs * 1000L) / durMs).toInt().coerceIn(0, 1000) else 0
        }

        // Update 5 Permission Badges + Readiness Counter
        var grantedCnt = 0
        val hasOverlay = Build.VERSION.SDK_INT < Build.VERSION_CODES.M || Settings.canDrawOverlays(this)
        if (hasOverlay) grantedCnt++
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
        if (hasWid) grantedCnt++
        styleChip(widPermBadge, hasWid, if (hasWid) tr("Granted", "فعال") else tr("Grant", "اعطا"))

        val enabledListeners = Settings.Secure.getString(contentResolver, "enabled_notification_listeners") ?: ""
        val hasMedia = enabledListeners.contains(packageName) || SyncFrameNotificationListener.isBound
        if (hasMedia) grantedCnt++
        styleChip(mediaPermBadge, hasMedia, if (hasMedia) tr("Active", "فعال") else tr("Enable", "فعال‌سازی"))

        val pm = getSystemService(POWER_SERVICE) as PowerManager
        val hasBat = pm.isIgnoringBatteryOptimizations(packageName)
        if (hasBat) grantedCnt++
        styleChip(batPermBadge, hasBat, if (hasBat) tr("Optimal", "بهینه") else tr("Allow", "مجاز"))

        val hasPhoneState = checkSelfPermission(Manifest.permission.READ_PHONE_STATE) == PackageManager.PERMISSION_GRANTED
        val hasAnswer = Build.VERSION.SDK_INT < Build.VERSION_CODES.O ||
            checkSelfPermission(Manifest.permission.ANSWER_PHONE_CALLS) == PackageManager.PERMISSION_GRANTED
        val hasCall = hasPhoneState && hasAnswer
        if (hasCall) grantedCnt++
        styleChip(callPermBadge, hasCall, if (hasCall) tr("Granted", "فعال") else tr("Grant", "اعطا"))

        val hasGallery = CompanionUiHelpers.hasGalleryPermission(this)
        if (hasGallery) grantedCnt++
        styleChip(galleryPermBadge, hasGallery, if (hasGallery) tr("Granted", "فعال") else tr("Grant", "اعطا"))

        styleChip(permsSummaryChip, grantedCnt == 6, "$grantedCnt / 6")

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
}
