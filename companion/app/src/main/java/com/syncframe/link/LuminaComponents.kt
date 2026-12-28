package com.syncframe.link

import android.animation.ValueAnimator
import android.content.Context
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.Path
import android.graphics.RadialGradient
import android.graphics.RectF
import android.graphics.Shader
import android.graphics.Typeface
import android.os.Handler
import android.os.Looper
import android.view.MotionEvent
import android.view.View
import android.view.animation.DecelerateInterpolator
import kotlin.math.abs
import kotlin.math.cos
import kotlin.math.sin

/**
 * Full-Screen Dynamic Ambient Chromatic Orbs Backdrop:
 * - In Frosty Liquid Glass skin: renders 3 softly drifting radial chromatic orbs behind translucent glass cards!
 * - In Material 3 Expressive skin: renders clean opaque tonal `surfaceLowest` with zero glass blur/orbs!
 */
class LuminaAmbientBackdropView(ctx: Context) : View(ctx) {
    private var tokens: LinkDesignTokens = LinkThemeEngine.build(Color.parseColor("#38BDF8"), false)
    private val bgPaint = Paint(Paint.ANTI_ALIAS_FLAG)
    private val orbPaint = Paint(Paint.ANTI_ALIAS_FLAG)
    private val handler = Handler(Looper.getMainLooper())
    private var phase: Double = 0.0
    private var animating: Boolean = false

    private val ticker = object : Runnable {
        override fun run() {
            if (!animating || tokens.isMaterial) return
            phase += 0.018
            invalidate()
            handler.postDelayed(this, 42L)
        }
    }

    fun applyTokens(t: LinkDesignTokens) {
        tokens = t
        if (t.isMaterial) {
            stopMotion()
        } else {
            startMotion()
        }
        invalidate()
    }

    fun startMotion() {
        if (tokens.isMaterial || animating) return
        animating = true
        handler.removeCallbacks(ticker)
        handler.post(ticker)
    }

    fun stopMotion() {
        animating = false
        handler.removeCallbacks(ticker)
    }

    override fun onDetachedFromWindow() {
        super.onDetachedFromWindow()
        stopMotion()
    }

    override fun onDraw(canvas: Canvas) {
        super.onDraw(canvas)
        val w = width.toFloat()
        val h = height.toFloat()
        if (w <= 0f || h <= 0f) return

        bgPaint.color = tokens.surfaceLowest
        canvas.drawRect(0f, 0f, w, h, bgPaint)
        // Pure Black AMOLED or Material 3 -> keep pitch-black #000000 / clean tonal canvas with zero background wash!
        if (tokens.isMaterial || tokens.isPureBlack) return

        val r1 = Color.red(tokens.accent); val g1 = Color.green(tokens.accent); val b1 = Color.blue(tokens.accent)
        val r2 = Color.red(tokens.secondaryAccent); val g2 = Color.green(tokens.secondaryAccent); val b2 = Color.blue(tokens.secondaryAccent)

        // Vivid luminous chromatic light orbs behind translucent Liquid Glass cards!
        val x1 = w * (0.22f + 0.11f * sin(phase).toFloat())
        val y1 = h * (0.14f + 0.04f * cos(phase * 0.8).toFloat())
        val rad1 = w * 0.74f
        orbPaint.shader = RadialGradient(x1, y1, rad1, Color.argb(128, r1, g1, b1), Color.TRANSPARENT, Shader.TileMode.CLAMP)
        canvas.drawCircle(x1, y1, rad1, orbPaint)

        val x2 = w * (0.84f + 0.09f * cos(phase * 0.7).toFloat())
        val y2 = h * (0.43f + 0.06f * sin(phase * 0.9).toFloat())
        val rad2 = w * 0.66f
        orbPaint.shader = RadialGradient(x2, y2, rad2, Color.argb(112, r2, g2, b2), Color.TRANSPARENT, Shader.TileMode.CLAMP)
        canvas.drawCircle(x2, y2, rad2, orbPaint)

        val x3 = w * (0.45f + 0.10f * sin(phase * 0.6 + 1.4).toFloat())
        val y3 = h * 0.86f
        val rad3 = w * 0.62f
        orbPaint.shader = RadialGradient(x3, y3, rad3, Color.argb(96, r1, g1, b1), Color.TRANSPARENT, Shader.TileMode.CLAMP)
        canvas.drawCircle(x3, y3, rad3, orbPaint)
    }
}

