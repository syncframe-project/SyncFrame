package com.syncframe.link

import android.app.Activity
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.net.Uri
import android.os.Bundle
import android.provider.OpenableColumns
import android.util.Base64
import android.widget.Toast
import java.io.ByteArrayOutputStream

class ShareToPcActivity : Activity() {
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

        if (action == Intent.ACTION_SEND && mime.startsWith("text/")) {
            val sharedText = src.getStringExtra(Intent.EXTRA_TEXT)?.trim() ?: ""
            if (sharedText.isNotEmpty()) {
                val isUrl = sharedText.startsWith("http://", ignoreCase = true) ||
                    sharedText.startsWith("https://", ignoreCase = true)
                SyncFrameLinkService.sendShareToPc(if (isUrl) "url" else "text", sharedText, "")
                Toast.makeText(this, if (isUrl) "Opened link on SyncFrame PC" else "Sent text to Lumina SuperHub", Toast.LENGTH_SHORT).show()
            }
            return
        }

        val uris = ArrayList<Uri>()
        if (action == Intent.ACTION_SEND) {
            @Suppress("DEPRECATION")
            val u = src.getParcelableExtra<Uri>(Intent.EXTRA_STREAM)
            if (u != null) uris.add(u)
        } else if (action == Intent.ACTION_SEND_MULTIPLE) {
            @Suppress("DEPRECATION")
            val list = src.getParcelableArrayListExtra<Uri>(Intent.EXTRA_STREAM)
            if (list != null) uris.addAll(list.take(5))
        }

        if (uris.isEmpty()) return
        val stripExif = mime.startsWith("image/")
        Thread {
            var sent = 0
            for (u in uris) {
                if (transmitUri(u, stripExif)) sent++
            }
            runOnUiThread {
                val msg = if (sent > 0) "Sent $sent file(s) to SyncFrame PC Desktop" else "Could not share file (max 8 MB)"
                Toast.makeText(applicationContext, msg, Toast.LENGTH_SHORT).show()
            }
        }.start()
    }

    private fun transmitUri(uri: Uri, stripExifImage: Boolean): Boolean {
        return try {
            val name = queryDisplayName(uri)
            val bytes: ByteArray? = if (stripExifImage && (name.endsWith(".jpg", true) || name.endsWith(".jpeg", true))) {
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
                    val buf = ByteArray(16384)
                    var total = 0
                    while (true) {
                        val n = ins.read(buf)
                        if (n <= 0) break
                        total += n
                        if (total > 8 * 1024 * 1024) return false
                        bos.write(buf, 0, n)
                    }
                    bos.toByteArray()
                }
            }
            if (bytes == null || bytes.isEmpty()) return false
            val b64 = Base64.encodeToString(bytes, Base64.NO_WRAP)
            SyncFrameLinkService.sendShareToPc("file", name, b64)
            true
        } catch (_: Throwable) {
            false
        }
    }

    private fun queryDisplayName(uri: Uri): String {
        try {
            contentResolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME), null, null, null)?.use { c ->
                if (c.moveToFirst()) {
                    val s = c.getString(0)
                    if (!s.isNullOrBlank()) return s
                }
            }
        } catch (_: Throwable) {}
        return "SyncFrame_Share_${System.currentTimeMillis() % 100000}.bin"
    }
}
