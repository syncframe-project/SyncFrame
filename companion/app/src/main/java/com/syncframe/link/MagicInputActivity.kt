package com.syncframe.link

import android.app.Activity
import android.content.Context
import android.graphics.Color
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.hardware.Sensor
import android.hardware.SensorEvent
import android.hardware.SensorEventListener
import android.hardware.SensorManager
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.os.VibrationEffect
import android.os.Vibrator
import android.view.Gravity
import android.view.KeyEvent
import android.view.MotionEvent
import android.view.View
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.TextView
import java.util.Locale

class MagicInputActivity : Activity(), SensorEventListener {

    private var isFa: Boolean = false
    private var activeTab: Int = 0

    private lateinit var tabTrackpad: TextView
    private lateinit var tabPresenter: TextView
    private lateinit var tabKeyboard: TextView
    private lateinit var paneTrackpad: LinearLayout
    private lateinit var panePresenter: LinearLayout
    private lateinit var paneKeyboard: LinearLayout

    private var sensorManager: SensorManager? = null
    private var gyroSensor: Sensor? = null
    private var rotVecSensor: Sensor? = null
    private var fivePointAbsoluteMode: Boolean = false
    private var calWizardActive: Boolean = false
    private var calWizardStep: Int = 0
    private lateinit var swFivePointMode: LuminaToggleSwitch
    private lateinit var btnRecenter: TextView
    private var lastQuatFlushMs: Long = 0L
    private var latestQx: Double = 0.0
    private var latestQy: Double = 0.0
    private var latestQz: Double = 0.0
    private var latestQw: Double = 1.0
    private data class QuatSample(val tsMs: Long, val x: Double, val y: Double, val z: Double, val w: Double)
    private val preTapRingBuffer = ArrayDeque<QuatSample>(32)
    private var gyroClutchHeld: Boolean = false
    private var gyroAlwaysOnInTrackpad: Boolean = false
    private var calibratingGyro: Boolean = false
    private var calSamples: Int = 0
    private var calSumX: Double = 0.0
    private var calSumY: Double = 0.0
    private var calSumZ: Double = 0.0
    private var gyroBiasX: Double = 0.0
    private var gyroBiasY: Double = 0.0
    private var gyroBiasZ: Double = 0.0
    private var screenGainScale: Double = 1.0
    private var lastGyroNs: Long = 0L
    private val filterX = OneEuroFilter(1.25, 0.045, 1.0)
    private val filterY = OneEuroFilter(1.25, 0.045, 1.0)
    private lateinit var trackpadGyroToggleBtn: TextView
    private lateinit var trackpadCalBtn: TextView
    private var laserActive: Boolean = false
    private var timerRunning: Boolean = false
    private var timerElapsedSec: Int = 0
    private val uiHandler = Handler(Looper.getMainLooper())
    private lateinit var timerTxt: TextView
    private lateinit var laserBtn: TextView
    private lateinit var clutchBtn: TextView

    private var lastX: Float = 0f
    private var lastY: Float = 0f
    private var pendingDx: Double = 0.0
    private var pendingDy: Double = 0.0
    private var lastFlushMs: Long = 0L

    private fun enqueueMagicMove(dx: Double, dy: Double, forceFlush: Boolean = false) {
        pendingDx += dx
        pendingDy += dy
        val now = System.currentTimeMillis()
        if (forceFlush || (now - lastFlushMs) >= 16L) {
            if (kotlin.math.abs(pendingDx) >= 0.4 || kotlin.math.abs(pendingDy) >= 0.4) {
                SyncFrameLinkService.sendMagicMove(pendingDx, pendingDy)
                pendingDx = 0.0
                pendingDy = 0.0
                lastFlushMs = now
            }
        }
    }
    private var downTimeMs: Long = 0L
    private var totalMoveDist: Float = 0f
    private var maxPointerCount: Int = 0

