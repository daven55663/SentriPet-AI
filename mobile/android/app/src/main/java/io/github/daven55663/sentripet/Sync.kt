package io.github.daven55663.sentripet

import android.content.Context
import android.net.ConnectivityManager
import android.net.NetworkCapabilities
import androidx.glance.appwidget.updateAll
import androidx.work.Constraints
import androidx.work.CoroutineWorker
import androidx.work.ExistingPeriodicWorkPolicy
import androidx.work.NetworkType
import androidx.work.PeriodicWorkRequestBuilder
import androidx.work.WorkManager
import androidx.work.WorkerParameters
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import java.io.File
import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL
import java.util.concurrent.TimeUnit

/** Why the last attempt brought no snapshot. the last three come from the relay (away from home). */
enum class Problem { NoAddress, Unreachable, Unauthorized, NotReady, Unreadable, RemoteExpired, RelayEmpty, RelayUnreachable }

sealed class FetchResult {
    class Ok(val snapshot: Snapshot, val json: String, val from: String) : FetchResult()
    class Failed(val problem: Problem, val detail: String?) : FetchResult()
}

/** Asks the computer on the LAN for the sealed snapshot (`GET /sentripet/v1/snapshot` with the token) and opens it. */
object SnapshotClient {
    private const val MAX_BODY = 1 shl 20

    /** [quick]: the relay is there to fall back on, so a computer that does not answer is given up on sooner. */
    fun fetch(p: Pairing, quick: Boolean = false): FetchResult {
        if (p.lan.isEmpty()) return FetchResult.Failed(Problem.NoAddress, null)
        val key = PhoneCrypto.key(p.secret)
        val token = PhoneCrypto.token(p.secret)
        var last = FetchResult.Failed(Problem.Unreachable, null)
        for (address in p.lan.distinct()) {
            var c: HttpURLConnection? = null
            try {
                c = URL("http://$address/sentripet/v1/snapshot").openConnection() as HttpURLConnection
                c.connectTimeout = if (quick) 1500 else 3000
                c.readTimeout = if (quick) 3000 else 4000
                c.useCaches = false
                c.setRequestProperty("Authorization", "Bearer $token")
                when (val code = c.responseCode) {
                    200 -> {
                        val body = c.inputStream.use { input ->
                            val out = java.io.ByteArrayOutputStream()
                            val buf = ByteArray(8192)
                            while (out.size() < MAX_BODY) {
                                val n = input.read(buf)
                                if (n < 0) break
                                out.write(buf, 0, n)
                            }
                            out.toByteArray()
                        }
                        val plain = PhoneCrypto.open(key, body)
                        val json = plain?.toString(Charsets.UTF_8)
                        val snapshot = json?.let(Snapshot::parse)
                        if (snapshot != null) return FetchResult.Ok(snapshot, json, address)
                        last = FetchResult.Failed(Problem.Unreadable, address)
                    }
                    401 -> last = FetchResult.Failed(Problem.Unauthorized, address)
                    503 -> if (last.problem == Problem.Unreachable) last = FetchResult.Failed(Problem.NotReady, address)
                    else -> if (last.problem == Problem.Unreachable) last = FetchResult.Failed(Problem.Unreachable, "$address: HTTP $code")
                }
            } catch (e: IOException) {
                if (last.problem == Problem.Unreachable) last = FetchResult.Failed(Problem.Unreachable, "$address: ${e.message}")
            } finally {
                c?.disconnect()
            }
        }
        return last
    }
}

/** What the app and the widget show: the newest snapshot, when it came and from where, and the last problem. */
class SyncView(
    val paired: Boolean,
    val computer: String?,
    val snapshot: Snapshot?,
    val fetchedAt: Long?,
    val from: String?,
    val problem: Problem?,
    val problemAt: Long?,
    /** Away from home: the pass (or that it expired) and the relay; null while it is off on the computer. */
    val remote: RemoteState? = null,
)

/** The newest snapshot in the app's files (plain JSON in private storage) and the state of the last attempt. */
class SyncState(private val context: Context) {
    private val prefs = context.getSharedPreferences("sync", Context.MODE_PRIVATE)
    private val file get() = File(context.filesDir, "snapshot.json")

    fun view(): SyncView {
        val pairing = PairingStore(context).load()
        val snapshot = if (pairing != null && file.exists()) Snapshot.parse(file.readText()) else null
        return SyncView(
            paired = pairing != null,
            computer = pairing?.name,
            snapshot = snapshot,
            fetchedAt = prefs.getLong("fetchedAt", 0).takeIf { it > 0 && snapshot != null },
            from = prefs.getString("from", null),
            problem = prefs.getString("problem", null)?.let { runCatching { Problem.valueOf(it) }.getOrNull() },
            problemAt = prefs.getLong("problemAt", 0).takeIf { it > 0 },
            remote = if (pairing != null) RemoteStore(context).load() else null,
        )
    }

