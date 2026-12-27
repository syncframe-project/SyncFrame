package com.syncframe.link

import android.content.ClipDescription
import android.os.Build
import android.util.Base64
import java.math.BigInteger
import java.nio.ByteBuffer
import java.security.AlgorithmParameters
import java.security.KeyFactory
import java.security.KeyPair
import java.security.KeyPairGenerator
import java.security.MessageDigest
import java.security.SecureRandom
import java.security.interfaces.ECPublicKey
import java.security.spec.ECGenParameterSpec
import java.security.spec.ECParameterSpec
import java.security.spec.ECPoint
import java.security.spec.ECPublicKeySpec
import javax.crypto.Cipher
import javax.crypto.KeyAgreement
import javax.crypto.Mac
import javax.crypto.spec.IvParameterSpec
import javax.crypto.spec.SecretKeySpec

class SyncFrameCryptoSession {
    private val infoEnc = "SyncFrame-v0.4-AES256-ENC".toByteArray(Charsets.US_ASCII)
    private val infoMac = "SyncFrame-v0.4-HMAC256-MAC".toByteArray(Charsets.US_ASCII)
    private val rng = SecureRandom()

    private var keyPair: KeyPair? = null
    private var localX962: ByteArray = ByteArray(0)
    private var encKey: ByteArray? = null
    private var macKey: ByteArray? = null
    private var sendSeq: Long = 0L
    private var recvSeq: Long = 0L

    @Volatile var isEstablished: Boolean = false
        private set
    @Volatile var peerFingerprint: String = ""
        private set

    init {
        regenerate()
    }

    fun regenerate() {
        isEstablished = false
        encKey = null
        macKey = null
        sendSeq = 0L
        recvSeq = 0L
        peerFingerprint = ""
        try {
            val kpg = KeyPairGenerator.getInstance("EC")
            kpg.initialize(ECGenParameterSpec("secp256r1"))
            val kp = kpg.generateKeyPair()
            keyPair = kp
            localX962 = encodeX962Uncompressed(kp.public as ECPublicKey)
        } catch (_: Throwable) {
            localX962 = ByteArray(0)
        }
    }

    fun getLocalPublicKeyBase64(): String {
        return if (localX962.size == 65) Base64.encodeToString(localX962, Base64.NO_WRAP) else ""
    }

    fun establishWithPeerBase64(peerPubB64: String, sessionSalt: String = "SyncFrame-Bridge-v4"): Boolean {
        val kp = keyPair ?: return false
        if (peerPubB64.isBlank()) return false
        return try {
            val peerX962 = Base64.decode(peerPubB64.trim(), Base64.DEFAULT)
            if (peerX962.size != 65 || peerX962[0].toInt() != 0x04) return false

            val peerPub = decodeX962Uncompressed(peerX962)
            val ka = KeyAgreement.getInstance("ECDH")
            ka.init(kp.private)
            ka.doPhase(peerPub, true)
            val rawSecret = ka.generateSecret()

            val hashedSecret = MessageDigest.getInstance("SHA-256").digest(rawSecret)
            rawSecret.fill(0)

            val salt = sessionSalt.toByteArray(Charsets.UTF_8)
            val prk = hmacSha256(salt, hashedSecret)
            hashedSecret.fill(0)

            encKey = hkdfExpand(prk, infoEnc, 32)
            macKey = hkdfExpand(prk, infoMac, 32)
            prk.fill(0)

            sendSeq = 0L
            recvSeq = 0L
            peerFingerprint = computeFingerprint(peerX962)
            isEstablished = true
            true
        } catch (_: Throwable) {
            false
        }
    }

    @Synchronized
    fun encryptFrame(plaintext: String): String? {
        val ek = encKey ?: return null
        val mk = macKey ?: return null
        return try {
            val seq = ++sendSeq
            val iv = ByteArray(16)
            rng.nextBytes(iv)

            val cipher = Cipher.getInstance("AES/CBC/PKCS5Padding")
            cipher.init(Cipher.ENCRYPT_MODE, SecretKeySpec(ek, "AES"), IvParameterSpec(iv))
            val ct = cipher.doFinal(plaintext.toByteArray(Charsets.UTF_8))

            val body = ByteArray(8 + 16 + ct.size)
            ByteBuffer.wrap(body, 0, 8).putLong(seq)
            System.arraycopy(iv, 0, body, 8, 16)
            System.arraycopy(ct, 0, body, 24, ct.size)

            val tag = hmacSha256(mk, body)
            val packet = ByteArray(body.size + 32)
            System.arraycopy(body, 0, packet, 0, body.size)
            System.arraycopy(tag, 0, packet, body.size, 32)
            Base64.encodeToString(packet, Base64.NO_WRAP)
        } catch (_: Throwable) {
            null
        }
    }

