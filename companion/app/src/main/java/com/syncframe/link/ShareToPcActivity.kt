package com.syncframe.link

import android.app.Activity
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.net.Uri
import android.os.Bundle
import android.provider.OpenableColumns
import android.util.Base64
import android.webkit.MimeTypeMap
import android.widget.Toast
import java.io.ByteArrayOutputStream
import java.io.File
import java.io.FileOutputStream

/**
 * Universal Android Share Sheet -> Windows PC Receiver (`Send to SyncFrame PC`):
 * Works from Gallery, Telegram, WhatsApp, Files, Chrome, etc. for ALL file types & ANY file size:
 * - Small files (<= 6 MB): instant direct bridge push (with automatic JPEG EXIF/GPS stripping).
 * - Large files (> 6 MB — videos, ZIPs, APKs, PDFs, RAW): streams into app-scoped `files/outbox/`
 *   and triggers high-speed Direct ADB Pull on Windows into the user's configured Save Folder (default: Downloads)!
 */
class ShareToPcActivity : Activity() {
    companion object {
        private const val INLINE_MAX_BYTES = 6L * 1024L * 1024L
        private const val MAX_BATCH_FILES = 25
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        handleShareIntent(intent)
        finish()
    }

    private fun handleShareIntent(src: Intent?) {
        if (src == null) return
        if (!SyncFrameLinkService.isConnected) {
            Toast.makeText(this, "SyncFrame PC is not connected right now.", Toast.LENGTH_SHORT).show()
            return
        }

        val action = src.action
        val mime = src.type ?: ""

        // Check file URIs FIRST (some apps like Telegram attach EXTRA_TEXT caption alongside EXTRA_STREAM file!)
        val uris = ArrayList<Uri>()
        if (action == Intent.ACTION_SEND) {
            @Suppress("DEPRECATION")
            val u = src.getParcelableExtra<Uri>(Intent.EXTRA_STREAM)
            if (u != null) uris.add(u)
        } else if (action == Intent.ACTION_SEND_MULTIPLE) {
            @Suppress("DEPRECATION")
            val list = src.getParcelableArrayListExtra<Uri>(Intent.EXTRA_STREAM)
            if (list != null) uris.addAll(list.take(MAX_BATCH_FILES))
        }

        if (uris.isEmpty()) {
            if (action == Intent.ACTION_SEND && mime.startsWith("text/")) {
                val sharedText = src.getStringExtra(Intent.EXTRA_TEXT)?.trim() ?: ""
                if (sharedText.isNotEmpty()) {
                    val isUrl = sharedText.startsWith("http://", ignoreCase = true) ||
                        sharedText.startsWith("https://", ignoreCase = true)
                    SyncFrameLinkService.sendShareToPc(if (isUrl) "url" else "text", sharedText, "")
                    Toast.makeText(this, if (isUrl) "Opened link on SyncFrame PC" else "Sent text to Lumina SuperHub", Toast.LENGTH_SHORT).show()
                }
            }
            return
        }

        Toast.makeText(applicationContext, "Sending ${uris.size} file(s) to SyncFrame PC...", Toast.LENGTH_SHORT).show()
        Thread {
            var sent = 0
            for (u in uris) {
                if (transmitUri(u, mime)) sent++
            }
            runOnUiThread {
                val msg = if (sent > 0) "Sent $sent file(s) to SyncFrame PC!" else "Could not send shared file to PC."
                Toast.makeText(applicationContext, msg, Toast.LENGTH_SHORT).show()
            }
        }.start()
    }