/**
 * Bespoke SyncFrame 24x24 Optical Vector Icon View:
 * Renders in TWO distinct visual languages automatically:
 * - Glass Duotone (`isMaterialStyle = false`): Crisp 1.65dp rounded strokes + soft translucent duotone interior wash!
 * - Material 3 Expressive (`isMaterialStyle = true`): Bold 2.2dp filled/solid geometric iconography!
 */
class LuminaVectorIcon(
    ctx: Context,
    private var iconName: String,
    initialTint: Int = Color.WHITE,
    initialMaterialStyle: Boolean = false
) : View(ctx) {

    private val strokePaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        style = Paint.Style.STROKE
        strokeCap = Paint.Cap.ROUND
        strokeJoin = Paint.Join.ROUND
        color = initialTint
    }
    private val fillPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        style = Paint.Style.FILL
        color = initialTint
    }
    private val duotonePaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        style = Paint.Style.FILL
    }

    var isMaterialStyle: Boolean = initialMaterialStyle
        set(value) {
            if (field != value) { field = value; invalidate() }
        }

    var tintColor: Int = initialTint
        set(value) {
            if (field != value) {
                field = value
                strokePaint.color = value
                fillPaint.color = value
                invalidate()
            }
        }

    fun setIcon(name: String) {
        if (iconName != name) { iconName = name; invalidate() }
    }

    override fun onDraw(canvas: Canvas) {
        super.onDraw(canvas)
        val w = width.toFloat(); val h = height.toFloat()
        if (w <= 4f || h <= 4f) return
        val s = minOf(w, h)
        val ox = (w - s) * 0.5f; val oy = (h - s) * 0.5f
        val u = s / 24f
        val d = resources.displayMetrics.density

        strokePaint.strokeWidth = if (isMaterialStyle) maxOf(2.15f * d, u * 2.25f) else maxOf(1.65f * d, u * 1.75f)
        duotonePaint.color = Color.argb(if (isMaterialStyle) 90 else 44, Color.red(tintColor), Color.green(tintColor), Color.blue(tintColor))

        fun px(v: Float) = ox + v * u
        fun py(v: Float) = oy + v * u

        when (iconName) {
            // SyncFrame Signature Bridge Home Icon (Twin Interlocking Glass Frames!)
            "bridge_home", "home" -> {
                val rBack = RectF(px(3.2f), py(5.5f), px(15.2f), py(16.5f))
                val rFront = RectF(px(9.2f), py(8.5f), px(20.8f), py(19.2f))
                canvas.drawRoundRect(rBack, 3.2f * u, 3.2f * u, duotonePaint)
                canvas.drawRoundRect(rBack, 3.2f * u, 3.2f * u, strokePaint)
                canvas.drawRoundRect(rFront, 3.2f * u, 3.2f * u, if (isMaterialStyle) fillPaint else duotonePaint)
                canvas.drawRoundRect(rFront, 3.2f * u, 3.2f * u, strokePaint)
            }
            // Security Permissions Shield + Check
            "shield_perm", "shield" -> {
                val p = Path().apply {
                    moveTo(px(12f), py(2.8f)); lineTo(px(19.5f), py(5.8f)); lineTo(px(19.5f), py(11.8f))
                    quadTo(px(19.5f), py(17.8f), px(12f), py(21.2f))
                    quadTo(px(4.5f), py(17.8f), px(4.5f), py(11.8f))
                    lineTo(px(4.5f), py(5.8f)); close()
                }
                canvas.drawPath(p, duotonePaint)
                canvas.drawPath(p, strokePaint)
                val chk = Path().apply {
                    moveTo(px(8.6f), py(12.2f)); lineTo(px(11.1f), py(14.7f)); lineTo(px(15.8f), py(9.6f))
                }
                canvas.drawPath(chk, strokePaint)
            }
            // Precision Dual Sliders Settings Icon
            "sliders_settings", "settings" -> {
                canvas.drawLine(px(4f), py(8f), px(20f), py(8f), strokePaint)
                canvas.drawLine(px(4f), py(16f), px(20f), py(16f), strokePaint)
                canvas.drawCircle(px(9.5f), py(8f), 2.7f * u, if (isMaterialStyle) fillPaint else duotonePaint)
                canvas.drawCircle(px(9.5f), py(8f), 2.7f * u, strokePaint)
                canvas.drawCircle(px(15.2f), py(16f), 2.7f * u, if (isMaterialStyle) fillPaint else duotonePaint)
                canvas.drawCircle(px(15.2f), py(16f), 2.7f * u, strokePaint)
            }
            // Magic Mouse Aim + Orbital Gyro Arc
            "magic_aim", "magic" -> {
                val orbit = RectF(px(3.2f), py(3.2f), px(20.8f), py(20.8f))
                canvas.drawArc(orbit, -155f, 210f, false, strokePaint)
                val arrow = Path().apply {
                    moveTo(px(9.2f), py(7.8f)); lineTo(px(18.6f), py(12.2f))
                    lineTo(px(13.6f), py(14.0f)); lineTo(px(11.8f), py(19.0f)); close()
                }
                canvas.drawPath(arrow, if (isMaterialStyle) fillPaint else duotonePaint)
                canvas.drawPath(arrow, strokePaint)
            }
            // Monitor Frame + Padlock (Distinct PC Lock!)
            "lock_pc", "lock" -> {
                val mon = RectF(px(2.8f), py(4.2f), px(21.2f), py(16.6f))
                canvas.drawRoundRect(mon, 2.8f * u, 2.8f * u, duotonePaint)
                canvas.drawRoundRect(mon, 2.8f * u, 2.8f * u, strokePaint)
                canvas.drawLine(px(9f), py(20f), px(15f), py(20f), strokePaint)
                canvas.drawLine(px(12f), py(16.6f), px(12f), py(20f), strokePaint)
                // Inner mini padlock
                canvas.drawRoundRect(RectF(px(9.2f), py(9.8f), px(14.8f), py(14.2f)), 1.4f * u, 1.4f * u, fillPaint)
                val shackle = Path().apply {
                    moveTo(px(10.3f), py(9.8f)); lineTo(px(10.3f), py(8.2f))
                    quadTo(px(10.3f), py(6.6f), px(12f), py(6.6f))
                    quadTo(px(13.7f), py(6.6f), px(13.7f), py(8.2f)); lineTo(px(13.7f), py(9.8f))
                }
                canvas.drawPath(shackle, strokePaint)
            }
            // Morphing Privacy Iris (Open vs Shuttered!)
            "privacy_open", "eye" -> {
                val p = Path().apply {
                    moveTo(px(2.6f), py(12f))
                    quadTo(px(12f), py(4.4f), px(21.4f), py(12f))
                    quadTo(px(12f), py(19.6f), px(2.6f), py(12f)); close()
                }
                canvas.drawPath(p, duotonePaint)
                canvas.drawPath(p, strokePaint)
                canvas.drawCircle(px(12f), py(12f), 2.9f * u, fillPaint)
            }
            "privacy_closed" -> {
                val p = Path().apply {
                    moveTo(px(2.6f), py(12f))
                    quadTo(px(12f), py(4.4f), px(21.4f), py(12f))
                    quadTo(px(12f), py(19.6f), px(2.6f), py(12f)); close()
                }
                canvas.drawPath(p, duotonePaint)
                canvas.drawPath(p, strokePaint)
                canvas.drawLine(px(4.2f), py(19.6f), px(19.8f), py(4.4f), strokePaint)
            }
            // Document Scanner Brackets + Laser Line
            "doc_scan", "scan" -> {
                canvas.drawRoundRect(RectF(px(7.2f), py(6.5f), px(16.8f), py(17.5f)), 1.8f * u, 1.8f * u, duotonePaint)
                val p = Path().apply {
                    moveTo(px(3.8f), py(8.2f)); lineTo(px(3.8f), py(4.2f)); lineTo(px(8.2f), py(4.2f))
                    moveTo(px(15.8f), py(4.2f)); lineTo(px(20.2f), py(4.2f)); lineTo(px(20.2f), py(8.2f))
                    moveTo(px(20.2f), py(15.8f)); lineTo(px(20.2f), py(19.8f)); lineTo(px(15.8f), py(19.8f))
                    moveTo(px(8.2f), py(19.8f)); lineTo(px(3.8f), py(19.8f)); lineTo(px(3.8f), py(15.8f))
                    moveTo(px(5.2f), py(12f)); lineTo(px(18.8f), py(12f))
                }
                canvas.drawPath(p, strokePaint)
            }
            // Dual Rotational Sync Pulse
            "sync_pulse", "sync" -> {
                val r = RectF(px(4.6f), py(4.6f), px(19.4f), py(19.4f))
                canvas.drawArc(r, -145f, 120f, false, strokePaint)
                canvas.drawArc(r, 35f, 120f, false, strokePaint)
                canvas.drawCircle(px(18.4f), py(8.8f), 1.8f * u, fillPaint)
                canvas.drawCircle(px(5.6f), py(15.2f), 1.8f * u, fillPaint)
            }
            // Clipboard + Upward PC Transfer Arrow
            "clip_up", "clip" -> {
                val body = RectF(px(5.2f), py(5.8f), px(18.8f), py(20.6f))
                canvas.drawRoundRect(body, 2.8f * u, 2.8f * u, duotonePaint)
                canvas.drawRoundRect(body, 2.8f * u, 2.8f * u, strokePaint)
                canvas.drawRoundRect(RectF(px(8.8f), py(3.2f), px(15.2f), py(6.8f)), 1.5f * u, 1.5f * u, fillPaint)
                val up = Path().apply {
                    moveTo(px(12f), py(16.6f)); lineTo(px(12f), py(10.6f))
                    moveTo(px(9.2f), py(13.2f)); lineTo(px(12f), py(10.4f)); lineTo(px(14.8f), py(13.2f))
                }
                canvas.drawPath(up, strokePaint)
            }
            // Confirmation Checkmark
            "check_done" -> {
                canvas.drawCircle(px(12f), py(12f), 8.6f * u, duotonePaint)
                val p = Path().apply {
                    moveTo(px(7.4f), py(12.4f)); lineTo(px(10.6f), py(15.6f)); lineTo(px(16.8f), py(8.8f))
                }
                canvas.drawPath(p, strokePaint)
            }
            else -> canvas.drawCircle(px(12f), py(12f), 6.5f * u, strokePaint)
        }
    }
}

