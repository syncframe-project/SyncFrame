package com.syncframe.link

import android.app.NotificationManager
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.os.Build

/**
 * Receives explicit ADB broadcasts from SyncFrame PC (`ACTION_PC_STOP` / `ACTION_CONNECT`)
 * so the companion service shuts down cleanly with 0% battery on Android 8..17 without
 * hitting background startService restrictions.
 */
class BridgeControlReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent?) {
        val action = intent?.action ?: return
        if (action == SyncFrameLinkService.ACTION_PC_STOP) {
            SyncFrameLinkService.stopFromPc(context)
            try {
                val nm = context.getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
                nm.cancel(101)
                nm.cancel(102)
            } catch (_: Throwable) {}
        } else if (action == SyncFrameLinkService.ACTION_CONNECT) {
            SyncFrameLinkService.isUserDisconnected = false
            val svc = Intent(context, SyncFrameLinkService::class.java).apply {
                this.action = SyncFrameLinkService.ACTION_CONNECT
            }
            try {
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) context.startForegroundService(svc)
                else context.startService(svc)
            } catch (_: Throwable) {}
        }
    }
}
