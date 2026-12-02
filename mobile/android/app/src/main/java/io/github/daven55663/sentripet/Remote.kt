package io.github.daven55663.sentripet

import android.content.Context
import org.json.JSONArray
import org.json.JSONObject
import java.io.ByteArrayOutputStream
import java.io.IOException
import java.net.HttpURLConnection
import java.net.URI
import java.net.URL
import java.security.SecureRandom
import java.util.Base64

/**
 * "Away from home" (docs/phone-sync.md): the computer hands the phone a remote pass inside the snapshot it serves on
 * the same Wi-Fi; with it the phone reads the sealed copy the computer leaves on the relay. Every fetch on the same
 * Wi-Fi renews the pass for 14 days; after that the relay forgets it and the phone has to be home once.
 */
object RelayAddress {
    /** The relay's address without a trailing slash: https, or plain http only on this device (tests). Else null. */
    fun normalize(url: String): String? {
        val text = url.trim().trimEnd('/')
        val u = try { URI(text) } catch (e: Exception) { return null }
        val host = u.host ?: return null
        if (u.rawQuery != null || u.rawFragment != null || u.rawUserInfo != null) return null
        val path = u.rawPath ?: ""
        if (path.isNotEmpty() && !path.startsWith("/")) return null
        return when (u.scheme?.lowercase()) {
            "https" -> text
            "http" -> if (host == "127.0.0.1" || host == "localhost" || host == "[::1]" || host == "::1") text else null
            else -> null
        }
    }
}

/** The pass the phone holds (null once it expired or was refused), the relay and when the pass runs out. */
class RemoteState(val pass: ByteArray?, val relay: String, val expiresAt: Long) {
    val keys: RemoteKeys? by lazy { pass?.let(::RemoteKeys) }

    fun valid(now: Long): Boolean = pass != null && now < expiresAt

    /** Less than two days left: the app says so and reminds once. */
    fun endingSoon(now: Long): Boolean = valid(now) && expiresAt - now < 2 * DAY

    companion object {
        const val DAY = 86_400_000L
    }
}

/**
 * The remote pass in the app's private preferences, sealed with the Keystore key like the pairing secret; also the
 * phone's id for the relay's push list, whether the user wants notifications, and what was last registered.
 */
class RemoteStore(context: Context) {
    private val prefs = context.getSharedPreferences("remote", Context.MODE_PRIVATE)

    fun load(): RemoteState? {
        val relay = prefs.getString("relay", null) ?: return null
        val pass = prefs.getString("pass", null)?.let { KeystoreBox.open(Base64.getDecoder().decode(it)) }
        return RemoteState(pass, relay, prefs.getLong("expiresAt", 0))
    }

    /** The phone got the snapshot on the same Wi-Fi with a pass in it: keep it for its days from now. */
    fun renew(info: RemoteInfo, now: Long) {
        val old = load()
        val e = prefs.edit()
        if (old?.pass?.contentEquals(info.pass) != true) {
            e.putString("pass", Base64.getEncoder().encodeToString(KeystoreBox.seal(info.pass)))
        }
        e.putString("relay", info.relay).putLong("expiresAt", now + info.days * RemoteState.DAY).apply()
    }

    /** The pass ran out or the relay refused it: forget it, but remember that there was one (the app says it expired). */
    fun expire(now: Long) {
        val until = minOf(prefs.getLong("expiresAt", now), now)
        prefs.edit().remove("pass").remove("registered").putLong("expiresAt", until).apply()
    }

    /** "Away from home" is off on the computer: forget everything about it except the phone's own choices. */
    fun clear() {
        prefs.edit().remove("pass").remove("relay").remove("expiresAt").remove("registered").remove("remindedFor")
            .remove("pushRefused").remove("pushRefusedAt").apply()
    }

    /** Unpaired: forget everything. */
    fun forgetAll() {
        prefs.edit().clear().apply()
    }

    /** The phone's random id on the relay (16 bytes, hex), made once. */
    val deviceId: String
        get() = prefs.getString("device", null) ?: ByteArray(16).also { SecureRandom().nextBytes(it) }.toHex().also {
            prefs.edit().putString("device", it).apply()
        }

    var notify: Boolean
        get() = prefs.getBoolean("notify", false)
        set(v) { prefs.edit().putBoolean("notify", v).apply() }

