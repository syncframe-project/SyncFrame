package com.syncframe.link

import android.Manifest
import android.app.Activity
import android.appwidget.AppWidgetHost
import android.appwidget.AppWidgetManager
import android.content.ClipboardManager
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.PackageManager
import android.graphics.BitmapFactory
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.Path
import android.graphics.RenderEffect
import android.graphics.Shader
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
import android.view.ViewGroup
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView
import androidx.core.view.ViewCompat
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.launch
import java.util.Locale

class VectorTransportButton(
    context: android.content.Context,
    private val kind: String,
    private val primaryStyle: Boolean
) : View(context) {

    var isPlayingState: Boolean = false
        set(value) {
            if (field != value) {
                field = value
                invalidate()
            }
        }

    var accentColor: Int = Color.parseColor("#38BDF8")
        set(value) {
            if (field != value) {
                field = value
                invalidate()
            }
        }

    private val bgPaint = Paint(Paint.ANTI_ALIAS_FLAG)
    private val strokePaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { style = Paint.Style.STROKE }
    private val glyphPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { style = Paint.Style.FILL }

    override fun onDraw(canvas: Canvas) {
        super.onDraw(canvas)
        val w = width.toFloat()
        val h = height.toFloat()
        if (w <= 0f || h <= 0f) return
        val cx = w * 0.5f
        val cy = h * 0.5f
        val radius = minOf(w, h) * 0.48f

        if (primaryStyle) {
            bgPaint.color = accentColor
            canvas.drawCircle(cx, cy, radius, bgPaint)
            glyphPaint.color = Color.parseColor("#050812")
        } else {
            bgPaint.color = Color.parseColor("#1DFFFFFF")
            canvas.drawCircle(cx, cy, radius, bgPaint)
            strokePaint.color = Color.parseColor("#38FFFFFF")
            strokePaint.strokeWidth = maxOf(1.2f, radius * 0.055f)
            canvas.drawCircle(cx, cy, radius - strokePaint.strokeWidth, strokePaint)
            glyphPaint.color = Color.parseColor("#F8FAFC")
        }

        val s = radius * 0.54f
        when (kind) {
            "play_pause" -> {
                if (isPlayingState) {
                    val barW = s * 0.36f
                    val gap = s * 0.28f
                    val top = cy - s * 0.78f
                    val bot = cy + s * 0.78f
                    canvas.drawRoundRect(cx - gap - barW, top, cx - gap, bot, barW * 0.4f, barW * 0.4f, glyphPaint)
                    canvas.drawRoundRect(cx + gap, top, cx + gap + barW, bot, barW * 0.4f, barW * 0.4f, glyphPaint)
                } else {
                    val tri = Path().apply {
                        moveTo(cx - s * 0.52f, cy - s * 0.78f)
                        lineTo(cx + s * 0.86f, cy)
                        lineTo(cx - s * 0.52f, cy + s * 0.78f)
                        close()
                    }
                    canvas.drawPath(tri, glyphPaint)
                }
            }
            "prev" -> {
                val barW = s * 0.24f
                canvas.drawRoundRect(cx - s * 0.78f, cy - s * 0.66f, cx - s * 0.78f + barW, cy + s * 0.66f, barW * 0.4f, barW * 0.4f, glyphPaint)
                val tri = Path().apply {
                    moveTo(cx + s * 0.76f, cy - s * 0.68f)
                    lineTo(cx - s * 0.36f, cy)
                    lineTo(cx + s * 0.76f, cy + s * 0.68f)
                    close()
                }
                canvas.drawPath(tri, glyphPaint)
            }
            "next" -> {
                val barW = s * 0.24f
                canvas.drawRoundRect(cx + s * 0.78f - barW, cy - s * 0.66f, cx + s * 0.78f, cy + s * 0.66f, barW * 0.4f, barW * 0.4f, glyphPaint)
                val tri = Path().apply {
                    moveTo(cx - s * 0.76f, cy - s * 0.68f)
                    lineTo(cx + s * 0.36f, cy)
                    lineTo(cx - s * 0.76f, cy + s * 0.68f)
                    close()
                }
                canvas.drawPath(tri, glyphPaint)
            }
        }
    }
}

class MainActivity : Activity() {

    private var isFa: Boolean = false
    private var activeTabIndex: Int = 0
    private var stagedApk: StagedApkInfo? = null
    private var pendingInstallAfterPerm: Boolean = false

