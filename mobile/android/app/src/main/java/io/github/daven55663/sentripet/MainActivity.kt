package io.github.daven55663.sentripet

import android.app.Activity
import android.content.Intent
import android.os.Bundle
import android.appwidget.AppWidgetManager
import android.content.ComponentName
import androidx.activity.ComponentActivity
import androidx.activity.SystemBarStyle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.darkColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.glance.appwidget.updateAll
import com.google.mlkit.vision.barcode.common.Barcode
import com.google.mlkit.vision.codescanner.GmsBarcodeScannerOptions
import com.google.mlkit.vision.codescanner.GmsBarcodeScanning
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import java.time.Instant

/**
 * Opened by a pairing link (the camera app scanned the QR code): passes the link to [MainActivity] in memory and
 * finishes. The link never becomes part of a screen's intent, so a screen Android restores later (after the process
 * was stopped, or from the recent apps) cannot pair again with it — e.g. after the user unpaired.
 */
class PairLinkActivity : Activity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        if (savedInstanceState == null) intent?.dataString?.let { PendingLink.put(it) }
        startActivity(
            Intent(this, MainActivity::class.java)
                .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP or Intent.FLAG_ACTIVITY_SINGLE_TOP)
        )
        finish()
    }
}

/** The pairing link waiting for [MainActivity]; taken once. Kept in memory only (it holds the secret). */
object PendingLink {
    @Volatile private var link: String? = null
    fun put(value: String) { link = value }
    @Synchronized fun take(): String? = link.also { link = null }
}

class MainActivity : ComponentActivity() {
    /** A pairing link handed over by [PairLinkActivity]. */
    private var incoming by mutableStateOf<String?>(null)

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        // light icons on the dark background, whatever the system's theme
        enableEdgeToEdge(
            statusBarStyle = SystemBarStyle.dark(android.graphics.Color.TRANSPARENT),
            navigationBarStyle = SystemBarStyle.dark(android.graphics.Color.TRANSPARENT),
        )
        setContent { SentriPetTheme { App(incoming) { incoming = null } } }
    }

    override fun onResume() {
        super.onResume()
        PendingLink.take()?.let { incoming = it }
    }
}

private val Bg = Color(0xFF14161C)
private val Panel = Color(0xFF1B1E26)
private val Line = Color(0xFF2A2E39)
private val Ink = Color(0xFFE8EAF0)
private val Sub = Color(0xFF8F98A8)
private val Accent = Color(0xFF7C9CFF)
private val Warn = Color(0xFFFCA5A5)

@Composable
fun SentriPetTheme(content: @Composable () -> Unit) {
    MaterialTheme(
        colorScheme = darkColorScheme(
            primary = Accent, onPrimary = Color(0xFF0B1020), background = Bg, onBackground = Ink,
            surface = Panel, onSurface = Ink, surfaceVariant = Line, onSurfaceVariant = Sub, outline = Line,
        ),
    ) {
        Surface(modifier = Modifier.fillMaxSize(), color = Bg) { content() }
    }
}

private fun levelColor(left: Double): Color = when {
    left >= 30 -> Color(0xFF45D1A0)
    left >= 12 -> Color(0xFFFFC34D)
    else -> Color(0xFFFF6B6B)
}

