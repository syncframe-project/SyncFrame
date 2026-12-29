package com.syncframe.link

import android.app.NotificationChannel
import android.app.NotificationManager
import android.content.Intent
import android.graphics.Color as AndroidColor
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.provider.OpenableColumns
import android.webkit.MimeTypeMap
import android.widget.Toast
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.Text
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableDoubleStateOf
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.app.NotificationCompat
import java.io.File
import java.io.FileOutputStream
import java.util.Locale

/**
 * Universal Android Share Sheet -> Windows PC Transfer Activity:
 * - Keeps temporary `FLAG_GRANT_READ_URI_PERMISSION` alive for the ENTIRE transfer (fixes large-file Permission Denial!).
 * - Streams ALL files over high-speed STP/2 (Port 27190) with live `%` progress bar, live `MB/s` speed & system notification!
 */
class ShareToPcActivity : ComponentActivity() {
    companion object {
        private const val MAX_BATCH_FILES = 25
        private const val PROG_CHANNEL_ID = "syncframe_transfer_prog"
        private const val PROG_NOTIF_ID = 4401
    }

    private var activeFileName by mutableStateOf("")
    private var progressPct by mutableIntStateOf(0)
    private var speedMbps by mutableDoubleStateOf(0.0)
    private var statusLine by mutableStateOf("Preparing STP/2 transfer...")
    private var isFinished by mutableStateOf(false)
    private var isError by mutableStateOf(false)
    private var fileIndexText by mutableStateOf("1 / 1")

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        @Suppress("DEPRECATION")
        window.statusBarColor = AndroidColor.TRANSPARENT
        @Suppress("DEPRECATION")
        window.navigationBarColor = AndroidColor.TRANSPARENT

        val src = intent
        if (src == null) { finish(); return }
        if (!SyncFrameLinkService.isConnected) {
            Toast.makeText(this, "SyncFrame PC is not connected right now.", Toast.LENGTH_SHORT).show()
            finish(); return
        }

