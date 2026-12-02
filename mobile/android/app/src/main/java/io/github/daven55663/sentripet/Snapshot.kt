package io.github.daven55663.sentripet

import org.json.JSONArray
import org.json.JSONException
import org.json.JSONObject
import java.time.Instant
import java.time.format.DateTimeParseException

/** The usage snapshot (docs/phone-sync.md, format "sentripet-phone" version 1). */
class Snapshot(
    val version: Int,
    val appVersion: String?,
    val language: String?,
    val updatedAt: Instant,
    val lan: List<String>,
    val providers: List<Provider>,
    val events: List<AgentEvent>,
    /** Only in the snapshot from the same Wi-Fi while "away from home" is on: the remote pass and the relay. */
    val remote: RemoteInfo? = null,
) {
    companion object {
        const val FORMAT = "sentripet-phone"

        /** Null when it is not a snapshot this app understands (another format, a newer major version). */
        fun parse(json: String): Snapshot? = try {
            val o = JSONObject(json)
            if (o.str("format") != FORMAT || o.optInt("version") != 1) null
            else Snapshot(
                version = o.optInt("version"),
                appVersion = o.str("appVersion"),
                language = o.str("language"),
                updatedAt = o.time("updatedAt") ?: Instant.EPOCH,
                lan = o.strings("lan"),
                providers = o.objects("providers").map(Provider::parse),
                events = o.objects("events").mapNotNull(AgentEvent::parse),
                remote = o.optJSONObject("remote")?.let(RemoteInfo::parse),
            )
        } catch (e: JSONException) {
            null
        }
    }
}

class Provider(
    val id: String,
    val name: String,
    val color: Long,
    val plan: String?,
    val hasData: Boolean,
    val active: Boolean,
    val stale: Boolean,
    val unlimited: Boolean,
    val remaining: Double?,
    val mood: String,
    val observedAt: Instant?,
    val meters: List<Meter>,
    val resetCredits: Int?,
    val nextCreditExpiry: Instant?,
) {
    /** Remaining % right now: a window whose reset time has passed counts as full again. */
    fun remainingAt(now: Instant): Double? {
        if (!hasData || unlimited) return null
        val left = meters.mapNotNull { it.remainingAt(now) }
        return left.minOrNull() ?: remaining
    }

    /** The limited window that runs out first right now (the one the widget shows). */
    fun tightest(now: Instant): Meter? = meters.filter { it.remainingAt(now) != null }.minByOrNull { it.remainingAt(now)!! }

    companion object {
        fun parse(o: JSONObject): Provider {
            val credits = o.optJSONObject("resetCredits")
            return Provider(
                id = o.str("id") ?: "",
                name = o.str("name") ?: o.str("id") ?: "?",
                color = parseColor(o.str("color")),
                plan = o.str("plan"),
                hasData = o.optBoolean("hasData"),
                active = o.optBoolean("active"),
                stale = o.optBoolean("stale"),
                unlimited = o.optBoolean("unlimited"),
                remaining = o.num("remaining"),
                mood = o.str("mood") ?: "unknown",
                observedAt = o.time("observedAt"),
                meters = o.objects("meters").map(Meter::parse),
                resetCredits = credits?.takeIf { !it.isNull("available") }?.optInt("available"),
                nextCreditExpiry = credits?.time("nextExpiry"),
            )
        }

        /** "#RRGGBB" as 0xAARRGGBB (grey when missing). */
        fun parseColor(hex: String?): Long {
            val h = hex?.removePrefix("#")
            if (h == null || h.length != 6) return 0xFF9CA3AF
            return try { 0xFF000000 or h.toLong(16) } catch (e: NumberFormatException) { 0xFF9CA3AF }
        }
    }
}

class Meter(
    val key: String,
    val label: String,
    val shortLabel: String?,
    val windowMinutes: Int?,
    val unlimited: Boolean,
    val remaining: Double?,
    val estimated: Boolean,
    val resetsAt: Instant?,
    val resetEstimated: Boolean,
    val runsOutAt: Instant?,
    val value: String?,
) {
    fun hasReset(now: Instant): Boolean = resetsAt != null && !resetsAt.isAfter(now)

    fun remainingAt(now: Instant): Double? = when {
        unlimited || remaining == null -> null
        hasReset(now) -> 100.0
        else -> remaining
    }

    companion object {
        fun parse(o: JSONObject) = Meter(
            key = o.str("key") ?: "",
            label = o.str("label") ?: "",
            shortLabel = o.str("shortLabel"),
            windowMinutes = if (o.isNull("windowMinutes")) null else o.optInt("windowMinutes"),
            unlimited = o.optBoolean("unlimited"),
            remaining = o.num("remaining"),
            estimated = o.optBoolean("estimated"),
            resetsAt = o.time("resetsAt"),
            resetEstimated = o.optBoolean("resetEstimated"),
            runsOutAt = o.time("runsOutAt"),
            value = o.str("value"),
        )
    }
}

/** The snapshot's `remote`: the pass (32 bytes), the relay's address and how many days the pass lasts from now. */
class RemoteInfo(val pass: ByteArray, val relay: String, val days: Int) {
    companion object {
        /** Null when something is missing or not acceptable (another length, a relay that is not https). */
        fun parse(o: JSONObject): RemoteInfo? {
            val pass = PhoneCrypto.fromB64url(o.str("pass") ?: return null) ?: return null
            if (pass.size != 32) return null
            val relay = RelayAddress.normalize(o.str("relay") ?: return null) ?: return null
            val days = o.optInt("days", 14).coerceIn(1, 14)
            return RemoteInfo(pass, relay, days)
        }
    }
}

/** Claude Code or Codex finished a turn (done) or waits for the user (waiting, permission). */
class AgentEvent(val provider: String, val kind: String, val at: Instant, val seconds: Double?) {
    companion object {
        fun parse(o: JSONObject): AgentEvent? {
            val at = o.time("at") ?: return null
            return AgentEvent(o.str("provider") ?: "", o.str("kind") ?: "", at, o.num("seconds"))
        }
    }
}

// ---------------------------------------------------------------- org.json helpers (null-safe on both Android and the JVM)

private fun JSONObject.str(k: String): String? = if (isNull(k)) null else optString(k)

private fun JSONObject.num(k: String): Double? = if (isNull(k)) null else optDouble(k).takeIf { !it.isNaN() }

private fun JSONObject.time(k: String): Instant? = str(k)?.let {
    try { Instant.parse(it) } catch (e: DateTimeParseException) { null }
}

private fun JSONObject.objects(k: String): List<JSONObject> {
    val a: JSONArray = optJSONArray(k) ?: return emptyList()
    return (0 until a.length()).mapNotNull { a.optJSONObject(it) }
}

private fun JSONObject.strings(k: String): List<String> {
    val a: JSONArray = optJSONArray(k) ?: return emptyList()
    return (0 until a.length()).mapNotNull { if (a.isNull(it)) null else a.optString(it) }
}