    fun saved(json: String, from: String, now: Long) {
        val tmp = File(context.filesDir, "snapshot.json.tmp")
        tmp.writeText(json)
        tmp.renameTo(file)
        prefs.edit().putLong("fetchedAt", now).putString("from", from).remove("problem").remove("problemAt").apply()
    }

    fun failed(problem: Problem, now: Long) {
        prefs.edit().putString("problem", problem.name).putLong("problemAt", now).apply()
    }

    fun clear() {
        file.delete()
        prefs.edit().clear().apply()
    }
}

object Sync {
    private const val WORK = "sentripet-sync"

    /**
     * Fetches now, keeps the result and redraws the widgets. Null when the phone is not paired. On the same Wi-Fi the
     * computer answers directly (and renews the remote pass); elsewhere, or when it does not answer, the relay's copy
     * is used while the pass is valid.
     */
    suspend fun refresh(context: Context): FetchResult? {
        val result = withContext(Dispatchers.IO) {
            val store = PairingStore(context)
            val pairing = store.load() ?: return@withContext null
            val remotes = RemoteStore(context)
            val state = SyncState(context)
            var remote = remotes.load()
            if (remote?.pass != null && !remote.valid(System.currentTimeMillis())) {
                remotes.expire(System.currentTimeMillis())
                remote = remotes.load()
            }
            val away = remote?.valid(System.currentTimeMillis()) == true
            val local = onLocalNetwork(context)
            // on mobile data the computer's LAN address cannot answer: straight to the relay
            val lan = if (away && !local) null else SnapshotClient.fetch(pairing, quick = away)
            if (lan is FetchResult.Ok) {
                val now = System.currentTimeMillis()
                state.saved(withoutPass(lan.json), lan.from, now)
                if (lan.snapshot.lan.isNotEmpty()) store.updateLan(lan.snapshot.lan)
                val info = lan.snapshot.remote
                if (info != null) remotes.renew(info, now) else if (remote != null) remotes.clear()
                Push.sync(context)
                return@withContext lan
            }
            val relay = if (away) RelayClient.fetch(remote!!) else null
            val now = System.currentTimeMillis()
            if (relay is FetchResult.Ok) {
                state.saved(relay.json, relay.from, now)
                Push.sync(context)
                return@withContext relay
            }
            if ((relay as? FetchResult.Failed)?.problem == Problem.RemoteExpired) remotes.expire(now)
            val problem = problem(
                (lan as? FetchResult.Failed)?.problem, (relay as? FetchResult.Failed)?.problem,
                remoteExpired = remote != null && !away, local = local,
            )
            state.failed(problem, now)
            FetchResult.Failed(problem, (relay as? FetchResult.Failed)?.detail ?: (lan as? FetchResult.Failed)?.detail)
        }
        UsageWidget().updateAll(context)
        // two days before the pass runs out (once per expiry; renewed passes move the expiry)
        Notifier.remindIfEnding(context)
        return result
    }

    /**
     * What to tell the user when neither way brought a snapshot: a new key on the computer first; then what the relay
     * said (unless it was just unreachable and the computer said more); an expired pass when away from the Wi-Fi.
     */
    internal fun problem(lan: Problem?, relay: Problem?, remoteExpired: Boolean, local: Boolean): Problem = when {
        lan == Problem.Unauthorized -> Problem.Unauthorized
        relay != null && (relay != Problem.RelayUnreachable || lan == null) -> relay
        relay != null -> lan!!
        remoteExpired && !local -> Problem.RemoteExpired
        else -> lan ?: Problem.Unreachable
    }

    /** The pass stays sealed in [RemoteStore]; the snapshot kept in the app's files leaves it out. */
    internal fun withoutPass(json: String): String = try {
        org.json.JSONObject(json).apply { remove("remote") }.toString()
    } catch (e: org.json.JSONException) {
        json
    }

    /** On Wi-Fi or Ethernet, where the computer may answer directly. */
    private fun onLocalNetwork(context: Context): Boolean {
        val cm = context.getSystemService(ConnectivityManager::class.java) ?: return true
        val caps = cm.getNetworkCapabilities(cm.activeNetwork) ?: return false
        return caps.hasTransport(NetworkCapabilities.TRANSPORT_WIFI) || caps.hasTransport(NetworkCapabilities.TRANSPORT_ETHERNET)
    }

    /** Every 15 minutes while paired (the shortest WorkManager allows), only with a network. */
    fun schedule(context: Context) {
        val request = PeriodicWorkRequestBuilder<SyncWorker>(15, TimeUnit.MINUTES)
            .setConstraints(Constraints.Builder().setRequiredNetworkType(NetworkType.CONNECTED).build())
            .build()
        WorkManager.getInstance(context).enqueueUniquePeriodicWork(WORK, ExistingPeriodicWorkPolicy.KEEP, request)
    }

    fun cancel(context: Context) {
        WorkManager.getInstance(context).cancelUniqueWork(WORK)
    }
}

class SyncWorker(context: Context, params: WorkerParameters) : CoroutineWorker(context, params) {
    override suspend fun doWork(): Result {
        Sync.refresh(applicationContext)
        return Result.success()
    }
}
