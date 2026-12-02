package io.github.daven55663.sentripet

import android.Manifest
import android.app.Activity
import android.appwidget.AppWidgetManager
import android.content.ComponentName
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Build
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.SystemBarStyle
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.asPaddingValues
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBars
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.requiredSize
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBars
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.pulltorefresh.PullToRefreshBox
import androidx.compose.material3.pulltorefresh.PullToRefreshDefaults
import androidx.compose.material3.pulltorefresh.rememberPullToRefreshState
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.derivedStateOf
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalResources
import androidx.compose.ui.res.colorResource
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardCapitalization
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.content.ContextCompat
import androidx.glance.appwidget.updateAll
import com.google.mlkit.vision.barcode.common.Barcode
import com.google.mlkit.vision.codescanner.GmsBarcodeScannerOptions
import com.google.mlkit.vision.codescanner.GmsBarcodeScanning
import kotlinx.coroutines.Dispatchers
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
        // transparent bars over the app; dark icons in the light theme, light ones in the dark theme
        val clear = android.graphics.Color.TRANSPARENT
        enableEdgeToEdge(
            statusBarStyle = SystemBarStyle.auto(clear, clear),
            navigationBarStyle = SystemBarStyle.auto(clear, clear),
        )
        setContent { SentriPetTheme { App(incoming) { incoming = null } } }
    }

    override fun onResume() {
        super.onResume()
        PendingLink.take()?.let { incoming = it }
    }
}

@Composable
fun App(incoming: String?, onIncomingHandled: () -> Unit) {
    val context = LocalContext.current
    val resources = LocalResources.current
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
            now = System.currentTimeMillis()
            busy = false
        }
    }

    fun pair(link: String) {
        val p = Pairing.parse(link)
        if (p == null) {
            message = resources.getString(R.string.bad_link)
            return
        }
        message = null
        val store = PairingStore(context)
        // the same computer again (the same QR code scanned twice): keep what the phone already has
        val same = store.load()?.secret?.contentEquals(p.secret) == true
        store.save(p)
        if (!same) {
            state.clear()
            MainAis.forget(context)
            RemoteStore(context).forgetAll()
        }
        Sync.schedule(context)
        view = state.view()
        refresh()
    }

    fun unpair() {
        Sync.cancel(context)
        // off the relay's push list first (best effort: the relay forgets it anyway when the pass runs out)
        val remotes = RemoteStore(context)
        val remote = remotes.load()
        val device = remotes.deviceId
        if (remotes.registered != null && remote != null && remote.valid(System.currentTimeMillis())) {
            scope.launch(Dispatchers.IO) { RelayClient.unregister(remote, device) }
        }
        remotes.forgetAll()
        PairingStore(context).clear()
        state.clear()
        MainAis.forget(context)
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

    Box(Modifier.fillMaxSize().background(LocalPalette.current.background)) {
        if (!view.paired) PairScreen(message, onScanned = ::pair, onFailed = { message = it })
        else UsageScreen(view, Instant.ofEpochMilli(now), busy, onRefresh = ::refresh, onUnpair = ::unpair)
    }
}

// ---------------------------------------------------------------- pairing

