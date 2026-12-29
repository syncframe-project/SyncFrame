package com.syncframe.link

import android.content.ContentResolver
import android.net.Uri
import org.json.JSONObject
import java.io.DataInputStream
import java.io.DataOutputStream
import java.net.InetSocketAddress
import java.net.Socket
import java.security.MessageDigest

object Stp2TransferClient {
    private const val DATA_PORT = 27190
    private const val CHUNK_SIZE = 512 * 1024
    private const val SOCKET_BUF = 1024 * 1024

    fun sendUriResumable(
        cr: ContentResolver,
        uri: Uri,
        fileName: String,
        transferId: String,
        @Suppress("UNUSED_PARAMETER") gcmKey32: ByteArray?,
        host: String = "127.0.0.1",
        port: Int = DATA_PORT
    ): Boolean {
        return try {
            val md = MessageDigest.getInstance("SHA-256")
            var totalSize = 0L
            val hashBuf = ByteArray(131072)
            cr.openInputStream(uri)?.use { ins ->
                while (true) {
                    val n = ins.read(hashBuf)
                    if (n <= 0) break
                    md.update(hashBuf, 0, n)
                    totalSize += n
                }
            } ?: return false
            if (totalSize <= 0L) return false
            val shaHex = md.digest().joinToString("") { String.format("%02x", it.toInt() and 0xFF) }

            Socket().use { sock ->
                sock.tcpNoDelay = true
                sock.sendBufferSize = SOCKET_BUF
                sock.receiveBufferSize = SOCKET_BUF
                sock.connect(InetSocketAddress(host, port), 2200)
                val out = DataOutputStream(sock.getOutputStream())
                val inp = DataInputStream(sock.getInputStream())

                val hdrJson = JSONObject().apply {
                    put("id", transferId)
                    put("name", fileName)
                    put("size", totalSize)
                    put("sha256", shaHex)
                    put("enc", false)
                }.toString().toByteArray(Charsets.UTF_8)

                out.write("STP2".toByteArray(Charsets.US_ASCII))
                out.writeInt(hdrJson.size)
                out.write(hdrJson)
                out.flush()

                val resumeOffset = inp.readLong().coerceIn(0L, totalSize)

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
                    }
                    out.flush()
                } ?: return false

                val ack = ByteArray(4)
                inp.readFully(ack)
                String(ack, Charsets.US_ASCII) == "OKAY"
            }
        } catch (_: Throwable) {
            false
        }
    }
}