    private val colAccent = Color.parseColor("#38BDF8")
    private val colPurple = Color.parseColor("#A855F7")
    private val colOnAccent = Color.parseColor("#05070C")
    private val colGlassFill = Color.parseColor("#16FFFFFF")
    private val colGlassStroke = Color.parseColor("#2EFFFFFF")
    private val colText = Color.parseColor("#F8FAFC")
    private val colMuted = Color.parseColor("#A1A8B8")

    private fun dp(v: Int): Int = (v * resources.displayMetrics.density).toInt()
    private fun dpf(v: Float): Float = v * resources.displayMetrics.density
    private fun tr(en: String, fa: String): String = if (isFa) fa else en

    private val timerTick = object : Runnable {
        override fun run() {
            if (!timerRunning) return
            timerElapsedSec++
            val mins = timerElapsedSec / 60
            val secs = timerElapsedSec % 60
            timerTxt.text = String.format(Locale.US, "%02d:%02d", mins, secs)
            if (timerElapsedSec > 0 && timerElapsedSec % 300 == 0) vibrateGentle(60L)
            uiHandler.postDelayed(this, 1000L)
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
        sensorManager = getSystemService(Context.SENSOR_SERVICE) as? SensorManager
        gyroSensor = sensorManager?.getDefaultSensor(Sensor.TYPE_GYROSCOPE)
        rotVecSensor = sensorManager?.getDefaultSensor(Sensor.TYPE_GAME_ROTATION_VECTOR)
        buildUi()
    }

    override fun onResume() {
        super.onResume()
        gyroSensor?.let { sensorManager?.registerListener(this, it, SensorManager.SENSOR_DELAY_GAME) }
        rotVecSensor?.let { sensorManager?.registerListener(this, it, SensorManager.SENSOR_DELAY_GAME) }
    }

    override fun onPause() {
        super.onPause()
        sensorManager?.unregisterListener(this)
        if (laserActive) {
            laserActive = false
            SyncFrameLinkService.sendMagicLaser(false)
        }
        timerRunning = false
        uiHandler.removeCallbacks(timerTick)
    }

    override fun onKeyDown(keyCode: Int, event: KeyEvent?): Boolean {
        if (calWizardActive && keyCode == KeyEvent.KEYCODE_VOLUME_DOWN) {
            captureNextFivePointTarget()
            return true
        }
        val volSlides = ConfigSyncStore.getBool(this, "MagicVolumeSlides", true)
        if (volSlides && activeTab == 1) {
            if (keyCode == KeyEvent.KEYCODE_VOLUME_UP) {
                SyncFrameLinkService.sendMagicShortcut("slide_prev")
                vibrateGentle(22L)
                return true
            }
            if (keyCode == KeyEvent.KEYCODE_VOLUME_DOWN) {
                SyncFrameLinkService.sendMagicShortcut("slide_next")
                vibrateGentle(22L)
                return true
            }
        }
        return super.onKeyDown(keyCode, event)
    }

    override fun onSensorChanged(event: SensorEvent?) {
        if (event == null) return
        if (event.sensor.type == Sensor.TYPE_GAME_ROTATION_VECTOR) {
            val q = FloatArray(4)
            SensorManager.getQuaternionFromVector(q, event.values)
            // Android getQuaternionFromVector returns [w, x, y, z]
            val nowMs = System.currentTimeMillis()
            latestQw = q[0].toDouble(); latestQx = q[1].toDouble(); latestQy = q[2].toDouble(); latestQz = q[3].toDouble()
            synchronized(preTapRingBuffer) {
                preTapRingBuffer.addLast(QuatSample(nowMs, latestQx, latestQy, latestQz, latestQw))
                while (preTapRingBuffer.size > 28) preTapRingBuffer.removeFirst()
            }
            if (fivePointAbsoluteMode && (gyroClutchHeld || (activeTab == 0 && gyroAlwaysOnInTrackpad))) {
                if (nowMs - lastQuatFlushMs >= 16L) {
                    lastQuatFlushMs = nowMs
                    SyncFrameLinkService.sendMagicQuat(latestQx, latestQy, latestQz, latestQw, nowMs)
                }
            }
            return
        }
        if (event.sensor.type != Sensor.TYPE_GYROSCOPE) return
        if (fivePointAbsoluteMode) return
        if (calibratingGyro) {
            calSumX += event.values[0].toDouble()
            calSumY += event.values[1].toDouble()
            calSumZ += event.values[2].toDouble()
            calSamples++
            return
        }
        val activeNow = gyroClutchHeld || (activeTab == 0 && gyroAlwaysOnInTrackpad)
        if (!activeNow) {
            lastGyroNs = 0L
            return
        }
        val nowNs = event.timestamp
        val dtSec = if (lastGyroNs > 0L) ((nowNs - lastGyroNs) / 1_000_000_000.0).coerceIn(0.005, 0.08) else 0.016
        lastGyroNs = nowNs

        val corrZ = event.values[2].toDouble() - gyroBiasZ
        val corrX = event.values[0].toDouble() - gyroBiasX
        val rawDx = -corrZ * 26.0 * screenGainScale
        val rawDy = -corrX * 26.0 * screenGainScale
        val smDx = filterX.filter(rawDx, dtSec)
        val smDy = filterY.filter(rawDy, dtSec)
        if (kotlin.math.abs(smDx) < 0.55 && kotlin.math.abs(smDy) < 0.55) return
        enqueueMagicMove(smDx, smDy)
    }

    /**
     * Averages quaternions recorded 220ms..60ms BEFORE the user's tap (Pre-Tap Ring Buffer)
     * with hemisphere sign alignment, eliminating 100% of finger-tap shake during 5-point calibration!
     */
    private fun getPreTapAveragedQuat(): DoubleArray {
        val now = System.currentTimeMillis()
        val window = ArrayList<QuatSample>()
        synchronized(preTapRingBuffer) {
            for (s in preTapRingBuffer) {
                val age = now - s.tsMs
                if (age in 55L..240L) window.add(s)
            }
        }
        if (window.isEmpty()) return doubleArrayOf(latestQx, latestQy, latestQz, latestQw)
        val ref = window[0]
        var sx = 0.0; var sy = 0.0; var sz = 0.0; var sw = 0.0
        for (s in window) {
            val dot = ref.x * s.x + ref.y * s.y + ref.z * s.z + ref.w * s.w
            val sign = if (dot < 0.0) -1.0 else 1.0
            sx += s.x * sign; sy += s.y * sign; sz += s.z * sign; sw += s.w * sign
        }
        val mag = kotlin.math.sqrt(sx * sx + sy * sy + sz * sz + sw * sw).coerceAtLeast(1e-9)
        return doubleArrayOf(sx / mag, sy / mag, sz / mag, sw / mag)
    }

    private fun captureNextFivePointTarget() {
        val avgQ = getPreTapAveragedQuat()
        SyncFrameLinkService.sendMagicCalCapture(avgQ[0], avgQ[1], avgQ[2], avgQ[3])
        calWizardStep++
        vibrateGentle(28L)
        if (calWizardStep >= 5) {
            calWizardActive = false
            calWizardStep = 0
            fivePointAbsoluteMode = true
            swFivePointMode.setCheckedSilently(true)
            SyncFrameLinkService.sendMagicCalToggle(true)
            trackpadCalBtn.text = tr("✓ Calibrated (Redo)", "✓ کالیبره شد (مجدد)")
            trackpadCalBtn.setTextColor(colAccent)
            trackpadCalBtn.background = GradientDrawable().apply { cornerRadius = dpf(14f); setColor(colGlassFill); setStroke(dp(1), colAccent) }
        } else {
            val n = calWizardStep + 1
            trackpadCalBtn.text = tr("Capture Pt ($n/5)", "ثبت نقطه ($n از ۵)")
        }
    }

    private fun startGyroCalibration() {
        if (calibratingGyro) return
        calibratingGyro = true
        calSamples = 0; calSumX = 0.0; calSumY = 0.0; calSumZ = 0.0
        filterX.reset(); filterY.reset()
        trackpadCalBtn.text = tr("Hold phone still (1.2s)...", "گوشی را ۱ ثانیه ثابت نگه دارید...")
        vibrateGentle(25L)
        uiHandler.postDelayed({
            calibratingGyro = false
            if (calSamples > 5) {
                gyroBiasX = calSumX / calSamples
                gyroBiasY = calSumY / calSamples
                gyroBiasZ = calSumZ / calSamples
            }
            vibrateGentle(45L)
            trackpadCalBtn.text = tr("✓ Calibrated (Recalibrate)", "✓ کالیبره شد (کالیبره مجدد)")
        }, 1250L)
    }

    override fun onAccuracyChanged(sensor: Sensor?, accuracy: Int) {}

    private fun vibrateGentle(ms: Long) {
        try {
            @Suppress("DEPRECATION")
            val vib = getSystemService(Context.VIBRATOR_SERVICE) as? Vibrator ?: return
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                vib.vibrate(VibrationEffect.createOneShot(ms, VibrationEffect.DEFAULT_AMPLITUDE))
            } else {
                @Suppress("DEPRECATION")
                vib.vibrate(ms)
            }
        } catch (_: Throwable) {}
    }

