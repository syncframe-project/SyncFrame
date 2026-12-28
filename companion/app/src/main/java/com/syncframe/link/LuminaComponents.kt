package com.syncframe.link

import android.animation.ValueAnimator
import android.content.Context
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.LinearGradient
import android.graphics.Paint
import android.graphics.Path
import android.graphics.RectF
import android.graphics.Shader
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.os.Handler
import android.os.Looper
import android.view.Gravity
import android.view.MotionEvent
import android.view.View
import android.view.animation.DecelerateInterpolator
import android.widget.LinearLayout
import android.widget.TextView
import kotlin.math.abs
import kotlin.math.sin

/**
 * Crisp Canvas-drawn Vector Icon View (Zero blurry bitmaps, zero inconsistent OS emojis!).
 */
class LuminaVectorIcon(
    ctx: Context,
    private var iconName: String,
    initialTint: Int = Color.WHITE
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
        if (iconName != name) {
            iconName = name
            invalidate()
        }
    }

    override fun onDraw(canvas: Canvas) {
        super.onDraw(canvas)
        val w = width.toFloat()
        val h = height.toFloat()
        if (w <= 4f || h <= 4f) return
        val s = minOf(w, h)
        val ox = (w - s) * 0.5f
        val oy = (h - s) * 0.5f
        val u = s / 24f
        strokePaint.strokeWidth = maxOf(1.9f * resources.displayMetrics.density, u * 1.95f)

        fun px(v: Float) = ox + v * u
        fun py(v: Float) = oy + v * u

        when (iconName) {
            "home" -> {
                val p = Path().apply {
                    moveTo(px(3.5f), py(11f)); lineTo(px(12f), py(4f)); lineTo(px(20.5f), py(11f))
                    moveTo(px(6f), py(10f)); lineTo(px(6f), py(19.5f)); lineTo(px(18f), py(19.5f)); lineTo(px(18f), py(10f))
                }
                canvas.drawPath(p, strokePaint)
            }
            "shield" -> {
                val p = Path().apply {
                    moveTo(px(12f), py(3.2f)); lineTo(px(19.2f), py(6.2f)); lineTo(px(19.2f), py(12.2f))
                    quadTo(px(19.2f), py(17.8f), px(12f), py(21f))
                    quadTo(px(4.8f), py(17.8f), px(4.8f), py(12.2f))
                    lineTo(px(4.8f), py(6.2f)); close()
                }
                canvas.drawPath(p, strokePaint)
            }
            "settings" -> {
                canvas.drawCircle(px(12f), py(12f), 3.4f * u, strokePaint)
                for (deg in 0 until 360 step 45) {
                    val rad = Math.toRadians(deg.toDouble())
                    val cos = kotlin.math.cos(rad).toFloat()
                    val sinv = kotlin.math.sin(rad).toFloat()
                    canvas.drawLine(px(12f + cos * 6.2f), py(12f + sinv * 6.2f), px(12f + cos * 8.8f), py(12f + sinv * 8.8f), strokePaint)
                }
            }
            "magic" -> {
                val p = Path().apply {
                    moveTo(px(12f), py(3f)); lineTo(px(14.2f), py(9.8f)); lineTo(px(21f), py(12f))
                    lineTo(px(14.2f), py(14.2f)); lineTo(px(12f), py(21f)); lineTo(px(9.8f), py(14.2f))
                    lineTo(px(3f), py(12f)); lineTo(px(9.8f), py(9.8f)); close()
                }
                canvas.drawPath(p, strokePaint)
            }
            "lock" -> {
                canvas.drawRoundRect(RectF(px(5.2f), py(10.5f), px(18.8f), py(20.2f)), 3f * u, 3f * u, strokePaint)
                val arc = Path().apply {
                    moveTo(px(8.2f), py(10.5f)); lineTo(px(8.2f), py(7.8f))
                    quadTo(px(8.2f), py(4f), px(12f), py(4f))
                    quadTo(px(15.8f), py(4f), px(15.8f), py(7.8f))
                    lineTo(px(15.8f), py(10.5f))
                }
                canvas.drawPath(arc, strokePaint)
            }
            "eye" -> {
                val p = Path().apply {
                    moveTo(px(2.8f), py(12f))
                    quadTo(px(12f), py(4.5f), px(21.2f), py(12f))
                    quadTo(px(12f), py(19.5f), px(2.8f), py(12f))
                }
                canvas.drawPath(p, strokePaint)
                canvas.drawCircle(px(12f), py(12f), 2.7f * u, fillPaint)
            }
            "scan" -> {
                val p = Path().apply {
                    moveTo(px(4f), py(8f)); lineTo(px(4f), py(4.5f)); lineTo(px(8f), py(4.5f))
                    moveTo(px(16f), py(4.5f)); lineTo(px(20f), py(4.5f)); lineTo(px(20f), py(8f))
                    moveTo(px(20f), py(16f)); lineTo(px(20f), py(19.5f)); lineTo(px(16f), py(19.5f))
                    moveTo(px(8f), py(19.5f)); lineTo(px(4f), py(19.5f)); lineTo(px(4f), py(16f))
                    moveTo(px(5.5f), py(12f)); lineTo(px(18.5f), py(12f))
                }
                canvas.drawPath(p, strokePaint)
            }
            "sync" -> {
                val r = RectF(px(5f), py(5f), px(19f), py(19f))
                canvas.drawArc(r, -150f, 125f, false, strokePaint)
                canvas.drawArc(r, 30f, 125f, false, strokePaint)
                canvas.drawCircle(px(18.2f), py(8.6f), 1.6f * u, fillPaint)
                canvas.drawCircle(px(5.8f), py(15.4f), 1.6f * u, fillPaint)
            }
            "clip" -> {
                canvas.drawRoundRect(RectF(px(5.5f), py(5.5f), px(18.5f), py(20.5f)), 2.8f * u, 2.8f * u, strokePaint)
                canvas.drawRoundRect(RectF(px(8.8f), py(3.2f), px(15.2f), py(7.2f)), 1.6f * u, 1.6f * u, strokePaint)
                canvas.drawLine(px(8.8f), py(12f), px(15.2f), py(12f), strokePaint)
                canvas.drawLine(px(8.8f), py(15.6f), px(13.5f), py(15.6f), strokePaint)
            }
            "target" -> {
                canvas.drawCircle(px(12f), py(12f), 7.8f * u, strokePaint)
                canvas.drawCircle(px(12f), py(12f), 3.6f * u, strokePaint)
                canvas.drawCircle(px(12f), py(12f), 1.4f * u, fillPaint)
            }
            "power" -> {
                val r = RectF(px(5.5f), py(6f), px(18.5f), py(19f))
                canvas.drawArc(r, -55f, 290f, false, strokePaint)
                canvas.drawLine(px(12f), py(3.5f), px(12f), py(11.2f), strokePaint)
            }
            else -> {
                canvas.drawCircle(px(12f), py(12f), 6.5f * u, strokePaint)
            }
        }
    }
}

