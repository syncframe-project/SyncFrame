package com.syncframe.link

import android.app.Activity
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.graphics.Color
import android.net.Uri
import android.os.Build
import android.os.Environment
import android.provider.Settings
import androidx.core.content.FileProvider
import java.io.File

data class StagedApkInfo(
    val file: File,
    val versionCode: Int,
    val versionName: String
)

object ApkUpdateHelper {
    const val ACTION_INSTALL_STAGED_UPDATE = "com.syncframe.link.ACTION_INSTALL_STAGED_UPDATE"
    const val EXTRA_TRIGGER_UPDATE = "trigger_in_place_update"
    private const val CH_UPDATE = "syncframe_link_updates"
    private const val NOTIF_ID_UPDATE = 103

    fun getCurrentVersionCode(context: Context): Int {
        return try {
            val pi = context.packageManager.getPackageInfo(context.packageName, 0)
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) pi.longVersionCode.toInt()
            else @Suppress("DEPRECATION") pi.versionCode
        } catch (_: Throwable) { 100 }
    }

    fun findStagedUpdateApk(context: Context): StagedApkInfo? {
        val currentVc = getCurrentVersionCode(context)
        val candidates = ArrayList<File>()
        val names = listOf("SyncFrameLink.apk", "SyncFrameLink2.apk")
        try {
            val extUpd = context.getExternalFilesDir("updates")
            if (extUpd != null) names.forEach { candidates.add(File(extUpd, it)) }
        } catch (_: Throwable) {}
        try {
            val privUpd = File(context.filesDir, "updates")
            names.forEach { candidates.add(File(privUpd, it)) }
        } catch (_: Throwable) {}
        try {
            @Suppress("DEPRECATION")
            val dl = Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_DOWNLOADS)
            if (dl != null) names.forEach { candidates.add(File(dl, it)) }
        } catch (_: Throwable) {}
        names.forEach { candidates.add(File("/storage/emulated/0/Download/$it")) }

        var best: StagedApkInfo? = null
        val seenPaths = HashSet<String>()
        for (f in candidates) {
            try {
                val canon = f.canonicalPath
                if (!seenPaths.add(canon)) continue
                if (!f.exists() || !f.isFile || !f.canRead() || f.length() < 16384L) continue
                @Suppress("DEPRECATION")
                val info = context.packageManager.getPackageArchiveInfo(f.absolutePath, 0) ?: continue
                if (info.packageName != context.packageName) continue
                val vc = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) info.longVersionCode.toInt()
                else @Suppress("DEPRECATION") info.versionCode
                if (vc > currentVc) {
                    val vn = info.versionName ?: "v$vc"
                    if (best == null || vc > best.versionCode) {
                        best = StagedApkInfo(f, vc, vn)
                    }
                }
            } catch (_: Throwable) {}
        }
        return best
    }

    fun canRequestPackageInstalls(context: Context): Boolean {
        return if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            try { context.packageManager.canRequestPackageInstalls() } catch (_: Throwable) { true }
        } else true
    }

    private fun ensureProviderAccessibleFile(context: Context, src: File): File {
        return try {
            val updDir = File(context.filesDir, "updates")
            if (!updDir.exists()) updDir.mkdirs()
            val dst = File(updDir, "SyncFrameLink.apk")
            if (src.canonicalPath != dst.canonicalPath) {
                src.inputStream().use { input ->
                    dst.outputStream().use { output -> input.copyTo(output) }
                }
            }
            dst
        } catch (_: Throwable) {
            src
        }
    }

    fun launchInPlaceInstall(activity: Activity, apkFile: File): Boolean {
        if (!canRequestPackageInstalls(activity)) {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                try {
                    val permIntent = Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES).apply {
                        data = Uri.parse("package:${activity.packageName}")
                    }
                    activity.startActivity(permIntent)
                } catch (_: Throwable) {}
            }
            return false
        }

        return try {
            val safeFile = ensureProviderAccessibleFile(activity, apkFile)
            val uri: Uri = FileProvider.getUriForFile(activity, "${activity.packageName}.fileprovider", safeFile)
            val installIntent = Intent(Intent.ACTION_VIEW).apply {
                setDataAndType(uri, "application/vnd.android.package-archive")
                addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
                addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
            }
            activity.startActivity(installIntent)
            true
        } catch (_: Throwable) {
            false
        }
    }

    fun postUpdateReadyNotification(context: Context, versionLabel: String) {
        try {
            val nm = context.getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                nm.createNotificationChannel(
                    NotificationChannel(CH_UPDATE, "SyncFrame Link Updates", NotificationManager.IMPORTANCE_HIGH)
                )
            }
            val tapIntent = Intent(context, MainActivity::class.java).apply {
                putExtra(EXTRA_TRIGGER_UPDATE, true)
                addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_SINGLE_TOP or Intent.FLAG_ACTIVITY_CLEAR_TOP)
            }
            val pi = PendingIntent.getActivity(
                context, 103, tapIntent,
                PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
            )
            val b = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                Notification.Builder(context, CH_UPDATE)
            } else {
                @Suppress("DEPRECATION") Notification.Builder(context)
            }
            val label = if (versionLabel.isNotBlank()) " ($versionLabel)" else ""
            val n = b.setSmallIcon(R.drawable.ic_stat_syncframe)
                .setColor(Color.parseColor("#38BDF8"))
                .setContentTitle("SyncFrame Link Update Ready$label")
                .setContentText("Tap once to update in-place — all permissions are preserved.")
                .setContentIntent(pi)
                .setAutoCancel(true)
                .build()
            nm.notify(NOTIF_ID_UPDATE, n)
        } catch (_: Throwable) {}
    }

    fun cancelUpdateNotification(context: Context) {
        try {
            val nm = context.getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
            nm.cancel(NOTIF_ID_UPDATE)
        } catch (_: Throwable) {}
    }
}