/**
 * Skin-Adaptive Spring Toggle Switch (Frosty Glass translucent pill vs Material 3 Expressive high-contrast thumb!).
 */
class LuminaToggleSwitch(
    ctx: Context,
    initialChecked: Boolean = false,
    accentHex: Int = Color.parseColor("#38BDF8")
) : View(ctx) {
    var accentColor: Int = accentHex
        set(value) { field = value; invalidate() }
    var isMaterialStyle: Boolean = false
        set(value) { field = value; invalidate() }

    private var _checked: Boolean = initialChecked
    private var animProgress: Float = if (initialChecked) 1f else 0f
    private var animator: ValueAnimator? = null
    var onCheckedChanged: ((Boolean) -> Unit)? = null

    private val trackPaint = Paint(Paint.ANTI_ALIAS_FLAG)
    private val borderPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { style = Paint.Style.STROKE }
    private val thumbPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.WHITE }

    val isChecked: Boolean get() = _checked

    init {
        isClickable = true
        setOnClickListener {
            LuminaMotionKit.performTickHaptic(this)
            setChecked(!_checked, notify = true)
        }
    }

    fun setCheckedSilently(checked: Boolean) {
        if (_checked == checked) return
        setChecked(checked, notify = false)
    }

    fun setChecked(checked: Boolean, notify: Boolean) {
        _checked = checked
        animator?.cancel()
        animator = ValueAnimator.ofFloat(animProgress, if (checked) 1f else 0f).apply {
            duration = 200L
            interpolator = DecelerateInterpolator()
            addUpdateListener { animProgress = it.animatedValue as Float; invalidate() }
            start()
        }
        if (notify) onCheckedChanged?.invoke(checked)
    }

    override fun onMeasure(widthMeasureSpec: Int, heightMeasureSpec: Int) {
        val d = resources.displayMetrics.density
        setMeasuredDimension((52f * d).toInt(), (30f * d).toInt())
    }

    override fun onDraw(canvas: Canvas) {
        super.onDraw(canvas)
        val w = width.toFloat(); val h = height.toFloat(); val r = h * 0.5f; val d = resources.displayMetrics.density
        val offR = if (isMaterialStyle) 52 else 36
        val offG = if (isMaterialStyle) 56 else 42
        val offB = if (isMaterialStyle) 72 else 58
        val onR = Color.red(accentColor); val onG = Color.green(accentColor); val onB = Color.blue(accentColor)
        trackPaint.color = Color.argb(
            if (isMaterialStyle) 255 else (190 + 65 * animProgress).toInt(),
            (offR + (onR - offR) * animProgress).toInt(),
            (offG + (onG - offG) * animProgress).toInt(),
            (offB + (onB - offB) * animProgress).toInt()
        )
        val rect = RectF(1.2f * d, 1.2f * d, w - 1.2f * d, h - 1.2f * d)
        canvas.drawRoundRect(rect, r, r, trackPaint)

        borderPaint.strokeWidth = if (isMaterialStyle) 1.5f * d else 1.0f * d
        borderPaint.color = if (isMaterialStyle && animProgress < 0.5f) Color.parseColor("#8C96AD") else Color.argb((70 + 70 * animProgress).toInt(), 255, 255, 255)
        canvas.drawRoundRect(rect, r, r, borderPaint)

        val pad = if (isMaterialStyle) (6f - 2f * animProgress) * d else 4.2f * d
        val thumbR = (h - pad * 2f) * 0.5f
        val cx = 4.2f * d + ((h - 8.4f * d) * 0.5f) + (w - h) * animProgress
        thumbPaint.color = if (animProgress > 0.5f) Color.parseColor("#050812") else Color.WHITE
        canvas.drawCircle(cx, h * 0.5f, thumbR, thumbPaint)
    }
}

