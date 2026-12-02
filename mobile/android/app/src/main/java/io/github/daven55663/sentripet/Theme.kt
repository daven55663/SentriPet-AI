package io.github.daven55663.sentripet

import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.FastOutSlowInEasing
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxScope
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.size
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.Immutable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.remember
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.text.SpanStyle
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.buildAnnotatedString
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.withStyle
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.TextUnit
import androidx.compose.ui.unit.sp
import kotlin.math.roundToInt

/**
 * The app's colours: grouped backgrounds, cards, labels and tints in the manner of iOS, light and dark (following the
 * phone's setting).
 */
@Immutable
data class Palette(
    val background: Color,
    val card: Color,
    val fill: Color,
    val label: Color,
    val secondary: Color,
    val tertiary: Color,
    val separator: Color,
    val tint: Color,
    val green: Color,
    val orange: Color,
    val red: Color,
    val dark: Boolean,
) {
    /** The ring's colour by the quota left: green, orange below 30 %, red below 12 % (as on the desktop). */
    fun level(left: Double?): Color = when {
        left == null -> tertiary
        left >= 30 -> green
        left >= 12 -> orange
        else -> red
    }
}

val LightPalette = Palette(
    background = Color(0xFFF2F2F7), card = Color.White, fill = Color(0x1F767680),
    label = Color.Black, secondary = Color(0x993C3C43), tertiary = Color(0x4D3C3C43), separator = Color(0x4A3C3C43),
    tint = Color(0xFF007AFF), green = Color(0xFF34C759), orange = Color(0xFFFF9500), red = Color(0xFFFF3B30), dark = false,
)

val DarkPalette = Palette(
    background = Color.Black, card = Color(0xFF1C1C1E), fill = Color(0x3D767680),
    label = Color.White, secondary = Color(0x99EBEBF5), tertiary = Color(0x4DEBEBF5), separator = Color(0x99545458),
    tint = Color(0xFF0A84FF), green = Color(0xFF30D158), orange = Color(0xFFFF9F0A), red = Color(0xFFFF453A), dark = true,
)

val LocalPalette = staticCompositionLocalOf { LightPalette }

/** Text sizes of the iOS type scale (large title 34, headline 17 semibold, footnote 13…). */
object Type {
    val largeTitle = TextStyle(fontSize = 34.sp, lineHeight = 41.sp, fontWeight = FontWeight.Bold)
    val title = TextStyle(fontSize = 28.sp, lineHeight = 34.sp, fontWeight = FontWeight.Bold)
    val headline = TextStyle(fontSize = 17.sp, lineHeight = 22.sp, fontWeight = FontWeight.SemiBold)
    val body = TextStyle(fontSize = 17.sp, lineHeight = 22.sp)
    val subhead = TextStyle(fontSize = 15.sp, lineHeight = 20.sp)
    val footnote = TextStyle(fontSize = 13.sp, lineHeight = 18.sp)
    val caption = TextStyle(fontSize = 12.sp, lineHeight = 16.sp)
}

@Composable
fun SentriPetTheme(content: @Composable () -> Unit) {
    val p = if (isSystemInDarkTheme()) DarkPalette else LightPalette
    // the Material parts still in use (text field, bottom sheet, dialog, pull to refresh) in the same colours
    val scheme = if (p.dark) darkColorScheme(
        primary = p.tint, onPrimary = Color.White, background = p.background, onBackground = p.label,
        surface = p.card, onSurface = p.label, surfaceVariant = p.fill, onSurfaceVariant = p.secondary,
        surfaceContainerLow = p.card, surfaceContainer = p.card, surfaceContainerHigh = Color(0xFF2C2C2E),
        surfaceContainerHighest = Color(0xFF2C2C2E), outline = p.separator, error = p.red,
    ) else lightColorScheme(
        primary = p.tint, onPrimary = Color.White, background = p.background, onBackground = p.label,
        surface = p.card, onSurface = p.label, surfaceVariant = p.fill, onSurfaceVariant = p.secondary,
        surfaceContainerLow = p.background, surfaceContainer = p.background, surfaceContainerHigh = Color.White,
        surfaceContainerHighest = Color.White, outline = p.separator, error = p.red,
    )
    CompositionLocalProvider(LocalPalette provides p) {
        MaterialTheme(colorScheme = scheme, content = content)
    }
}

/**
 * A ring that fills clockwise from the top with [fraction] (0–1; null = an empty track), like the Activity rings:
 * round ends on a faint track of the same colour. It fills up from empty when it first appears and moves smoothly
 * when the number changes.
 */
@Composable
fun Ring(
    fraction: Float?,
    color: Color,
    size: Dp,
    stroke: Dp,
    modifier: Modifier = Modifier,
    content: @Composable BoxScope.() -> Unit = {},
) {
    val target = (fraction ?: 0f).coerceIn(0f, 1f)
    val shown = remember { Animatable(0f) }
    LaunchedEffect(target) { shown.animateTo(target, tween(durationMillis = 900, easing = FastOutSlowInEasing)) }
    val dark = LocalPalette.current.dark
    Box(modifier.size(size), contentAlignment = Alignment.Center) {
        Canvas(Modifier.fillMaxSize()) {
            val w = stroke.toPx()
            val topLeft = Offset(w / 2, w / 2)
            val arc = Size(this.size.width - w, this.size.height - w)
            drawArc(color.copy(alpha = if (dark) 0.26f else 0.18f), 0f, 360f, false, topLeft, arc, style = Stroke(w))
            val v = shown.value
            if (v > 0.001f) drawArc(color, -90f, 360f * v, false, topLeft, arc, style = Stroke(w, cap = StrokeCap.Round))
        }
        content()
    }
}

/** "66%" with a smaller per cent sign (and "≈" for an estimate); "∞" without a limit, "–" without a number. */
@Composable
fun Percent(left: Double?, approx: Boolean, size: TextUnit, color: Color, unlimited: Boolean = false, weight: FontWeight = FontWeight.SemiBold) {
    val small = SpanStyle(fontSize = size * 0.58f, fontWeight = FontWeight.Medium)
    Text(
        buildAnnotatedString {
            when {
                unlimited -> append("∞")
                left == null -> append("–")
                else -> {
                    if (approx) withStyle(small) { append("≈") }
                    append(left.roundToInt().toString())
                    withStyle(small) { append("%") }
                }
            }
        },
        color = color, fontSize = size, fontWeight = weight, maxLines = 1, softWrap = false,
    )
}
