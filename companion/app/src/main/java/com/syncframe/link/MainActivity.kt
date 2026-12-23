package com.syncframe.link

import android.app.Activity
import android.content.ComponentName
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Color
import android.graphics.drawable.GradientDrawable
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.provider.Settings
import android.view.Gravity
import android.widget.Button
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.Switch
import android.widget.TextView

class MainActivity : Activity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)

        val root = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(52, 72, 52, 52)
            setBackgroundColor(Color.parseColor("#0A1020"))
        }

        val title = TextView(this).apply {
            text = "SyncFrame Link  v0.1.1"
            textSize = 24f
            setTextColor(Color.WHITE)
        }
        val sub = TextView(this).apply {
            text = if (SyncFrameLinkService.isConnected) "● Connected to SyncFrame Desktop" else "○ Waiting for SyncFrame PC (ADB reverse :27189)"
            textSize = 13f
            setTextColor(Color.parseColor(if (SyncFrameLinkService.isConnected) "#4ADE80" else "#38BDF8"))
            setPadding(0, 10, 0, 32)
        }
        root.addView(title)
        root.addView(sub)

        fun makeCard(): LinearLayout {
            val bg = GradientDrawable().apply {
                setColor(Color.parseColor("#141E36"))
                cornerRadius = 32f
                setStroke(2, Color.parseColor("#33FFFFFF"))
            }
            return LinearLayout(this).apply {
                orientation = LinearLayout.VERTICAL
                background = bg
                setPadding(36, 30, 36, 30)
                val lp = LinearLayout.LayoutParams(
                    LinearLayout.LayoutParams.MATCH_PARENT,
                    LinearLayout.LayoutParams.WRAP_CONTENT
                )
                lp.bottomMargin = 24
                layoutParams = lp
            }
        }

        // Card 1: Service Control
        val c1 = makeCard()
        val btnStart = Button(this).apply {
            text = "Start / Reconnect Companion Bridge"
            setTextColor(Color.parseColor("#08101A"))
            setBackgroundColor(Color.parseColor("#38BDF8"))
            setOnClickListener {
                val svc = Intent(this@MainActivity, SyncFrameLinkService::class.java)
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) startForegroundService(svc) else startService(svc)
                sub.text = "● Bridge Service Running — Listening for PC"
            }
        }
        c1.addView(btnStart)
        root.addView(c1)

        // Card 2: Privacy & App Drawer Visibility
        val c2 = makeCard()
        val swRow = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
        }
        val swLbl = TextView(this).apply {
            text = "Show Icon in Phone App Drawer"
            textSize = 15f
            setTextColor(Color.WHITE)
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        }
        val swDrawer = Switch(this).apply {
            isChecked = true
            setOnCheckedChangeListener { _, checked ->
                val state = if (checked) PackageManager.COMPONENT_ENABLED_STATE_ENABLED else PackageManager.COMPONENT_ENABLED_STATE_DISABLED
                packageManager.setComponentEnabledSetting(
                    ComponentName(this@MainActivity, MainActivity::class.java),
                    state,
                    PackageManager.DONT_KILL_APP
                )
            }
        }
        swRow.addView(swLbl)
        swRow.addView(swDrawer)
        c2.addView(swRow)
        root.addView(c2)

        // Card 3: Battery Optimization
        val c3 = makeCard()
        val btnBat = Button(this).apply {
            text = "Allow Unrestricted Background Execution"
            setTextColor(Color.WHITE)
            setBackgroundColor(Color.parseColor("#243456"))
            setOnClickListener {
                try {
                    val i = Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS)
                    i.data = Uri.parse("package:$packageName")
                    startActivity(i)
                } catch (_: Throwable) {
                    startActivity(Intent(Settings.ACTION_IGNORE_BATTERY_OPTIMIZATION_SETTINGS))
                }
            }
        }
        c3.addView(btnBat)
        root.addView(c3)

        val scroll = ScrollView(this)
        scroll.addView(root)
        setContentView(scroll)

        // Auto-start companion bridge when opened
        val svc = Intent(this, SyncFrameLinkService::class.java)
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) startForegroundService(svc) else startService(svc)
    }
}
