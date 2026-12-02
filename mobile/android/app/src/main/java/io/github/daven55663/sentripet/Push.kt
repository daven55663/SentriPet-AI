package io.github.daven55663.sentripet

import android.content.Context
import androidx.work.Constraints
import androidx.work.CoroutineWorker
import androidx.work.ExistingWorkPolicy
import androidx.work.NetworkType
import androidx.work.OneTimeWorkRequestBuilder
import androidx.work.WorkManager
import androidx.work.WorkerParameters
import com.google.android.gms.tasks.Tasks
import com.google.firebase.FirebaseApp
import com.google.firebase.FirebaseOptions
import com.google.firebase.messaging.FirebaseMessaging
import com.google.firebase.messaging.FirebaseMessagingService
import com.google.firebase.messaging.RemoteMessage
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import java.util.concurrent.TimeUnit

/**
 * Notifications away from home: the relay passes the computer's sealed "done / waiting" messages on to this phone through
 * Firebase Cloud Messaging. Only in builds made with a Firebase project (BuildConfig.FCM_*); other builds never start
 * Firebase, and Firebase starts only once the user turns notifications on.
 */
object Push {
    val configured: Boolean
        get() = BuildConfig.FCM_APP_ID.isNotEmpty() && BuildConfig.FCM_API_KEY.isNotEmpty() &&
            BuildConfig.FCM_PROJECT_ID.isNotEmpty() && BuildConfig.FCM_SENDER_ID.isNotEmpty()

    private fun start(context: Context) {
        if (FirebaseApp.getApps(context).isNotEmpty()) return
        FirebaseApp.initializeApp(
            context,
            FirebaseOptions.Builder()
                .setApplicationId(BuildConfig.FCM_APP_ID)
                .setApiKey(BuildConfig.FCM_API_KEY)
                .setProjectId(BuildConfig.FCM_PROJECT_ID)
                .setGcmSenderId(BuildConfig.FCM_SENDER_ID)
                .build(),
        )
    }

    /**
     * Makes the relay's list match the user's choice: registers this phone's push token while notifications are on and
     * the pass is valid, takes it off otherwise. Blocking (network), so never on the main thread.
     */
    fun sync(context: Context) {
        if (!configured) return
        val store = RemoteStore(context)
        val remote = store.load()
        val now = System.currentTimeMillis()
        if (remote == null || !remote.valid(now)) {
            store.registered = null
            return
        }
        if (!store.notify || !Notifier.allowed(context)) {
            if (store.registered != null) RelayClient.unregister(remote, store.deviceId)
            store.registered = null
            return
        }
        if (store.pushRefused == remote.relay && now - store.pushRefusedAt < RemoteState.DAY) return
        start(context)
        val token = try {
            Tasks.await(FirebaseMessaging.getInstance().token, 20, TimeUnit.SECONDS)
        } catch (e: Exception) {
            return
        }
        val key = remote.relay + "|" + remote.keys!!.channel + "|" + token
        if (store.registered == key) return
        when (RelayClient.register(remote, store.deviceId, "fcm", token, RelayClient.KINDS)) {
            200, 204 -> {
                store.registered = key
                if (store.pushRefused != null) store.pushRefused = null
            }
            501 -> store.pushRefused = remote.relay
        }
    }

    /** [sync] in the background, once there is a network (after the switch changed or Firebase gave a new token). */
    fun syncLater(context: Context) {
        val request = OneTimeWorkRequestBuilder<PushWorker>()
            .setConstraints(Constraints.Builder().setRequiredNetworkType(NetworkType.CONNECTED).build())
            .build()
        WorkManager.getInstance(context).enqueueUniqueWork("sentripet-push", ExistingWorkPolicy.REPLACE, request)
    }
}

class PushWorker(context: Context, params: WorkerParameters) : CoroutineWorker(context, params) {
    override suspend fun doWork(): Result {
        withContext(Dispatchers.IO) { Push.sync(applicationContext) }
        return Result.success()
    }
}

/** Firebase's messages: `sp` is the sealed notification; the app opens it and writes the text in the phone's language. */
class PushService : FirebaseMessagingService() {
    override fun onNewToken(token: String) {
        Push.syncLater(this)
    }

    override fun onMessageReceived(message: RemoteMessage) {
        message.data["sp"]?.let { Notifier.agent(this, it) }
    }
}