    private fun transmitUri(uri: Uri, intentMime: String): Boolean {
        return try {
            val resolvedMime = contentResolver.getType(uri) ?: intentMime
            val rawName = queryDisplayName(uri, resolvedMime)
            val safeName = rawName.replace(Regex("[\\\\/:*?\"<>|']"), "_").ifBlank {
                "SyncFrame_Share_${System.currentTimeMillis() % 100000}.bin"
            }
            val sizeHint = queryFileSize(uri)
            val isJpegImage = resolvedMime.startsWith("image/jpeg", ignoreCase = true) ||
                safeName.endsWith(".jpg", true) || safeName.endsWith(".jpeg", true)

            // Fast inline path for small files (<= 6 MB)
            if (sizeHint in 1L..INLINE_MAX_BYTES) {
                val bytes: ByteArray? = if (isJpegImage) {
                    contentResolver.openInputStream(uri)?.use { ins ->
                        val bmp = BitmapFactory.decodeStream(ins)
                        if (bmp != null) {
                            val bos = ByteArrayOutputStream()
                            bmp.compress(Bitmap.CompressFormat.JPEG, 92, bos)
                            bmp.recycle()
                            bos.toByteArray()
                        } else null
                    }
                } else {
                    contentResolver.openInputStream(uri)?.use { ins ->
                        val bos = ByteArrayOutputStream()
                        val buf = ByteArray(32768)
                        var total = 0L
                        while (true) {
                            val n = ins.read(buf)
                            if (n <= 0) break
                            total += n
                            if (total > INLINE_MAX_BYTES) return stageAndRequestAdbPull(uri, safeName)
                            bos.write(buf, 0, n)
                        }
                        bos.toByteArray()
                    }
                }
                if (bytes != null && bytes.isNotEmpty() && bytes.size <= INLINE_MAX_BYTES) {
                    val b64 = Base64.encodeToString(bytes, Base64.NO_WRAP)
                    return SyncFrameLinkService.sendShareToPc("file", safeName, b64)
                }
            }

            // Unlimited-size streaming path (> 6 MB): try STP/2 Resumable Binary Data Plane (Port 27190) first, fallback to ADB pull!
            val txId = "sh_${Math.abs(safeName.hashCode())}_${sizeHint.coerceAtLeast(0L)}"
            val lanHost = getSharedPreferences(SyncFrameLinkService.PREFS_NAME, MODE_PRIVATE).getString(SyncFrameLinkService.PREF_PC_LAN_HOST, "")?.trim() ?: ""
            val stpOk = (lanHost.isNotEmpty() && lanHost != "127.0.0.1" && Stp2TransferClient.sendUriResumable(contentResolver, uri, safeName, txId, SyncFrameLinkService.exportActiveGcmKey(), lanHost)) ||
                Stp2TransferClient.sendUriResumable(contentResolver, uri, safeName, txId, SyncFrameLinkService.exportActiveGcmKey(), "127.0.0.1")
            if (stpOk) {
                return true
            }
            stageAndRequestAdbPull(uri, safeName)
        } catch (_: Throwable) {
            false
        }
    }

    private fun stageAndRequestAdbPull(uri: Uri, safeName: String): Boolean {
        return try {
            val outbox = getExternalFilesDir("outbox") ?: return false
            if (!outbox.exists()) outbox.mkdirs()
            val stagedName = "${System.currentTimeMillis() % 100000}_$safeName"
            val dst = File(outbox, stagedName)
            var totalBytes = 0L
            contentResolver.openInputStream(uri)?.use { ins ->
                FileOutputStream(dst).use { fos ->
                    val buf = ByteArray(65536)
                    while (true) {
                        val n = ins.read(buf)
                        if (n <= 0) break
                        fos.write(buf, 0, n)
                        totalBytes += n
                    }
                }
            } ?: return false
            if (totalBytes <= 0L) {
                try { dst.delete() } catch (_: Throwable) {}
                return false
            }
            val remotePath = "/sdcard/Android/data/$packageName/files/outbox/$stagedName"
            SyncFrameLinkService.sendShareFilePullToPc(safeName, remotePath, totalBytes)
        } catch (_: Throwable) {
            false
        }
    }

    private fun queryFileSize(uri: Uri): Long {
        return try {
            contentResolver.query(uri, arrayOf(OpenableColumns.SIZE), null, null, null)?.use { c ->
                if (c.moveToFirst() && !c.isNull(0)) c.getLong(0) else -1L
            } ?: -1L
        } catch (_: Throwable) {
            -1L
        }
    }

    private fun queryDisplayName(uri: Uri, mime: String): String {
        try {
            contentResolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME), null, null, null)?.use { c ->
                if (c.moveToFirst()) {
                    val s = c.getString(0)
                    if (!s.isNullOrBlank()) return s
                }
            }
        } catch (_: Throwable) {}
        val ext = MimeTypeMap.getSingleton().getExtensionFromMimeType(mime) ?: "bin"
        return "SyncFrame_Share_${System.currentTimeMillis() % 100000}.$ext"
    }
}
