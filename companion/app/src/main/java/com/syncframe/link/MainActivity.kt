package com.syncframe.link

import android.Manifest
import android.app.Activity
import android.appwidget.AppWidgetHost
import android.appwidget.AppWidgetManager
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
import android.view.View
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.Switch
import android.widget.TextView

class MainActivity : Activity() {

    private lateinit var statusDot: View
    private lateinit var statusPillTxt: TextView
    private lateinit var statusPillBox: LinearLayout
    private lateinit var telemetryTxt: TextView
    private lateinit var primaryActionBtn: TextView
    private lateinit var overlayPermBadge: TextView
    private lateinit var widPermBadge: TextView
    private lateinit var mediaPermBadge: TextView
    private lateinit var batPermBadge: TextView
    private lateinit var syncNowBtn: TextView

    private fun dp(v: Int): Int = (v * resources.displayMetrics.density).toInt()

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)

        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            if (checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) {
                requestPermissions(arrayOf(Manifest.permission.POST_NOTIFICATIONS), 201)
            }
        }

        val pageBg = GradientDrawable(
            GradientDrawable.Orientation.TL_BR,
            intArrayOf(Color.parseColor("#060A14"), Color.parseColor("#0C1528"), Color.parseColor("#080D1B"))
        )

        val root = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            background = pageBg
            setPadding(dp(20), dp(38), dp(20), dp(28))
        }

        // ==================== HERO HEADER (LUMINA FRAME) ====================
        val heroBg = GradientDrawable(
            GradientDrawable.Orientation.TL_BR,
            intArrayOf(Color.parseColor("#182542"), Color.parseColor("#0F182D"))
        ).apply {
            cornerRadius = dp(26).toFloat()
            setStroke(dp(1), Color.parseColor("#38FFFFFF"))
        }

        val hero = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            background = heroBg
            setPadding(dp(20), dp(20), dp(20), dp(18))
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply { bottomMargin = dp(18) }
        }

        val brandRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
        }

        val logoWrap = LinearLayout(this).apply {
            gravity = Gravity.CENTER
            background = GradientDrawable().apply {
                setColor(Color.parseColor("#182B49"))
                cornerRadius = dp(16).toFloat()
                setStroke(dp(1), Color.parseColor("#5538BDF8"))
            }
            layoutParams = LinearLayout.LayoutParams(dp(54), dp(54)).apply { marginEnd = dp(14) }
            addView(ImageView(this@MainActivity).apply {
                setImageResource(R.drawable.ic_syncframe_logo)
                layoutParams = LinearLayout.LayoutParams(dp(40), dp(40))
            })
        }
        brandRow.addView(logoWrap)

        val titleCol = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        }
        titleCol.addView(TextView(this).apply {
            text = "SyncFrame Link"
            textSize = 21f
            setTypeface(null, Typeface.BOLD)
            setTextColor(Color.WHITE)
        })
        titleCol.addView(TextView(this).apply {
            text = "Lumina Frame Companion • v0.2.0"
            textSize = 12f
            setTextColor(Color.parseColor("#94A3B8"))
        })
        brandRow.addView(titleCol)
        hero.addView(brandRow)

        // Status Pill
        statusDot = View(this).apply {
            layoutParams = LinearLayout.LayoutParams(dp(9), dp(9)).apply { marginEnd = dp(8) }
        }
        statusPillTxt = TextView(this).apply {
            textSize = 12.5f
            setTypeface(null, Typeface.BOLD)
        }
        statusPillBox = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(dp(12), dp(7), dp(14), dp(7))
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.WRAP_CONTENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            ).apply {
                topMargin = dp(15)
                bottomMargin = dp(8)
            }
            addView(statusDot)
            addView(statusPillTxt)
        }
        hero.addView(statusPillBox)

        // Live Session Telemetry Line (Battery + Widgets + Media)
        telemetryTxt = TextView(this).apply {
            textSize = 11.5f
            setTextColor(Color.parseColor("#B8CBD5E1"))
            setPadding(dp(2), 0, dp(2), dp(14))
        }
        hero.addView(telemetryTxt)

        // Primary Safe Disconnect / Connect Pill Button
        primaryActionBtn = TextView(this).apply {
            gravity = Gravity.CENTER
            textSize = 14f
            setTypeface(null, Typeface.BOLD)
            setPadding(dp(16), dp(13), dp(16), dp(13))
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                LinearLayout.LayoutParams.WRAP_CONTENT
            )
            setOnClickListener {
                if (SyncFrameLinkService.isConnected) {
                    val i = Intent(this@MainActivity, SyncFrameLinkService::class.java).apply {
                        action = SyncFrameLinkService.ACTION_DISCONNECT
                    }
                    startService(i)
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
                root.postDelayed({ refreshUiState() }, 350)
            }
        }
        hero.addView(primaryActionBtn)
        root.addView(hero)

        // ==================== SECTION 1: PERMISSIONS (ALL 4 CRITICAL GRANTS) ====================
        root.addView(makeSectionHeader("LIVE WIDGETS, MEDIA & PERMISSIONS"))

        val permCard = makeGlassCard()

        overlayPermBadge = makeStatusChip()
        permCard.addView(makeActionRow(
            "Display Over Other Apps (Live Widgets)",
            "Required by Android to render live Phone Widgets on DeX desktop",
            overlayPermBadge
        ) {
            try {
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.M) {
                    val i = Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, Uri.parse("package:$packageName"))
                    startActivity(i)
                }
            } catch (_: Throwable) {}
        })
        permCard.addView(makeDivider())

        widPermBadge = makeStatusChip()
        permCard.addView(makeActionRow(
            "Desktop Phone Widgets Binding",
            "Allows binding installed phone widgets directly to SyncFrame DeX",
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
            "Live SeekBar & Cover Art Access",
            "Enables YouTube/Deezer cover art, live seek bar & lyric-tap jump",
            mediaPermBadge
        ) {
            try { startActivity(Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS)) } catch (_: Throwable) {}
        })
        permCard.addView(makeDivider())

        batPermBadge = makeStatusChip()
        permCard.addView(makeActionRow(
            "Unrestricted Background Bridge",
            "Prevents Android from pausing the bridge while connected to PC",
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
        root.addView(permCard)

        // ==================== SECTION 2: QUICK ACTIONS & POWER ====================
        root.addView(makeSectionHeader("QUICK TOOLS & ZERO-BATTERY GUARD"))

        val toolsCard = makeGlassCard()
        syncNowBtn = TextView(this).apply {
            text = "↻  Sync Icons, Widgets & Live Media Now"
            gravity = Gravity.CENTER
            textSize = 13f
            setTypeface(null, Typeface.BOLD)
            setTextColor(Color.WHITE)
            setPadding(dp(14), dp(11), dp(14), dp(11))
            background = GradientDrawable().apply {
                cornerRadius = dp(14).toFloat()
                setColor(Color.parseColor("#2438BDF8"))
                setStroke(dp(1), Color.parseColor("#4438BDF8"))
            }
            setOnClickListener {
                if (SyncFrameLinkService.isConnected) {
                    val i = Intent(this@MainActivity, SyncFrameLinkService::class.java).apply {
                        action = SyncFrameLinkService.ACTION_SYNC_NOW
                    }
                    startService(i)
                    text = "✓  Synced with SyncFrame Desktop"
                    postDelayed({ text = "↻  Sync Icons, Widgets & Live Media Now" }, 1800)
                }
            }
        }
        toolsCard.addView(syncNowBtn)
        toolsCard.addView(TextView(this).apply {
            text = "⚡ Auto-Sleep Active: Service automatically stops 12s after PC disconnects so battery drain is 0%."
            textSize = 11.2f
            setTextColor(Color.parseColor("#94A3B8"))
            setPadding(dp(2), dp(10), dp(2), dp(2))
        })
        root.addView(toolsCard)

        // ==================== SECTION 3: SYSTEM & PRIVACY ====================
        root.addView(makeSectionHeader("SYSTEM & PRIVACY"))

        val privCard = makeGlassCard()
        val swRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(dp(4), dp(4), dp(4), dp(4))
        }
        val swTxtCol = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        }
        swTxtCol.addView(TextView(this).apply {
            text = "Show Icon in Phone App Drawer"
            textSize = 14f
            setTypeface(null, Typeface.BOLD)
            setTextColor(Color.WHITE)
        })
        swTxtCol.addView(TextView(this).apply {
            text = "Hide from launcher while keeping ADB bridge available"
            textSize = 11.5f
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
        privCard.addView(swRow)
        root.addView(privCard)

        root.addView(TextView(this).apply {
            text = "100% Local ADB Bridge • Zero Cloud • SyncFrame Lumina"
            textSize = 11f
            setTextColor(Color.parseColor("#64748B"))
            gravity = Gravity.CENTER
            setPadding(0, dp(8), 0, dp(8))
        })

        val scroll = ScrollView(this).apply {
            isFillViewport = true
            addView(root)
        }
        setContentView(scroll)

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
    }

    override fun onResume() {
        super.onResume()
        refreshUiState()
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
            if (lv >= 0) "🔋 $lv% • ${"%.1f".format(temp)}°C" else ""
        } catch (_: Throwable) { "" }
    }

    private fun refreshUiState() {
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
            conn -> "Connected to SyncFrame Desktop"
            discByUser -> "Disconnected Safely"
            else -> "Waiting for SyncFrame PC..."
        }
        statusPillTxt.setTextColor(Color.parseColor(if (conn) "#86EFAC" else (if (discByUser) "#FCA5A5" else "#7DD3FC")))

        val bat = readBatterySummary()
        val widCnt = SyncFrameLinkService.activeWidgetCount
        val med = SyncFrameLinkService.activeMediaTitle
        telemetryTxt.text = buildString {
            if (bat.isNotEmpty()) append(bat)
            if (conn) {
                append("  •  🧩 $widCnt widgets")
                if (med.isNotEmpty()) append("  •  ♪ ${med.take(22)}")
            }
        }

        syncNowBtn.alpha = if (conn) 1.0f else 0.45f

        if (conn) {
            primaryActionBtn.text = "Disconnect Safely from PC"
            primaryActionBtn.setTextColor(Color.parseColor("#FFE4E6"))
            primaryActionBtn.background = GradientDrawable().apply {
                cornerRadius = dp(16).toFloat()
                setColor(Color.parseColor("#88BE123C"))
                setStroke(dp(1), Color.parseColor("#AAFB7185"))
            }
        } else {
            primaryActionBtn.text = "Connect to SyncFrame Desktop"
            primaryActionBtn.setTextColor(Color.parseColor("#06101E"))
            primaryActionBtn.background = GradientDrawable().apply {
                cornerRadius = dp(16).toFloat()
                setColor(Color.parseColor("#38BDF8"))
            }
        }

        val hasOverlay = Build.VERSION.SDK_INT < Build.VERSION_CODES.M || Settings.canDrawOverlays(this)
        styleChip(overlayPermBadge, hasOverlay, if (hasOverlay) "Granted" else "Grant")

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
        styleChip(widPermBadge, hasWid, if (hasWid) "Granted" else "Grant")

        val enabledListeners = Settings.Secure.getString(contentResolver, "enabled_notification_listeners") ?: ""
        val hasMedia = enabledListeners.contains(packageName) || SyncFrameNotificationListener.isBound
        styleChip(mediaPermBadge, hasMedia, if (hasMedia) "Active" else "Enable")

        val pm = getSystemService(POWER_SERVICE) as PowerManager
        val hasBat = pm.isIgnoringBatteryOptimizations(packageName)
        styleChip(batPermBadge, hasBat, if (hasBat) "Optimal" else "Allow")
    }

    private fun makeSectionHeader(label: String): TextView = TextView(this).apply {
        text = label
        textSize = 11f
        setTypeface(null, Typeface.BOLD)
        letterSpacing = 0.08f
        setTextColor(Color.parseColor("#7DD3FC"))
        setPadding(dp(6), dp(2), dp(6), dp(8))
    }

    private fun makeGlassCard(): LinearLayout = LinearLayout(this).apply {
        orientation = LinearLayout.VERTICAL
        background = GradientDrawable().apply {
            setColor(Color.parseColor("#121C32"))
            cornerRadius = dp(22).toFloat()
            setStroke(dp(1), Color.parseColor("#2AFFFFFF"))
        }
        setPadding(dp(16), dp(14), dp(16), dp(14))
        layoutParams = LinearLayout.LayoutParams(
            LinearLayout.LayoutParams.MATCH_PARENT,
            LinearLayout.LayoutParams.WRAP_CONTENT
        ).apply { bottomMargin = dp(16) }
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
            setColor(Color.parseColor(if (ok) "#224ADE80" else "#24F59E0B"))
        }
    }

    private fun makeActionRow(title: String, sub: String, badge: TextView, onClick: () -> Unit): LinearLayout {
        return LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(dp(4), dp(4), dp(4), dp(4))
            setOnClickListener { onClick() }
            addView(LinearLayout(this@MainActivity).apply {
                orientation = LinearLayout.VERTICAL
                layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f).apply { marginEnd = dp(10) }
                addView(TextView(this@MainActivity).apply {
                    text = title
                    textSize = 13.8f
                    setTypeface(null, Typeface.BOLD)
                    setTextColor(Color.WHITE)
                })
                addView(TextView(this@MainActivity).apply {
                    text = sub
                    textSize = 11.2f
                    setTextColor(Color.parseColor("#94A3B8"))
                })
            })
            addView(badge)
        }
    }
}
