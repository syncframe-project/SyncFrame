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
import javax.crypto.spec.GCMParameterSpec
import javax.crypto.spec.IvParameterSpec
import javax.crypto.spec.SecretKeySpec

/**
 * SyncFrame Secure v2 Android Cryptography Session:
 * - Wire-compatible with .NET 10 `SecureSessionV2`: ECDH P-256 + HKDF-SHA256 + Hardware `AES-256-GCM` with AAD (`sf2|ctrl|<seq>`).
 * - Computes matching 6-Digit SAS Trust Pinning Code (`sixDigitSas`) for MITM defense.
 * - Keeps legacy `encryptFrame/decryptFrame` (AES-256-CBC + HMAC-SHA256) for seamless backward compatibility.
 */
class SyncFrameCryptoSession {
    private val infoGcm = "SyncFrame-v0.5.1-AES256-GCM-KEY".toByteArray(Charsets.US_ASCII)
    private val infoEnc = "SyncFrame-v0.4-AES256-ENC".toByteArray(Charsets.US_ASCII)
    private val infoMac = "SyncFrame-v0.4-HMAC256-MAC".toByteArray(Charsets.US_ASCII)
    private val rng = SecureRandom()

    private var keyPair: KeyPair? = null
    private var localX962: ByteArray = ByteArray(0)
    private var gcmKey: ByteArray? = null
    private var encKey: ByteArray? = null
    private var macKey: ByteArray? = null
    private val nonceSalt4 = ByteArray(4)
    private var sendSeq: Long = 0L
    private var recvSeq: Long = 0L

    @Volatile var isEstablished: Boolean = false
        private set
    @Volatile var useGcmMode: Boolean = true
        private set
    @Volatile var localFingerprint: String = ""
        private set
    @Volatile var peerFingerprint: String = ""
        private set
    @Volatile var sixDigitSas: String = ""
        private set

    init { regenerate() }

    fun regenerate() {
        isEstablished = false
        gcmKey = null; encKey = null; macKey = null
        sendSeq = 0L; recvSeq = 0L
        peerFingerprint = ""; sixDigitSas = ""
        rng.nextBytes(nonceSalt4)
        try {
            val kpg = KeyPairGenerator.getInstance("EC")
            kpg.initialize(ECGenParameterSpec("secp256r1"), rng)
            val kp = kpg.generateKeyPair()
            keyPair = kp
            val pub = kp.public as ECPublicKey
            val x = toFixed32(pub.w.affineX)
            val y = toFixed32(pub.w.affineY)
            val raw = ByteArray(65)
            raw[0] = 0x04
            System.arraycopy(x, 0, raw, 1, 32)
            System.arraycopy(y, 0, raw, 33, 32)
            localX962 = raw
            localFingerprint = computeFingerprint(raw)
        } catch (_: Throwable) {
            localX962 = ByteArray(0)
        }
    }

    fun getLocalPublicKeyBase64(): String =
        if (localX962.size == 65) Base64.encodeToString(localX962, Base64.NO_WRAP) else ""

    fun exportGcmKeyCopy(): ByteArray? = gcmKey?.copyOf()

    fun establishWithPeerBase64(peerB64: String, preferGcm: Boolean = true, salt: String = "SyncFrame-Bridge-v5"): Boolean {
        val kp = keyPair ?: return false
        return try {
            val peerRaw = Base64.decode(peerB64.trim(), Base64.DEFAULT)
            if (peerRaw.size != 65 || peerRaw[0] != 0x04.toByte()) return false
            val px = BigInteger(1, peerRaw.copyOfRange(1, 33))
            val py = BigInteger(1, peerRaw.copyOfRange(33, 65))

            val params = AlgorithmParameters.getInstance("EC")
            params.init(ECGenParameterSpec("secp256r1"))
            val ecSpec = params.getParameterSpec(ECParameterSpec::class.java)
            val peerPub = KeyFactory.getInstance("EC").generatePublic(ECPublicKeySpec(ECPoint(px, py), ecSpec))

            val ka = KeyAgreement.getInstance("ECDH")
            ka.init(kp.private)
            ka.doPhase(peerPub, true)
            val rawSecret = ka.generateSecret()
            val hashedSecret = MessageDigest.getInstance("SHA-256").digest(rawSecret)
            rawSecret.fill(0)

            val prk = hmacSha256(salt.toByteArray(Charsets.UTF_8), hashedSecret)
            hashedSecret.fill(0)
            gcmKey = hkdfExpand(prk, infoGcm, 32)
            encKey = hkdfExpand(prk, infoEnc, 32)
            macKey = hkdfExpand(prk, infoMac, 32)
            prk.fill(0)

            useGcmMode = preferGcm
            sendSeq = 0L; recvSeq = 0L
            peerFingerprint = computeFingerprint(peerRaw)
            sixDigitSas = computeSixDigitSas(localFingerprint, peerFingerprint)
            isEstablished = true
            true
        } catch (_: Throwable) {
            isEstablished = false
            false
        }
    }