/**
 * Modern Spring-Animated Lumina Toggle Switch (Replaces legacy stock Android Switch!).
 */
class LuminaToggleSwitch(
    ctx: Context,
    initialChecked: Boolean = false,
    accentHex: Int = Color.parseColor("#38BDF8")
) : View(ctx) {
    var accentColor: Int = accentHex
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
        setOnClickListener { setChecked(!_checked, notify = true) }
    }

    fun setCheckedSilently(checked: Boolean) {
        if (_checked == checked) return
        setChecked(checked, notify = false)
    }

    fun setChecked(checked: Boolean, notify: Boolean) {
        _checked = checked
        animator?.cancel()
        val target = if (checked) 1f else 0f
        animator = ValueAnimator.ofFloat(animProgress, target).apply {
            duration = 190L
            interpolator = DecelerateInterpolator()
            addUpdateListener {
                animProgress = it.animatedValue as Float
                invalidate()
            }
            start()
        }
        if (notify) onCheckedChanged?.invoke(checked)
    }

    override fun onMeasure(widthMeasureSpec: Int, heightMeasureSpec: Int) {
        val d = resources.displayMetrics.density
        setMeasuredDimension((50f * d).toInt(), (28f * d).toInt())
    }

    override fun onDraw(canvas: Canvas) {
        super.onDraw(canvas)
        val w = width.toFloat()
        val h = height.toFloat()
        val r = h * 0.5f
        val d = resources.displayMetrics.density

        // Interpolate track color from smoked obsidian glass to vibrant chromatic accent
        val offR = 38; val offG = 42; val offB = 56
        val onR = Color.red(accentColor); val onG = Color.green(accentColor); val onB = Color.blue(accentColor)
        val cr = (offR + (onR - offR) * animProgress).toInt()
        val cg = (offG + (onG - offG) * animProgress).toInt()
        val cb = (offB + (onB - offB) * animProgress).toInt()
        trackPaint.color = Color.argb((195 + 60 * animProgress).toInt(), cr, cg, cb)

        val rect = RectF(1f * d, 1f * d, w - 1f * d, h - 1f * d)
        canvas.drawRoundRect(rect, r, r, trackPaint)

        borderPaint.strokeWidth = 1f * d
        borderPaint.color = Color.argb((75 + 65 * animProgress).toInt(), 255, 255, 255)
        canvas.drawRoundRect(rect, r, r, borderPaint)

        val pad = 4f * d
        val thumbR = (h - pad * 2f) * 0.5f
        val cx = pad + thumbR + (w - (pad + thumbR) * 2f) * animProgress
        thumbPaint.color = if (animProgress > 0.5f) Color.parseColor("#050812") else Color.WHITE
        canvas.drawCircle(cx, h * 0.5f, thumbR, thumbPaint)
    }
}

