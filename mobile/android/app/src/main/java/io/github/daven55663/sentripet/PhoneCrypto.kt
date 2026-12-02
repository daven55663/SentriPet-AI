package io.github.daven55663.sentripet

import java.security.GeneralSecurityException
import java.security.MessageDigest
import java.security.SecureRandom
import java.util.Base64
import javax.crypto.Cipher
import javax.crypto.Mac
import javax.crypto.spec.GCMParameterSpec
import javax.crypto.spec.SecretKeySpec

/**
 * The phone's side of docs/phone-sync.md: the three values derived from the pairing secret (HKDF-SHA256, empty salt)
 * and the sealed message `0x01 ‖ nonce (12) ‖ ciphertext ‖ tag (16)` with the first byte as associated data.
 * mobile/shared/test-vectors.json checks it against the desktop (see PhoneCryptoTest).
 */
object PhoneCrypto {
    const val VERSION: Byte = 1
    private const val NONCE = 12
    private const val TAG = 16

    fun key(secret: ByteArray): ByteArray = hkdf(secret, "SentriPet phone v1 key", 32)

    fun channel(secret: ByteArray): String = hkdf(secret, "SentriPet phone v1 channel", 16).toHex()

    fun token(secret: ByteArray): String = b64url(hkdf(secret, "SentriPet phone v1 token", 32))

    /** HKDF-SHA256 (RFC 5869). An empty salt is HashLen zero bytes, which HMAC treats the same. */
    fun hkdf(ikm: ByteArray, info: String, length: Int): ByteArray {
        val mac = Mac.getInstance("HmacSHA256")
        mac.init(SecretKeySpec(ByteArray(32), "HmacSHA256"))
        val prk = mac.doFinal(ikm)
        mac.init(SecretKeySpec(prk, "HmacSHA256"))
        val out = ByteArray(length)
        var t = ByteArray(0)
        var pos = 0
        var counter = 1
        while (pos < length) {
            mac.update(t)
            mac.update(info.toByteArray(Charsets.US_ASCII))
            mac.update(counter.toByte())
            t = mac.doFinal()
            val n = minOf(t.size, length - pos)
            System.arraycopy(t, 0, out, pos, n)
            pos += n
            counter++
        }
        return out
    }

    /** Seals a message as the desktop does (the phone only opens them; this is for the tests and a later relay). */
    fun seal(key: ByteArray, plaintext: ByteArray, nonce: ByteArray = ByteArray(NONCE).also { SecureRandom().nextBytes(it) }): ByteArray {
        require(nonce.size == NONCE)
        val c = Cipher.getInstance("AES/GCM/NoPadding")
        c.init(Cipher.ENCRYPT_MODE, SecretKeySpec(key, "AES"), GCMParameterSpec(TAG * 8, nonce))
        c.updateAAD(byteArrayOf(VERSION))
        return byteArrayOf(VERSION) + nonce + c.doFinal(plaintext)
    }

    /** The plaintext, or null when the message is not ours (another key, changed on the way, another version). */
    fun open(key: ByteArray, envelope: ByteArray): ByteArray? {
        if (envelope.size < 1 + NONCE + TAG || envelope[0] != VERSION) return null
        return try {
            val c = Cipher.getInstance("AES/GCM/NoPadding")
            c.init(Cipher.DECRYPT_MODE, SecretKeySpec(key, "AES"), GCMParameterSpec(TAG * 8, envelope, 1, NONCE))
            c.updateAAD(byteArrayOf(VERSION))
            c.doFinal(envelope, 1 + NONCE, envelope.size - 1 - NONCE)
        } catch (e: GeneralSecurityException) {
            null
        }
    }

    /** What the relay keeps of a token: the SHA-256 of its ASCII text, lowercase hex. */
    fun tokenHash(token: String): String = MessageDigest.getInstance("SHA-256").digest(token.toByteArray(Charsets.US_ASCII)).toHex()

    fun b64url(b: ByteArray): String = Base64.getUrlEncoder().withoutPadding().encodeToString(b)

    fun fromB64url(s: String): ByteArray? = try {
        Base64.getUrlDecoder().decode(s.trim())
    } catch (e: IllegalArgumentException) {
        null
    }
}

/**
 * The four values the relay uses, derived from the remote pass the computer hands over on the same Wi-Fi
 * (docs/phone-sync.md, "Away from home"). The phone uses the key, the channel and the read token; the write token is
 * the computer's (here for the test vectors).
 */
class RemoteKeys(pass: ByteArray) {
    val key: ByteArray = PhoneCrypto.hkdf(pass, "SentriPet relay v1 key", 32)
    val channel: String = PhoneCrypto.hkdf(pass, "SentriPet relay v1 channel", 16).toHex()
    val read: String = PhoneCrypto.b64url(PhoneCrypto.hkdf(pass, "SentriPet relay v1 read", 32))
    val write: String = PhoneCrypto.b64url(PhoneCrypto.hkdf(pass, "SentriPet relay v1 write", 32))
    val readHash: String get() = PhoneCrypto.tokenHash(read)
}

fun ByteArray.toHex(): String = joinToString("") { "%02x".format(it) }

fun String.hexToBytes(): ByteArray = chunked(2).map { it.toInt(16).toByte() }.toByteArray()