@Composable
private fun PairScreen(message: String?, onScanned: (String) -> Unit, onFailed: (String) -> Unit) {
    val context = LocalContext.current
    val resources = LocalResources.current
    val p = LocalPalette.current
    var link by remember { mutableStateOf("") }
    val insets = WindowInsets.safeDrawing.asPaddingValues()
    Column(
        modifier = Modifier.fillMaxSize().verticalScroll(rememberScrollState())
            .padding(top = insets.calculateTopPadding() + 40.dp, bottom = insets.calculateBottomPadding() + 24.dp)
            .padding(horizontal = 20.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        AppIcon(88.dp)
        Spacer(Modifier.height(20.dp))
        Text(stringResource(R.string.pair_title), style = Type.title, color = p.label, textAlign = TextAlign.Center)
        Spacer(Modifier.height(28.dp))
        Group {
            Step(1, stringResource(R.string.pair_step_1))
            Separator(start = 56.dp)
            Step(2, stringResource(R.string.pair_step_2))
            Separator(start = 56.dp)
            Step(3, stringResource(R.string.pair_step_3))
        }
        Spacer(Modifier.height(24.dp))
        FilledButton(stringResource(R.string.scan_qr)) {
            val options = GmsBarcodeScannerOptions.Builder().setBarcodeFormats(Barcode.FORMAT_QR_CODE).build()
            GmsBarcodeScanning.getClient(context, options).startScan()
                .addOnSuccessListener { code -> code.rawValue?.let(onScanned) }
                .addOnFailureListener { onFailed(resources.getString(R.string.scanner_unavailable)) }
        }
        Spacer(Modifier.height(28.dp))
        SectionHeader(stringResource(R.string.paste_label))
        Group {
            Row(Modifier.fillMaxWidth().heightIn(min = 50.dp).padding(start = 16.dp), verticalAlignment = Alignment.CenterVertically) {
                Box(Modifier.weight(1f).padding(vertical = 12.dp)) {
                    if (link.isEmpty()) Text("sentripet://pair?v=1&s=…", style = Type.body, color = p.tertiary, maxLines = 1)
                    BasicTextField(
                        value = link, onValueChange = { link = it.trim() }, singleLine = true,
                        textStyle = Type.body.copy(color = p.label), cursorBrush = SolidColor(p.tint),
                        modifier = Modifier.fillMaxWidth(),
                        // a link: the keyboard's Latin layout, nothing corrected or capitalised
                        keyboardOptions = KeyboardOptions(
                            keyboardType = KeyboardType.Uri, autoCorrectEnabled = false,
                            capitalization = KeyboardCapitalization.None, imeAction = ImeAction.Done,
                        ),
                        keyboardActions = KeyboardActions(onDone = { if (link.isNotBlank()) onScanned(link) }),
                    )
                }
                Text(
                    stringResource(R.string.pair_button), style = Type.headline,
                    color = if (link.isNotBlank()) p.tint else p.tertiary,
                    modifier = Modifier.clip(RoundedCornerShape(10.dp)).press(enabled = link.isNotBlank()) { onScanned(link) }
                        .padding(horizontal = 16.dp, vertical = 12.dp),
                )
            }
        }
        if (message != null) {
            Spacer(Modifier.height(12.dp))
            Text(message, style = Type.subhead, color = p.red, modifier = Modifier.fillMaxWidth().padding(horizontal = 16.dp))
        }
    }
}

@Composable
private fun Step(n: Int, text: String) {
    val p = LocalPalette.current
    Row(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 13.dp), verticalAlignment = Alignment.CenterVertically) {
        Box(Modifier.size(26.dp).clip(CircleShape).background(p.tint), contentAlignment = Alignment.Center) {
            Text(n.toString(), color = Color.White, fontSize = 15.sp, fontWeight = FontWeight.SemiBold)
        }
        Spacer(Modifier.width(14.dp))
        Text(text, style = Type.subhead, color = p.label)
    }
}

/** The jelly pet of the launcher icon, as a rounded app icon. */
@Composable
private fun AppIcon(size: Dp) {
    Box(
        Modifier.size(size).clip(RoundedCornerShape(size * 0.225f)).background(colorResource(R.color.ic_launcher_background)),
        contentAlignment = Alignment.Center,
    ) {
        Image(painterResource(R.drawable.ic_launcher_foreground), contentDescription = null, modifier = Modifier.requiredSize(size * 1.34f))
    }
}

