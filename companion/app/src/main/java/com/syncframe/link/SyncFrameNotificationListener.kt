package com.syncframe.link

import android.app.Notification
import android.app.RemoteInput
import android.content.Intent
import android.os.Bundle
import android.service.notification.NotificationListenerService
import android.service.notification.StatusBarNotification
import org.json.JSONArray
import org.json.JSONObject

class SyncFrameNotificationListener : NotificationListenerService() {
    companion object {
        @Volatile var isBound: Boolean = false
        @Volatile var instance: SyncFrameNotificationListener? = null
        @Volatile var onChangedCallback: (() -> Unit)? = null

        fun dismissByKey(key: String): Boolean {
            val svc = instance ?: return false
            return try {
                svc.cancelNotification(key)
                true
            } catch (_: Throwable) {
                false
            }
        }

        fun replyByKey(key: String, replyText: String): Boolean {
            val svc = instance ?: return false
            if (key.isBlank() || replyText.isBlank()) return false
            return try {
                val active = svc.activeNotifications ?: return false
                val target = active.firstOrNull { it.key == key } ?: return false
                val actions = target.notification?.actions ?: return false
                for (act in actions) {
                    val inputs = act.remoteInputs ?: continue
                    if (inputs.isEmpty() || act.actionIntent == null) continue
                    val fillIntent = Intent()
                    val bundle = Bundle()
                    for (ri in inputs) {
                        bundle.putCharSequence(ri.resultKey, replyText)
                    }
                    RemoteInput.addResultsToIntent(inputs, fillIntent, bundle)
                    act.actionIntent.send(svc, 0, fillIntent)
                    return true
                }
                false
            } catch (_: Throwable) {
                false
            }
        }

        fun collectActiveNotificationsJson(): JSONArray {
            val arr = JSONArray()
            val svc = instance ?: return arr
            try {
                val pm = svc.packageManager
                val list = svc.activeNotifications ?: return arr
                val seen = HashSet<String>()
                for (sbn in list) {
                    val pkg = sbn.packageName ?: continue
                    if (pkg == svc.packageName || pkg == "com.syncframe.link" || pkg == "com.genymobile.scrcpy" || pkg == "android" || pkg == "com.android.systemui") continue
                    val n = sbn.notification ?: continue
                    val extras = n.extras ?: continue
                    val title = extras.getCharSequence(Notification.EXTRA_TITLE)?.toString()?.trim() ?: ""
                    val text = extras.getCharSequence(Notification.EXTRA_TEXT)?.toString()?.trim()
                        ?: extras.getCharSequence(Notification.EXTRA_BIG_TEXT)?.toString()?.trim() ?: ""
                    if (title.isEmpty() && text.isEmpty()) continue
                    val sig = "$pkg|$title|$text"
                    if (!seen.add(sig)) continue

                    var canReply = false
                    val actions = n.actions
                    if (actions != null) {
                        for (a in actions) {
                            if (a.remoteInputs != null && a.remoteInputs.isNotEmpty() && a.actionIntent != null) {
                                canReply = true
                                break
                            }
                        }
                    }

                    val progMax = extras.getInt(Notification.EXTRA_PROGRESS_MAX, 0)
                    val progCur = extras.getInt(Notification.EXTRA_PROGRESS, 0)
                    val usesChrono = extras.getBoolean(Notification.EXTRA_SHOW_CHRONOMETER, false)
                    val isOngoing = (n.flags and Notification.FLAG_ONGOING_EVENT) != 0
                    val isLive = (usesChrono || progMax > 0 || (isOngoing && n.category in listOf(
                        Notification.CATEGORY_NAVIGATION,
                        Notification.CATEGORY_PROGRESS,
                        Notification.CATEGORY_CALL,
                        "stopwatch",
                        Notification.CATEGORY_ALARM
                    )))

                    val appLabel = try {
                        val ai = pm.getApplicationInfo(pkg, 0)
                        pm.getApplicationLabel(ai)?.toString() ?: pkg
                    } catch (_: Throwable) { pkg }

                    arr.put(JSONObject().apply {
                        put("key", sbn.key ?: "")
                        put("pkg", pkg)
                        put("app", appLabel)
                        put("title", title)
                        put("text", text)
                        put("can_reply", canReply)
                        put("is_live", isLive)
                        put("prog", progCur)
                        put("max", progMax)
                    })
                    if (arr.length() >= 20) break
                }
            } catch (_: Throwable) {}
            return arr
        }
    }

    override fun onListenerConnected() {
        super.onListenerConnected()
        instance = this
        isBound = true
        onChangedCallback?.invoke()
    }

    override fun onListenerDisconnected() {
        isBound = false
        instance = null
        super.onListenerDisconnected()
    }

    override fun onNotificationPosted(sbn: StatusBarNotification?) {
        onChangedCallback?.invoke()
    }

    override fun onNotificationRemoved(sbn: StatusBarNotification?) {
        onChangedCallback?.invoke()
    }
}
