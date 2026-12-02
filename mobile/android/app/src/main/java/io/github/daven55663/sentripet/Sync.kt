package io.github.daven55663.sentripet

import android.content.Context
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

/** Why the last attempt brought no snapshot. */
enum class Problem { NoAddress, Unreachable, Unauthorized, NotReady, Unreadable }

sealed class FetchResult {
    class Ok(val snapshot: Snapshot, val json: String, val from: String) : FetchResult()
    class Failed(val problem: Problem, val detail: String?) : FetchResult()
}

/** Asks the computer on the LAN for the sealed snapshot (`GET /sentripet/v1/snapshot` with the token) and opens it. */
object SnapshotClient {
    private const val MAX_BODY = 1 shl 20

    fun fetch(p: Pairing): FetchResult {
        if (p.lan.isEmpty()) return FetchResult.Failed(Problem.NoAddress, null)
        val key = PhoneCrypto.key(p.secret)
        val token = PhoneCrypto.token(p.secret)
        var last = FetchResult.Failed(Problem.Unreachable, null)
        for (address in p.lan.distinct()) {
            var c: HttpURLConnection? = null
            try {
                c = URL("http://$address/sentripet/v1/snapshot").openConnection() as HttpURLConnection
                c.connectTimeout = 3000
                c.readTimeout = 4000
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

    /** Fetches now, keeps the result and redraws the widgets. Null when the phone is not paired. */
    suspend fun refresh(context: Context): FetchResult? {
        val result = withContext(Dispatchers.IO) {
            val store = PairingStore(context)
            val pairing = store.load() ?: return@withContext null
            val r = SnapshotClient.fetch(pairing)
            val state = SyncState(context)
            val now = System.currentTimeMillis()
            when (r) {
                is FetchResult.Ok -> {
                    state.saved(r.json, r.from, now)
                    if (r.snapshot.lan.isNotEmpty()) store.updateLan(r.snapshot.lan)
                }
                is FetchResult.Failed -> state.failed(r.problem, now)
            }
            r
        }
        UsageWidget().updateAll(context)
        return result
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