// ---------------------------------------------------------------- usage

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun UsageScreen(view: SyncView, now: Instant, busy: Boolean, onRefresh: () -> Unit, onUnpair: () -> Unit) {
    val context = LocalContext.current
    val p = LocalPalette.current
    val scope = rememberCoroutineScope()
    val snapshot = view.snapshot
    val list = rememberLazyListState()
    var chosen by remember { mutableStateOf(MainAis.chosen(context)) }
    var picking by remember { mutableStateOf(false) }
    var confirmUnpair by remember { mutableStateOf(false) }
    // the spinner only when the user pulled (not for the refresh every minute)
    var pulled by remember { mutableStateOf(false) }
    LaunchedEffect(busy) { if (!busy) pulled = false }

    val insets = WindowInsets.safeDrawing.asPaddingValues()
    val top = WindowInsets.statusBars.asPaddingValues().calculateTopPadding()
    val pull = rememberPullToRefreshState()
    PullToRefreshBox(
        isRefreshing = pulled && busy,
        onRefresh = { pulled = true; onRefresh() },
        state = pull,
        modifier = Modifier.fillMaxSize(),
        indicator = {
            PullToRefreshDefaults.Indicator(
                state = pull, isRefreshing = pulled && busy, containerColor = p.card, color = p.secondary,
                modifier = Modifier.align(Alignment.TopCenter).padding(top = top),
            )
        },
    ) {
        LazyColumn(
            state = list,
            modifier = Modifier.fillMaxSize(),
            contentPadding = PaddingValues(
                start = 16.dp, end = 16.dp, top = insets.calculateTopPadding() + 12.dp,
                bottom = WindowInsets.navigationBars.asPaddingValues().calculateBottomPadding() + 32.dp,
            ),
        ) {
            item(key = "title") {
                Column(Modifier.padding(horizontal = 4.dp)) {
                    Text("SentriPet", style = Type.largeTitle, color = p.label)
                    val updated = snapshot?.updatedAt?.toEpochMilli()
                    val computer = stringResource(R.string.paired_with, view.computer ?: stringResource(R.string.your_computer))
                    val time = if (updated != null) stringResource(R.string.updated, Fmt.ago(context, updated, now.toEpochMilli()))
                               else stringResource(R.string.no_data_yet)
                    val via = if (snapshot != null && view.from == RelayClient.FROM) " · " + stringResource(R.string.via_relay) else ""
                    Text("$computer · $time$via", style = Type.subhead, color = p.secondary)
                }
            }
            val problem = view.problem
            if (problem != null && (view.fetchedAt == null || (view.problemAt ?: 0) > view.fetchedAt)) {
                item(key = "problem") {
                    Spacer(Modifier.height(16.dp))
                    Group {
                        Row(Modifier.padding(16.dp), verticalAlignment = Alignment.CenterVertically) {
                            Box(Modifier.size(24.dp).clip(CircleShape).background(p.red), contentAlignment = Alignment.Center) {
                                Text("!", color = Color.White, fontSize = 15.sp, fontWeight = FontWeight.Bold)
                            }
                            Spacer(Modifier.width(12.dp))
                            Text(Fmt.problem(context, problem), style = Type.subhead, color = p.label)
                        }
                    }
                }
            }
            if (snapshot != null) {
                val main = MainAis.pick(snapshot.providers, chosen, now)
                item(key = "main") {
                    Spacer(Modifier.height(24.dp))
                    SectionTitle(stringResource(R.string.main_title), action = stringResource(R.string.edit)) { picking = true }
                    Group { MainRings(main, now) }
                }
                item(key = "details") {
                    Spacer(Modifier.height(28.dp))
                    SectionTitle(stringResource(R.string.details_title))
                }
                for (provider in snapshot.providers) {
                    item(key = "p:" + provider.id) {
                        ProviderCard(provider, now)
                        Spacer(Modifier.height(12.dp))
                    }
                }
                val recent = snapshot.events.filter { now.toEpochMilli() - it.at.toEpochMilli() < 60 * 60_000L }
                if (recent.isNotEmpty()) item(key = "recent") {
                    Spacer(Modifier.height(16.dp))
                    SectionTitle(stringResource(R.string.recent))
                    Group {
                        recent.forEachIndexed { i, e ->
                            if (i > 0) Separator(start = 16.dp)
                            val name = snapshot.providers.firstOrNull { it.id == e.provider }?.name ?: e.provider
                            Row(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 13.dp), verticalAlignment = Alignment.CenterVertically) {
                                Text(Fmt.event(context, e, name), style = Type.body, color = p.label, modifier = Modifier.weight(1f))
                                Spacer(Modifier.width(12.dp))
                                Text(Fmt.ago(context, e.at.toEpochMilli(), now.toEpochMilli()), style = Type.subhead, color = p.secondary)
                            }
                        }
                    }
                }
            }
            val remote = view.remote
            if (remote != null) item(key = "away") {
                Spacer(Modifier.height(28.dp))
                SectionTitle(stringResource(R.string.away_title))
                AwayCard(remote, now)
            }
            item(key = "actions") {
                Spacer(Modifier.height(28.dp))
                Group {
                    ActionRow(stringResource(if (busy) R.string.refreshing else R.string.refresh), p.tint, enabled = !busy, onClick = onRefresh)
                    val widgets = remember { context.getSystemService(AppWidgetManager::class.java) }
                    if (widgets != null && widgets.isRequestPinAppWidgetSupported) {
                        Separator(start = 16.dp)
                        ActionRow(stringResource(R.string.add_widget), p.tint) {
                            widgets.requestPinAppWidget(ComponentName(context, UsageWidgetReceiver::class.java), null, null)
                        }
                    }
                    Separator(start = 16.dp)
                    ActionRow(stringResource(R.string.unpair), p.red) { confirmUnpair = true }
                }
            }
        }

        // the small title in a bar that appears once the large title has scrolled away
        val scrolled by remember { derivedStateOf { list.firstVisibleItemIndex > 0 || list.firstVisibleItemScrollOffset > 120 } }
        val shown by animateFloatAsState(if (scrolled) 1f else 0f, label = "bar")
        if (shown > 0f) {
            Column(Modifier.fillMaxWidth().alpha(shown).background(p.background.copy(alpha = 0.94f))) {
                Box(Modifier.fillMaxWidth().padding(top = top).height(44.dp), contentAlignment = Alignment.Center) {
                    Text("SentriPet", style = Type.headline, color = p.label)
                }
                Separator()
            }
        }
    }

    if (picking && snapshot != null) {
        PickSheet(snapshot.providers, MainAis.pick(snapshot.providers, chosen, now).map { it.id }, onChange = { ids ->
            MainAis.choose(context, ids)
            chosen = ids
        }, onClose = {
            picking = false
            scope.launch { UsageWidget().updateAllSafely(context) }
        })
    }
    if (confirmUnpair) {
        AlertDialog(
            onDismissRequest = { confirmUnpair = false },
            containerColor = p.card,
            shape = RoundedCornerShape(24.dp),
            title = {
                Text(
                    stringResource(R.string.unpair_title, view.computer ?: stringResource(R.string.your_computer)),
                    style = Type.headline, color = p.label,
                )
            },
            text = { Text(stringResource(R.string.unpair_body), style = Type.subhead, color = p.secondary) },
            confirmButton = {
                TextButton(onClick = { confirmUnpair = false; onUnpair() }) {
                    Text(stringResource(R.string.unpair), style = Type.headline, color = p.red)
                }
            },
            dismissButton = {
                TextButton(onClick = { confirmUnpair = false }) { Text(stringResource(R.string.cancel), style = Type.body, color = p.tint) }
            },
        )
    }
}