    @Synchronized
    fun encryptGcmFrame(plaintext: String, aadContext: String = "ctrl"): String? {
        val k = gcmKey ?: return null
        return try {
            val seq = ++sendSeq
            val nonce = ByteArray(12)
            System.arraycopy(nonceSalt4, 0, nonce, 0, 4)
            ByteBuffer.wrap(nonce, 4, 8).putLong(seq)

            val aad = "sf2|$aadContext|$seq".toByteArray(Charsets.UTF_8)
            val cipher = Cipher.getInstance("AES/GCM/NoPadding")
            cipher.init(Cipher.ENCRYPT_MODE, SecretKeySpec(k, "AES"), GCMParameterSpec(128, nonce))
            cipher.updateAAD(aad)
            val ctWithTag = cipher.doFinal(plaintext.toByteArray(Charsets.UTF_8))
            if (ctWithTag.size < 16) return null
            val ctLen = ctWithTag.size - 16

            // Wire format matches .NET 10 SecureSessionV2: [12B nonce][16B tag][N ciphertext]
            val packet = ByteArray(12 + 16 + ctLen)
            System.arraycopy(nonce, 0, packet, 0, 12)
            System.arraycopy(ctWithTag, ctLen, packet, 12, 16)
            if (ctLen > 0) System.arraycopy(ctWithTag, 0, packet, 28, ctLen)
            Base64.encodeToString(packet, Base64.NO_WRAP)
        } catch (_: Throwable) {
            null
        }
    }

    @Synchronized
    fun decryptGcmFrame(b64Packet: String, aadContext: String = "ctrl"): String? {
        val k = gcmKey ?: return null
        return try {
            val packet = Base64.decode(b64Packet.trim(), Base64.DEFAULT)
            if (packet.size < 28) return null
            val nonce = packet.copyOfRange(0, 12)
            val tag = packet.copyOfRange(12, 28)
            val ctLen = packet.size - 28
            val seq = ByteBuffer.wrap(nonce, 4, 8).long
            if (seq <= recvSeq) return null

            // Java AES/GCM expects [ciphertext || tag]
            val ctWithTag = ByteArray(ctLen + 16)
            if (ctLen > 0) System.arraycopy(packet, 28, ctWithTag, 0, ctLen)
            System.arraycopy(tag, 0, ctWithTag, ctLen, 16)

            val aad = "sf2|$aadContext|$seq".toByteArray(Charsets.UTF_8)
            val cipher = Cipher.getInstance("AES/GCM/NoPadding")
            cipher.init(Cipher.DECRYPT_MODE, SecretKeySpec(k, "AES"), GCMParameterSpec(128, nonce))
            cipher.updateAAD(aad)
            val plain = cipher.doFinal(ctWithTag)
            recvSeq = seq
            String(plain, Charsets.UTF_8)
        } catch (_: Throwable) {
            null
        }
    }

    @Synchronized
    fun encryptFrame(plaintext: String): String? {
        val ek = encKey ?: return null
        val mk = macKey ?: return null
        return try {
            val seq = ++sendSeq
            val iv = ByteArray(16).also { rng.nextBytes(it) }
            val cipher = Cipher.getInstance("AES/CBC/PKCS5Padding")
            cipher.init(Cipher.ENCRYPT_MODE, SecretKeySpec(ek, "AES"), IvParameterSpec(iv))
            val ct = cipher.doFinal(plaintext.toByteArray(Charsets.UTF_8))
            val body = ByteBuffer.allocate(8 + 16 + ct.size).putLong(seq).put(iv).put(ct).array()
            val mac = hmacSha256(mk, body)
            val pkt = ByteArray(body.size + mac.size)
            System.arraycopy(body, 0, pkt, 0, body.size)
            System.arraycopy(mac, 0, pkt, body.size, mac.size)
            Base64.encodeToString(pkt, Base64.NO_WRAP)
        } catch (_: Throwable) { null }
    }