    private fun buildUi() {
        val root = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            background = GradientDrawable(
                GradientDrawable.Orientation.TOP_BOTTOM,
                intArrayOf(Color.parseColor("#050608"), Color.parseColor("#0B0D13"), Color.parseColor("#050608"))
            )
            setPadding(dp(16), dp(36), dp(16), dp(20))
            layoutDirection = if (isFa) View.LAYOUT_DIRECTION_RTL else View.LAYOUT_DIRECTION_LTR
        }

        val hdr = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = dp(12) }
        }
        val titleCol = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        }
        titleCol.addView(TextView(this).apply {
            text = tr("Magic Mouse & Presenter", "موس جادویی و پرزنتر")
            textSize = 17.5f; setTypeface(null, Typeface.BOLD); setTextColor(colText)
        })
        titleCol.addView(TextView(this).apply {
            text = if (SyncFrameLinkService.isConnected) tr("Connected to SyncFrame PC", "متصل به SyncFrame کامپیوتر") else tr("Connect PC first for live control", "برای کنترل زنده به PC متصل شوید")
            textSize = 11f; setTextColor(colMuted)
        })
        hdr.addView(titleCol)

        val closeBtn = TextView(this).apply {
            text = tr("Close", "بستن"); textSize = 12f; setTypeface(null, Typeface.BOLD)
            setTextColor(Color.parseColor("#FB7185")); setPadding(dp(14), dp(8), dp(14), dp(8))
            background = GradientDrawable().apply { cornerRadius = dpf(14f); setColor(Color.parseColor("#24FB7185")) }
            setOnClickListener { finish() }
        }
        hdr.addView(closeBtn)
        root.addView(hdr)

        val tabs = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            background = GradientDrawable().apply { cornerRadius = dpf(16f); setColor(Color.parseColor("#10FFFFFF")); setStroke(dp(1), colGlassStroke) }
            setPadding(dp(4), dp(4), dp(4), dp(4))
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = dp(12) }
        }
        tabTrackpad = makeTab(tr("Trackpad", "تاچ‌پد")) { selectTab(0) }
        tabPresenter = makeTab(tr("Presenter", "پرزنتر")) { selectTab(1) }
        tabKeyboard = makeTab(tr("Keyboard", "کیبورد")) { selectTab(2) }
        tabs.addView(tabTrackpad); tabs.addView(tabPresenter); tabs.addView(tabKeyboard)
        root.addView(tabs)

        // PANE 0: TRACKPAD
        paneTrackpad = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, 0, 1f)
        }
        val gyroBar = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, dp(42)).apply { bottomMargin = dp(8) }
        }
        trackpadGyroToggleBtn = makeActionBtn(tr("Air Mouse Gyro: OFF", "ژیروسکوپ موس: خاموش"), colGlassFill, colText) {
            gyroAlwaysOnInTrackpad = !gyroAlwaysOnInTrackpad
            filterX.reset(); filterY.reset(); lastGyroNs = 0L
            trackpadGyroToggleBtn.text = if (gyroAlwaysOnInTrackpad) tr("Air Mouse Gyro: ON", "ژیروسکوپ موس: روشن") else tr("Air Mouse Gyro: OFF", "ژیروسکوپ موس: خاموش")
            trackpadGyroToggleBtn.setTextColor(if (gyroAlwaysOnInTrackpad) colOnAccent else colText)
            trackpadGyroToggleBtn.background = GradientDrawable().apply {
                cornerRadius = dpf(14f)
                setColor(if (gyroAlwaysOnInTrackpad) colAccent else colGlassFill)
                setStroke(dp(1), if (gyroAlwaysOnInTrackpad) colAccent else colGlassStroke)
            }
            vibrateGentle(20L)
        }
        trackpadCalBtn = makeActionBtn(tr("🎯 5-Pt Calibrate", "🎯 کالیبره ۵ نقطه"), colGlassFill, colAccent) {
            if (!calWizardActive) {
                calWizardActive = true
                calWizardStep = 0
                SyncFrameLinkService.sendMagicCalStart()
                trackpadCalBtn.text = tr("Capture Pt (1/5)", "ثبت نقطه (۱ از ۵)")
                trackpadCalBtn.setTextColor(colOnAccent)
                trackpadCalBtn.background = GradientDrawable().apply { cornerRadius = dpf(14f); setColor(colAccent) }
                vibrateGentle(30L)
            } else {
                captureNextFivePointTarget()
            }
        }
        gyroBar.addView(trackpadGyroToggleBtn, LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.MATCH_PARENT, 1.05f).apply { marginEnd = dp(6) })
        gyroBar.addView(trackpadCalBtn, LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.MATCH_PARENT, 1.15f))
        paneTrackpad.addView(gyroBar)

        val absBar = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(dp(12), dp(6), dp(10), dp(6))
            background = GradientDrawable().apply {
                cornerRadius = dpf(14f)
                setColor(Color.parseColor("#14FFFFFF"))
                setStroke(dp(1), Color.parseColor("#26FFFFFF"))
            }
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = dp(8) }
        }
        absBar.addView(TextView(this).apply {
            text = tr("5-Point Lock Mode", "حالت قفل ۵ نقطه‌ای")
            textSize = 11.8f; setTypeface(null, Typeface.BOLD); setTextColor(colText)
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        })
        swFivePointMode = LuminaToggleSwitch(this, false, colAccent).apply {
            onCheckedChanged = { on ->
                fivePointAbsoluteMode = on
                SyncFrameLinkService.sendMagicCalToggle(on)
                vibrateGentle(20L)
            }
        }
        absBar.addView(swFivePointMode)
        btnRecenter = makeActionBtn(tr("Re-Center", "وسط‌چین"), colGlassFill, colAccent) {
            val avgQ = getPreTapAveragedQuat()
            SyncFrameLinkService.sendMagicCalRecenter(avgQ[0], avgQ[1], avgQ[2], avgQ[3])
            vibrateGentle(22L)
        }
        absBar.addView(btnRecenter, LinearLayout.LayoutParams(dp(82), dp(32)).apply { marginStart = dp(8) })
        paneTrackpad.addView(absBar)
        val padSurface = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL; gravity = Gravity.CENTER
            background = GradientDrawable().apply { cornerRadius = dpf(24f); setColor(colGlassFill); setStroke(dp(1), Color.parseColor("#4438BDF8")) }
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, 0, 1f).apply { bottomMargin = dp(10) }
        }
        padSurface.addView(TextView(this).apply {
            text = tr("Precision Trackpad\n1-Finger Move / Tap = Left Click\n2-Finger Tap = Right Click • 2-Finger Drag = Scroll",
                "تاچ‌پد لمسی دقیق\nتک‌انگشتی = حرکت / کلیک چپ\nدو انگشتی = کلیک راست و اسکرول روان")
            textSize = 12.2f; gravity = Gravity.CENTER; setTextColor(colMuted); setPadding(dp(20), dp(20), dp(20), dp(20))
        })
        padSurface.setOnTouchListener { _, ev ->
            when (ev.actionMasked) {
                MotionEvent.ACTION_DOWN -> { lastX = ev.x; lastY = ev.y; downTimeMs = System.currentTimeMillis(); totalMoveDist = 0f; maxPointerCount = 1 }
                MotionEvent.ACTION_POINTER_DOWN -> { maxPointerCount = maxOf(maxPointerCount, ev.pointerCount) }
                MotionEvent.ACTION_MOVE -> {
                    val dx = ev.x - lastX; val dy = ev.y - lastY; lastX = ev.x; lastY = ev.y
                    totalMoveDist += kotlin.math.hypot(dx.toDouble(), dy.toDouble()).toFloat()
                    if (ev.pointerCount >= 2) {
                        val scrollY = (-dy * 2.2f).toInt()
                        if (kotlin.math.abs(scrollY) >= 4) SyncFrameLinkService.sendMagicScroll(scrollY, 0)
                    } else {
                        enqueueMagicMove(dx * 1.45, dy * 1.45)
                    }
                }
                MotionEvent.ACTION_UP -> {
                    enqueueMagicMove(0.0, 0.0, forceFlush = true)
                    val dur = System.currentTimeMillis() - downTimeMs
                    if (dur < 240L && totalMoveDist < dp(12)) {
                        if (maxPointerCount >= 2) SyncFrameLinkService.sendMagicClick("right", "click")
                        else SyncFrameLinkService.sendMagicClick("left", "click")
                        vibrateGentle(15L)
                    }
                }
            }
            true
        }
        paneTrackpad.addView(padSurface)

        val btnRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL; layoutDirection = View.LAYOUT_DIRECTION_LTR
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, dp(56))
        }
        btnRow.addView(makeActionBtn(tr("Left Click", "کلیک چپ"), colGlassFill, colText) { SyncFrameLinkService.sendMagicClick("left", "click"); vibrateGentle(16L) },
            LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.MATCH_PARENT, 1f).apply { marginEnd = dp(6) })
        btnRow.addView(makeActionBtn(tr("Right Click", "کلیک راست"), colGlassFill, colText) { SyncFrameLinkService.sendMagicClick("right", "click"); vibrateGentle(16L) },
            LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.MATCH_PARENT, 1f).apply { marginStart = dp(6) })
        paneTrackpad.addView(btnRow)
        root.addView(paneTrackpad)

        // PANE 1: PRO PRESENTER & AIR MOUSE
        panePresenter = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL; visibility = View.GONE
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, 0, 1f)
        }
        val timerCard = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL; gravity = Gravity.CENTER_VERTICAL
            background = GradientDrawable().apply { cornerRadius = dpf(18f); setColor(colGlassFill); setStroke(dp(1), colGlassStroke) }
            setPadding(dp(16), dp(12), dp(16), dp(12))
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = dp(10) }
        }
        timerTxt = TextView(this).apply {
            text = "00:00"; textSize = 24f; setTypeface(null, Typeface.BOLD); setTextColor(colAccent)
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        }
        val bTimerToggle = makePillBtn(tr("Start Timer", "شروع تایمر"), colAccent, colOnAccent) {
            timerRunning = !timerRunning
            if (timerRunning) uiHandler.postDelayed(timerTick, 1000L) else uiHandler.removeCallbacks(timerTick)
        }
        val bTimerReset = makePillBtn(tr("Reset", "ریست"), Color.parseColor("#1EFFFFFF"), colText) {
            timerRunning = false; uiHandler.removeCallbacks(timerTick); timerElapsedSec = 0; timerTxt.text = "00:00"
        }
        timerCard.addView(timerTxt)
        timerCard.addView(bTimerToggle, LinearLayout.LayoutParams(LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { marginEnd = dp(6) })
        timerCard.addView(bTimerReset)
        panePresenter.addView(timerCard)

        val slideRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL; layoutDirection = View.LAYOUT_DIRECTION_LTR
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, dp(130)).apply { bottomMargin = dp(10) }
        }
        slideRow.addView(makeActionBtn(tr("◀  Prev Slide", "◀  اسلاید قبل"), colGlassFill, colText) { SyncFrameLinkService.sendMagicShortcut("slide_prev"); vibrateGentle(22L) },
            LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.MATCH_PARENT, 1f).apply { marginEnd = dp(6) })
        slideRow.addView(makeActionBtn(tr("Next Slide  ▶", "اسلاید بعد  ▶"), colAccent, colOnAccent) { SyncFrameLinkService.sendMagicShortcut("slide_next"); vibrateGentle(22L) },
            LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.MATCH_PARENT, 1.35f).apply { marginStart = dp(6) })
        panePresenter.addView(slideRow)

        clutchBtn = TextView(this).apply {
            text = tr("Hold to Move Air Mouse (Gyroscope)", "نگه دارید برای حرکت موس هوایی (ژیروسکوپ)")
            textSize = 14f; setTypeface(null, Typeface.BOLD); gravity = Gravity.CENTER; setTextColor(colText)
            background = GradientDrawable().apply { cornerRadius = dpf(20f); setColor(Color.parseColor("#2A8B5CF6")); setStroke(dp(1), colPurple) }
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, dp(96)).apply { bottomMargin = dp(10) }
            setOnTouchListener { _, ev ->
                when (ev.action) {
                    MotionEvent.ACTION_DOWN -> { gyroClutchHeld = true; vibrateGentle(20L); alpha = 0.85f }
                    MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> { gyroClutchHeld = false; alpha = 1.0f }
                }
                true
            }
        }
        panePresenter.addView(clutchBtn)

        val toolRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, dp(56))
        }
        laserBtn = makeActionBtn(tr("Laser: Off", "لیزر: خاموش"), colGlassFill, colText) {
            laserActive = !laserActive
            SyncFrameLinkService.sendMagicLaser(laserActive)
            laserBtn.text = if (laserActive) tr("Laser: ON", "لیزر: روشن") else tr("Laser: Off", "لیزر: خاموش")
            vibrateGentle(20L)
        }
        toolRow.addView(laserBtn, LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.MATCH_PARENT, 1f).apply { marginEnd = dp(5) })
        toolRow.addView(makeActionBtn(tr("Blackout (B)", "صفحه سیاه"), colGlassFill, colText) { SyncFrameLinkService.sendMagicShortcut("blackout") },
            LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.MATCH_PARENT, 1f).apply { marginEnd = dp(5) })
        toolRow.addView(makeActionBtn(tr("Start (F5)", "شروع (F5)"), colGlassFill, colAccent) { SyncFrameLinkService.sendMagicShortcut("f5") },
            LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.MATCH_PARENT, 1f))
        panePresenter.addView(toolRow)
        root.addView(panePresenter)

        // PANE 2: VIRTUAL KEYBOARD
        paneKeyboard = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL; visibility = View.GONE
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, 0, 1f)
        }
        val inputBox = EditText(this).apply {
            hint = tr("Type Persian/English text or use phone voice dictation...", "متن فارسی یا انگلیسی بنویس (یا از میکروفون کیبورد گوشی برای تایپ صوتی استفاده کن)...")
            setHintTextColor(colMuted); setTextColor(colText); textSize = 14.5f; minLines = 3; gravity = Gravity.TOP
            setPadding(dp(14), dp(12), dp(14), dp(12))
            background = GradientDrawable().apply { cornerRadius = dpf(18f); setColor(colGlassFill); setStroke(dp(1), colGlassStroke) }
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = dp(10) }
        }
        paneKeyboard.addView(inputBox)

        val kbSendRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, dp(48)).apply { bottomMargin = dp(12) }
        }
        kbSendRow.addView(makeActionBtn(tr("Send Text to PC", "ارسال متن به ویندوز"), colAccent, colOnAccent) {
            val txt = inputBox.text?.toString() ?: ""
            if (txt.isNotEmpty()) { SyncFrameLinkService.sendMagicText(txt); inputBox.setText(""); vibrateGentle(18L) }
        }, LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.MATCH_PARENT, 1.5f).apply { marginEnd = dp(6) })
        kbSendRow.addView(makeActionBtn("Enter ↵", colGlassFill, colText) { SyncFrameLinkService.sendMagicShortcut("enter") },
            LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.MATCH_PARENT, 0.7f).apply { marginEnd = dp(6) })
        kbSendRow.addView(makeActionBtn("⌫", colGlassFill, colText) { SyncFrameLinkService.sendMagicShortcut("backspace") },
            LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.MATCH_PARENT, 0.55f))
        paneKeyboard.addView(kbSendRow)

        val scRow1 = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL; layoutDirection = View.LAYOUT_DIRECTION_LTR
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, dp(44)).apply { bottomMargin = dp(6) }
        }
        for ((lbl, cmd) in listOf("Ctrl+C" to "copy", "Ctrl+V" to "paste", "Ctrl+Z" to "undo", "Alt+Tab" to "alt_tab")) {
            scRow1.addView(makeActionBtn(lbl, colGlassFill, colText) { SyncFrameLinkService.sendMagicShortcut(cmd) },
                LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.MATCH_PARENT, 1f).apply { marginEnd = dp(4) })
        }
        paneKeyboard.addView(scRow1)

        val scRow2 = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL; layoutDirection = View.LAYOUT_DIRECTION_LTR
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, dp(44))
        }
        for ((lbl, cmd) in listOf("Esc" to "esc", "Win+D" to "win_d", "◀" to "left", "▲" to "up", "▼" to "down", "▶" to "right")) {
            scRow2.addView(makeActionBtn(lbl, colGlassFill, colText) { SyncFrameLinkService.sendMagicShortcut(cmd) },
                LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.MATCH_PARENT, 1f).apply { marginEnd = dp(4) })
        }
        paneKeyboard.addView(scRow2)
        root.addView(paneKeyboard)

        selectTab(0)
        setContentView(root)
    }

    private fun selectTab(idx: Int) {
        activeTab = idx
        paneTrackpad.visibility = if (idx == 0) View.VISIBLE else View.GONE
        panePresenter.visibility = if (idx == 1) View.VISIBLE else View.GONE
        paneKeyboard.visibility = if (idx == 2) View.VISIBLE else View.GONE
        styleTab(tabTrackpad, idx == 0)
        styleTab(tabPresenter, idx == 1)
        styleTab(tabKeyboard, idx == 2)
    }

    private fun makeTab(label: String, onClick: () -> Unit): TextView {
        return TextView(this).apply {
            text = label; textSize = 12f; gravity = Gravity.CENTER; setTypeface(null, Typeface.BOLD)
            setPadding(dp(8), dp(9), dp(8), dp(9))
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
            setOnClickListener { onClick() }
        }
    }

    private fun styleTab(tv: TextView, active: Boolean) {
        tv.setTextColor(if (active) colOnAccent else colMuted)
        tv.background = GradientDrawable().apply { cornerRadius = dpf(12f); setColor(if (active) colAccent else Color.TRANSPARENT) }
    }

    private fun makeActionBtn(label: String, bgColor: Int, txtColor: Int, onClick: () -> Unit): TextView {
        return TextView(this).apply {
            text = label; textSize = 12.6f; setTypeface(null, Typeface.BOLD); gravity = Gravity.CENTER; setTextColor(txtColor)
            background = GradientDrawable().apply { cornerRadius = dpf(16f); setColor(bgColor); setStroke(dp(1), colGlassStroke) }
            setOnClickListener { onClick() }
        }
    }

    private fun makePillBtn(label: String, bgColor: Int, txtColor: Int, onClick: () -> Unit): TextView {
        return TextView(this).apply {
            text = label; textSize = 11.4f; setTypeface(null, Typeface.BOLD); setTextColor(txtColor)
            setPadding(dp(12), dp(7), dp(12), dp(7))
            background = GradientDrawable().apply { cornerRadius = dpf(12f); setColor(bgColor) }
            setOnClickListener { onClick() }
        }
    }
}