/**
 * Sleek Custom Lumina Pill SeekBar (Replaces legacy stock SeekBar!).
 */
class LuminaSeekBar(ctx: Context, accentHex: Int = Color.parseColor("#38BDF8")) : View(ctx) {
    var accentColor: Int = accentHex
        set(value) { field = value; invalidate() }

    var max: Int = 1000
    var progress: Int = 0
        set(value) {
            field = value.coerceIn(0, max)
            invalidate()
        }

    var onSeekStart: (() -> Unit)? = null
    var onSeekChanged: ((Int, Boolean) -> Unit)? = null
    var onSeekCommit: ((Int) -> Unit)? = null

    private var dragging: Boolean = false
    private val trackPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.parseColor("#2AFFFFFF") }
    private val fillPaint = Paint(Paint.ANTI_ALIAS_FLAG)
    private val thumbPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.WHITE }

    override fun onMeasure(widthMeasureSpec: Int, heightMeasureSpec: Int) {
        val w = MeasureSpec.getSize(widthMeasureSpec)
        val h = (26f * resources.displayMetrics.density).toInt()
        setMeasuredDimension(w, h)
    }

    override fun onTouchEvent(event: MotionEvent): Boolean {
        val d = resources.displayMetrics.density
        val pad = 10f * d
        val usable = (width - pad * 2f).coerceAtLeast(1f)
        val ratio = ((event.x - pad) / usable).coerceIn(0f, 1f)
        val newProg = (ratio * max).toInt()
        when (event.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                parent?.requestDisallowInterceptTouchEvent(true)
                dragging = true
                onSeekStart?.invoke()
                progress = newProg
                onSeekChanged?.invoke(newProg, true)
                return true
            }
            MotionEvent.ACTION_MOVE -> {
                progress = newProg
                onSeekChanged?.invoke(newProg, true)
                return true
            }
            MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> {
                dragging = false
                progress = newProg
                onSeekCommit?.invoke(newProg)
                invalidate()
                return true
            }
        }
        return super.onTouchEvent(event)
    }

    override fun onDraw(canvas: Canvas) {
        super.onDraw(canvas)
        val d = resources.displayMetrics.density
        val pad = 10f * d
        val cy = height * 0.5f
        val trackH = if (dragging) 5.5f * d else 4f * d
        val usable = (width - pad * 2f).coerceAtLeast(1f)
        val ratio = if (max > 0) progress.toFloat() / max.toFloat() else 0f
        val fillX = pad + usable * ratio

        canvas.drawRoundRect(RectF(pad, cy - trackH * 0.5f, width - pad, cy + trackH * 0.5f), trackH, trackH, trackPaint)
        fillPaint.color = accentColor
        canvas.drawRoundRect(RectF(pad, cy - trackH * 0.5f, fillX, cy + trackH * 0.5f), trackH, trackH, fillPaint)

        val thumbR = if (dragging) 7.5f * d else 5.5f * d
        thumbPaint.color = Color.WHITE
        canvas.drawCircle(fillX, cy, thumbR, thumbPaint)
    }
}