    private val uiScope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)
    private var stateCollectorJob: Job? = null

    private lateinit var rootFrame: FrameLayout
    private lateinit var scrollContent: LinearLayout
    private lateinit var scrollView: ScrollView
    private lateinit var floatingDock: LinearLayout

    private lateinit var tabBtnHome: LinearLayout
    private lateinit var tabBtnPerms: LinearLayout
    private lateinit var tabBtnSettings: LinearLayout
    private lateinit var tabIcoHome: LuminaVectorIcon
    private lateinit var tabIcoPerms: LuminaVectorIcon
    private lateinit var tabIcoSettings: LuminaVectorIcon
    private lateinit var tabLblHome: TextView
    private lateinit var tabLblPerms: TextView
    private lateinit var tabLblSettings: TextView

    private lateinit var paneHome: LinearLayout
    private lateinit var panePerms: LinearLayout
    private lateinit var paneSettings: LinearLayout

    // Update Banner
    private lateinit var updateBannerCard: LinearLayout
    private lateinit var updateBannerTitle: TextView
    private lateinit var updateBannerSub: TextView

    // Hero Status + Security Shield
    private lateinit var statusDot: View
    private lateinit var statusPillTxt: TextView
    private lateinit var statusPillBox: LinearLayout
    private lateinit var encBadgeTxt: TextView
    private lateinit var telemetryTxt: TextView
    private lateinit var primaryActionBtn: TextView

    // Full-Bleed Blurred Album Art Media Card
    private lateinit var mediaCardFrame: FrameLayout
    private lateinit var mediaBgBlurImg: ImageView
    private lateinit var mediaArtImg: ImageView
    private lateinit var mediaTitleTxt: TextView
    private lateinit var mediaArtistTxt: TextView
    private lateinit var mediaStateBadge: TextView
    private lateinit var mediaSpectrum: LuminaSpectrumView
    private lateinit var mediaSeekBar: LuminaSeekBar
    private lateinit var mediaPosTxt: TextView
    private lateinit var mediaDurTxt: TextView
    private lateinit var mediaPlayBtn: VectorTransportButton
    private var userSeekingMedia: Boolean = false
    private var lastRenderedArtHash: Int = -1
    private var lastAppliedAccent: Int = Color.parseColor("#38BDF8")
    private var lastAppliedSkinIsMat: Boolean = false

    // Live PC Telemetry & Quick Remote Controls
    private lateinit var pcStatusTxt: TextView
    private lateinit var pcRamGauge: LuminaRingGauge
    private lateinit var pcBatGauge: LuminaRingGauge
    private lateinit var privacyBtn: LinearLayout
    private lateinit var privacyLbl: TextView
    private lateinit var privacyIco: LuminaVectorIcon

    // Permissions (6/6)
    private lateinit var permsSummaryChip: TextView
    private lateinit var overlayPermBadge: TextView
    private lateinit var widPermBadge: TextView
    private lateinit var mediaPermBadge: TextView
    private lateinit var batPermBadge: TextView
    private lateinit var callPermBadge: TextView
    private lateinit var galleryPermBadge: TextView

    // Settings Controls (Updated reactively in 0ms without page rebuild!)
    private lateinit var langEnChip: TextView
    private lateinit var langFaChip: TextView
    private lateinit var sleepChip12: TextView
    private lateinit var sleepChip30: TextView
    private lateinit var sleepChip60: TextView
    private lateinit var widRateEco: TextView
    private lateinit var widRateBal: TextView
    private lateinit var widRateFast: TextView
    private lateinit var audChipPc: TextView
    private lateinit var audChipPhone: TextView
    private lateinit var audChipBoth: TextView
    private lateinit var skinChipGlass: TextView
    private lateinit var skinChipMat: TextView
    private lateinit var callChipPhone: TextView
    private lateinit var callChipPc: TextView
    private lateinit var swMagicInDex: LuminaToggleSwitch
    private lateinit var swSensClip: LuminaToggleSwitch
    private lateinit var swQuietNotif: LuminaToggleSwitch

    private val themedCards = ArrayList<View>()
    private var colAccent: Int = Color.parseColor("#38BDF8")
    private val colOnAccent = Color.parseColor("#050812")
    private val colTextPrimary = Color.parseColor("#F8FAFC")
    private val colTextMuted = Color.parseColor("#9DA8BD")
    private val colGreen = Color.parseColor("#4ADE80")
    private val colGreenBg = Color.parseColor("#224ADE80")
    private val colDanger = Color.parseColor("#FB7185")
    private val colDangerBg = Color.parseColor("#24FB7185")
    private val colWarn = Color.parseColor("#FBBF24")
    private val colWarnBg = Color.parseColor("#24FBBF24")

    private fun dp(v: Int): Int = (v * resources.displayMetrics.density).toInt()
    private fun dpf(v: Float): Float = v * resources.displayMetrics.density
    private fun tr(en: String, fa: String): String = if (isFa) fa else en

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)

        // True Edge-to-Edge Immersive Chrome (Android 14..17 flagship look!)
        WindowCompat.setDecorFitsSystemWindows(window, false)
        @Suppress("DEPRECATION")
        window.statusBarColor = Color.TRANSPARENT
        @Suppress("DEPRECATION")
        window.navigationBarColor = Color.TRANSPARENT

        val prefs = getSharedPreferences(SyncFrameLinkService.PREFS_NAME, MODE_PRIVATE)
        val savedLang = prefs.getString(SyncFrameLinkService.PREF_LANG, null)
        isFa = when (savedLang) {
            "FA" -> true
            "EN" -> false
            else -> Locale.getDefault().language.equals("fa", ignoreCase = true)
        }

        buildUi()

        if (!SyncFrameLinkService.isUserDisconnected) {
            val svc = Intent(this, SyncFrameLinkService::class.java).apply { action = SyncFrameLinkService.ACTION_CONNECT }
            try {
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) startForegroundService(svc)
                else startService(svc)
            } catch (_: Throwable) {
                try { startService(svc) } catch (_: Throwable) {}
            }
        }

        // Reactive StateFlow Subscription — Instant 0ms Zero-Flicker Updates!
        stateCollectorJob?.cancel()
        stateCollectorJob = uiScope.launch {
            LinkStateBus.state.collectLatest { st ->
                renderReactiveState(st)
            }
        }

        SyncFrameLinkService.onStateChanged = { runOnUiThread { refreshUiState() } }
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

    override fun onDestroy() {
        stateCollectorJob?.cancel()
        uiScope.cancel()
        if (SyncFrameLinkService.onStateChanged != null) SyncFrameLinkService.onStateChanged = null
        super.onDestroy()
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
        themedCards.clear()
        val isMatSkin = ConfigSyncStore.getString(this, "ThemeSkin", "Glass").equals("Material", ignoreCase = true)
        lastAppliedSkinIsMat = isMatSkin
        colAccent = SyncFrameLinkService.activeMediaAccentColor
        lastAppliedAccent = colAccent

        rootFrame = FrameLayout(this).apply {
            background = CompanionUiHelpers.buildRootBackdrop(colAccent, isMatSkin)
            layoutDirection = if (isFa) View.LAYOUT_DIRECTION_RTL else View.LAYOUT_DIRECTION_LTR
        }

        scrollContent = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(dp(18), dp(44), dp(18), dp(104))
        }

        // =================================================================
        // 1. STAGED IN-PLACE UPDATE BANNER
        // =================================================================
        updateBannerCard = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            visibility = View.GONE
            background = GradientDrawable(
                GradientDrawable.Orientation.LEFT_RIGHT,
                intArrayOf(Color.parseColor("#2A38BDF8"), Color.parseColor("#2014B8A6"))
            ).apply {
                cornerRadius = dpf(22f)
                setStroke(dp(1), Color.parseColor("#7738BDF8"))
            }
            setPadding(dp(14), dp(12), dp(14), dp(12))
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = dp(12) }
        }
        val updTxtCol = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply { marginEnd = dp(10) }
        }
        updateBannerTitle = TextView(this).apply { textSize = 13.4f; setTypeface(null, Typeface.BOLD); setTextColor(colTextPrimary) }
        updateBannerSub = TextView(this).apply { textSize = 11.0f; setTextColor(colTextMuted) }
        updTxtCol.addView(updateBannerTitle); updTxtCol.addView(updateBannerSub)
        val updBtn = TextView(this).apply {
            text = tr("Update", "آپدیت"); textSize = 12f; setTypeface(null, Typeface.BOLD)
            setTextColor(colOnAccent); setPadding(dp(14), dp(8), dp(14), dp(8))
            background = GradientDrawable().apply { cornerRadius = dpf(14f); setColor(colAccent) }
            setOnClickListener { triggerStagedInPlaceUpdate() }
        }
        updateBannerCard.addView(updTxtCol); updateBannerCard.addView(updBtn)
        scrollContent.addView(updateBannerCard)

        // =================================================================
        // 2. MODERN TOP BRAND HEADER + LIVE CONNECTION & E2E SHIELD PILL
        // =================================================================
        val header = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = dp(16) }
        }
        val logoWrap = FrameLayout(this).apply {
            layoutParams = LinearLayout.LayoutParams(dp(44), dp(44)).apply { marginEnd = dp(12) }
            background = GradientDrawable().apply {
                cornerRadius = dpf(14f)
                setColor(Color.parseColor("#1AFFFFFF"))
                setStroke(dp(1), Color.parseColor("#36FFFFFF"))
            }
            setPadding(dp(5), dp(5), dp(5), dp(5))
        }
        logoWrap.addView(ImageView(this).apply {
            setImageResource(R.drawable.ic_syncframe_logo)
            scaleType = ImageView.ScaleType.FIT_CENTER
            layoutParams = FrameLayout.LayoutParams(FrameLayout.LayoutParams.MATCH_PARENT, FrameLayout.LayoutParams.MATCH_PARENT)
        })
        header.addView(logoWrap)

        val brandCol = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        }
        brandCol.addView(TextView(this).apply {
            text = "SyncFrame Link"
            textSize = 19.5f; setTypeface(null, Typeface.BOLD); setTextColor(colTextPrimary)
        })
        brandCol.addView(TextView(this).apply {
            text = tr("Lumina Companion • v0.5.0-p3", "همراه لومینا • نسخه 0.5.0-p3")
            textSize = 11.2f; setTextColor(colTextMuted)
        })
        header.addView(brandCol)

        statusPillBox = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(dp(11), dp(6), dp(11), dp(6))
        }
        statusDot = View(this).apply {
            layoutParams = LinearLayout.LayoutParams(dp(8), dp(8)).apply { marginEnd = dp(6) }
        }
        statusPillTxt = TextView(this).apply { textSize = 11.2f; setTypeface(null, Typeface.BOLD); setTextColor(colTextPrimary) }
        statusPillBox.addView(statusDot); statusPillBox.addView(statusPillTxt)
        header.addView(statusPillBox)
        scrollContent.addView(header)

        // =================================================================
        // PANE 0: HOME (Hero Bridge Card + Full-Bleed Blurred Media Card + PC Ring Gauges & Actions)
        // =================================================================
        paneHome = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL }

        // A. Hero Bridge Card
        val heroCard = makeGlassCard()
        val heroMetaRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = dp(12) }
        }
        telemetryTxt = TextView(this).apply {
            textSize = 11.6f; setTextColor(colTextMuted)
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        }
        encBadgeTxt = TextView(this).apply {
            text = "E2E"; textSize = 10f; setTypeface(null, Typeface.BOLD); setTextColor(colGreen)
            setPadding(dp(8), dp(3), dp(8), dp(3))
            background = GradientDrawable().apply { cornerRadius = dpf(99f); setColor(colGreenBg) }
        }
        heroMetaRow.addView(telemetryTxt); heroMetaRow.addView(encBadgeTxt)
        heroCard.addView(heroMetaRow)

        primaryActionBtn = TextView(this).apply {
            textSize = 14f; setTypeface(null, Typeface.BOLD); gravity = Gravity.CENTER
            setPadding(dp(16), dp(13), dp(16), dp(13))
            setOnClickListener {
                if (SyncFrameLinkService.isConnected) {
                    val i = Intent(this@MainActivity, SyncFrameLinkService::class.java).apply { action = SyncFrameLinkService.ACTION_DISCONNECT }
                    try { startService(i) } catch (_: Throwable) {}
                } else {
                    SyncFrameLinkService.isUserDisconnected = false
                    val i = Intent(this@MainActivity, SyncFrameLinkService::class.java).apply { action = SyncFrameLinkService.ACTION_CONNECT }
                    try {
                        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) startForegroundService(i) else startService(i)
                    } catch (_: Throwable) { try { startService(i) } catch (_: Throwable) {} }
                }
                refreshUiState()
            }
        }
        attachTouchSpring(primaryActionBtn)
        heroCard.addView(primaryActionBtn)
        paneHome.addView(heroCard)

        // B. Full-Bleed GPU-Blurred Album Art Hero Music Card!
        mediaCardFrame = FrameLayout(this).apply {
            clipToOutline = true
            background = LuminaCardFactory.buildCardBackground(this@MainActivity, colAccent, isMatSkin, 24f)
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = dp(12) }
        }
        themedCards.add(mediaCardFrame)

        mediaBgBlurImg = ImageView(this).apply {
            scaleType = ImageView.ScaleType.CENTER_CROP
            alpha = 0.28f
            layoutParams = FrameLayout.LayoutParams(FrameLayout.LayoutParams.MATCH_PARENT, FrameLayout.LayoutParams.MATCH_PARENT)
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                setRenderEffect(RenderEffect.createBlurEffect(36f, 36f, Shader.TileMode.CLAMP))
            }
        }
        mediaCardFrame.addView(mediaBgBlurImg)

        val mediaCardInner = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(dp(16), dp(16), dp(16), dp(14))
            background = GradientDrawable(GradientDrawable.Orientation.TOP_BOTTOM, intArrayOf(Color.parseColor("#3306080E"), Color.parseColor("#AA06080E")))
        }
        val mediaTop = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = dp(12) }
        }
        val artWrap = FrameLayout(this).apply {
            clipToOutline = true
            background = GradientDrawable().apply { cornerRadius = dpf(16f); setColor(Color.parseColor("#24FFFFFF")); setStroke(dp(1), Color.parseColor("#44FFFFFF")) }
            layoutParams = LinearLayout.LayoutParams(dp(58), dp(58)).apply { marginEnd = dp(12) }
        }
        mediaArtImg = ImageView(this).apply {
            setImageResource(R.drawable.ic_stat_syncframe)
            setColorFilter(colAccent)
            scaleType = ImageView.ScaleType.CENTER_CROP
            layoutParams = FrameLayout.LayoutParams(FrameLayout.LayoutParams.MATCH_PARENT, FrameLayout.LayoutParams.MATCH_PARENT)
        }
        artWrap.addView(mediaArtImg)
        mediaTop.addView(artWrap)

        val metaCol = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        }
        mediaTitleTxt = TextView(this).apply {
            text = tr("No active media", "موزیکی در حال پخش نیست")
            textSize = 15.2f; setTypeface(null, Typeface.BOLD); setTextColor(colTextPrimary)
            maxLines = 1; ellipsize = TextUtils.TruncateAt.END
        }
        mediaArtistTxt = TextView(this).apply {
            text = tr("Play music for live cover & chromatic aura", "برای کاور زنده و رنگ هماهنگ، موزیک پخش کن")
            textSize = 11.6f; setTextColor(colTextMuted); maxLines = 1; ellipsize = TextUtils.TruncateAt.END
        }
        metaCol.addView(mediaTitleTxt); metaCol.addView(mediaArtistTxt)
        mediaTop.addView(metaCol)

        val rightMediaCol = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; gravity = Gravity.END }
        mediaStateBadge = TextView(this).apply {
            text = tr("IDLE", "آماده"); textSize = 9.8f; setTypeface(null, Typeface.BOLD); setTextColor(colTextMuted)
            setPadding(dp(8), dp(3), dp(8), dp(3))
            background = GradientDrawable().apply { cornerRadius = dpf(99f); setColor(Color.parseColor("#20FFFFFF")) }
        }
        mediaSpectrum = LuminaSpectrumView(this, colAccent).apply {
            layoutParams = LinearLayout.LayoutParams(dp(28), dp(14)).apply { topMargin = dp(6) }
        }
        rightMediaCol.addView(mediaStateBadge); rightMediaCol.addView(mediaSpectrum)
        mediaTop.addView(rightMediaCol)
        mediaCardInner.addView(mediaTop)

        // Custom Sleek LuminaSeekBar + Timestamps
        mediaSeekBar = LuminaSeekBar(this, colAccent).apply {
            layoutDirection = View.LAYOUT_DIRECTION_LTR
            onSeekStart = { userSeekingMedia = true }
            onSeekChanged = { prog, fromUser ->
                if (fromUser && SyncFrameLinkService.activeMediaDurMs > 0L) {
                    mediaPosTxt.text = CompanionUiHelpers.formatMmSs((prog.toLong() * SyncFrameLinkService.activeMediaDurMs) / 1000L)
                }
            }
            onSeekCommit = { prog ->
                userSeekingMedia = false
                val dur = SyncFrameLinkService.activeMediaDurMs
                if (dur > 0L) SyncFrameLinkService.seekActiveMedia((prog.toLong() * dur) / 1000L)
            }
        }
        mediaCardInner.addView(mediaSeekBar)

        val timeRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL; layoutDirection = View.LAYOUT_DIRECTION_LTR
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = dp(10) }
        }
        mediaPosTxt = TextView(this).apply { text = "00:00"; textSize = 10.2f; setTextColor(colTextMuted); layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f) }
        mediaDurTxt = TextView(this).apply { text = "00:00"; textSize = 10.2f; setTextColor(colTextMuted); gravity = Gravity.END; layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f) }
        timeRow.addView(mediaPosTxt); timeRow.addView(mediaDurTxt)
        mediaCardInner.addView(timeRow)

        val transportRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER; layoutDirection = View.LAYOUT_DIRECTION_LTR
            setPadding(dp(10), dp(6), dp(10), dp(6))
            background = GradientDrawable().apply { cornerRadius = dpf(20f); setColor(Color.parseColor("#12FFFFFF")); setStroke(dp(1), Color.parseColor("#22FFFFFF")) }
        }
        val btnPrev = VectorTransportButton(this, "prev", false).apply {
            layoutParams = LinearLayout.LayoutParams(dp(42), dp(42)); setOnClickListener { sendLocalMediaAction("prev") }
        }
        mediaPlayBtn = VectorTransportButton(this, "play_pause", true).apply {
            accentColor = colAccent
            layoutParams = LinearLayout.LayoutParams(dp(52), dp(52)).apply { marginStart = dp(20); marginEnd = dp(20) }
            setOnClickListener { sendLocalMediaAction("play_pause") }
        }
        val btnNext = VectorTransportButton(this, "next", false).apply {
            layoutParams = LinearLayout.LayoutParams(dp(42), dp(42)); setOnClickListener { sendLocalMediaAction("next") }
        }
        attachTouchSpring(btnPrev); attachTouchSpring(mediaPlayBtn); attachTouchSpring(btnNext)
        transportRow.addView(btnPrev); transportRow.addView(mediaPlayBtn); transportRow.addView(btnNext)
        mediaCardInner.addView(transportRow)
        mediaCardFrame.addView(mediaCardInner)
        paneHome.addView(mediaCardFrame)

        // C. Magic Mouse + Pro Presenter + 5-Point Calibration Hero Launcher Card!
        val magicCard = makeGlassCard()
        val magicRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL
            setOnClickListener { startActivity(Intent(this@MainActivity, MagicInputActivity::class.java)) }
        }
        val magicIcoBox = FrameLayout(this).apply {
            layoutParams = LinearLayout.LayoutParams(dp(44), dp(44)).apply { marginEnd = dp(12) }
            background = GradientDrawable().apply { cornerRadius = dpf(14f); setColor(Color.parseColor("#28A855F7")); setStroke(dp(1), Color.parseColor("#66A855F7")) }
            setPadding(dp(10), dp(10), dp(10), dp(10))
            addView(LuminaVectorIcon(this@MainActivity, "magic", Color.parseColor("#C084FC")))
        }
        val magicMeta = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f) }
        magicMeta.addView(TextView(this).apply { text = tr("Magic Mouse & 5-Point Presenter", "موس جادویی، پرزنتر و کالیبره ۵ نقطه"); textSize = 14.2f; setTypeface(null, Typeface.BOLD); setTextColor(colTextPrimary) })
        magicMeta.addView(TextView(this).apply { text = tr("Trackpad, 5-Point Absolute Air-Mouse, Laser & Keyboard", "تاچ‌پد، موس هوایی ۵ نقطه‌ای، لیزر و کیبورد مجازی"); textSize = 11.2f; setTextColor(colTextMuted) })
        magicRow.addView(magicIcoBox); magicRow.addView(magicMeta)
        magicCard.addView(magicRow)
        attachTouchSpring(magicCard)
        paneHome.addView(magicCard)

        // D. Live PC Telemetry Gauges & Instant Remote Controls Card!
        val pcCard = makeGlassCard()
        val pcTopRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = dp(12) }
        }
        pcRamGauge = LuminaRingGauge(this, tr("RAM", "رم"), colAccent).apply { layoutParams = LinearLayout.LayoutParams(dp(64), dp(64)).apply { marginEnd = dp(10) } }
        pcBatGauge = LuminaRingGauge(this, tr("PC", "لپ‌تاپ"), colGreen).apply { layoutParams = LinearLayout.LayoutParams(dp(64), dp(64)).apply { marginEnd = dp(12) } }
        pcStatusTxt = TextView(this).apply {
            text = tr("Waiting for SyncFrame PC telemetry...", "در انتظار دریافت وضعیت زنده سیستم...")
            textSize = 11.8f; setTextColor(colTextMuted)
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        }
        pcTopRow.addView(pcRamGauge); pcTopRow.addView(pcBatGauge); pcTopRow.addView(pcStatusTxt)
        pcCard.addView(pcTopRow)

        val pcActions = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL }
        val lockTile = makeVectorTile("lock", tr("Lock PC", "قفل سیستم"), colDanger) { SyncFrameLinkService.sendLockPc() }
        privacyIco = LuminaVectorIcon(this, "eye", colWarn).apply { layoutParams = LinearLayout.LayoutParams(dp(20), dp(20)).apply { bottomMargin = dp(5) } }
        privacyLbl = TextView(this).apply { text = tr("Privacy", "حریم خصوصی"); textSize = 11.2f; setTypeface(null, Typeface.BOLD); setTextColor(colTextPrimary); gravity = Gravity.CENTER }
        privacyBtn = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL; gravity = Gravity.CENTER
            setPadding(dp(8), dp(11), dp(8), dp(11))
            background = GradientDrawable().apply { cornerRadius = dpf(16f); setColor(Color.parseColor("#16FFFFFF")); setStroke(dp(1), Color.parseColor("#28FFFFFF")) }
            addView(privacyIco); addView(privacyLbl)
            setOnClickListener { SyncFrameLinkService.sendPrivacyShield(!SyncFrameLinkService.pcPrivacyActive) }
        }
        attachTouchSpring(privacyBtn)
        val scanTile = makeVectorTile("scan", tr("Scan Doc", "اسکن سند"), colAccent) { startActivity(Intent(this@MainActivity, QuickScanActivity::class.java)) }

        pcActions.addView(lockTile, LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply { marginEnd = dp(6) })
        pcActions.addView(privacyBtn, LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply { marginEnd = dp(6) })
        pcActions.addView(scanTile, LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f))
        pcCard.addView(pcActions)

        val quickRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { topMargin = dp(8) }
        }
        val syncTile = makeVectorTile("sync", tr("Sync Now", "همگام‌سازی"), colAccent) {
            val i = Intent(this@MainActivity, SyncFrameLinkService::class.java).apply { action = SyncFrameLinkService.ACTION_SYNC_NOW }
            try { startService(i) } catch (_: Throwable) {}
        }
        val clipTile = makeVectorTile("clip", tr("Push Clipboard", "ارسال کلیپ‌بورد"), colGreen) { pushCurrentClipboardToPc() }
        quickRow.addView(syncTile, LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply { marginEnd = dp(6) })
        quickRow.addView(clipTile, LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f))
        pcCard.addView(quickRow)
        paneHome.addView(pcCard)
        scrollContent.addView(paneHome)

        // =================================================================
        // PANE 1: PERMISSIONS (6/6 Readiness Checklist)
        // =================================================================
        panePerms = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; visibility = View.GONE }
        val permHdr = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = dp(10) }
        }
        permHdr.addView(TextView(this).apply {
            text = tr("BRIDGE PERMISSIONS", "مجوزهای پل ارتباطی")
            textSize = 11.4f; setTypeface(null, Typeface.BOLD); setTextColor(colTextMuted)
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        })
        permsSummaryChip = makeStatusChip()
        permHdr.addView(permsSummaryChip)
        panePerms.addView(permHdr)

        val permCard = makeGlassCard()
        overlayPermBadge = makeStatusChip()
        permCard.addView(makeActionRow(tr("Display Over Other Apps", "نمایش روی برنامه‌های دیگر"), tr("Live Android phone widgets on DeX", "ویجت‌های زنده گوشی روی میزکار DeX"), overlayPermBadge) {
            try { startActivity(Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, Uri.parse("package:$packageName"))) } catch (_: Throwable) {}
        })
        permCard.addView(makeDivider())

        widPermBadge = makeStatusChip()
        permCard.addView(makeActionRow(tr("Desktop Phone Widgets Binding", "اتصال ویجت‌های گوشی به دسکتاپ"), tr("Pin native phone widgets onto Lumina DeX", "سنجاق ویجت‌های اصلی گوشی روی ویندوز"), widPermBadge) {
            try {
                val awm = AppWidgetManager.getInstance(this)
                val provs = awm.installedProviders
                if (provs.isNotEmpty()) {
                    val tmpHost = AppWidgetHost(this, 0x5346)
                    val tmpId = tmpHost.allocateAppWidgetId()
                    if (!awm.bindAppWidgetIdIfAllowed(tmpId, provs[0].provider)) {
                        @Suppress("DEPRECATION")
                        startActivityForResult(Intent(AppWidgetManager.ACTION_APPWIDGET_BIND).apply {
                            putExtra(AppWidgetManager.EXTRA_APPWIDGET_ID, tmpId)
                            putExtra(AppWidgetManager.EXTRA_APPWIDGET_PROVIDER, provs[0].provider)
                        }, 305)
                    } else { tmpHost.deleteAppWidgetId(tmpId); refreshUiState() }
                }
            } catch (_: Throwable) {}
        })
        permCard.addView(makeDivider())

        mediaPermBadge = makeStatusChip()
        permCard.addView(makeActionRow(tr("Live SeekBar, Cover & 2-Way Notifications", "کاور زنده، سیک‌بار و اعلان دوطرفه"), tr("Album art, inline reply & 2-way dismiss", "کاور آهنگ، پاسخ سریع و بستن دوطرفه اعلان"), mediaPermBadge) {
            try { startActivity(Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS)) } catch (_: Throwable) {}
        })
        permCard.addView(makeDivider())

        batPermBadge = makeStatusChip()
        permCard.addView(makeActionRow(tr("Unrestricted Background Bridge", "اجرای بدون محدودیت در پس‌زمینه"), tr("Prevents HyperOS from sleeping the bridge", "جلوگیری از توقف سرویس توسط HyperOS"), batPermBadge) {
            try { startActivity(Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, Uri.parse("package:$packageName"))) }
            catch (_: Throwable) { try { startActivity(Intent(Settings.ACTION_IGNORE_BATTERY_OPTIMIZATION_SETTINGS)) } catch (_: Throwable) {} }
        })
        permCard.addView(makeDivider())

        callPermBadge = makeStatusChip()
        permCard.addView(makeActionRow(tr("Incoming Call Banner & PC Routing", "بنر تماس ورودی و پاسخ روی سیستم"), tr("Caller banner & answer on Phone or PC HFP", "بنر تماس روی داینامیک بار و پاسخ روی سیستم"), callPermBadge) {
            try {
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) requestPermissions(arrayOf(Manifest.permission.READ_PHONE_STATE, Manifest.permission.ANSWER_PHONE_CALLS), 204)
                else requestPermissions(arrayOf(Manifest.permission.READ_PHONE_STATE), 204)
            } catch (_: Throwable) {}
        })
        permCard.addView(makeDivider())

        galleryPermBadge = makeStatusChip()
        permCard.addView(makeActionRow(tr("Gallery & Image Previews (File Explorer)", "گالری و پیش‌نمایش تصاویر فایل‌منیجر"), tr("Instant thumbnails & Recent Photos on PC", "بندانگشتی فوری عکس‌ها در ویندوز"), galleryPermBadge) {
            try {
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) requestPermissions(arrayOf(Manifest.permission.READ_MEDIA_IMAGES, Manifest.permission.READ_MEDIA_VIDEO), 206)
                else requestPermissions(arrayOf(Manifest.permission.READ_EXTERNAL_STORAGE), 206)
            } catch (_: Throwable) {}
        })
        panePerms.addView(permCard)
        scrollContent.addView(panePerms)

        // =================================================================
        // PANE 2: SETTINGS (Reactive Zero-Flicker 2-Way Synced Controls!)
        // =================================================================
        paneSettings = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; visibility = View.GONE }

        val dexSyncCard = makeGlassCard()
        dexSyncCard.addView(TextView(this).apply {
            text = tr("Default DeX & PC Settings (2-Way Sync)", "تنظیمات پیش‌فرض DeX و اتصال (سینک دوطرفه با PC)")
            textSize = 13.4f; setTypeface(null, Typeface.BOLD); setTextColor(colAccent)
            setPadding(dp(2), 0, dp(2), dp(10))
        })

        // Workspace Skin
        dexSyncCard.addView(makeSubLabel(tr("Lumina Design Style (PC & Phone)", "سبک ظاهری لومینا (ویندوز و گوشی)")))
        val skinRow = makeChipRow()
        skinChipGlass = makeSelectChip(tr("Frosty Glass", "فراستی گلس")) { applySyncedString("ThemeSkin", "Glass") }
        skinChipMat = makeSelectChip(tr("Material 3", "متریال ۳")) { applySyncedString("ThemeSkin", "Material") }
        skinRow.addView(skinChipGlass); skinRow.addView(skinChipMat)
        dexSyncCard.addView(skinRow)

        // Audio Route
        dexSyncCard.addView(makeSubLabel(tr("Default DeX Audio Route", "مسیر پیش‌فرض پخش صدا")))
        val audRow = makeChipRow()
        audChipPc = makeSelectChip(tr("PC", "سیستم")) { applySyncedString("AudioRoute", "PC") }
        audChipPhone = makeSelectChip(tr("Phone", "گوشی")) { applySyncedString("AudioRoute", "Phone") }
        audChipBoth = makeSelectChip(tr("Both", "هر دو")) { applySyncedString("AudioRoute", "Both") }
        audRow.addView(audChipPc); audRow.addView(audChipPhone); audRow.addView(audChipBoth)
        dexSyncCard.addView(audRow)

        // Call Route
        dexSyncCard.addView(makeSubLabel(tr("Incoming Call Answer Route", "شیوه پاسخ به تماس ورودی")))
        val callRow = makeChipRow()
        callChipPhone = makeSelectChip(tr("On Phone", "روی گوشی")) { applySyncedString("CallAnswerMode", "Phone") }
        callChipPc = makeSelectChip(tr("On PC (HFP)", "روی سیستم")) { applySyncedString("CallAnswerMode", "PC") }
        callRow.addView(callChipPhone); callRow.addView(callChipPc)
        dexSyncCard.addView(callRow)

        dexSyncCard.addView(makeDivider())
        swMagicInDex = LuminaToggleSwitch(this, ConfigSyncStore.getBool(this, "MagicInputInDex", false), colAccent).apply {
            onCheckedChanged = { chk ->
                ConfigSyncStore.setBool(this@MainActivity, "MagicInputInDex", chk)
                SyncFrameLinkService.pushConfigSyncNow(this@MainActivity)
            }
        }
        dexSyncCard.addView(makeToggleRow(tr("Enable Magic Mouse inside DeX", "فعال‌سازی موس جادویی در حالت DeX"), swMagicInDex))

        swSensClip = LuminaToggleSwitch(this, ConfigSyncStore.getBool(this, "SensitiveClipboardFilter", true), colAccent).apply {
            onCheckedChanged = { chk ->
                ConfigSyncStore.setBool(this@MainActivity, "SensitiveClipboardFilter", chk)
                SyncFrameLinkService.pushConfigSyncNow(this@MainActivity)
            }
        }
        dexSyncCard.addView(makeToggleRow(tr("Sensitive Clipboard Filter", "فیلتر کلیپ‌بورد حساس (رمز و کارت)"), swSensClip))
        paneSettings.addView(dexSyncCard)

        // Local Companion Preferences Card
        val prefCard = makeGlassCard()
        prefCard.addView(makeSubLabel(tr("App Language", "زبان برنامه")))
        val langRow = makeChipRow()
        langEnChip = makeSelectChip("English") { setLanguage(false) }
        langFaChip = makeSelectChip("فارسی") { setLanguage(true) }
        langRow.addView(langEnChip); langRow.addView(langFaChip)
        prefCard.addView(langRow)

        prefCard.addView(makeSubLabel(tr("Auto-Sleep After PC Disconnect", "خواب خودکار پس از قطع اتصال")))
        val sleepRow = makeChipRow()
        sleepChip12 = makeSelectChip("12s") { saveAutoSleep(12) }
        sleepChip30 = makeSelectChip("30s") { saveAutoSleep(30) }
        sleepChip60 = makeSelectChip("60s") { saveAutoSleep(60) }
        sleepRow.addView(sleepChip12); sleepRow.addView(sleepChip30); sleepRow.addView(sleepChip60)
        prefCard.addView(sleepRow)

        prefCard.addView(makeSubLabel(tr("Phone Widget Refresh Rate", "سرعت بروزرسانی ویجت گوشی")))
        val widRow = makeChipRow()
        widRateEco = makeSelectChip(tr("Eco 20s", "اقتصادی ۲۰ث")) { saveWidgetRate(20) }
        widRateBal = makeSelectChip(tr("Balanced 12s", "متعادل ۱۲ث")) { saveWidgetRate(12) }
        widRateFast = makeSelectChip(tr("Fast 6s", "سریع ۶ث")) { saveWidgetRate(6) }
        widRow.addView(widRateEco); widRow.addView(widRateBal); widRow.addView(widRateFast)
        prefCard.addView(widRow)

        swQuietNotif = LuminaToggleSwitch(this, true, colAccent)
        prefCard.addView(makeToggleRow(tr("Silent Low-Priority Bridge Status", "اعلان بی‌صدا در نوار وضعیت"), swQuietNotif))
        paneSettings.addView(prefCard)

        paneSettings.addView(TextView(this).apply {
            text = tr(
                "SyncFrame v0.5.0-p3 • Dual License (GNU AGPLv3 / Commercial) • Zero Cloud E2E Encrypted",
                "SyncFrame نسخه 0.5.0-p3 • لایسنس دوگانه (AGPLv3 / تجاری) • رمزنگاری محلی E2E"
            )
            textSize = 10.6f; setTextColor(colTextMuted); gravity = Gravity.CENTER; setPadding(dp(8), dp(6), dp(8), dp(12))
        })
        scrollContent.addView(paneSettings)

        scrollView = ScrollView(this).apply {
            isVerticalScrollBarEnabled = false
            addView(scrollContent, ViewGroup.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT))
        }
        rootFrame.addView(scrollView, FrameLayout.LayoutParams(FrameLayout.LayoutParams.MATCH_PARENT, FrameLayout.LayoutParams.MATCH_PARENT))

        // =================================================================
        // 3. FLOATING FROSTED GLASS BOTTOM PILL NAVIGATION DOCK (iOS 26 / Android 17 Style!)
        // =================================================================
        floatingDock = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER
            background = LuminaCardFactory.buildFloatingDockBackground(this@MainActivity, colAccent, isMatSkin)
            setPadding(dp(6), dp(6), dp(6), dp(6))
            elevation = dpf(14f)
        }
        val (hBtn, hIco, hLbl) = makeDockTab("home", tr("Home", "خانه")) { selectTab(0) }
        val (pBtn, pIco, pLbl) = makeDockTab("shield", tr("Permissions", "مجوزها")) { selectTab(1) }
        val (sBtn, sIco, sLbl) = makeDockTab("settings", tr("Settings", "تنظیمات")) { selectTab(2) }
        tabBtnHome = hBtn; tabIcoHome = hIco; tabLblHome = hLbl
        tabBtnPerms = pBtn; tabIcoPerms = pIco; tabLblPerms = pLbl
        tabBtnSettings = sBtn; tabIcoSettings = sIco; tabLblSettings = sLbl
        floatingDock.addView(tabBtnHome); floatingDock.addView(tabBtnPerms); floatingDock.addView(tabBtnSettings)

        val dockLp = FrameLayout.LayoutParams(FrameLayout.LayoutParams.MATCH_PARENT, FrameLayout.LayoutParams.WRAP_CONTENT, Gravity.BOTTOM).apply {
            marginStart = dp(18); marginEnd = dp(18); bottomMargin = dp(18)
        }
        rootFrame.addView(floatingDock, dockLp)

        // Apply exact system bar insets for Edge-to-Edge phones (gesture pill + punch-hole status bar!)
        ViewCompat.setOnApplyWindowInsetsListener(rootFrame) { _, insets ->
            val sys = insets.getInsets(WindowInsetsCompat.Type.systemBars())
            scrollContent.setPadding(dp(18), sys.top + dp(14), dp(18), sys.bottom + dp(104))
            val dlp = floatingDock.layoutParams as FrameLayout.LayoutParams
            dlp.bottomMargin = sys.bottom + dp(14)
            floatingDock.layoutParams = dlp
            insets
        }

        selectTab(activeTabIndex)
        setContentView(rootFrame)
    }

    private fun applySyncedString(key: String, value: String) {
        ConfigSyncStore.setString(this, key, value)
        SyncFrameLinkService.pushConfigSyncNow(this)
        syncSettingsControlsOnly()
    }

    private fun setLanguage(fa: Boolean) {
        if (isFa == fa) return
        isFa = fa
        getSharedPreferences(SyncFrameLinkService.PREFS_NAME, MODE_PRIVATE)
            .edit().putString(SyncFrameLinkService.PREF_LANG, if (fa) "FA" else "EN").apply()
        buildUi()
        selectTab(2)
        refreshUiState()
    }

    private fun saveAutoSleep(sec: Int) {
        getSharedPreferences(SyncFrameLinkService.PREFS_NAME, MODE_PRIVATE)
            .edit().putInt(SyncFrameLinkService.PREF_AUTOSLEEP_SEC, sec).apply()
        syncSettingsControlsOnly()
    }

    private fun saveWidgetRate(sec: Int) {
        getSharedPreferences(SyncFrameLinkService.PREFS_NAME, MODE_PRIVATE)
            .edit().putInt(SyncFrameLinkService.PREF_WIDGET_REFRESH_SEC, sec).apply()
        syncSettingsControlsOnly()
    }

    private fun selectTab(index: Int) {
        activeTabIndex = index
        paneHome.visibility = if (index == 0) View.VISIBLE else View.GONE
        panePerms.visibility = if (index == 1) View.VISIBLE else View.GONE
        paneSettings.visibility = if (index == 2) View.VISIBLE else View.GONE
        styleDockTab(tabBtnHome, tabIcoHome, tabLblHome, index == 0)
        styleDockTab(tabBtnPerms, tabIcoPerms, tabLblPerms, index == 1)
        styleDockTab(tabBtnSettings, tabIcoSettings, tabLblSettings, index == 2)
    }

    private fun makeDockTab(iconName: String, label: String, onClick: () -> Unit): Triple<LinearLayout, LuminaVectorIcon, TextView> {
        val ico = LuminaVectorIcon(this, iconName, colTextMuted).apply {
            layoutParams = LinearLayout.LayoutParams(dp(20), dp(20)).apply { marginEnd = dp(6) }
        }
        val tv = TextView(this).apply { text = label; textSize = 12.2f; setTypeface(null, Typeface.BOLD); setTextColor(colTextMuted) }
        val box = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER
            setPadding(dp(12), dp(11), dp(12), dp(11))
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
            addView(ico); addView(tv)
            setOnClickListener { onClick() }
        }
        return Triple(box, ico, tv)
    }

    private fun styleDockTab(box: LinearLayout, ico: LuminaVectorIcon, tv: TextView, active: Boolean) {
        ico.tintColor = if (active) colOnAccent else colTextMuted
        tv.setTextColor(if (active) colOnAccent else colTextMuted)
        box.background = GradientDrawable().apply {
            cornerRadius = dpf(24f)
            setColor(if (active) colAccent else Color.TRANSPARENT)
        }
    }

    private fun makeGlassCard(): LinearLayout {
        val isMat = ConfigSyncStore.getString(this, "ThemeSkin", "Glass").equals("Material", ignoreCase = true)
        return LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            background = LuminaCardFactory.buildCardBackground(this@MainActivity, colAccent, isMat, 24f)
            setPadding(dp(16), dp(15), dp(16), dp(15))
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = dp(12) }
        }.also { themedCards.add(it) }
    }

    private fun makeVectorTile(iconName: String, label: String, iconTint: Int, onClick: () -> Unit): LinearLayout {
        val ico = LuminaVectorIcon(this, iconName, iconTint).apply {
            layoutParams = LinearLayout.LayoutParams(dp(20), dp(20)).apply { bottomMargin = dp(5) }
        }
        val tv = TextView(this).apply { text = label; textSize = 11.2f; setTypeface(null, Typeface.BOLD); setTextColor(colTextPrimary); gravity = Gravity.CENTER }
        return LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL; gravity = Gravity.CENTER
            setPadding(dp(8), dp(11), dp(8), dp(11))
            background = GradientDrawable().apply { cornerRadius = dpf(16f); setColor(Color.parseColor("#16FFFFFF")); setStroke(dp(1), Color.parseColor("#28FFFFFF")) }
            addView(ico); addView(tv)
            setOnClickListener { onClick() }
        }.also { attachTouchSpring(it) }
    }

    private fun makeSubLabel(text: String) = TextView(this).apply {
        this.text = text; textSize = 11.8f; setTextColor(colTextMuted); setPadding(dp(2), dp(2), dp(2), dp(6))
    }

    private fun makeChipRow() = LinearLayout(this).apply {
        orientation = LinearLayout.HORIZONTAL
        layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = dp(10) }
    }

    private fun makeSelectChip(label: String, onClick: () -> Unit) = TextView(this).apply {
        text = label; textSize = 12f; setTypeface(null, Typeface.BOLD); gravity = Gravity.CENTER
        setPadding(dp(10), dp(9), dp(10), dp(9))
        layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply { marginEnd = dp(6) }
        setOnClickListener { onClick() }
    }

    private fun styleSelectChip(tv: TextView, active: Boolean) {
        tv.setTextColor(if (active) colOnAccent else colTextMuted)
        tv.background = GradientDrawable().apply {
            cornerRadius = dpf(13f)
            setColor(if (active) colAccent else Color.parseColor("#14FFFFFF"))
            setStroke(dp(1), if (active) colAccent else Color.parseColor("#28FFFFFF"))
        }
    }

    private fun makeToggleRow(label: String, sw: LuminaToggleSwitch): LinearLayout {
        return LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL
            setPadding(dp(2), dp(7), dp(2), dp(7))
            addView(TextView(this@MainActivity).apply {
                text = label; textSize = 12.8f; setTypeface(null, Typeface.BOLD); setTextColor(colTextPrimary)
                layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply { marginEnd = dp(8) }
            })
            addView(sw)
        }
    }

    private fun makeStatusChip() = TextView(this).apply {
        textSize = 11f; setTypeface(null, Typeface.BOLD); setPadding(dp(10), dp(5), dp(10), dp(5))
    }

    private fun styleChip(tv: TextView, ok: Boolean, text: String) {
        tv.text = text
        tv.setTextColor(if (ok) colGreen else colWarn)
        tv.background = GradientDrawable().apply {
            cornerRadius = dpf(99f)
            setColor(if (ok) colGreenBg else colWarnBg)
            setStroke(dp(1), if (ok) Color.parseColor("#444ADE80") else Color.parseColor("#44FBBF24"))
        }
    }

    private fun makeActionRow(title: String, sub: String, badge: TextView, onClick: () -> Unit): LinearLayout {
        val row = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL; setPadding(dp(2), dp(9), dp(2), dp(9))
            setOnClickListener { onClick() }
        }
        val col = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply { marginEnd = dp(10) } }
        col.addView(TextView(this).apply { text = title; textSize = 13.4f; setTypeface(null, Typeface.BOLD); setTextColor(colTextPrimary) })
        col.addView(TextView(this).apply { text = sub; textSize = 11.2f; setTextColor(colTextMuted) })
        row.addView(col); row.addView(badge)
        return row
    }

    private fun makeDivider() = View(this).apply {
        setBackgroundColor(Color.parseColor("#1AFFFFFF"))
        layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, dp(1)).apply { topMargin = dp(4); bottomMargin = dp(4) }
    }

    private fun attachTouchSpring(view: View) {
        view.setOnTouchListener { v, ev ->
            when (ev.action) {
                MotionEvent.ACTION_DOWN -> v.animate().scaleX(0.965f).scaleY(0.965f).setDuration(90).start()
                MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> v.animate().scaleX(1f).scaleY(1f).setDuration(140).start()
            }
            false
        }
    }

    private fun sendLocalMediaAction(act: String) {
        val i = Intent(this, SyncFrameLinkService::class.java).apply {
            action = SyncFrameLinkService.ACTION_MEDIA_LOCAL
            putExtra(SyncFrameLinkService.EXTRA_MEDIA_ACTION, act)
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

    private fun readBatterySummary(): String {
        return try {
            val bi = registerReceiver(null, IntentFilter(Intent.ACTION_BATTERY_CHANGED))
            val lvl = bi?.getIntExtra(BatteryManager.EXTRA_LEVEL, -1) ?: -1
            val scale = (bi?.getIntExtra(BatteryManager.EXTRA_SCALE, 100) ?: 100).coerceAtLeast(1)
            val pct = if (lvl >= 0) (lvl * 100) / scale else 0
            val tempC = (bi?.getIntExtra(BatteryManager.EXTRA_TEMPERATURE, 0) ?: 0) / 10.0
            val widCnt = SyncFrameLinkService.activeWidgetCount
            if (isFa) "باتری: $pct% • دما: ${String.format(Locale.US, "%.1f", tempC)}°C • ویجت: $widCnt"
            else "Battery: $pct% • Temp: ${String.format(Locale.US, "%.1f", tempC)}°C • Widgets: $widCnt"
        } catch (_: Throwable) { tr("Local ADB Bridge Ready", "پل محلی ADB آماده است") }
    }

    private fun syncSettingsControlsOnly() {
        val curSkin = ConfigSyncStore.getString(this, "ThemeSkin", "Glass")
        val isMat = curSkin.equals("Material", ignoreCase = true)
        styleSelectChip(skinChipGlass, !isMat)
        styleSelectChip(skinChipMat, isMat)

        val curAud = ConfigSyncStore.getString(this, "AudioRoute", "PC")
        styleSelectChip(audChipPc, curAud == "PC")
        styleSelectChip(audChipPhone, curAud == "Phone")
        styleSelectChip(audChipBoth, curAud == "Both")

        val curCall = ConfigSyncStore.getString(this, "CallAnswerMode", "Phone")
        styleSelectChip(callChipPhone, curCall != "PC")
        styleSelectChip(callChipPc, curCall == "PC")

        swMagicInDex.setCheckedSilently(ConfigSyncStore.getBool(this, "MagicInputInDex", false))
        swSensClip.setCheckedSilently(ConfigSyncStore.getBool(this, "SensitiveClipboardFilter", true))

        styleSelectChip(langEnChip, !isFa)
        styleSelectChip(langFaChip, isFa)

        val prefs = getSharedPreferences(SyncFrameLinkService.PREFS_NAME, MODE_PRIVATE)
        val curSleep = prefs.getInt(SyncFrameLinkService.PREF_AUTOSLEEP_SEC, 12)
        styleSelectChip(sleepChip12, curSleep == 12)
        styleSelectChip(sleepChip30, curSleep == 30)
        styleSelectChip(sleepChip60, curSleep == 60)

        val curRate = prefs.getInt(SyncFrameLinkService.PREF_WIDGET_REFRESH_SEC, 12)
        styleSelectChip(widRateEco, curRate == 20)
        styleSelectChip(widRateBal, curRate == 12)
        styleSelectChip(widRateFast, curRate == 6)

        if (isMat != lastAppliedSkinIsMat) {
            lastAppliedSkinIsMat = isMat
            reapplyDynamicTheme(colAccent, isMat)
        }
    }

    private fun reapplyDynamicTheme(accent: Int, isMat: Boolean) {
        colAccent = accent
        rootFrame.background = CompanionUiHelpers.buildRootBackdrop(accent, isMat)
        floatingDock.background = LuminaCardFactory.buildFloatingDockBackground(this, accent, isMat)
        for (c in themedCards) c.background = LuminaCardFactory.buildCardBackground(this, accent, isMat, 24f)
        mediaPlayBtn.accentColor = accent
        mediaSeekBar.accentColor = accent
        mediaSpectrum.accentColor = accent
        pcRamGauge.accentColor = accent
        swMagicInDex.accentColor = accent
        swSensClip.accentColor = accent
        swQuietNotif.accentColor = accent
        selectTab(activeTabIndex)
    }

    private fun renderReactiveState(st: LinkUiState) {
        val connected = st.isConnected
        statusPillTxt.text = if (connected) tr("Connected", "متصل به PC") else tr("Standby", "آماده‌باش")
        statusDot.background = GradientDrawable().apply { shape = GradientDrawable.OVAL; setColor(if (connected) colGreen else colTextMuted) }
        statusPillBox.background = GradientDrawable().apply {
            cornerRadius = dpf(99f)
            setColor(if (connected) colGreenBg else Color.parseColor("#18FFFFFF"))
            setStroke(dp(1), if (connected) Color.parseColor("#554ADE80") else Color.parseColor("#32FFFFFF"))
        }
        encBadgeTxt.visibility = if (connected && st.isEncrypted) View.VISIBLE else View.GONE
        encBadgeTxt.text = if (st.isEncrypted) "E2E AES-256" else "LOCAL"

        telemetryTxt.text = readBatterySummary()

        // Live PC Gauges & Instant Privacy Shield Synchronization (PC <-> Phone!)
        pcRamGauge.percent = if (connected) st.pcRamPct else -1
        pcBatGauge.percent = if (connected) st.pcBatPct else -1
        pcBatGauge.suffix = if (st.pcOnAc) "⚡" else "%"
        pcStatusTxt.text = if (connected && st.pcRamPct >= 0) {
            val privTag = if (st.pcPrivacyActive) tr(" • Privacy ON", " • حریم روشن") else ""
            tr("SyncFrame PC Live", "اتصال زنده به سیستم") + privTag
        } else {
            tr("Waiting for SyncFrame PC telemetry...", "در انتظار دریافت وضعیت زنده سیستم...")
        }

        val privOn = st.pcPrivacyActive
        privacyLbl.text = if (privOn) tr("Privacy: ON", "حریم: روشن") else tr("Privacy", "حریم خصوصی")
        privacyLbl.setTextColor(if (privOn) colOnAccent else colTextPrimary)
        privacyIco.tintColor = if (privOn) colOnAccent else colWarn
        privacyBtn.background = GradientDrawable().apply {
            cornerRadius = dpf(16f)
            setColor(if (privOn) colWarn else Color.parseColor("#16FFFFFF"))
            setStroke(dp(1), if (privOn) colWarn else Color.parseColor("#28FFFFFF"))
        }

        if (connected) {
            primaryActionBtn.text = tr("Disconnect Safely from PC", "قطع ایمن اتصال از کامپیوتر")
            primaryActionBtn.setTextColor(colDanger)
            primaryActionBtn.background = GradientDrawable().apply { cornerRadius = dpf(16f); setColor(colDangerBg); setStroke(dp(1), Color.parseColor("#66FB7185")) }
        } else {
            primaryActionBtn.text = tr("Connect to SyncFrame PC", "اتصال به SyncFrame کامپیوتر")
            primaryActionBtn.setTextColor(colOnAccent)
            primaryActionBtn.background = GradientDrawable().apply { cornerRadius = dpf(16f); setColor(colAccent) }
        }

        // Hero Media Card + Blurred Backdrop + Spectrum + SeekBar
        if (st.mediaTitle.isNotBlank()) {
            mediaTitleTxt.text = st.mediaTitle
            mediaArtistTxt.text = st.mediaArtist.ifBlank { tr("Playing on phone", "در حال پخش روی گوشی") }
            mediaStateBadge.text = if (st.mediaPlaying) tr("PLAYING", "در حال پخش") else tr("PAUSED", "متوقف")
            mediaStateBadge.setTextColor(if (st.mediaPlaying) colGreen else colAccent)
        } else {
            mediaTitleTxt.text = tr("No active media", "موزیکی در حال پخش نیست")
            mediaArtistTxt.text = tr("Play music for live cover & chromatic aura", "برای کاور زنده و رنگ هماهنگ، موزیک پخش کن")
            mediaStateBadge.text = tr("IDLE", "آماده")
            mediaStateBadge.setTextColor(colTextMuted)
        }
        mediaPlayBtn.isPlayingState = st.mediaPlaying
        mediaSpectrum.setPlaying(st.mediaPlaying)

        if (st.mediaArtHash != lastRenderedArtHash) {
            lastRenderedArtHash = st.mediaArtHash
            val artBytes = SyncFrameLinkService.activeMediaArtBytes
            if (artBytes != null && artBytes.size > 64) {
                try {
                    val bmp = BitmapFactory.decodeByteArray(artBytes, 0, artBytes.size)
                    if (bmp != null) {
                        mediaArtImg.clearColorFilter()
                        mediaArtImg.setImageBitmap(bmp)
                        mediaBgBlurImg.setImageBitmap(bmp)
                    }
                } catch (_: Throwable) {}
            } else {
                mediaArtImg.setImageResource(R.drawable.ic_stat_syncframe)
                mediaArtImg.setColorFilter(colAccent)
                mediaBgBlurImg.setImageDrawable(null)
            }
        }

        if (!userSeekingMedia) {
            mediaPosTxt.text = CompanionUiHelpers.formatMmSs(st.mediaPosMs)
            mediaDurTxt.text = CompanionUiHelpers.formatMmSs(st.mediaDurMs)
            mediaSeekBar.progress = if (st.mediaDurMs > 0L) ((st.mediaPosMs * 1000L) / st.mediaDurMs).toInt().coerceIn(0, 1000) else 0
        }

        if (st.accentColor != lastAppliedAccent) {
            lastAppliedAccent = st.accentColor
            val isMat = ConfigSyncStore.getString(this, "ThemeSkin", "Glass").equals("Material", ignoreCase = true)
            reapplyDynamicTheme(st.accentColor, isMat)
        }

        // Instant zero-flicker update of all Settings controls!
        syncSettingsControlsOnly()
    }

    private fun refreshUiState() {
        val sInfo = ApkUpdateHelper.findStagedUpdateApk(this)
        stagedApk = sInfo
        if (sInfo != null) {
            updateBannerCard.visibility = View.VISIBLE
            updateBannerTitle.text = tr("SyncFrame Link ${sInfo.versionName} Ready", "آپدیت SyncFrame Link (${sInfo.versionName}) آماده است")
            updateBannerSub.text = tr("Tap Update to install in-place without losing settings", "برای نصب فوری بدون حذف تنظیمات ضربه بزن")
        } else {
            updateBannerCard.visibility = View.GONE
        }

        renderReactiveState(LinkStateBus.state.value)

        // Update 6/6 Permission Badges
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
    }
}
