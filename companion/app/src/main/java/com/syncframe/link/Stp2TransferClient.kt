package com.syncframe.link

import android.content.ContentResolver
import android.net.Uri
import android.os.Environment
import org.json.JSONObject
import java.io.BufferedInputStream
import java.io.BufferedOutputStream
import java.io.DataInputStream
import java.io.DataOutputStream
import java.io.File
import java.io.FileOutputStream
import java.net.InetSocketAddress
import java.net.Socket

object Stp2TransferClient {
    private const val DATA_PORT = 27190
    private const val CHUNK_SIZE = 1024 * 1024
    private const val SOCKET_BUF = 2 * 1024 * 1024

    /**
     * Single-pass high-speed STP/2 Upload (Phone -> PC) with real-time progress & MB/s callback!
     * Uses `"sha256":"stream"` so multi-GB files stream immediately in ONE pass (zero double-read SecurityException or wait delay!).
     */
    fun sendUriResumable(
        cr: ContentResolver,
        uri: Uri,
        fileName: String,
        transferId: String,
        @Suppress("UNUSED_PARAMETER") gcmKey32: ByteArray?,
        host: String = "127.0.0.1",
        port: Int = DATA_PORT,
        knownSizeBytes: Long = -1L,
        onProgress: ((percent: Int, mbps: Double) -> Unit)? = null
    ): Boolean {
        return try {
            var totalSize = knownSizeBytes
            if (totalSize <= 0L) {
                cr.openAssetFileDescriptor(uri, "r")?.use { afd ->
                    if (afd.length > 0L) totalSize = afd.length
                }
            }
            if (totalSize <= 0L) {
                val probeBuf = ByteArray(131072)
                var cnt = 0L
                cr.openInputStream(uri)?.use { ins ->
                    while (true) {
                        val n = ins.read(probeBuf)
                        if (n <= 0) break
                        cnt += n
                    }
                } ?: return false
                totalSize = cnt
            }
            if (totalSize <= 0L) return false

            Socket().use { sock ->
                sock.tcpNoDelay = true
                sock.sendBufferSize = SOCKET_BUF
                sock.receiveBufferSize = SOCKET_BUF
                sock.connect(InetSocketAddress(host, port), 3500)
                val out = DataOutputStream(BufferedOutputStream(sock.getOutputStream(), CHUNK_SIZE))
                val inp = DataInputStream(BufferedInputStream(sock.getInputStream(), 65536))

                val hdrJson = JSONObject().apply {
                    put("mode", "PUT")
                    put("id", transferId)
                    put("name", fileName)
                    put("size", totalSize)
                    put("sha256", "stream")
                    put("enc", false)
                }.toString().toByteArray(Charsets.UTF_8)

                out.write("STP2".toByteArray(Charsets.US_ASCII))
                out.writeInt(hdrJson.size)
                out.write(hdrJson)
                out.flush()

                val resumeOffset = inp.readLong().coerceIn(0L, totalSize)
                val startNs = System.nanoTime()
                var sentBytes = 0L
                var lastCbMs = 0L

                cr.openInputStream(uri)?.use { ins ->
                    var toSkip = resumeOffset
                    while (toSkip > 0L) {
                        val skipped = ins.skip(toSkip)
                        if (skipped <= 0L) {
                            if (ins.read() < 0) break
                            toSkip--
                        } else toSkip -= skipped
                    }

                    val buf = ByteArray(CHUNK_SIZE)
                    var seq = resumeOffset / CHUNK_SIZE
                    while (true) {
                        val n = ins.read(buf)
                        if (n <= 0) break
                        seq++
                        out.writeLong(seq)
                        out.writeInt(n)
                        out.write(buf, 0, n)
                        sentBytes += n

                        val nowMs = System.currentTimeMillis()
                        if (onProgress != null && (nowMs - lastCbMs) >= 90L) {
                            lastCbMs = nowMs
                            val pct = (((resumeOffset + sentBytes) * 100L) / totalSize).toInt().coerceIn(0, 100)
                            val sec = ((System.nanoTime() - startNs) / 1_000_000_000.0).coerceAtLeast(0.04)
                            onProgress(pct, (sentBytes / 1048576.0) / sec)
                        }
                    }
                    out.flush()
                } ?: return false

                val ack = ByteArray(4)
                inp.readFully(ack)
                val ok = String(ack, Charsets.US_ASCII) == "OKAY"
                if (ok && onProgress != null) {
                    val sec = ((System.nanoTime() - startNs) / 1_000_000_000.0).coerceAtLeast(0.04)
                    onProgress(100, (sentBytes / 1048576.0) / sec)
                }
                ok
            }
        } catch (_: Throwable) {
            false
        }
    }

