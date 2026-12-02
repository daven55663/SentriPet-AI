package io.github.daven55663.sentripet

import android.content.Context
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.RectF
import android.os.Build
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.graphics.createBitmap
import androidx.glance.GlanceId
import androidx.glance.GlanceModifier
import androidx.glance.Image
import androidx.glance.ImageProvider
import androidx.glance.LocalSize
import androidx.glance.action.actionStartActivity
import androidx.glance.action.clickable
import androidx.glance.appwidget.GlanceAppWidget
import androidx.glance.appwidget.GlanceAppWidgetReceiver
import androidx.glance.appwidget.SizeMode
import androidx.glance.appwidget.appWidgetBackground
import androidx.glance.appwidget.cornerRadius
import androidx.glance.appwidget.provideContent
import androidx.glance.background
import androidx.glance.color.ColorProvider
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
import kotlin.math.roundToInt

/**
 * The home-screen (and, where the phone allows, lock-screen) widget: the main AIs (up to four, chosen in the app) as
 * rings of the quota left, laid out for the widget's size — a 2 × 2 grid when square, a row when wide, small rings
 * with the name beside them when short. Redrawn after every sync (WorkManager, every 15 minutes) and when the app
 * opens; a window whose reset time has passed counts as full, so it stays right between syncs.
 */
class UsageWidget : GlanceAppWidget() {
    override val sizeMode: SizeMode = SizeMode.Exact

    override suspend fun provideGlance(context: Context, id: GlanceId) {
        val view = withContext(Dispatchers.IO) { SyncState(context).view() }
        val chosen = MainAis.chosen(context)
        provideContent { WidgetContent(context, view, chosen) }
    }
}

class UsageWidgetReceiver : GlanceAppWidgetReceiver() {
    override val glanceAppWidget: GlanceAppWidget = UsageWidget()
}

/** How the rings fit a widget of w × h dp (inside the padding): a pure function, checked by the unit tests. */
internal object WidgetGrid {
    /** [stacked]: the percentage inside the ring and the name below; otherwise a small ring with both beside it. */
    data class Plan(val count: Int, val cols: Int, val rows: Int, val ring: Float, val stacked: Boolean)

    const val NAME = 18f
    const val INLINE_TEXT = 46f

    fun plan(w: Float, h: Float, n: Int): Plan? {
        for (count in n downTo 1) {
            var best: Plan? = null
            for (rows in if (count >= 2) listOf(1, 2) else listOf(1)) {
                val cols = (count + rows - 1) / rows
                val cellW = w / cols
                val cellH = h / rows
                val tall = minOf(cellW - 8f, cellH - NAME - 4f, 84f)
                if (tall >= 40f && (best == null || !best.stacked || tall > best.ring)) best = Plan(count, cols, rows, tall, true)
                val short = minOf(cellH - 6f, 34f, cellW - INLINE_TEXT - 8f)
                if (short >= 22f && cellH >= 34f && (best == null || (!best.stacked && short > best.ring))) best = Plan(count, cols, rows, short, false)
            }
            if (best != null) return best
        }
        return null
    }
}

// iOS colours: white / dark grey cards, black / white labels; the ring colours work on both
private val Label = ColorProvider(day = Color.Black, night = Color.White)
private val Secondary = ColorProvider(day = Color(0x993C3C43), night = Color(0x99EBEBF5))
private val Warn = ColorProvider(day = Color(0xFFFF3B30), night = Color(0xFFFF453A))
private val Green = Color(0xFF34C759)
private val Orange = Color(0xFFFF9500)
private val Red = Color(0xFFFF3B30)
private val Grey = Color(0xFF8E8E93)

private fun level(left: Double?): Color = when {
    left == null -> Grey
    left >= 30 -> Green
    left >= 12 -> Orange
    else -> Red
}

@Composable
private fun WidgetContent(context: Context, v: SyncView, chosen: List<String>?) {
    val size = LocalSize.current
    val now = Instant.now()
    val pad = if (size.height < 90.dp) 6.dp else 10.dp
    var box = GlanceModifier.fillMaxSize().background(ImageProvider(R.drawable.widget_background))
    if (Build.VERSION.SDK_INT >= 31) box = box.appWidgetBackground().cornerRadius(android.R.dimen.system_app_widget_background_radius)
    Box(modifier = box.padding(pad).clickable(actionStartActivity<MainActivity>()), contentAlignment = Alignment.Center) {
        val snapshot = v.snapshot
        val main = if (snapshot != null) MainAis.pick(snapshot.providers, chosen, now) else emptyList()
        val w = (size.width - pad * 2).value
        val h = (size.height - pad * 2).value
        val old = snapshot != null && now.toEpochMilli() - snapshot.updatedAt.toEpochMilli() > 30 * 60_000L
        // the time of the numbers at the bottom when there is room (always when they are old and it fits)
        val footer = snapshot != null && main.isNotEmpty() && h >= (if (old) 96f else 150f)
        val plan = WidgetGrid.plan(w, if (footer) h - 16f else h, main.size)
        if (!v.paired || snapshot == null || plan == null) {
            Column(horizontalAlignment = Alignment.CenterHorizontally) {
                Text("SentriPet", style = TextStyle(color = Label, fontSize = 14.sp, fontWeight = FontWeight.Bold))
                Text(
                    context.getString(if (!v.paired) R.string.widget_not_paired else R.string.no_data_yet),
                    style = TextStyle(color = Secondary, fontSize = 12.sp, textAlign = TextAlign.Center),
                )
            }
            return@Box
        }
        Column(modifier = GlanceModifier.fillMaxSize()) {
            val shown = main.take(plan.count)
            for (r in 0 until plan.rows) {
                Row(modifier = GlanceModifier.fillMaxWidth().defaultWeight(), verticalAlignment = Alignment.CenterVertically) {
                    for (c in 0 until plan.cols) {
                        val ai = shown.getOrNull(r * plan.cols + c)
                        Box(modifier = GlanceModifier.defaultWeight(), contentAlignment = Alignment.Center) {
                            if (ai != null) {
                                if (plan.stacked) Stacked(context, ai, now, plan.ring) else Inline(context, ai, now, plan.ring)
                            }
                        }
                    }
                }
            }
            if (footer) Footer(context, snapshot, now, old)
        }
    }
}

