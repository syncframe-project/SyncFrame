package com.syncframe.link

import android.app.Notification
import android.app.RemoteInput
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.media.AudioManager
import android.media.MediaMetadata
import android.media.session.MediaController
import android.media.session.MediaSessionManager
import android.media.session.PlaybackState
import android.os.Bundle
import android.service.notification.NotificationListenerService
import android.service.notification.StatusBarNotification
import android.view.KeyEvent
import java.util.concurrent.CopyOnWriteArrayList

data class CapturedNotif(
    val key: String,
    val pkg: String,
    val title: String,
    val text: String,
    val canReply: Boolean,
    val timeMs: Long
)

data class LiveMediaInfo(
    val title: String = "",
    val artist: String = "",
    val isPlaying: Boolean = false
)

class SyncFrameNotificationListener : NotificationListenerService() {

    companion object {
        @Volatile var isConnectedToSystem: Boolean = false
        @Volatile var activeInstance: SyncFrameNotificationListener? = null
        val recentNotifications = CopyOnWriteArrayList<CapturedNotif>()

        fun queryActiveMedia(context: Context): LiveMediaInfo {
            return try {
                val msm = context.getSystemService(Context.MEDIA_SESSION_SERVICE) as? MediaSessionManager ?: return LiveMediaInfo()
                val comp = ComponentName(context, SyncFrameNotificationListener::class.java)
                val controllers: List<MediaController> = msm.getActiveSessions(comp)
                val active = controllers.firstOrNull { it.playbackState?.state == PlaybackState.STATE_PLAYING }
                    ?: controllers.firstOrNull()
                    ?: return LiveMediaInfo()
                val meta = active.metadata
                val title = meta?.getString(MediaMetadata.METADATA_KEY_TITLE) ?: ""
                val artist = meta?.getString(MediaMetadata.METADATA_KEY_ARTIST) ?: ""
                val playing = active.playbackState?.state == PlaybackState.STATE_PLAYING
                LiveMediaInfo(title, artist, playing)
            } catch (_: Throwable) {
                LiveMediaInfo()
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

        fun dismissByKey(key: String): Boolean {
            val inst = activeInstance ?: return false
            return try { inst.cancelNotification(key); inst.refreshSnapshot(); true } catch (_: Throwable) { false }
        }

        fun replyByKey(key: String, replyText: String): Boolean {
            val inst = activeInstance ?: return false
            if (replyText.isBlank()) return false
            return try {
                val sbn = inst.activeNotifications?.firstOrNull { it.key == key } ?: return false
                val actions = sbn.notification?.actions ?: return false
                for (act in actions) {
                    val inputs = act.remoteInputs ?: continue
                    if (inputs.isNotEmpty() && act.actionIntent != null) {
                        val intent = Intent()
                        val bundle = Bundle()
                        for (ri in inputs) bundle.putCharSequence(ri.resultKey, replyText)
                        RemoteInput.addResultsToIntent(inputs, intent, bundle)
                        act.actionIntent.send(inst, 0, intent)
                        return true
                    }
                }
                false
            } catch (_: Throwable) { false }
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
        if (activeInstance === this) activeInstance = null
    }

    override fun onNotificationPosted(sbn: StatusBarNotification?) {
        super.onNotificationPosted(sbn)
        refreshSnapshot()
    }

    override fun onNotificationRemoved(sbn: StatusBarNotification?) {
        super.onNotificationRemoved(sbn)
        refreshSnapshot()
    }

    fun refreshSnapshot() {
        try {
            val list = ArrayList<CapturedNotif>()
            val active = activeNotifications ?: return
            for (sbn in active) {
                if (sbn.packageName == packageName) continue
                val n = sbn.notification ?: continue
                if ((n.flags and Notification.FLAG_ONGOING_EVENT) != 0) continue
                val ex = n.extras ?: continue
                val title = ex.getCharSequence(Notification.EXTRA_TITLE)?.toString()?.trim().orEmpty()
                val text = ex.getCharSequence(Notification.EXTRA_TEXT)?.toString()?.trim()
                    ?: ex.getCharSequence(Notification.EXTRA_BIG_TEXT)?.toString()?.trim().orEmpty()
                if (title.isEmpty() && text.isEmpty()) continue
                val canReply = n.actions?.any { a -> a.remoteInputs?.isNotEmpty() == true } == true
                list.add(CapturedNotif(sbn.key, sbn.packageName ?: "", title, text, canReply, sbn.postTime))
            }
            list.sortByDescending { it.timeMs }
            recentNotifications.clear()
            recentNotifications.addAll(list.take(30))
        } catch (_: Throwable) {}
    }
}
