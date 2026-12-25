package com.syncframe.link

import android.app.NotificationManager
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.os.Build

/**
 * Receives explicit ADB broadcasts from SyncFrame PC (`ACTION_PC_STOP`, `ACTION_CONNECT`,
 * and `ACTION_INSTALL_STAGED_UPDATE`) so the companion shuts down with 0% battery or pops
 * an instant 1-tap in-place update notification when HyperOS blocks silent ADB install.
 */
class BridgeControlReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent?) {
        val action = intent?.action ?: return
        when (action) {
            SyncFrameLinkService.ACTION_PC_STOP -> {
                SyncFrameLinkService.stopFromPc(context)
                try {
                    val nm = context.getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
                    nm.cancel(101)
                    nm.cancel(102)
                } catch (_: Throwable) {}
            }
            SyncFrameLinkService.ACTION_CONNECT -> {
                SyncFrameLinkService.isUserDisconnected = false
                val svc = Intent(context, SyncFrameLinkService::class.java).apply {
                    this.action = SyncFrameLinkService.ACTION_CONNECT
                }
                try {
                    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) context.startForegroundService(svc)
                    else context.startService(svc)
                } catch (_: Throwable) {}
            }
            ApkUpdateHelper.ACTION_INSTALL_STAGED_UPDATE -> {
                val staged = ApkUpdateHelper.findStagedUpdateApk(context)
                val verHint = staged?.versionName ?: intent.getStringExtra("version") ?: ""
                ApkUpdateHelper.postUpdateReadyNotification(context, verHint)
                try { SyncFrameLinkService.onStateChanged?.invoke() } catch (_: Throwable) {}
            }
        }
    }
}