    /**
     * High-Speed STP/2 Download (PC -> Phone) for the in-app PC File Explorer!
     * Saves directly into `Downloads/SyncFrame/` with live `%` and `MB/s` callbacks!
     */
    fun downloadPcFileToPhone(
        pcFullPath: String,
        displayName: String,
        host: String,
        port: Int = DATA_PORT,
        onProgress: ((percent: Int, mbps: Double) -> Unit)? = null
    ): File? {
        return try {
            val dlBase = Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_DOWNLOADS)
            val saveDir = File(dlBase, "SyncFrame")
            if (!saveDir.exists()) saveDir.mkdirs()
            val safeName = displayName.replace(Regex("[\\\\/:*?\"<>|']"), "_").ifBlank { "SyncFrame_Download.bin" }
            var dest = File(saveDir, safeName)
            if (dest.exists()) {
                val dot = safeName.lastIndexOf('.')
                val stem = if (dot > 0) safeName.substring(0, dot) else safeName
                val ext = if (dot > 0) safeName.substring(dot) else ""
                dest = File(saveDir, "${stem}_${System.currentTimeMillis() % 10000}$ext")
            }

            Socket().use { sock ->
                sock.tcpNoDelay = true
                sock.receiveBufferSize = SOCKET_BUF
                sock.sendBufferSize = SOCKET_BUF
                sock.connect(InetSocketAddress(host, port), 3500)
                val out = DataOutputStream(BufferedOutputStream(sock.getOutputStream(), 65536))
                val inp = DataInputStream(BufferedInputStream(sock.getInputStream(), CHUNK_SIZE))

                val hdrJson = JSONObject().apply {
                    put("mode", "GET")
                    put("path", pcFullPath)
                }.toString().toByteArray(Charsets.UTF_8)

                out.write("STP2".toByteArray(Charsets.US_ASCII))
                out.writeInt(hdrJson.size)
                out.write(hdrJson)
                out.flush()

                val status = ByteArray(4)
                inp.readFully(status)
                if (String(status, Charsets.US_ASCII) != "OKAY") return null
                val totalSize = inp.readLong()
                if (totalSize < 0L) return null

                val startNs = System.nanoTime()
                var recvd = 0L
                var lastCbMs = 0L
                val buf = ByteArray(CHUNK_SIZE)
                FileOutputStream(dest).use { fos ->
                    while (recvd < totalSize) {
                        val want = minOf(buf.size.toLong(), totalSize - recvd).toInt()
                        val n = inp.read(buf, 0, want)
                        if (n <= 0) break
                        fos.write(buf, 0, n)
                        recvd += n
                        val nowMs = System.currentTimeMillis()
                        if (onProgress != null && totalSize > 0L && (nowMs - lastCbMs) >= 90L) {
                            lastCbMs = nowMs
                            val pct = ((recvd * 100L) / totalSize).toInt().coerceIn(0, 100)
                            val sec = ((System.nanoTime() - startNs) / 1_000_000_000.0).coerceAtLeast(0.04)
                            onProgress(pct, (recvd / 1048576.0) / sec)
                        }
                    }
                    fos.flush()
                }
                if (recvd < totalSize) {
                    try { dest.delete() } catch (_: Throwable) {}
                    return null
                }
                if (onProgress != null) {
                    val sec = ((System.nanoTime() - startNs) / 1_000_000_000.0).coerceAtLeast(0.04)
                    onProgress(100, (recvd / 1048576.0) / sec)
                }
                dest
            }
        } catch (_: Throwable) {
            null
        }
    }
}