    @Synchronized
    fun decryptFrame(b64Packet: String): String? {
        val ek = encKey ?: return null
        val mk = macKey ?: return null
        return try {
            val pkt = Base64.decode(b64Packet.trim(), Base64.DEFAULT)
            if (pkt.size < 8 + 16 + 16 + 32) return null
            val bodyLen = pkt.size - 32
            val body = pkt.copyOfRange(0, bodyLen)
            val recvMac = pkt.copyOfRange(bodyLen, pkt.size)
            if (!MessageDigest.isEqual(recvMac, hmacSha256(mk, body))) return null
            val seq = ByteBuffer.wrap(body, 0, 8).long
            if (seq <= recvSeq) return null
            val iv = body.copyOfRange(8, 24)
            val ct = body.copyOfRange(24, body.size)
            val cipher = Cipher.getInstance("AES/CBC/PKCS5Padding")
            cipher.init(Cipher.DECRYPT_MODE, SecretKeySpec(ek, "AES"), IvParameterSpec(iv))
            val plain = cipher.doFinal(ct)
            recvSeq = seq
            String(plain, Charsets.UTF_8)
        } catch (_: Throwable) { null }
    }

    private fun toFixed32(bi: BigInteger): ByteArray {
        val src = bi.toByteArray()
        val dst = ByteArray(32)
        if (src.size >= 32) System.arraycopy(src, src.size - 32, dst, 0, 32)
        else System.arraycopy(src, 0, dst, 32 - src.size, src.size)
        return dst
    }

    private fun hmacSha256(key: ByteArray, data: ByteArray): ByteArray {
        val mac = Mac.getInstance("HmacSHA256")
        mac.init(SecretKeySpec(key, "HmacSHA256"))
        return mac.doFinal(data)
    }

    private fun hkdfExpand(prk: ByteArray, info: ByteArray, outLen: Int): ByteArray {
        val input = ByteArray(info.size + 1)
        System.arraycopy(info, 0, input, 0, info.size)
        input[info.size] = 0x01
        return hmacSha256(prk, input).copyOf(outLen)
    }

    private fun computeFingerprint(keyBytes: ByteArray): String {
        val h = MessageDigest.getInstance("SHA-256").digest(keyBytes)
        return (0 until 8).joinToString(":") { String.format("%02X", h[it].toInt() and 0xFF) }
    }

    companion object {
        fun computeSixDigitSas(fpA: String, fpB: String): String {
            val ordered = listOf(fpA, fpB).sorted()
            val h = MessageDigest.getInstance("SHA-256").digest("${ordered[0]}|${ordered[1]}|SyncFrame-SAS-v2".toByteArray(Charsets.UTF_8))
            val u32 = ((h[0].toLong() and 0xFFL)) or
                ((h[1].toLong() and 0xFFL) shl 8) or
                ((h[2].toLong() and 0xFFL) shl 16) or
                ((h[3].toLong() and 0xFFL) shl 24)
            return String.format("%06d", u32 % 1_000_000L)
        }
    }
}

object SensitiveClipboardFilter {
    private val rxPrivateKey = Regex("-----BEGIN\\s+[A-Z0-9\\s]*PRIVATE KEY-----")
    private val rxApiToken = Regex("\\b(?:sk-[A-Za-z0-9_\\-]{20,}|ghp_[A-Za-z0-9]{30,}|gho_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{30,}|AIza[0-9A-Za-z_\\-]{30,}|AKIA[0-9A-Z]{16}|eyJ[A-Za-z0-9_\\-]{15,}\\.eyJ[A-Za-z0-9_\\-]{15,}\\.[A-Za-z0-9_\\-]{15,})\\b")
    private val rxCard = Regex("(?<!\\d)(?:\\d[ -]?){13,19}(?!\\d)")

    fun isMarkedSensitive(desc: ClipDescription?): Boolean {
        if (desc == null) return false
        return try {
            val extras = desc.extras ?: return false
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                if (extras.getBoolean(ClipDescription.EXTRA_IS_SENSITIVE, false)) return true
            }
            extras.getBoolean("android.content.extra.IS_SENSITIVE", false)
        } catch (_: Throwable) { false }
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
        var sum = 0; var dbl = false
        for (i in digits.length - 1 downTo 0) {
            var d = digits[i] - '0'
            if (dbl) { d *= 2; if (d > 9) d -= 9 }
            sum += d; dbl = !dbl
        }
        return (sum % 10) == 0
    }
}
