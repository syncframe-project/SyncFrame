package com.syncframe.link

import android.service.notification.NotificationListenerService
import android.service.notification.StatusBarNotification

/**
 * Lightweight NotificationListenerService enabling Android MediaSessionManager access
 * for Live SeekBar scrubbing and YouTube/Deezer/Spotify album artwork extraction.
 */
class SyncFrameNotificationListener : NotificationListenerService() {
    companion object {
        @Volatile var isBound: Boolean = false
    }

    override fun onListenerConnected() {
        super.onListenerConnected()
        isBound = true
    }

    override fun onListenerDisconnected() {
        isBound = false
        super.onListenerDisconnected()
    }

    override fun onNotificationPosted(sbn: StatusBarNotification?) {
        // Passive — keeps listener session bound cleanly without waking CPU
    }
}