/** The main AIs side by side, each a ring with what is left of the window that runs out first. */
@Composable
private fun MainRings(main: List<Provider>, now: Instant) {
    val context = LocalContext.current
    val p = LocalPalette.current
    if (main.isEmpty()) {
        Text(
            stringResource(R.string.no_data_yet), style = Type.subhead, color = p.secondary,
            modifier = Modifier.fillMaxWidth().padding(24.dp), textAlign = TextAlign.Center,
        )
        return
    }
    Row(Modifier.fillMaxWidth().padding(horizontal = 6.dp, vertical = 20.dp), horizontalArrangement = Arrangement.SpaceEvenly) {
        for (ai in main) {
            val left = ai.remainingAt(now)
            val m = ai.tightest(now)
            val endless = ai.unlimited && ai.hasData
            Column(Modifier.weight(1f), horizontalAlignment = Alignment.CenterHorizontally) {
                Ring(
                    fraction = if (endless) 1f else left?.let { (it / 100).toFloat() },
                    color = if (endless) p.green else p.level(left), size = 68.dp, stroke = 8.dp,
                ) {
                    Percent(left, approx = m != null && m.estimated && !m.hasReset(now), size = 19.sp, color = p.label, unlimited = endless)
                }
                Spacer(Modifier.height(10.dp))
                Text(ai.name, style = Type.footnote, fontWeight = FontWeight.SemiBold, color = p.label, maxLines = 1, overflow = TextOverflow.Ellipsis)
                Text(
                    when {
                        m != null -> Fmt.window(context, m)
                        endless -> stringResource(R.string.no_limit)
                        else -> stringResource(R.string.no_data)
                    },
                    style = Type.caption, color = p.secondary, maxLines = 1, overflow = TextOverflow.Ellipsis,
                )
            }
        }
    }
}