class LuminaSeekBar(ctx: Context, accentHex: Int = Color.parseColor("#38BDF8")) : View(ctx) {
    var accentColor: Int = accentHex
        set(value) { field = value; invalidate() }
    var isMaterialStyle: Boolean = false
        set(value) { field = value; invalidate() }

    var max: Int = 1000
    var progress: Int = 0
        set(value) { field = value.coerceIn(0, max); invalidate() }

    var onSeekStart: (() -> Unit)? = null
    var onSeekChanged: ((Int, Boolean) -> Unit)? = null
    var onSeekCommit: ((Int) -> Unit)? = null

    private var dragging: Boolean = false
    private val trackPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.parseColor("#2AFFFFFF") }
    private val fillPaint = Paint(Paint.ANTI_ALIAS_FLAG)
    private val thumbPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.WHITE }

    override fun onMeasure(widthMeasureSpec: Int, heightMeasureSpec: Int) {
        setMeasuredDimension(MeasureSpec.getSize(widthMeasureSpec), (28f * resources.displayMetrics.density).toInt())
    }

    override fun onTouchEvent(event: MotionEvent): Boolean {
        val d = resources.displayMetrics.density
        val pad = 10f * d
        val usable = (width - pad * 2f).coerceAtLeast(1f)
        val newProg = (((event.x - pad) / usable).coerceIn(0f, 1f) * max).toInt()
        when (event.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                parent?.requestDisallowInterceptTouchEvent(true)
                LuminaMotionKit.performTickHaptic(this)
                dragging = true; onSeekStart?.invoke(); progress = newProg; onSeekChanged?.invoke(newProg, true); return true
            }
            MotionEvent.ACTION_MOVE -> { progress = newProg; onSeekChanged?.invoke(newProg, true); return true }
            MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> { dragging = false; progress = newProg; onSeekCommit?.invoke(newProg); invalidate(); return true }
        }
        return super.onTouchEvent(event)
    }

    override fun onDraw(canvas: Canvas) {
        super.onDraw(canvas)
        val d = resources.displayMetrics.density
        val pad = 10f * d; val cy = height * 0.5f
        val baseH = if (isMaterialStyle) 6.0f * d else 4.0f * d
        val trackH = if (dragging) baseH * 1.35f else baseH
        val usable = (width - pad * 2f).coerceAtLeast(1f)
        val fillX = pad + usable * (if (max > 0) progress.toFloat() / max.toFloat() else 0f)

        canvas.drawRoundRect(RectF(pad, cy - trackH * 0.5f, width - pad, cy + trackH * 0.5f), trackH, trackH, trackPaint)
        fillPaint.color = accentColor
        canvas.drawRoundRect(RectF(pad, cy - trackH * 0.5f, fillX, cy + trackH * 0.5f), trackH, trackH, fillPaint)

        if (isMaterialStyle) {
            // Expressive Material 3 vertical capsule handle!
            val hw = (if (dragging) 3.0f else 2.2f) * d
            val hh = (if (dragging) 10.5f else 8.5f) * d
            thumbPaint.color = Color.WHITE
            canvas.drawRoundRect(RectF(fillX - hw, cy - hh, fillX + hw, cy + hh), hw, hw, thumbPaint)
        } else {
            val thumbR = (if (dragging) 7.5f else 5.5f) * d
            thumbPaint.color = Color.WHITE
            canvas.drawCircle(fillX, cy, thumbR, thumbPaint)
        }
    }
}

