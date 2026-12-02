package io.github.daven55663.sentripet

import android.Manifest
import android.annotation.SuppressLint
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Build
import androidx.core.app.NotificationCompat
import androidx.core.app.NotificationManagerCompat
import androidx.core.content.ContextCompat
import org.json.JSONException
import org.json.JSONObject

/** The phone's own notifications: an AI finished or waits (from the relay), and away from home ending in two days. */
object Notifier {
    private const val AGENTS = "agents"
    private const val REMINDERS = "reminders"
    private const val REMINDER_ID = 1

    /** The app may show notifications (Android 13+: the permission; before that, unless they were turned off). */
    fun allowed(context: Context): Boolean {
        if (Build.VERSION.SDK_INT >= 33 &&
            ContextCompat.checkSelfPermission(context, Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED
        ) return false
        return NotificationManagerCompat.from(context).areNotificationsEnabled()
    }

    fun channels(context: Context) {
        val nm = context.getSystemService(NotificationManager::class.java) ?: return
        nm.createNotificationChannel(
            NotificationChannel(AGENTS, context.getString(R.string.channel_agents), NotificationManager.IMPORTANCE_HIGH)
        )
        nm.createNotificationChannel(
            NotificationChannel(REMINDERS, context.getString(R.string.channel_reminders), NotificationManager.IMPORTANCE_DEFAULT)
        )
    }

    /** A sealed notification from the relay: opened with the relay key; ignored when it is not ours or they are off. */
    fun agent(context: Context, sealed: String) {
        val store = RemoteStore(context)
        if (!store.notify) return
        val keys = store.load()?.keys ?: return
        val plain = PhoneCrypto.fromB64url(sealed)?.let { PhoneCrypto.open(keys.key, it) } ?: return
        val o = try { JSONObject(plain.toString(Charsets.UTF_8)) } catch (e: JSONException) { return }
        val event = AgentEvent.parse(o) ?: return
        val name = o.optString("name").ifBlank { event.provider }
        val computer = PairingStore(context).load()?.name ?: context.getString(R.string.your_computer)
        var text = context.getString(R.string.push_on, computer)
        val seconds = event.seconds
        if (seconds != null && seconds >= 60) text = context.getString(R.string.push_after, text, Fmt.duration(context, (seconds * 1000).toLong()))
        show(context, AGENTS, ("agent:" + event.provider + ":" + event.kind).hashCode(), Fmt.event(context, event, name), text, event.at.toEpochMilli())
    }

    /** Once per expiry, when less than two days are left (from the background refresh). */
    fun remindIfEnding(context: Context) {
        val store = RemoteStore(context)
        val remote = store.load() ?: return
        val now = System.currentTimeMillis()
        if (!store.notify || !remote.endingSoon(now) || store.remindedFor == remote.expiresAt || !allowed(context)) return
        store.remindedFor = remote.expiresAt
        show(
            context, REMINDERS, REMINDER_ID, context.getString(R.string.reminder_title),
            context.getString(R.string.reminder_body, Fmt.date(context, remote.expiresAt)), now,
        )
    }

    @SuppressLint("MissingPermission") // checked in allowed()
    private fun show(context: Context, channel: String, id: Int, title: String, text: String, at: Long) {
        if (!allowed(context)) return
        channels(context)
        val open = PendingIntent.getActivity(
            context, 0,
            Intent(context, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_SINGLE_TOP),
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT,
        )
        val n = NotificationCompat.Builder(context, channel)
            .setSmallIcon(R.drawable.ic_notify)
            .setColor(0xFF34C759.toInt())
            .setContentTitle(title)
            .setContentText(text)
            .setStyle(NotificationCompat.BigTextStyle().bigText(text))
            .setContentIntent(open)
            .setAutoCancel(true)
            .setWhen(at)
            .setShowWhen(true)
            .setCategory(if (channel == AGENTS) NotificationCompat.CATEGORY_STATUS else NotificationCompat.CATEGORY_REMINDER)
            .build()
        try {
            NotificationManagerCompat.from(context).notify(id, n)
        } catch (e: SecurityException) {
            // the permission was taken back in the meantime
        }
    }
}