@Composable
private fun ProviderCard(ai: Provider, now: Instant) {
    val context = LocalContext.current
    val p = LocalPalette.current
    Group {
        Row(Modifier.fillMaxWidth().padding(start = 16.dp, end = 16.dp, top = 14.dp, bottom = 12.dp), verticalAlignment = Alignment.CenterVertically) {
            Avatar(ai)
            Spacer(Modifier.width(12.dp))
            Column(Modifier.weight(1f)) {
                Text(ai.name, style = Type.headline, color = p.label, maxLines = 1, overflow = TextOverflow.Ellipsis)
                val observed = ai.observedAt
                val sub = listOfNotNull(
                    ai.plan,
                    if (ai.stale && observed != null) stringResource(R.string.data_from, Fmt.ago(context, observed.toEpochMilli(), now.toEpochMilli())) else null,
                ).joinToString(" · ")
                if (sub.isNotEmpty()) Text(sub, style = Type.footnote, color = p.secondary, maxLines = 1, overflow = TextOverflow.Ellipsis)
            }
        }
        val meters = ai.meters.filter { it.remainingAt(now) != null }
        when {
            !ai.hasData -> InfoRow(stringResource(R.string.no_data))
            ai.unlimited -> InfoRow(stringResource(R.string.no_limit))
            meters.isEmpty() -> InfoRow(stringResource(R.string.no_data))
            else -> for (m in meters) {
                Separator(start = 16.dp)
                MeterRow(m, now)
            }
        }
        val credits = ai.resetCredits ?: 0
        if (credits > 0) {
            Separator(start = 16.dp)
            Text(
                stringResource(R.string.credits, credits), style = Type.subhead, color = p.secondary,
                modifier = Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 12.dp),
            )
        }
    }
}

@Composable
private fun MeterRow(m: Meter, now: Instant) {
    val context = LocalContext.current
    val p = LocalPalette.current
    val left = m.remainingAt(now)
    Row(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 12.dp), verticalAlignment = Alignment.CenterVertically) {
        Ring(left?.let { (it / 100).toFloat() }, p.level(left), size = 34.dp, stroke = 5.dp)
        Spacer(Modifier.width(14.dp))
        Column(Modifier.weight(1f)) {
            Text(Fmt.window(context, m), style = Type.body, color = p.label, maxLines = 1, overflow = TextOverflow.Ellipsis)
            Fmt.reset(context, m, now)?.let { Text(it, style = Type.footnote, color = p.secondary) }
        }
        Spacer(Modifier.width(12.dp))
        Column(horizontalAlignment = Alignment.End) {
            Percent(left, approx = m.estimated && !m.hasReset(now), size = 22.sp, color = p.label)
            if (m.value != null) Text(m.value, style = Type.caption, color = p.secondary, maxLines = 1)
        }
    }
}

@Composable
private fun InfoRow(text: String) {
    Separator(start = 16.dp)
    Text(text, style = Type.subhead, color = LocalPalette.current.secondary, modifier = Modifier.fillMaxWidth().padding(16.dp))
}

/** The jelly pet on the AI's colour, as a rounded square like the icons in a settings list. */
@Composable
private fun Avatar(ai: Provider, size: Dp = 32.dp) {
    Box(Modifier.size(size).clip(RoundedCornerShape(size * 0.28f)).background(Color(ai.color)), contentAlignment = Alignment.Center) {
        Image(painterResource(R.drawable.ic_pet_glyph), contentDescription = null, modifier = Modifier.width(size * 0.7f))
    }
}

