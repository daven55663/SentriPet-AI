package io.github.daven55663.sentripet

import android.content.Context
import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import java.net.URLDecoder
import java.security.KeyStore
import java.util.Base64
import javax.crypto.Cipher
import javax.crypto.KeyGenerator
import javax.crypto.SecretKey
import javax.crypto.spec.GCMParameterSpec

/** A pairing with one computer: the secret from its QR code, its name and where it is on the LAN. */
class Pairing(val secret: ByteArray, val name: String?, val lan: List<String>) {
    companion object {
        const val PREFIX = "sentripet://pair?"

        /** `sentripet://pair?v=1&s=…&n=…&l=…` (docs/phone-sync.md), or null when it is not one. Unknown parameters are ignored. */
        fun parse(link: String): Pairing? {
            val text = link.trim()
            if (!text.startsWith(PREFIX)) return null
            val params = text.removePrefix(PREFIX).split('&').mapNotNull { kv ->
                val i = kv.indexOf('=')
                if (i <= 0) null else kv.substring(0, i) to URLDecoder.decode(kv.substring(i + 1), "UTF-8")
            }.toMap()
            if (params["v"] != "1") return null
            val secret = PhoneCrypto.fromB64url(params["s"] ?: return null) ?: return null
            if (secret.size != 32) return null
            val lan = params["l"]?.split(',')?.map { it.trim() }?.filter { it.isNotEmpty() } ?: emptyList()
            return Pairing(secret, params["n"]?.takeIf { it.isNotBlank() }, lan)
        }
    }
}

/**
 * Keeps the pairing in the app's private preferences, the secret sealed with a key in the Android Keystore (which never
 * leaves the phone, so a copy of the preferences is useless elsewhere). Backups are off in the manifest.
 */
class PairingStore(context: Context) {
    private val prefs = context.getSharedPreferences("pairing", Context.MODE_PRIVATE)

    fun load(): Pairing? {
        val sealed = prefs.getString("secret", null) ?: return null
        val secret = KeystoreBox.open(Base64.getDecoder().decode(sealed)) ?: return null
        val lan = prefs.getString("lan", "")!!.split(',').filter { it.isNotBlank() }
        return Pairing(secret, prefs.getString("name", null), lan)
    }

    fun save(p: Pairing) {
        prefs.edit()
            .putString("secret", Base64.getEncoder().encodeToString(KeystoreBox.seal(p.secret)))
            .putString("name", p.name)
            .putString("lan", p.lan.joinToString(","))
            .apply()
    }

    /** The computer told its current addresses (they come first; the old ones stay as a fallback). */
    fun updateLan(current: List<String>) {
        val old = prefs.getString("lan", "")!!.split(',').filter { it.isNotBlank() }
        val merged = (current + old).distinct().take(6)
        if (merged != old) prefs.edit().putString("lan", merged.joinToString(",")).apply()
    }

    fun clear() {
        prefs.edit().clear().apply()
    }
}

internal object KeystoreBox {
    private const val ALIAS = "sentripet-pairing"

    private fun key(): SecretKey {
        val ks = KeyStore.getInstance("AndroidKeyStore").apply { load(null) }
        (ks.getKey(ALIAS, null) as? SecretKey)?.let { return it }
        val generator = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore")
        generator.init(
            KeyGenParameterSpec.Builder(ALIAS, KeyProperties.PURPOSE_ENCRYPT or KeyProperties.PURPOSE_DECRYPT)
                .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
                .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
                .setKeySize(256)
                .build()
        )
        return generator.generateKey()
    }

    fun seal(plain: ByteArray): ByteArray {
        val c = Cipher.getInstance("AES/GCM/NoPadding")
        c.init(Cipher.ENCRYPT_MODE, key())
        return c.iv + c.doFinal(plain)
    }

    fun open(box: ByteArray): ByteArray? = try {
        val c = Cipher.getInstance("AES/GCM/NoPadding")
        c.init(Cipher.DECRYPT_MODE, key(), GCMParameterSpec(128, box, 0, 12))
        c.doFinal(box, 12, box.size - 12)
    } catch (e: Exception) {
        null
    }
}