@Composable
fun App(incoming: String?, onIncomingHandled: () -> Unit) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val state = remember { SyncState(context) }
    var view by remember { mutableStateOf(state.view()) }
    var busy by remember { mutableStateOf(false) }
    var message by remember { mutableStateOf<String?>(null) }
    var now by remember { mutableLongStateOf(System.currentTimeMillis()) }

    fun refresh() {
        if (busy) return
        scope.launch {
            busy = true
            Sync.refresh(context)
            view = state.view()
            busy = false
        }
    }

    fun pair(link: String) {
        val p = Pairing.parse(link)
        if (p == null) {
            message = context.getString(R.string.bad_link)
            return
        }
        message = null
        val store = PairingStore(context)
        // the same computer again (the same QR code scanned twice): keep what the phone already has
        val same = store.load()?.secret?.contentEquals(p.secret) == true
        store.save(p)
        if (!same) state.clear()
        Sync.schedule(context)
        view = state.view()
        refresh()
    }

    fun unpair() {
        Sync.cancel(context)
        PairingStore(context).clear()
        state.clear()
        view = state.view()
        scope.launch { UsageWidget().updateAllSafely(context) }
    }

    LaunchedEffect(incoming) {
        if (incoming != null) {
            pair(incoming)
            onIncomingHandled()
        }
    }
    // while the app is open: fetch now and every minute, and keep the countdowns moving
    LaunchedEffect(view.paired) {
        if (!view.paired) return@LaunchedEffect
        Sync.schedule(context)
        while (true) {
            refresh()
            repeat(4) {
                delay(15_000)
                now = System.currentTimeMillis()
            }
        }
    }

    Box(modifier = Modifier.fillMaxSize().safeDrawingPadding()) {
        if (!view.paired) PairScreen(message, onScanned = ::pair, onFailed = { message = it })
        else UsageScreen(view, Instant.ofEpochMilli(now), busy, onRefresh = ::refresh, onUnpair = ::unpair)
    }
}

@Composable
private fun PairScreen(message: String?, onScanned: (String) -> Unit, onFailed: (String) -> Unit) {
    val context = LocalContext.current
    var link by remember { mutableStateOf("") }
    Column(modifier = Modifier.fillMaxSize().padding(24.dp), verticalArrangement = Arrangement.spacedBy(16.dp)) {
        Text("SentriPet", fontSize = 28.sp, fontWeight = FontWeight.Bold, color = Ink)
        Text(stringResource(R.string.pair_title), fontSize = 18.sp, fontWeight = FontWeight.SemiBold, color = Ink)
        Text(stringResource(R.string.pair_steps), color = Sub, fontSize = 14.sp)
        Button(
            onClick = {
                val options = GmsBarcodeScannerOptions.Builder().setBarcodeFormats(Barcode.FORMAT_QR_CODE).build()
                GmsBarcodeScanning.getClient(context, options).startScan()
                    .addOnSuccessListener { code -> code.rawValue?.let(onScanned) }
                    .addOnFailureListener { onFailed(context.getString(R.string.scanner_unavailable)) }
            },
            modifier = Modifier.fillMaxWidth().height(52.dp),
        ) { Text(stringResource(R.string.scan_qr), fontSize = 16.sp) }
        Text(stringResource(R.string.paste_label), color = Sub, fontSize = 13.sp)
        OutlinedTextField(
            value = link, onValueChange = { link = it.trim() }, singleLine = true, modifier = Modifier.fillMaxWidth(),
            placeholder = { Text("sentripet://pair?v=1&s=…", color = Sub) },
            // a link: the keyboard's Latin layout, nothing corrected or capitalised
            keyboardOptions = KeyboardOptions(
                keyboardType = KeyboardType.Uri, autoCorrectEnabled = false,
                capitalization = KeyboardCapitalization.None, imeAction = ImeAction.Done,
            ),
            keyboardActions = KeyboardActions(onDone = { if (link.isNotBlank()) onScanned(link) }),
        )
        OutlinedButton(onClick = { onScanned(link) }, enabled = link.isNotBlank()) { Text(stringResource(R.string.pair_button)) }
        if (message != null) Text(message, color = Warn, fontSize = 14.sp)
    }
}