/** The ring with the percentage inside and the name below. */
@Composable
private fun Stacked(context: Context, ai: Provider, now: Instant, ring: Float) {
    Column(horizontalAlignment = Alignment.CenterHorizontally) {
        RingImage(context, ai, now, ring) { PercentText(ai, now, (ring * 0.27f).coerceIn(10f, 20f)) }
        Spacer(GlanceModifier.height(3.dp))
        Text(ai.name, style = TextStyle(color = Label, fontSize = 11.sp, fontWeight = FontWeight.Medium, textAlign = TextAlign.Center), maxLines = 1)
    }
}

/** A small ring with the name and the percentage beside it, for short widgets. */
@Composable
private fun Inline(context: Context, ai: Provider, now: Instant, ring: Float) {
    Row(verticalAlignment = Alignment.CenterVertically) {
        RingImage(context, ai, now, ring) {}
        Spacer(GlanceModifier.width(6.dp))
        Column {
            Text(ai.name, style = TextStyle(color = Secondary, fontSize = 11.sp), maxLines = 1)
            PercentText(ai, now, 15f)
        }
    }
}

@Composable
private fun RingImage(context: Context, ai: Provider, now: Instant, ring: Float, inside: @Composable () -> Unit) {
    val left = ai.remainingAt(now)
    val endless = ai.unlimited && ai.hasData
    val fraction = if (endless) 1f else ((left ?: 0.0) / 100).toFloat()
    val bitmap = ringBitmap(context, ring, maxOf(3f, ring * 0.12f), fraction, if (endless) Green else level(left))
    Box(modifier = GlanceModifier.size(ring.dp), contentAlignment = Alignment.Center) {
        Image(ImageProvider(bitmap), contentDescription = null, modifier = GlanceModifier.fillMaxSize())
        inside()
    }
}

/** "66%" with a smaller per cent sign; "∞" without a limit, "–" without a number. */
@Composable
private fun PercentText(ai: Provider, now: Instant, size: Float) {
    val left = ai.remainingAt(now)
    val big = TextStyle(color = Label, fontSize = size.sp, fontWeight = FontWeight.Medium)
    when {
        ai.unlimited && ai.hasData -> Text("∞", style = big, maxLines = 1)
        left == null -> Text("–", style = big, maxLines = 1)
        else -> Row(verticalAlignment = Alignment.Bottom) {
            Text(left.roundToInt().toString(), style = big, maxLines = 1)
            Text(
                "%", style = TextStyle(color = Label, fontSize = (size * 0.6f).sp, fontWeight = FontWeight.Medium), maxLines = 1,
                modifier = GlanceModifier.padding(bottom = (size * 0.1f).dp),
            )
        }
    }
}

@Composable
private fun Footer(context: Context, snapshot: Snapshot, now: Instant, old: Boolean) {
    val updated = snapshot.updatedAt.toEpochMilli()
    val text = if (old) context.getString(R.string.data_from, Fmt.ago(context, updated, now.toEpochMilli()))
               else context.getString(R.string.updated_at, Fmt.clock(context, snapshot.updatedAt, now))
    Text(
        text, maxLines = 1, modifier = GlanceModifier.fillMaxWidth().height(16.dp),
        style = TextStyle(color = if (old) Warn else Secondary, fontSize = 10.sp, textAlign = TextAlign.Center),
    )
}

/** The ring as a picture (a widget cannot draw arcs): a faint full track and the arc from the top, round ends. */
private fun ringBitmap(context: Context, sizeDp: Float, strokeDp: Float, fraction: Float, color: Color): Bitmap {
    val density = context.resources.displayMetrics.density
    val px = (sizeDp * density).roundToInt().coerceAtLeast(8)
    val stroke = strokeDp * density
    val bitmap = createBitmap(px, px)
    val canvas = Canvas(bitmap)
    val paint = Paint(Paint.ANTI_ALIAS_FLAG).apply { style = Paint.Style.STROKE; strokeWidth = stroke }
    val r = RectF(stroke / 2, stroke / 2, px - stroke / 2, px - stroke / 2)
    paint.color = color.copy(alpha = 0.22f).toArgb()
    canvas.drawArc(r, 0f, 360f, false, paint)
    val f = fraction.coerceIn(0f, 1f)
    if (f > 0.001f) {
        paint.color = color.toArgb()
        paint.strokeCap = Paint.Cap.ROUND
        canvas.drawArc(r, -90f, 360f * f, false, paint)
    }
    return bitmap
}
