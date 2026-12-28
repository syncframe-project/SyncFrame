package com.syncframe.link

import android.animation.ObjectAnimator
import android.animation.ValueAnimator
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.view.HapticFeedbackConstants
import android.view.MotionEvent
import android.view.View
import android.view.ViewGroup
import android.view.animation.DecelerateInterpolator
import android.widget.TextView
import androidx.dynamicanimation.animation.DynamicAnimation
import androidx.dynamicanimation.animation.SpringAnimation
import androidx.dynamicanimation.animation.SpringForce

/**
 * 120Hz Physics-Based Motion & Multi-Sensory Tactile Engine (`androidx.dynamicanimation`):
 * Provides tactile spring press feedback + haptics on EVERY interactive card/tile,
 * sliding dock indicator springs, staggered card entrance, breathing status dot & live action confirmations!
 */
object LuminaMotionKit {
    private val mainHandler = Handler(Looper.getMainLooper())

    fun performLightHaptic(v: View) {
        try {
            val code = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R)
                HapticFeedbackConstants.CONFIRM
            else
                HapticFeedbackConstants.VIRTUAL_KEY
            v.performHapticFeedback(code)
        } catch (_: Throwable) {}
    }

    fun performTickHaptic(v: View) {
        try {
            val code = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O_MR1)
                HapticFeedbackConstants.TEXT_HANDLE_MOVE
            else
                HapticFeedbackConstants.KEYBOARD_TAP
            v.performHapticFeedback(code)
        } catch (_: Throwable) {}
    }

    /**
     * Attaches physics-based Spring scale press + tactile haptic directly to a clickable View
     * without interfering with `setOnClickListener` or `RippleDrawable`!
     */
    fun attachPhysicsPress(view: View, pressScale: Float = 0.94f) {
        view.isClickable = true
        view.setOnTouchListener { v, ev ->
            when (ev.actionMasked) {
                MotionEvent.ACTION_DOWN -> {
                    animateSpringScale(v, pressScale, SpringForce.STIFFNESS_MEDIUM, SpringForce.DAMPING_RATIO_NO_BOUNCY)
                }
                MotionEvent.ACTION_UP -> {
                    performLightHaptic(v)
                    animateSpringScale(v, 1.0f, SpringForce.STIFFNESS_LOW, SpringForce.DAMPING_RATIO_LOW_BOUNCY)
                }
                MotionEvent.ACTION_CANCEL -> {
                    animateSpringScale(v, 1.0f, SpringForce.STIFFNESS_MEDIUM, SpringForce.DAMPING_RATIO_NO_BOUNCY)
                }
            }
            false
        }
    }

    fun animateSpringScale(view: View, target: Float, stiffness: Float, damping: Float) {
        val sx = SpringAnimation(view, DynamicAnimation.SCALE_X, target).apply {
            spring.stiffness = stiffness
            spring.dampingRatio = damping
        }
        val sy = SpringAnimation(view, DynamicAnimation.SCALE_Y, target).apply {
            spring.stiffness = stiffness
            spring.dampingRatio = damping
        }
        sx.start()
        sy.start()
    }

    fun animateSlidingPill(pill: View, targetX: Float) {
        SpringAnimation(pill, DynamicAnimation.TRANSLATION_X, targetX).apply {
            spring.stiffness = 420f
            spring.dampingRatio = 0.78f
            start()
        }
    }

    fun animateStaggeredEntrance(container: ViewGroup) {
        val d = container.resources.displayMetrics.density
        for (i in 0 until container.childCount) {
            val child = container.getChildAt(i)
            if (child.visibility != View.VISIBLE) continue
            child.alpha = 0f
            child.translationY = 18f * d
            child.animate()
                .alpha(1f)
                .translationY(0f)
                .setStartDelay((i * 42L).coerceAtMost(240L))
                .setDuration(260L)
                .setInterpolator(DecelerateInterpolator(1.6f))
                .start()
        }
    }

    fun animatePaneSwitch(incoming: View, slideFromRight: Boolean) {
        val d = incoming.resources.displayMetrics.density
        incoming.visibility = View.VISIBLE
        incoming.alpha = 0f
        incoming.translationX = (if (slideFromRight) 22f else -22f) * d
        incoming.animate()
            .alpha(1f)
            .translationX(0f)
            .setDuration(220L)
            .setInterpolator(DecelerateInterpolator(1.5f))
            .start()
    }

    fun startBreathingPulse(dot: View): ObjectAnimator {
        return ObjectAnimator.ofFloat(dot, View.ALPHA, 1.0f, 0.38f, 1.0f).apply {
            duration = 1900L
            repeatCount = ValueAnimator.INFINITE
            start()
        }
    }

    fun flashTileConfirmation(
        icon: LuminaVectorIcon,
        label: TextView,
        originalIconName: String,
        originalLabel: String,
        originalTint: Int,
        confirmLabel: String,
        confirmColor: Int,
        spinInsteadOfCheck: Boolean = false
    ) {
        if (spinInsteadOfCheck) {
            icon.animate().rotationBy(360f).setDuration(460L).setInterpolator(DecelerateInterpolator()).start()
        } else {
            icon.setIcon("check_done")
            icon.tintColor = confirmColor
        }
        label.text = confirmLabel
        label.setTextColor(confirmColor)
        mainHandler.postDelayed({
            icon.setIcon(originalIconName)
            icon.tintColor = originalTint
            label.text = originalLabel
            label.setTextColor(android.graphics.Color.parseColor("#F8FAFC"))
        }, 1250L)
    }
}
