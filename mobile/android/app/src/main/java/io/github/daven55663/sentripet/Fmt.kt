package io.github.daven55663.sentripet

import android.content.Context
import android.text.format.DateFormat
import android.text.format.DateUtils
import java.time.Instant
import java.util.Date
import kotlin.math.abs
import kotlin.math.roundToInt

/** Texts for the app and the widget, in the phone's language (the snapshot's labels are in the computer's). */
object Fmt {
    fun percent(v: Double): String = "${v.roundToInt()}%"

    /** "2h 13m", "45m", "3d 4h" — how long until a reset. */
    fun duration(ctx: Context, millis: Long): String {
        val minutes = maxOf(0L, (millis + 59_999) / 60_000)
        val d = minutes / 1440
        val h = (minutes % 1440) / 60
        val m = minutes % 60
        return when {
            d > 0 -> ctx.getString(R.string.duration_dh, d.toInt(), h.toInt())
            h > 0 -> ctx.getString(R.string.duration_hm, h.toInt(), m.toInt())
            else -> ctx.getString(R.string.duration_m, m.toInt())
        }
    }

    /** The time of day within 20 hours, otherwise with the weekday. */
    fun clock(ctx: Context, at: Instant, now: Instant): String {
        val ms = at.toEpochMilli()
        return if (abs(ms - now.toEpochMilli()) < 20 * 3_600_000L) DateFormat.getTimeFormat(ctx).format(Date(ms))
        else DateUtils.formatDateTime(ctx, ms, DateUtils.FORMAT_SHOW_WEEKDAY or DateUtils.FORMAT_ABBREV_WEEKDAY or DateUtils.FORMAT_SHOW_TIME)
    }

    /** "3 min. ago", or "just now" (the computer's clock may run a little ahead of the phone's). */
    fun ago(ctx: Context, then: Long, now: Long): String =
        if (now - then < 60_000) ctx.getString(R.string.just_now)
        else DateUtils.getRelativeTimeSpanString(then, now, DateUtils.MINUTE_IN_MILLIS, DateUtils.FORMAT_ABBREV_RELATIVE).toString()

    /** The window's name in the phone's language when it is a common one; otherwise the computer's label. */
    fun window(ctx: Context, m: Meter): String = when (m.windowMinutes) {
        300 -> ctx.getString(R.string.window_5h)
        1440 -> ctx.getString(R.string.window_day)
        10080 -> ctx.getString(R.string.window_week)
        in 40320..44640 -> ctx.getString(R.string.window_month)
        else -> m.label
    }

    /** "Resets 14:30 · in 2h 13m", or "Reset — full again" once the time has passed. */
    fun reset(ctx: Context, m: Meter, now: Instant): String? {
        if (m.hasReset(now)) return ctx.getString(R.string.has_reset)
        val at = m.resetsAt ?: return null
        return ctx.getString(R.string.resets_at, clock(ctx, at, now), duration(ctx, at.toEpochMilli() - now.toEpochMilli()))
    }

    /** Just the reset time, for small widgets. */
    fun resetShort(ctx: Context, m: Meter, now: Instant): String? {
        if (m.hasReset(now)) return ctx.getString(R.string.has_reset)
        val at = m.resetsAt ?: return null
        return ctx.getString(R.string.resets_short, clock(ctx, at, now))
    }

    fun problem(ctx: Context, p: Problem): String = ctx.getString(
        when (p) {
            Problem.NoAddress -> R.string.problem_no_address
            Problem.Unreachable -> R.string.problem_unreachable
            Problem.Unauthorized, Problem.Unreadable -> R.string.problem_unauthorized
            Problem.NotReady -> R.string.problem_not_ready
            Problem.RemoteExpired -> R.string.problem_remote_expired
            Problem.RelayEmpty -> R.string.problem_relay_empty
            Problem.RelayUnreachable -> R.string.problem_relay_unreachable
        }
    )

    /** "Wed, Dec 16" — the day away from home ends. */
    fun date(ctx: Context, millis: Long): String = DateUtils.formatDateTime(
        ctx, millis,
        DateUtils.FORMAT_SHOW_DATE or DateUtils.FORMAT_ABBREV_MONTH or DateUtils.FORMAT_SHOW_WEEKDAY or DateUtils.FORMAT_ABBREV_WEEKDAY,
    )

    fun event(ctx: Context, e: AgentEvent, name: String): String = ctx.getString(
        when (e.kind) {
            "waiting" -> R.string.event_waiting
            "permission" -> R.string.event_permission
            else -> R.string.event_done
        }, name
    )
}
