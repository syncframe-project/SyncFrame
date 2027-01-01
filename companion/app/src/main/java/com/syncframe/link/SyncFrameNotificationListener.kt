package com.syncframe.link

import android.app.Notification
import android.content.ComponentName
import android.content.Context
import android.media.AudioManager
import android.media.session.MediaController
import android.media.session.MediaSessionManager
import android.media.session.PlaybackState
import android.service.notification.NotificationListenerService
import android.service.notification.StatusBarNotification
import android.view.KeyEvent
import java.util.concurrent.CopyOnWriteArrayList

data class LiveNotifItem(
    val pkg: String,
    val title: String,
    val text: String,
    val timestamp: Long
)

data class LiveMediaInfo(
    val title: String = "",
    val artist: String = "",
    val isPlaying: Boolean = false
)

class SyncFrameNotificationListener : NotificationListenerService() {

    companion object {
        val recentNotifications = CopyOnWriteArrayList<LiveNotifItem>()
        @Volatile var isConnectedToSystem: Boolean = false
        @Volatile var activeInstance: SyncFrameNotificationListener? = null

        fun queryActiveMedia(context: Context): LiveMediaInfo {
            try {
                val msm = context.getSystemService(Context.MEDIA_SESSION_SERVICE) as? MediaSessionManager ?: return LiveMediaInfo()
                val comp = ComponentName(context, SyncFrameNotificationListener::class.java)
                val controllers: List<MediaController> = msm.getActiveSessions(comp)
                val active = controllers.firstOrNull { it.playbackState?.state == PlaybackState.STATE_PLAYING }
                    ?: controllers.firstOrNull()
                    ?: return LiveMediaInfo()
                val meta = active.metadata
                val title = meta?.getString(android.media.MediaMetadata.METADATA_KEY_TITLE) ?: ""
                val artist = meta?.getString(android.media.MediaMetadata.METADATA_KEY_ARTIST) ?: ""
                val playing = active.playbackState?.state == PlaybackState.STATE_PLAYING
                return LiveMediaInfo(title, artist, playing)
            } catch (_: Throwable) {
                return LiveMediaInfo()
            }
        }

        fun sendMediaAction(context: Context, action: String): Boolean {
            val keyCode = when (action.uppercase()) {
                "NEXT" -> KeyEvent.KEYCODE_MEDIA_NEXT
                "PREV" -> KeyEvent.KEYCODE_MEDIA_PREVIOUS
                else -> KeyEvent.KEYCODE_MEDIA_PLAY_PAUSE
            }
            return try {
                val am = context.getSystemService(Context.AUDIO_SERVICE) as? AudioManager ?: return false
                am.dispatchMediaKeyEvent(KeyEvent(KeyEvent.ACTION_DOWN, keyCode))
                am.dispatchMediaKeyEvent(KeyEvent(KeyEvent.ACTION_UP, keyCode))
                true
            } catch (_: Throwable) {
                false
            }
        }
    }

    override fun onListenerConnected() {
        super.onListenerConnected()
        isConnectedToSystem = true
        activeInstance = this
        refreshSnapshot()
    }

    override fun onListenerDisconnected() {
        super.onListenerDisconnected()
        isConnectedToSystem = false
        if (activeInstance == this) activeInstance = null
    }

    fun refreshSnapshot() {
        try {
            val active = activeNotifications ?: return
            recentNotifications.clear()
            for (sbn in active.sortedByDescending { it.postTime }.take(25)) {
                pushSbn(sbn, prepend = false)
            }
        } catch (_: Throwable) {}
    }

    override fun onNotificationPosted(sbn: StatusBarNotification?) {
        if (sbn != null) pushSbn(sbn, prepend = true)
    }

    private fun pushSbn(sbn: StatusBarNotification, prepend: Boolean) {
        if (sbn.packageName == packageName) return
        val extras = sbn.notification?.extras ?: return
        val title = extras.getCharSequence(Notification.EXTRA_TITLE)?.toString()?.trim().orEmpty()
        val text = extras.getCharSequence(Notification.EXTRA_TEXT)?.toString()?.trim().orEmpty()
        if (title.isEmpty() && text.isEmpty()) return
        val item = LiveNotifItem(sbn.packageName, title, text, sbn.postTime)
        if (prepend) {
            recentNotifications.add(0, item)
            while (recentNotifications.size > 25) recentNotifications.removeAt(recentNotifications.lastIndex)
        } else {
            recentNotifications.add(item)
        }
    }
}