/** Choose the AIs shown at the top and in the widget (up to [MainAis.MAX]). */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun PickSheet(providers: List<Provider>, initial: List<String>, onChange: (List<String>) -> Unit, onClose: () -> Unit) {
    val p = LocalPalette.current
    val sheet = rememberModalBottomSheetState(skipPartiallyExpanded = true)
    val scope = rememberCoroutineScope()
    var ids by remember { mutableStateOf(initial) }
    ModalBottomSheet(onDismissRequest = onClose, sheetState = sheet, containerColor = p.background) {
        Column(Modifier.padding(horizontal = 16.dp).padding(bottom = 24.dp)) {
            Box(Modifier.fillMaxWidth()) {
                Text(stringResource(R.string.pick_title), style = Type.headline, color = p.label, modifier = Modifier.align(Alignment.Center))
                Text(
                    stringResource(R.string.done), style = Type.headline, color = p.tint,
                    modifier = Modifier.align(Alignment.CenterEnd).clip(RoundedCornerShape(10.dp))
                        .press { scope.launch { sheet.hide() }.invokeOnCompletion { onClose() } }.padding(horizontal = 8.dp, vertical = 6.dp),
                )
            }
            Spacer(Modifier.height(16.dp))
            Group {
                providers.forEachIndexed { i, ai ->
                    if (i > 0) Separator(start = 60.dp)
                    val on = ai.id in ids
                    val enabled = on || ids.size < MainAis.MAX
                    Row(
                        Modifier.fillMaxWidth().press(enabled = enabled) {
                            // one stays chosen: none would show the first four again while nothing is ticked here
                            if (on && ids.size == 1) return@press
                            ids = if (on) ids - ai.id else providers.map { it.id }.filter { it in ids || it == ai.id }
                            onChange(ids)
                        }.alpha(if (enabled) 1f else 0.4f).padding(horizontal = 16.dp, vertical = 11.dp),
                        verticalAlignment = Alignment.CenterVertically,
                    ) {
                        Avatar(ai, 30.dp)
                        Spacer(Modifier.width(14.dp))
                        Text(ai.name, style = Type.body, color = p.label, modifier = Modifier.weight(1f), maxLines = 1, overflow = TextOverflow.Ellipsis)
                        Text(if (on) "✓" else "", style = Type.headline, color = p.tint)
                    }
                }
            }
            Text(
                stringResource(R.string.pick_hint, MainAis.MAX), style = Type.footnote, color = p.secondary,
                modifier = Modifier.padding(start = 16.dp, end = 16.dp, top = 8.dp),
            )
        }
    }
}

// ---------------------------------------------------------------- away from home