        val action = src.action
        val mime = src.type ?: ""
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
                    val isUrl = sharedText.startsWith("http://", true) || sharedText.startsWith("https://", true)
                    SyncFrameLinkService.sendShareToPc(if (isUrl) "url" else "text", sharedText, "")
                    Toast.makeText(this, if (isUrl) "Opened link on SyncFrame PC" else "Sent text to Lumina SuperHub", Toast.LENGTH_SHORT).show()
                }
            }
            finish()
            return
        }

        setContent {
            Box(
                modifier = Modifier.fillMaxSize().background(Color(0x99030509)).padding(22.dp),
                contentAlignment = Alignment.Center
            ) {
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(24.dp))
                        .background(Color(0xEE101626))
                        .border(1.dp, Color(0x5538BDF8), RoundedCornerShape(24.dp))
                        .padding(18.dp),
                    verticalArrangement = Arrangement.spacedBy(10.dp)
                ) {
                    Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
                        Text("SyncFrame STP/2 Transfer", color = Color(0xFF38BDF8), fontWeight = FontWeight.Bold, fontSize = 14.sp)
                        Text(fileIndexText, color = Color(0xFFB8C4DC), fontSize = 11.5.sp, fontWeight = FontWeight.SemiBold)
                    }
                    Text(activeFileName.ifBlank { "Starting..." }, color = Color.White, fontWeight = FontWeight.SemiBold, fontSize = 13.5.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
                    LinearProgressIndicator(
                        progress = { (progressPct / 100f).coerceIn(0f, 1f) },
                        modifier = Modifier.fillMaxWidth().height(8.dp).clip(RoundedCornerShape(99.dp)),
                        color = if (isError) Color(0xFFFB7185) else Color(0xFF38BDF8),
                        trackColor = Color(0x33FFFFFF)
                    )
                    Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                        Text(statusLine, color = if (isError) Color(0xFFFB7185) else Color(0xFFC8D6EC), fontSize = 11.5.sp)
                        Text(
                            if (speedMbps > 0.05) String.format(Locale.US, "%d%% • %.1f MB/s", progressPct, speedMbps) else "$progressPct%",
                            color = Color(0xFF4ADE80),
                            fontWeight = FontWeight.Bold,
                            fontSize = 11.5.sp
                        )
                    }
                    if (isFinished) {
                        Box(
                            modifier = Modifier
                                .fillMaxWidth()
                                .height(42.dp)
                                .clip(RoundedCornerShape(14.dp))
                                .background(Color(0xFF38BDF8))
                                .clickable { finish() },
                            contentAlignment = Alignment.Center
                        ) {
                            Text("Done / بستن", color = Color(0xFF040710), fontWeight = FontWeight.Bold, fontSize = 13.sp)
                        }
                    }
                }
            }
        }

        Thread {
            var sent = 0
            for (idx in uris.indices) {
                val u = uris[idx]
                runOnUiThread {
                    fileIndexText = "${idx + 1} / ${uris.size}"
                    progressPct = 0
                    speedMbps = 0.0
                    statusLine = "Streaming over STP/2..."
                }
                if (transmitUri(u, mime)) sent++
            }
            cancelProgressNotification()
            runOnUiThread {
                isFinished = true
                if (sent > 0) {
                    progressPct = 100
                    isError = false
                    statusLine = "✓ Sent $sent file(s) to SyncFrame PC!"
                    Toast.makeText(applicationContext, statusLine, Toast.LENGTH_SHORT).show()
                    window.decorView.postDelayed({ if (!isFinishing) finish() }, 950L)
                } else {
                    isError = true
                    statusLine = "Could not send shared file to SyncFrame PC."
                }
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
            runOnUiThread { activeFileName = safeName }

            val txId = "sh_${Math.abs(safeName.hashCode())}_${sizeHint.coerceAtLeast(0L)}"
            val lanHost = getSharedPreferences(SyncFrameLinkService.PREFS_NAME, MODE_PRIVATE)
                .getString(SyncFrameLinkService.PREF_PC_LAN_HOST, "")?.trim() ?: ""

            val progressCb: (Int, Double) -> Unit = { pct, mbps ->
                runOnUiThread {
                    progressPct = pct
                    speedMbps = mbps
                    statusLine = "STP/2 (Port 27190)"
                }
                postProgressNotification(safeName, pct, mbps)
            }

            // Try Direct LAN IP first (max Wi-Fi/modem speed), then USB/ADB reverse 127.0.0.1!
            val hosts = ArrayList<String>().apply {
                if (lanHost.isNotEmpty() && lanHost != "127.0.0.1") add(lanHost)
                add("127.0.0.1")
            }
            for (h in hosts) {
                if (Stp2TransferClient.sendUriResumable(contentResolver, uri, safeName, txId, null, h, 27190, sizeHint, progressCb)) {
                    return true
                }
            }

            // Last-resort ADB outbox pull fallback
            stageAndRequestAdbPull(uri, safeName)
        } catch (_: Throwable) {
            false
        }
    }

    private fun postProgressNotification(name: String, pct: Int, mbps: Double) {
        try {
            val nm = getSystemService(NOTIFICATION_SERVICE) as NotificationManager
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                nm.createNotificationChannel(NotificationChannel(PROG_CHANNEL_ID, "SyncFrame Transfers", NotificationManager.IMPORTANCE_LOW))
            }
            val n = NotificationCompat.Builder(this, PROG_CHANNEL_ID)
                .setSmallIcon(R.drawable.ic_stat_syncframe)
                .setContentTitle("Sending: $name")
                .setContentText(String.format(Locale.US, "%d%% • %.1f MB/s (STP/2)", pct, mbps))
                .setProgress(100, pct, false)
                .setOngoing(pct < 100)
                .setOnlyAlertOnce(true)
                .build()
            nm.notify(PROG_NOTIF_ID, n)
        } catch (_: Throwable) {}
    }

    private fun cancelProgressNotification() {
        try { (getSystemService(NOTIFICATION_SERVICE) as NotificationManager).cancel(PROG_NOTIF_ID) } catch (_: Throwable) {}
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
                    val buf = ByteArray(131072)
                    while (true) {
                        val n = ins.read(buf)
                        if (n <= 0) break
                        fos.write(buf, 0, n)
                        totalBytes += n
                    }
                }
            } ?: return false
            if (totalBytes <= 0L) { try { dst.delete() } catch (_: Throwable) {}; return false }
            val remotePath = "/sdcard/Android/data/$packageName/files/outbox/$stagedName"
            SyncFrameLinkService.sendShareFilePullToPc(safeName, remotePath, totalBytes)
        } catch (_: Throwable) { false }
    }

    private fun queryFileSize(uri: Uri): Long {
        return try {
            contentResolver.query(uri, arrayOf(OpenableColumns.SIZE), null, null, null)?.use { c ->
                if (c.moveToFirst() && !c.isNull(0)) c.getLong(0) else -1L
            } ?: -1L
        } catch (_: Throwable) { -1L }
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
