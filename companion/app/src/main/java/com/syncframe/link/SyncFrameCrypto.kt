package com.syncframe.link

import android.util.Base64
import java.math.BigInteger
import java.nio.ByteBuffer
import java.nio.charset.StandardCharsets
import java.security.KeyFactory
import java.security.KeyPairGenerator
import java.security.MessageDigest
import java.security.SecureRandom
import java.security.interfaces.ECPrivateKey
import java.security.interfaces.ECPublicKey
import java.security.spec.ECGenParameterSpec
import java.security.spec.ECPoint
import java.security.spec.ECPublicKeySpec
import java.util.concurrent.atomic.AtomicLong
import javax.crypto.Cipher
import javax.crypto.KeyAgreement
import javax.crypto.Mac
import javax.crypto.spec.GCMParameterSpec
import javax.crypto.spec.SecretKeySpec

class SyncFrameCryptoSession {
    private val rng = SecureRandom()
    private val sendCounter = AtomicLong(1L)
    private var localPrivate: ECPrivateKey? = null
    private var localPublicX962: ByteArray = ByteArray(0)
    @Volatile private var sessionKey: ByteArray? = null
    @Volatile var sasCode: String = ""
        private set

    init { regenerate() }

    fun isEstablished(): Boolean = sessionKey != null

    fun regenerate() {
        val kpg = KeyPairGenerator.getInstance("EC")
        kpg.initialize(ECGenParameterSpec("secp256r1"), rng)
        val kp = kpg.generateKeyPair()
        localPrivate = kp.private as ECPrivateKey
        localPublicX962 = encodeUncompressedX962((kp.public as ECPublicKey).w)
        sessionKey = null
        sasCode = ""
    }

    fun getLocalPublicKeyBase64(): String = Base64.encodeToString(localPublicX962, Base64.NO_WRAP)

    fun establishWithPeerBase64(peerB64: String): Boolean {
        return try {
            val peerBytes = Base64.decode(peerB64.trim(), Base64.DEFAULT)
            if (peerBytes.size != 65 || peerBytes[0] != 0x04.toByte()) return false
            val priv = localPrivate ?: return false
            val x = BigInteger(1, peerBytes.copyOfRange(1, 33))
            val y = BigInteger(1, peerBytes.copyOfRange(33, 65))
            val peerPub = KeyFactory.getInstance("EC").generatePublic(ECPublicKeySpec(ECPoint(x, y), priv.params))

            val ka = KeyAgreement.getInstance("ECDH")
            ka.init(priv); ka.doPhase(peerPub, true)
            val sharedSecret = ka.generateSecret()

            val prk = hmacSha256(ByteArray(32), sharedSecret)
            val okm = hkdfExpand(prk, "SyncFrame-STP3-E2E-v2".toByteArray(StandardCharsets.US_ASCII), 32)
            sessionKey = okm
            sasCode = deriveSas6Digits(okm)
            true
        } catch (_: Throwable) { sessionKey = null; false }
    }

    fun encryptText(plain: String, aad: String = "sf2|ctrl"): Triple<String, String, String>? {
        val key = sessionKey ?: return null
        return try {
            val nonce = ByteArray(12)
            val rand4 = ByteArray(4); rng.nextBytes(rand4)
            System.arraycopy(rand4, 0, nonce, 0, 4)
            ByteBuffer.wrap(nonce, 4, 8).putLong(sendCounter.getAndIncrement())

            val cipher = Cipher.getInstance("AES/GCM/NoPadding")
            cipher.init(Cipher.ENCRYPT_MODE, SecretKeySpec(key, "AES"), GCMParameterSpec(128, nonce))
            if (aad.isNotEmpty()) cipher.updateAAD(aad.toByteArray(StandardCharsets.UTF_8))
            val combined = cipher.doFinal(plain.toByteArray(StandardCharsets.UTF_8))
            val ctLen = combined.size - 16
            Triple(
                Base64.encodeToString(nonce, Base64.NO_WRAP),
                Base64.encodeToString(combined.copyOfRange(ctLen, combined.size), Base64.NO_WRAP),
                Base64.encodeToString(combined.copyOfRange(0, ctLen), Base64.NO_WRAP)
            )
        } catch (_: Throwable) { null }
    }

    fun decryptText(nonceB64: String, tagB64: String, ctB64: String, aad: String = "sf2|ctrl"): String? {
        val key = sessionKey ?: return null
        return try {
            val nonce = Base64.decode(nonceB64, Base64.DEFAULT)
            val tag = Base64.decode(tagB64, Base64.DEFAULT)
            val ct = Base64.decode(ctB64, Base64.DEFAULT)
            val combined = ByteArray(ct.size + tag.size)
            System.arraycopy(ct, 0, combined, 0, ct.size)
            System.arraycopy(tag, 0, combined, ct.size, tag.size)
            val cipher = Cipher.getInstance("AES/GCM/NoPadding")
            cipher.init(Cipher.DECRYPT_MODE, SecretKeySpec(key, "AES"), GCMParameterSpec(128, nonce))
            if (aad.isNotEmpty()) cipher.updateAAD(aad.toByteArray(StandardCharsets.UTF_8))
            String(cipher.doFinal(combined), StandardCharsets.UTF_8)
        } catch (_: Throwable) { null }
    }

    private fun encodeUncompressedX962(pt: ECPoint): ByteArray {
        val out = ByteArray(65); out[0] = 0x04
        copyBigInt32(pt.affineX, out, 1); copyBigInt32(pt.affineY, out, 33)
        return out
    }

    private fun copyBigInt32(bi: BigInteger, dst: ByteArray, offset: Int) {
        val b = bi.toByteArray()
        val srcOff = if (b.size > 32) b.size - 32 else 0
        val len = minOf(b.size, 32)
        System.arraycopy(b, srcOff, dst, offset + (32 - len), len)
    }

    private fun hmacSha256(key: ByteArray, data: ByteArray): ByteArray {
        val mac = Mac.getInstance("HmacSHA256")
        mac.init(SecretKeySpec(key, "HmacSHA256"))
        return mac.doFinal(data)
    }

    private fun hkdfExpand(prk: ByteArray, info: ByteArray, outLen: Int): ByteArray {
        val input = ByteArray(info.size + 1)
        System.arraycopy(info, 0, input, 0, info.size); input[info.size] = 1
        return hmacSha256(prk, input).copyOf(outLen)
    }

    private fun deriveSas6Digits(key: ByteArray): String {
        val h = MessageDigest.getInstance("SHA-256").digest(key)
        val v = ((h[0].toLong() and 0xFF) shl 24) or ((h[1].toLong() and 0xFF) shl 16) or
                ((h[2].toLong() and 0xFF) shl 8) or (h[3].toLong() and 0xFF)
        val code = (v % 1000000L).toInt()
        return String.format("%03d %03d", code / 1000, code % 1000)
    }
}