@Composable
private fun UsageScreen(view: SyncView, now: Instant, busy: Boolean, onRefresh: () -> Unit, onUnpair: () -> Unit) {
    val context = LocalContext.current
    val snapshot = view.snapshot
    LazyColumn(contentPadding = PaddingValues(16.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
        item {
            Column {
                Text("SentriPet", fontSize = 26.sp, fontWeight = FontWeight.Bold, color = Ink)
                Text(
                    stringResource(R.string.paired_with, view.computer ?: stringResource(R.string.your_computer)),
                    color = Sub, fontSize = 13.sp,
                )
                val updated = snapshot?.updatedAt?.toEpochMilli()
                Text(
                    if (updated != null) stringResource(R.string.updated, Fmt.ago(context, updated, now.toEpochMilli())) else stringResource(R.string.no_data_yet),
                    color = Sub, fontSize = 13.sp,
                )
                val problem = view.problem
                if (problem != null && (view.fetchedAt == null || (view.problemAt ?: 0) > view.fetchedAt)) {
                    Spacer(Modifier.height(6.dp))
                    Text(Fmt.problem(context, problem), color = Warn, fontSize = 14.sp)
                }
                Spacer(Modifier.height(8.dp))
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    Button(onClick = onRefresh, enabled = !busy) { Text(stringResource(if (busy) R.string.refreshing else R.string.refresh)) }
                    val widgets = remember { context.getSystemService(AppWidgetManager::class.java) }
                    if (widgets != null && widgets.isRequestPinAppWidgetSupported) {
                        OutlinedButton(onClick = {
                            widgets.requestPinAppWidget(ComponentName(context, UsageWidgetReceiver::class.java), null, null)
                        }) { Text(stringResource(R.string.add_widget)) }
                    }
                    TextButton(onClick = onUnpair) { Text(stringResource(R.string.unpair), color = Sub) }
                }
            }
        }
        if (snapshot != null) {
            items(snapshot.providers, key = { it.id }) { p -> ProviderCard(p, now) }
            val recent = snapshot.events.filter { now.toEpochMilli() - it.at.toEpochMilli() < 60 * 60_000L }
            if (recent.isNotEmpty()) {
                item { Text(stringResource(R.string.recent), color = Sub, fontSize = 13.sp, fontWeight = FontWeight.SemiBold) }
                items(recent.size) { i ->
                    val e = recent[i]
                    val name = snapshot.providers.firstOrNull { it.id == e.provider }?.name ?: e.provider
                    Text(
                        Fmt.event(context, e, name) + " · " + Fmt.ago(context, e.at.toEpochMilli(), now.toEpochMilli()),
                        color = Ink, fontSize = 14.sp,
                    )
                }
            }
        }
    }
}

@Composable
private fun ProviderCard(p: Provider, now: Instant) {
    val context = LocalContext.current
    Card(colors = CardDefaults.cardColors(containerColor = Panel), shape = RoundedCornerShape(14.dp)) {
        Column(modifier = Modifier.fillMaxWidth().padding(14.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Box(Modifier.size(10.dp).clip(CircleShape).background(Color(p.color)))
                Spacer(Modifier.width(8.dp))
                Text(p.name, color = Ink, fontSize = 16.sp, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis)
                if (p.plan != null) {
                    Spacer(Modifier.width(8.dp))
                    Text(p.plan, color = Sub, fontSize = 13.sp, maxLines = 1)
                }
                Spacer(Modifier.weight(1f))
                val left = p.remainingAt(now)
                Text(
                    when {
                        p.unlimited -> stringResource(R.string.no_limit)
                        left == null -> stringResource(R.string.no_data)
                        else -> Fmt.percent(left)
                    },
                    color = if (left != null) levelColor(left) else Sub, fontSize = 20.sp, fontWeight = FontWeight.Bold,
                )
            }
            for (m in p.meters) {
                val left = m.remainingAt(now) ?: continue
                Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                    Row {
                        Text(Fmt.window(context, m), color = Ink, fontSize = 13.sp)
                        Spacer(Modifier.weight(1f))
                        Text(
                            (if (m.estimated && !m.hasReset(now)) "≈" else "") + stringResource(R.string.left, Fmt.percent(left)),
                            color = Sub, fontSize = 13.sp,
                        )
                    }
                    LinearProgressIndicator(
                        progress = { (left / 100.0).toFloat().coerceIn(0f, 1f) },
                        modifier = Modifier.fillMaxWidth().height(6.dp).clip(RoundedCornerShape(3.dp)),
                        color = levelColor(left), trackColor = Line, gapSize = 0.dp, drawStopIndicator = {},
                    )
                    Fmt.reset(context, m, now)?.let { Text(it, color = Sub, fontSize = 12.sp) }
                }
            }
            if ((p.resetCredits ?: 0) > 0) Text(stringResource(R.string.credits, p.resetCredits!!), color = Sub, fontSize = 12.sp)
        }
    }
}

/** Redraws every widget, ignoring a launcher that has none yet. */
suspend fun UsageWidget.updateAllSafely(context: android.content.Context) {
    runCatching { updateAll(context) }
}