    /** "relay|channel|push token" of the last successful registration, so the phone registers only when it changes. */
    var registered: String?
        get() = prefs.getString("registered", null)
        set(v) { prefs.edit().putString("registered", v).apply() }

    /** The relay that answered 501 (it has no credentials to send to this platform), and when; asked again a day later. */
    var pushRefused: String?
        get() = prefs.getString("pushRefused", null)
        set(v) { prefs.edit().putString("pushRefused", v).putLong("pushRefusedAt", System.currentTimeMillis()).apply() }

    val pushRefusedAt: Long get() = prefs.getLong("pushRefusedAt", 0)

    /** The expiry the two-day reminder was shown for (each renewal moves the expiry, so it can come again later). */
    var remindedFor: Long
        get() = prefs.getLong("remindedFor", 0)
        set(v) { prefs.edit().putLong("remindedFor", v).apply() }
}

/** The phone's requests to the relay (docs/phone-sync.md, "Relay requests"). */
object RelayClient {
    private const val MAX_BODY = 128 * 1024

    private fun open(remote: RemoteState, path: String, method: String): HttpURLConnection {
        val keys = remote.keys ?: throw IOException("no pass")
        val c = URL(remote.relay + "/v1/c/" + keys.channel + path).openConnection() as HttpURLConnection
        c.requestMethod = method
        c.connectTimeout = 5000
        c.readTimeout = 8000
        c.useCaches = false
        c.instanceFollowRedirects = false
        c.setRequestProperty("Authorization", "Bearer " + keys.read)
        return c
    }

    /** The relay's copy of the snapshot, opened with the relay key. */
    fun fetch(remote: RemoteState): FetchResult {
        val keys = remote.keys ?: return FetchResult.Failed(Problem.RemoteExpired, null)
        var c: HttpURLConnection? = null
        return try {
            c = open(remote, "/snapshot", "GET")
            when (val code = c.responseCode) {
                200 -> {
                    val body = c.inputStream.use { input ->
                        val out = ByteArrayOutputStream()
                        val buf = ByteArray(8192)
                        while (out.size() < MAX_BODY) {
                            val n = input.read(buf)
                            if (n < 0) break
                            out.write(buf, 0, n)
                        }
                        out.toByteArray()
                    }
                    val json = PhoneCrypto.open(keys.key, body)?.toString(Charsets.UTF_8)
                    val snapshot = json?.let(Snapshot::parse)
                    if (snapshot != null && json != null) FetchResult.Ok(snapshot, json, FROM)
                    else FetchResult.Failed(Problem.Unreadable, "relay")
                }
                404 -> FetchResult.Failed(Problem.RelayEmpty, "relay")
                401, 410 -> FetchResult.Failed(Problem.RemoteExpired, "relay: HTTP $code")
                else -> FetchResult.Failed(Problem.RelayUnreachable, "relay: HTTP $code")
            }
        } catch (e: IOException) {
            FetchResult.Failed(Problem.RelayUnreachable, "relay: ${e.message}")
        } finally {
            c?.disconnect()
        }
    }

    /** Asks the relay to pass notifications on to this phone's push token: the HTTP status (204, 501…), or -1. */
    fun register(remote: RemoteState, deviceId: String, platform: String, token: String, kinds: List<String>): Int =
        send(remote, "/devices/$deviceId", "PUT", JSONObject().put("platform", platform).put("token", token).put("kinds", JSONArray(kinds)).toString())

    fun unregister(remote: RemoteState, deviceId: String): Int = send(remote, "/devices/$deviceId", "DELETE", null)

    private fun send(remote: RemoteState, path: String, method: String, body: String?): Int {
        var c: HttpURLConnection? = null
        return try {
            c = open(remote, path, method)
            if (body != null) {
                val bytes = body.toByteArray(Charsets.UTF_8)
                c.doOutput = true
                c.setRequestProperty("Content-Type", "application/json")
                c.setFixedLengthStreamingMode(bytes.size)
                c.outputStream.use { it.write(bytes) }
            }
            c.responseCode
        } catch (e: IOException) {
            -1
        } finally {
            c?.disconnect()
        }
    }

    /** What [FetchResult.Ok.from] says for a snapshot that came through the relay. */
    const val FROM = "relay"
    val KINDS = listOf("done", "waiting", "permission")
}
