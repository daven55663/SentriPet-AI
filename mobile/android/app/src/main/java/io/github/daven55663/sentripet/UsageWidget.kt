package io.github.daven55663.sentripet

import android.content.Context
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.glance.GlanceId
import androidx.glance.GlanceModifier
import androidx.glance.LocalSize
import androidx.glance.action.actionStartActivity
import androidx.glance.action.clickable
import androidx.glance.appwidget.GlanceAppWidget
import androidx.glance.appwidget.GlanceAppWidgetReceiver
import androidx.glance.appwidget.LinearProgressIndicator
import androidx.glance.appwidget.SizeMode
import androidx.glance.appwidget.cornerRadius
import androidx.glance.appwidget.provideContent
import androidx.glance.background
import androidx.glance.layout.Alignment
import androidx.glance.layout.Box
import androidx.glance.layout.Column
import androidx.glance.layout.Row
import androidx.glance.layout.Spacer
import androidx.glance.layout.fillMaxSize
import androidx.glance.layout.fillMaxWidth
import androidx.glance.layout.height
import androidx.glance.layout.padding
import androidx.glance.layout.size
import androidx.glance.layout.width
import androidx.glance.text.FontWeight
import androidx.glance.text.Text
import androidx.glance.text.TextAlign
import androidx.glance.text.TextStyle
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import java.time.Instant

/**
 * The home-screen (and, where the phone allows, lock-screen) widget: every AI's remaining % with the reset time, or,
 * when small, the one that runs out first. Redrawn after every sync (WorkManager, every 15 minutes) and when the app
 * opens; reset times are absolute, so they stay right between syncs.
 */
class UsageWidget : GlanceAppWidget() {
    override val sizeMode: SizeMode = SizeMode.Exact

    override suspend fun provideGlance(context: Context, id: GlanceId) {
        val view = withContext(Dispatchers.IO) { SyncState(context).view() }
        provideContent { WidgetContent(context, view) }
    }
}

class UsageWidgetReceiver : GlanceAppWidgetReceiver() {
    override val glanceAppWidget: GlanceAppWidget = UsageWidget()
}

private val Bg = Color(0xFF14161C)
private val Ink = Color(0xFFE8EAF0)
private val Sub = Color(0xFF8F98A8)
private val Track = Color(0xFF2A2E39)
private val Warn = Color(0xFFFCA5A5)

private fun cp(c: Color) = androidx.glance.color.ColorProvider(day = c, night = c)

/** Green / yellow / red as on the desktop (60 %, 30 %, 12 %). */
private fun levelColor(left: Double): Color = when {
    left >= 30 -> Color(0xFF45D1A0)
    left >= 12 -> Color(0xFFFFC34D)
    else -> Color(0xFFFF6B6B)
}

@Composable
private fun WidgetContent(context: Context, v: SyncView) {
    val size = LocalSize.current
    val now = Instant.now()
    Column(
        modifier = GlanceModifier.fillMaxSize().background(Bg).cornerRadius(18.dp).padding(horizontal = 12.dp, vertical = 10.dp)
            .clickable(actionStartActivity<MainActivity>()),
    ) {
        val snapshot = v.snapshot
        if (!v.paired || snapshot == null) {
            Text("SentriPet", style = TextStyle(color = cp(Ink), fontSize = 14.sp, fontWeight = FontWeight.Bold))
            Text(
                context.getString(if (!v.paired) R.string.widget_not_paired else R.string.no_data_yet),
                style = TextStyle(color = cp(Sub), fontSize = 12.sp),
            )
            return@Column
        }
        val shown = snapshot.providers.filter { it.hasData && it.remainingAt(now) != null }
        if (shown.isEmpty()) {
            Text(context.getString(R.string.no_data_yet), style = TextStyle(color = cp(Sub), fontSize = 12.sp))
            return@Column
        }
        if (size.width < 170.dp || size.height < 100.dp) {
            val p = shown.minByOrNull { it.remainingAt(now)!! }!!
            Small(context, p, now)
        } else {
            val rows = maxOf(1, ((size.height - 34.dp) / 40.dp).toInt())
            for (p in shown.take(rows)) ProviderRow(context, p, now)
            Spacer(GlanceModifier.defaultWeight())
            Footer(context, v, snapshot, now)
        }
    }
}

@Composable
private fun Small(context: Context, p: Provider, now: Instant) {
    val left = p.remainingAt(now)!!
    Row(verticalAlignment = Alignment.CenterVertically) {
        Dot(p)
        Spacer(GlanceModifier.width(6.dp))
        Text(p.name, style = TextStyle(color = cp(Sub), fontSize = 12.sp), maxLines = 1)
    }
    Text(Fmt.percent(left), style = TextStyle(color = cp(levelColor(left)), fontSize = 26.sp, fontWeight = FontWeight.Bold))
    val m = p.tightest(now)
    val reset = m?.let { Fmt.resetShort(context, it, now) }
    if (reset != null) Text(reset, style = TextStyle(color = cp(Sub), fontSize = 11.sp), maxLines = 1)
}

@Composable
private fun ProviderRow(context: Context, p: Provider, now: Instant) {
    val left = p.remainingAt(now)!!
    val m = p.tightest(now)
    Column(modifier = GlanceModifier.fillMaxWidth().padding(bottom = 6.dp)) {
        Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
            Dot(p)
            Spacer(GlanceModifier.width(6.dp))
            Text(p.name, style = TextStyle(color = cp(Ink), fontSize = 13.sp, fontWeight = FontWeight.Medium), maxLines = 1)
            Spacer(GlanceModifier.width(6.dp))
            // the reset time takes what is left and is cut short first; the percentage always fits
            Text(
                m?.let { Fmt.resetShort(context, it, now) } ?: "",
                modifier = GlanceModifier.defaultWeight(),
                style = TextStyle(color = cp(Sub), fontSize = 11.sp, textAlign = TextAlign.End),
                maxLines = 1,
            )
            Spacer(GlanceModifier.width(6.dp))
            Text(Fmt.percent(left), style = TextStyle(color = cp(levelColor(left)), fontSize = 14.sp, fontWeight = FontWeight.Bold), maxLines = 1)
        }
        LinearProgressIndicator(
            progress = (left / 100.0).toFloat().coerceIn(0f, 1f),
            modifier = GlanceModifier.fillMaxWidth().height(4.dp),
            color = cp(levelColor(left)),
            backgroundColor = cp(Track),
        )
    }
}

@Composable
private fun Dot(p: Provider) {
    Box(modifier = GlanceModifier.size(8.dp).background(Color(p.color)).cornerRadius(4.dp)) {}
}

@Composable
private fun Footer(context: Context, v: SyncView, snapshot: Snapshot, now: Instant) {
    val updated = snapshot.updatedAt.toEpochMilli()
    val old = now.toEpochMilli() - updated > 30 * 60_000L
    val text = if (old) context.getString(R.string.data_from, Fmt.ago(context, updated, now.toEpochMilli()))
               else context.getString(R.string.updated_at, Fmt.clock(context, snapshot.updatedAt, now))
    Text(text, style = TextStyle(color = cp(if (old) Warn else Sub), fontSize = 10.sp), maxLines = 1)
}
