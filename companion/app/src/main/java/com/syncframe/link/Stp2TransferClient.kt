package com.syncframe.link

import android.content.ContentResolver
import android.net.Uri
import org.json.JSONObject
import java.io.DataInputStream
import java.io.DataOutputStream
import java.net.InetSocketAddress
import java.net.Socket
import java.security.MessageDigest
import java.security.SecureRandom
import javax.crypto.Cipher
import javax.crypto.spec.GCMParameterSpec
import javax.crypto.spec.SecretKeySpec

/**
 * SyncFrame Transfer Protocol v2 (STP/2) Android Client:
 * Streams files of ANY size (including multi-GB videos) over dedicated Port 27190 with:
 * - True Byte-Range Resume negotiation
 * - 512KB chunks with hardware AES-256-GCM encryption
 * - Full-file SHA-256 integrity verification
 */
object Stp2TransferClient {
    private const val DATA_PORT = 27190
    private const val CHUNK_SIZE = 512 * 1024
    private val rng = SecureRandom()

    fun sendUriResumable(
        cr: ContentResolver,
        uri: Uri,
        fileName: String,
        transferId: String,
        gcmKey32: ByteArray?,
        host: String = "127.0.0.1",
        port: Int = DATA_PORT
    ): Boolean {
        return try {
            // Pass 1: compute total size & SHA-256 without loading file into RAM
            val md = MessageDigest.getInstance("SHA-256")
            var totalSize = 0L
            val hashBuf = ByteArray(65536)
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
            val useEnc = gcmKey32 != null && gcmKey32.size == 32

            Socket().use { sock ->
                sock.tcpNoDelay = true
                sock.connect(InetSocketAddress(host, port), 2500)
                val out = DataOutputStream(sock.getOutputStream())
                val inp = DataInputStream(sock.getInputStream())

                val hdrJson = JSONObject().apply {
                    put("id", transferId)
                    put("name", fileName)
                    put("size", totalSize)
                    put("sha256", shaHex)
                    put("enc", useEnc)
                }.toString().toByteArray(Charsets.UTF_8)

                out.write("STP2".toByteArray(Charsets.US_ASCII))
                out.writeInt(hdrJson.size)
                out.write(hdrJson)
                out.flush()

                // Read 8-byte BE resume offset from Windows ChunkedTransferEngine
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
                        val payload: ByteArray = if (useEnc) {
                            val nonce = ByteArray(12).also { rng.nextBytes(it) }
                            val cipher = Cipher.getInstance("AES/GCM/NoPadding")
                            cipher.init(Cipher.ENCRYPT_MODE, SecretKeySpec(gcmKey32, "AES"), GCMParameterSpec(128, nonce))
                            cipher.updateAAD("stp2|$transferId|$seq".toByteArray(Charsets.UTF_8))
                            val ctTag = cipher.doFinal(buf, 0, n)
                            val ctLen = ctTag.size - 16
                            val wire = ByteArray(28 + ctLen)
                            System.arraycopy(nonce, 0, wire, 0, 12)
                            System.arraycopy(ctTag, ctLen, wire, 12, 16)
                            if (ctLen > 0) System.arraycopy(ctTag, 0, wire, 28, ctLen)
                            wire
                        } else {
                            buf.copyOf(n)
                        }
                        out.writeLong(seq)
                        out.writeInt(payload.size)
                        out.write(payload)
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
