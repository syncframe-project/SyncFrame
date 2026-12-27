package com.syncframe.link

import android.app.Activity
import android.app.ActivityOptions
import android.content.Intent
import android.os.Build
import android.os.Bundle
import android.webkit.MimeTypeMap
import androidx.core.content.FileProvider
import java.io.File

class ShareDispatchActivity : Activity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        dispatchFromIntent(intent)
        finish()
    }

    private fun dispatchFromIntent(src: Intent?) {
        if (src == null) return
        val fileName = src.getStringExtra("file_name")?.trim() ?: ""
        val rawPath = src.getStringExtra("path")?.trim() ?: ""
        val targetPkg = src.getStringExtra("target_pkg")?.trim() ?: ""
        val targetDisplay = src.getIntExtra("target_display", -1)

        var targetFile: File? = null
        if (fileName.isNotEmpty()) {
            val sharedDir = getExternalFilesDir("shared")
            if (sharedDir != null) {
                val cand = File(sharedDir, fileName)
                if (cand.exists() && cand.isFile) targetFile = cand
            }
        }
        if (targetFile == null && rawPath.isNotEmpty()) {
            val cand = File(rawPath)
            if (cand.exists() && cand.isFile) targetFile = cand
        }
        val file = targetFile ?: return

        try {
            val ext = file.extension.lowercase()
            val mime = MimeTypeMap.getSingleton().getMimeTypeFromExtension(ext)
                ?: when (ext) {
                    "jpg", "jpeg", "png", "webp", "gif" -> "image/*"
                    "mp4", "mkv", "mov", "webm" -> "video/*"
                    "mp3", "flac", "wav", "m4a", "ogg" -> "audio/*"
                    "pdf" -> "application/pdf"
                    else -> "*/*"
                }

            val uri = FileProvider.getUriForFile(this, "$packageName.fileprovider", file)
            val sendIntent = Intent(Intent.ACTION_SEND).apply {
                type = mime
                putExtra(Intent.EXTRA_STREAM, uri)
                addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
            }

            val optsBundle: Bundle? = if (targetDisplay > 0 && Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                try { ActivityOptions.makeBasic().setLaunchDisplayId(targetDisplay).toBundle() } catch (_: Throwable) { null }
            } else null

            if (targetPkg.isNotEmpty()) {
                try {
                    sendIntent.`package` = targetPkg
                    grantUriPermission(targetPkg, uri, Intent.FLAG_GRANT_READ_URI_PERMISSION)
                    if (optsBundle != null) startActivity(sendIntent, optsBundle) else startActivity(sendIntent)
                    return
                } catch (_: Throwable) {
                    sendIntent.`package` = null
                }
            }

            val chooser = Intent.createChooser(sendIntent, "Share via SyncFrame").apply {
                addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
            }
            if (optsBundle != null) startActivity(chooser, optsBundle) else startActivity(chooser)
        } catch (_: Throwable) {}
    }
}