class LuminaSpectrumView(ctx: Context, accentHex: Int = Color.parseColor("#38BDF8")) : View(ctx) {
    var accentColor: Int = accentHex
        set(value) { field = value; paint.color = value; invalidate() }
    private val paint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = accentHex }
    private val handler = Handler(Looper.getMainLooper())
    private var phase: Double = 0.0
    private var active: Boolean = false

    private val ticker = object : Runnable {
        override fun run() {
            if (!active) return
            phase += 0.32; invalidate(); handler.postDelayed(this, 65L)
        }
    }

    fun setPlaying(playing: Boolean) {
        if (active == playing) return
        active = playing; handler.removeCallbacks(ticker)
        if (playing) handler.post(ticker)
        invalidate()
    }

    override fun onDetachedFromWindow() { super.onDetachedFromWindow(); handler.removeCallbacks(ticker) }

    override fun onDraw(canvas: Canvas) {
        super.onDraw(canvas)
        val w = width.toFloat(); val h = height.toFloat()
        if (w <= 0f || h <= 0f) return
        val bars = 5; val gap = w * 0.11f; val barW = (w - gap * (bars - 1)) / bars
        for (i in 0 until bars) {
            val frac = if (active) (0.28 + 0.72 * abs(sin(phase * (0.9 + i * 0.22) + i * 1.1))).toFloat() else 0.22f
            val bh = maxOf(barW, h * frac)
            val left = i * (barW + gap)
            canvas.drawRoundRect(RectF(left, h - bh, left + barW, h), barW * 0.5f, barW * 0.5f, paint)
        }
    }
}

