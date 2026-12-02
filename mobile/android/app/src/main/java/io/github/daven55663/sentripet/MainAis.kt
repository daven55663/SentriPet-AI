package io.github.daven55663.sentripet

import android.content.Context
import androidx.core.content.edit
import java.time.Instant

/**
 * The (up to) four AIs shown as rings at the top of the app and in the widget. The user may choose them; otherwise
 * they are the first four with a number, in the desktop's order.
 */
object MainAis {
    const val MAX = 4
    private const val PREFS = "ui"
    private const val KEY = "main"

    /** The ids the user chose, or null when they never chose (then [pick] chooses). */
    fun chosen(context: Context): List<String>? =
        context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).getString(KEY, null)
            ?.split(',')?.filter { it.isNotEmpty() }

    fun choose(context: Context, ids: List<String>) {
        context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).edit { putString(KEY, ids.take(MAX).joinToString(",")) }
    }

    fun forget(context: Context) {
        context.getSharedPreferences(PREFS, Context.MODE_PRIVATE).edit { remove(KEY) }
    }

    /** The providers to show, in the snapshot's order. */
    fun pick(providers: List<Provider>, chosen: List<String>?, now: Instant): List<Provider> {
        if (chosen != null) {
            val mine = providers.filter { it.id in chosen }
            if (mine.isNotEmpty()) return mine.take(MAX)
        }
        return providers.filter { it.hasData && it.remainingAt(now) != null }.take(MAX)
    }

    fun pick(context: Context, providers: List<Provider>, now: Instant): List<Provider> = pick(providers, chosen(context), now)
}