    @Synchronized
    fun decryptFrame(base64Packet: String): String? {
        val ek = encKey ?: return null
        val mk = macKey ?: return null
        if (base64Packet.isBlank()) return null
        return try {
            val packet = Base64.decode(base64Packet.trim(), Base64.DEFAULT)
            if (packet.size < 8 + 16 + 16 + 32) return null

            val bodyLen = packet.size - 32
            val body = packet.copyOfRange(0, bodyLen)
            val expectedTag = hmacSha256(mk, body)

            var diff = 0
            for (i in 0 until 32) {
                diff = diff or (packet[bodyLen + i].toInt() xor expectedTag[i].toInt())
            }
            if (diff != 0) return null

            val seq = ByteBuffer.wrap(body, 0, 8).long
            if (seq <= recvSeq) return null

            val iv = body.copyOfRange(8, 24)
            val ct = body.copyOfRange(24, bodyLen)
            val cipher = Cipher.getInstance("AES/CBC/PKCS5Padding")
            cipher.init(Cipher.DECRYPT_MODE, SecretKeySpec(ek, "AES"), IvParameterSpec(iv))
            val plain = cipher.doFinal(ct)
            recvSeq = seq
            String(plain, Charsets.UTF_8)
        } catch (_: Throwable) {
            null
        }
    }

    private fun hmacSha256(key: ByteArray, data: ByteArray): ByteArray {
        val mac = Mac.getInstance("HmacSHA256")
        mac.init(SecretKeySpec(key, "HmacSHA256"))
        return mac.doFinal(data)
    }

    private fun hkdfExpand(prk: ByteArray, info: ByteArray, len: Int): ByteArray {
        val okm = ByteArray(len)
        var prev = ByteArray(0)
        var copied = 0
        var counter = 1
        while (copied < len) {
            val inp = ByteArray(prev.size + info.size + 1)
            if (prev.isNotEmpty()) System.arraycopy(prev, 0, inp, 0, prev.size)
            System.arraycopy(info, 0, inp, prev.size, info.size)
            inp[inp.size - 1] = counter.toByte()
            counter++
            prev = hmacSha256(prk, inp)
            val take = minOf(prev.size, len - copied)
            System.arraycopy(prev, 0, okm, copied, take)
            copied += take
        }
        return okm
    }

    private fun encodeX962Uncompressed(pub: ECPublicKey): ByteArray {
        val out = ByteArray(65)
        out[0] = 0x04
        val x = bigIntTo32(pub.w.affineX)
        val y = bigIntTo32(pub.w.affineY)
        System.arraycopy(x, 0, out, 1, 32)
        System.arraycopy(y, 0, out, 33, 32)
        return out
    }

    private fun decodeX962Uncompressed(raw: ByteArray): ECPublicKey {
        val x = BigInteger(1, raw.copyOfRange(1, 33))
        val y = BigInteger(1, raw.copyOfRange(33, 65))
        val params = AlgorithmParameters.getInstance("EC")
        params.init(ECGenParameterSpec("secp256r1"))
        val ecSpec = params.getParameterSpec(ECParameterSpec::class.java)
        val pubSpec = ECPublicKeySpec(ECPoint(x, y), ecSpec)
        return KeyFactory.getInstance("EC").generatePublic(pubSpec) as ECPublicKey
    }

    private fun bigIntTo32(v: BigInteger): ByteArray {
        val raw = v.toByteArray()
        val out = ByteArray(32)
        if (raw.size >= 32) {
            System.arraycopy(raw, raw.size - 32, out, 0, 32)
        } else {
            System.arraycopy(raw, 0, out, 32 - raw.size, raw.size)
        }
        return out
    }

    companion object {
        fun computeFingerprint(keyBytes: ByteArray): String {
            if (keyBytes.isEmpty()) return ""
            val h = MessageDigest.getInstance("SHA-256").digest(keyBytes)
            return (0 until 8).joinToString(":") { String.format("%02X", h[it].toInt() and 0xFF) }
        }
    }
}

object SensitiveClipboardFilter {
    private val rxPrivateKey = Regex("-----BEGIN\\s+[A-Z0-9\\s]*PRIVATE KEY-----")
    private val rxApiToken = Regex("\\b(?:sk-[A-Za-z0-9_\\-]{20,}|ghp_[A-Za-z0-9]{30,}|gho_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{30,}|AIza[0-9A-Za-z_\\-]{30,}|AKIA[0-9A-Z]{16}|xox[baprs]-[0-9A-Za-z\\-]{18,}|eyJ[A-Za-z0-9_\\-]{15,}\\.eyJ[A-Za-z0-9_\\-]{15,}\\.[A-Za-z0-9_\\-]{15,})\\b")
    private val rxCard = Regex("(?<!\\d)(?:\\d[ -]?){13,19}(?!\\d)")

    fun isMarkedSensitive(desc: ClipDescription?): Boolean {
        if (desc == null) return false
        return try {
            val extras = desc.extras ?: return false
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                if (extras.getBoolean(ClipDescription.EXTRA_IS_SENSITIVE, false)) return true
            }
            extras.getBoolean("android.content.extra.IS_SENSITIVE", false)
        } catch (_: Throwable) {
            false
        }
    }

    fun isSensitiveText(text: String?): Boolean {
        if (text.isNullOrBlank()) return false
        val t = text.trim()
        if (rxPrivateKey.containsMatchIn(t)) return true
        if (rxApiToken.containsMatchIn(t)) return true
        for (m in rxCard.findAll(t)) {
            val digits = m.value.filter { it in '0'..'9' }
            if (digits.length in 13..19 && passesLuhn(digits)) return true
        }
        return false
    }

    private fun passesLuhn(digits: String): Boolean {
        var sum = 0
        var dbl = false
        for (i in digits.length - 1 downTo 0) {
            var d = digits[i] - '0'
            if (dbl) {
                d *= 2
                if (d > 9) d -= 9
            }
            sum += d
            dbl = !dbl
        }
        return (sum % 10) == 0
    }
}