/**
 * Smoothly Animated Circular Ring Gauge (ValueAnimator sweep!) for PC RAM & Battery Telemetry.
 */
class LuminaRingGauge(ctx: Context, private val label: String, accentHex: Int = Color.parseColor("#38BDF8")) : View(ctx) {
    var accentColor: Int = accentHex
        set(value) { field = value; invalidate() }
    var isMaterialStyle: Boolean = false
        set(value) { field = value; invalidate() }

    private var animatedPercent: Float = -1f
    private var sweepAnim: ValueAnimator? = null
    var percent: Int = -1
        set(value) {
            if (field == value) return
            field = value
            sweepAnim?.cancel()
            if (value < 0) {
                animatedPercent = -1f
                invalidate()
            } else {
                val start = if (animatedPercent < 0f) 0f else animatedPercent
                sweepAnim = ValueAnimator.ofFloat(start, value.toFloat()).apply {
                    duration = 380L
                    interpolator = DecelerateInterpolator(1.4f)
                    addUpdateListener { animatedPercent = it.animatedValue as Float; invalidate() }
                    start()
                }
            }
        }
    var suffix: String = "%"

    private val trackPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { style = Paint.Style.STROKE; color = Color.parseColor("#24FFFFFF") }
    private val arcPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { style = Paint.Style.STROKE; strokeCap = Paint.Cap.ROUND }
    private val valPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.WHITE; textAlign = Paint.Align.CENTER; typeface = Typeface.DEFAULT_BOLD }
    private val lblPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.parseColor("#A3B1C8"); textAlign = Paint.Align.CENTER }

    override fun onDraw(canvas: Canvas) {
        super.onDraw(canvas)
        val d = resources.displayMetrics.density
        val size = minOf(width, height).toFloat()
        val stroke = (if (isMaterialStyle) 6.5f else 5.2f) * d
        val ox = (width - size) * 0.5f; val oy = (height - size) * 0.5f
        val rect = RectF(ox + stroke, oy + stroke, ox + size - stroke, oy + size - stroke)

        trackPaint.strokeWidth = stroke
        arcPaint.strokeWidth = stroke
        arcPaint.color = accentColor

        canvas.drawArc(rect, 0f, 360f, false, trackPaint)
        if (animatedPercent >= 0f) {
            canvas.drawArc(rect, -90f, animatedPercent.coerceIn(0f, 100f) * 3.6f, false, arcPaint)
        }
        valPaint.textSize = size * (if (isMaterialStyle) 0.26f else 0.23f)
        lblPaint.textSize = size * 0.16f
        val txt = if (percent >= 0) "$percent$suffix" else "--"
        canvas.drawText(txt, width * 0.5f, height * 0.5f + valPaint.textSize * 0.12f, valPaint)
        canvas.drawText(label, width * 0.5f, height * 0.5f + valPaint.textSize * 0.88f, lblPaint)
    }
}