/**
 * Animated 5-Bar Chromatic Audio Spectrum View (Live on Hero Music Card when playing!).
 */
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
            phase += 0.32
            invalidate()
            handler.postDelayed(this, 65L)
        }
    }

    fun setPlaying(playing: Boolean) {
        if (active == playing) return
        active = playing
        handler.removeCallbacks(ticker)
        if (playing) handler.post(ticker)
        invalidate()
    }

    override fun onDetachedFromWindow() {
        super.onDetachedFromWindow()
        handler.removeCallbacks(ticker)
    }

    override fun onDraw(canvas: Canvas) {
        super.onDraw(canvas)
        val w = width.toFloat()
        val h = height.toFloat()
        if (w <= 0f || h <= 0f) return
        val bars = 5
        val gap = w * 0.11f
        val barW = (w - gap * (bars - 1)) / bars
        for (i in 0 until bars) {
            val frac = if (active) (0.28 + 0.72 * abs(sin(phase * (0.9 + i * 0.22) + i * 1.1))).toFloat() else 0.22f
            val bh = maxOf(barW, h * frac)
            val left = i * (barW + gap)
            canvas.drawRoundRect(RectF(left, h - bh, left + barW, h), barW * 0.5f, barW * 0.5f, paint)
        }
    }
}

/**
 * Modern Circular Ring Gauge for Live PC RAM % & Battery % Telemetry!
 */
class LuminaRingGauge(ctx: Context, private val label: String, accentHex: Int = Color.parseColor("#38BDF8")) : View(ctx) {
    var accentColor: Int = accentHex
        set(value) { field = value; invalidate() }
    var percent: Int = -1
        set(value) { field = value; invalidate() }
    var suffix: String = "%"

    private val trackPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { style = Paint.Style.STROKE; color = Color.parseColor("#24FFFFFF") }
    private val arcPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { style = Paint.Style.STROKE; strokeCap = Paint.Cap.ROUND }
    private val valPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.WHITE; textAlign = Paint.Align.CENTER; typeface = Typeface.DEFAULT_BOLD }
    private val lblPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.parseColor("#9DA8BD"); textAlign = Paint.Align.CENTER }

    override fun onDraw(canvas: Canvas) {
        super.onDraw(canvas)
        val d = resources.displayMetrics.density
        val size = minOf(width, height).toFloat()
        val stroke = 5.5f * d
        val ox = (width - size) * 0.5f
        val oy = (height - size) * 0.5f
        val rect = RectF(ox + stroke, oy + stroke, ox + size - stroke, oy + size - stroke)

        trackPaint.strokeWidth = stroke
        arcPaint.strokeWidth = stroke
        arcPaint.color = accentColor

        canvas.drawArc(rect, 0f, 360f, false, trackPaint)
        val p = percent.coerceIn(0, 100)
        if (percent >= 0) {
            canvas.drawArc(rect, -90f, (p * 3.6f), false, arcPaint)
        }
        valPaint.textSize = size * 0.24f
        lblPaint.textSize = size * 0.16f
        val txt = if (percent >= 0) "$p$suffix" else "--"
        canvas.drawText(txt, width * 0.5f, height * 0.5f + valPaint.textSize * 0.12f, valPaint)
        canvas.drawText(label, width * 0.5f, height * 0.5f + valPaint.textSize * 0.85f, lblPaint)
    }
}

/**
 * Lumina v3 Glass & Material 3 Card Factory with Specular Top Rim Highlight.
 */
object LuminaCardFactory {
    fun buildCardBackground(ctx: Context, accent: Int, isMaterial: Boolean, radiusDp: Float = 24f): GradientDrawable {
        val d = ctx.resources.displayMetrics.density
        val r = Color.red(accent); val g = Color.green(accent); val b = Color.blue(accent)
        return if (isMaterial) {
            GradientDrawable().apply {
                cornerRadius = radiusDp * d
                setColor(Color.parseColor("#181A24"))
                setStroke((1.1f * d).toInt(), Color.argb(85, r, g, b))
            }
        } else {
            GradientDrawable(
                GradientDrawable.Orientation.TL_BR,
                intArrayOf(
                    Color.argb(36, r, g, b),
                    Color.parseColor("#16FFFFFF"),
                    Color.parseColor("#12090C14")
                )
            ).apply {
                cornerRadius = radiusDp * d
                setStroke((1.0f * d).toInt(), Color.argb(72, 255, 255, 255))
            }
        }
    }

    fun buildFloatingDockBackground(ctx: Context, accent: Int, isMaterial: Boolean): GradientDrawable {
        val d = ctx.resources.displayMetrics.density
        val r = Color.red(accent); val g = Color.green(accent); val b = Color.blue(accent)
        return GradientDrawable().apply {
            cornerRadius = 32f * d
            setColor(if (isMaterial) Color.parseColor("#F0191C28") else Color.parseColor("#E60B0E16"))
            setStroke((1.1f * d).toInt(), if (isMaterial) Color.argb(110, r, g, b) else Color.parseColor("#3EFFFFFF"))
        }
    }
}