/** Until when the remote pass works (or that it ended) and the switch for notifications. */
@Composable
private fun AwayCard(remote: RemoteState, now: Instant) {
    val context = LocalContext.current
    val p = LocalPalette.current
    val store = remember { RemoteStore(context) }
    var notify by remember { mutableStateOf(store.notify) }
    var allowed by remember { mutableStateOf(Notifier.allowed(context)) }
    fun choose(on: Boolean) {
        store.notify = on
        notify = on
        allowed = Notifier.allowed(context)
        if (on) Notifier.channels(context)
        Push.syncLater(context)
    }
    val ask = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { granted -> choose(granted) }
    val ms = now.toEpochMilli()
    val valid = remote.valid(ms)
    Group {
        Column(Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 12.dp)) {
            Text(
                if (valid) stringResource(R.string.away_until, Fmt.date(context, remote.expiresAt)) else stringResource(R.string.away_expired),
                style = Type.body,
                color = when {
                    !valid -> p.red
                    remote.endingSoon(ms) -> p.orange
                    else -> p.label
                },
            )
            Spacer(Modifier.height(2.dp))
            Text(
                stringResource(if (valid) R.string.away_renew else R.string.away_expired_hint),
                style = Type.footnote, color = p.secondary,
            )
        }
        Separator(start = 16.dp)
        Row(
            Modifier.fillMaxWidth().padding(start = 16.dp, end = 12.dp, top = 10.dp, bottom = 10.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Column(Modifier.weight(1f)) {
                Text(stringResource(R.string.notify_title), style = Type.body, color = p.label)
                Spacer(Modifier.height(2.dp))
                val hint = when {
                    notify && !allowed -> R.string.notify_denied
                    !Push.configured -> R.string.notify_hint_reminder
                    store.pushRefused == remote.relay -> R.string.notify_hint_refused
                    else -> R.string.notify_hint
                }
                Text(stringResource(hint), style = Type.footnote, color = p.secondary)
            }
            Spacer(Modifier.width(12.dp))
            Toggle(notify) { on ->
                val needsPermission = Build.VERSION.SDK_INT >= 33 &&
                    ContextCompat.checkSelfPermission(context, Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED
                if (on && needsPermission) ask.launch(Manifest.permission.POST_NOTIFICATIONS) else choose(on)
            }
        }
    }
}

/** An iOS-style switch: green track when on, a white knob that slides. */
@Composable
private fun Toggle(on: Boolean, onChange: (Boolean) -> Unit) {
    val p = LocalPalette.current
    val x by animateFloatAsState(if (on) 1f else 0f, label = "toggle")
    val track = if (on) p.green else p.fill
    Box(
        Modifier.size(width = 51.dp, height = 31.dp).clip(CircleShape).background(track)
            .clickable(remember { MutableInteractionSource() }, indication = null) { onChange(!on) }
            .padding(2.dp),
    ) {
        Box(
            Modifier.padding(start = 20.dp * x).size(27.dp).shadow(2.dp, CircleShape).background(Color.White, CircleShape),
        )
    }
}

// ---------------------------------------------------------------- building blocks

/** A rounded card on the grouped background, like an inset grouped list. */
@Composable
private fun Group(content: @Composable ColumnScope.() -> Unit) {
    Column(Modifier.fillMaxWidth().clip(RoundedCornerShape(20.dp)).background(LocalPalette.current.card), content = content)
}

@Composable
private fun SectionTitle(text: String, action: String? = null, onAction: () -> Unit = {}) {
    val p = LocalPalette.current
    Row(Modifier.fillMaxWidth().padding(start = 4.dp, bottom = 8.dp), verticalAlignment = Alignment.CenterVertically) {
        Text(text, fontSize = 22.sp, lineHeight = 28.sp, fontWeight = FontWeight.Bold, color = p.label, modifier = Modifier.weight(1f))
        if (action != null) Text(
            action, style = Type.body, color = p.tint,
            modifier = Modifier.clip(RoundedCornerShape(8.dp)).press(onClick = onAction).padding(horizontal = 6.dp, vertical = 4.dp),
        )
    }
}

@Composable
private fun SectionHeader(text: String) {
    Text(
        text, style = Type.footnote, color = LocalPalette.current.secondary,
        modifier = Modifier.fillMaxWidth().padding(start = 16.dp, bottom = 6.dp),
    )
}

@Composable
private fun Separator(start: Dp = 0.dp) {
    val hairline = with(LocalDensity.current) { 1.toDp() }
    Box(Modifier.fillMaxWidth().padding(start = start).height(hairline).background(LocalPalette.current.separator))
}

@Composable
private fun ActionRow(text: String, color: Color, enabled: Boolean = true, onClick: () -> Unit) {
    Text(
        text, style = Type.body, color = if (enabled) color else LocalPalette.current.tertiary,
        modifier = Modifier.fillMaxWidth().press(enabled = enabled, onClick = onClick).padding(horizontal = 16.dp, vertical = 13.dp),
    )
}

@Composable
private fun FilledButton(text: String, onClick: () -> Unit) {
    val p = LocalPalette.current
    val source = remember { MutableInteractionSource() }
    val pressed by source.collectIsPressedAsState()
    Box(
        Modifier.fillMaxWidth().height(52.dp).alpha(if (pressed) 0.7f else 1f).clip(RoundedCornerShape(14.dp)).background(p.tint)
            .clickable(source, indication = null, onClick = onClick),
        contentAlignment = Alignment.Center,
    ) {
        Text(text, style = Type.headline, color = Color.White)
    }
}

/** Tappable, with the grey highlight of a list row while pressed (instead of Material's ripple). */
@Composable
private fun Modifier.press(enabled: Boolean = true, onClick: () -> Unit): Modifier {
    val source = remember { MutableInteractionSource() }
    val pressed by source.collectIsPressedAsState()
    return this
        .background(if (pressed) LocalPalette.current.fill else Color.Transparent)
        .clickable(source, indication = null, enabled = enabled, onClick = onClick)
}

/** Redraws every widget, ignoring a launcher that has none yet. */
suspend fun UsageWidget.updateAllSafely(context: android.content.Context) {
    runCatching { updateAll(context) }
}
