package app.orbe.ui

import android.Manifest
import android.content.ActivityNotFoundException
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Build
import android.text.format.Formatter
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.background
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.GridItemSpan
import androidx.compose.foundation.lazy.grid.LazyGridScope
import androidx.compose.foundation.lazy.grid.LazyGridState
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.lazy.grid.items
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Text
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.pluralStringResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.content.ContextCompat
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import app.orbe.MainViewModel
import app.orbe.R
import app.orbe.files.Browser
import app.orbe.files.BrowserState
import app.orbe.files.Folder
import app.orbe.files.Order
import app.orbe.files.Step
import app.orbe.files.Transfer
import app.orbe.files.mimeOf
import app.orbe.net.Pc
import app.orbe.net.PcItem
import kotlinx.coroutines.delay
import java.text.DateFormat
import java.util.Date

/** Los archivos del PC: mirar, abrir allí y copiar en los dos sentidos. Nada se borra ni se mueve. */
@Composable
fun FilesTab(model: MainViewModel, pc: Pc) {
    val supported by model.client.files.collectAsStateWithLifecycle()
    if (supported) Files(model, pc) else Message(stringResource(R.string.files_old_pc))
}

@Composable
private fun Files(model: MainViewModel, pc: Pc) {
    val browser = model.browser
    val state by browser.state.collectAsStateWithLifecycle()
    val settings by model.settings.collectAsStateWithLifecycle()
    val context = LocalContext.current
    val order = Order.of(settings.fileOrder)
    val folder = state.trail.lastOrNull()
    var touched by remember(state.trail) { mutableStateOf<PcItem?>(null) }
    var chosen by remember(state.trail) { mutableStateOf(emptySet<PcItem>()) }
    var sorting by remember { mutableStateOf(false) }

    DisposableEffect(pc.id) {
        browser.show(pc, order)
        onDispose { browser.rest() }
    }
    BackHandler(folder != null || chosen.isNotEmpty()) { if (chosen.isNotEmpty()) chosen = emptySet() else browser.up() }

    // Android 7 a 9 piden permiso para guardar; desde el 13, para enseñar la notificación, y sin ella se copia igual.
    var after by remember { mutableStateOf<(() -> Unit)?>(null) }
    val permission = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { granted ->
        if (granted || Build.VERSION.SDK_INT >= 33) after?.invoke() else browser.say("permission")
        after = null
    }
    fun allowed(saving: Boolean, go: () -> Unit) {
        val needed = if (Build.VERSION.SDK_INT >= 33) Manifest.permission.POST_NOTIFICATIONS
        else if (Build.VERSION.SDK_INT < 29 && saving) Manifest.permission.WRITE_EXTERNAL_STORAGE else null
        if (needed == null || ContextCompat.checkSelfPermission(context, needed) == PackageManager.PERMISSION_GRANTED) return go()
        after = go
        permission.launch(needed)
    }
    fun copy(items: Collection<PcItem>) {
        val from = folder ?: return
        allowed(saving = true) { model.transfers.download(pc, items.map { from.child(it) to it }) }
        chosen = emptySet()
    }
    val picker = rememberLauncherForActivityResult(ActivityResultContracts.OpenMultipleDocuments()) { uris ->
        if (uris.isNotEmpty()) model.transfers.upload(pc, folder?.path.orEmpty(), uris)
    }

    Column(Modifier.fillMaxSize(), Arrangement.spacedBy(8.dp)) {
        if (chosen.isEmpty()) Row(Modifier.fillMaxWidth(), Arrangement.spacedBy(6.dp), Alignment.CenterVertically) {
            if (folder != null) Key({ browser.up() }, icon = R.drawable.ic_back, description = stringResource(R.string.files_up), iconSize = 22.dp, vibrate = settings.vibrate)
            Column(Modifier.weight(1f).padding(horizontal = 4.dp)) {
                Text(
                    folder?.title() ?: stringResource(R.string.tab_files), color = Tone.Ink, fontSize = 18.sp, fontWeight = FontWeight.SemiBold,
                    maxLines = 1, overflow = TextOverflow.Ellipsis,
                )
                // De una ruta larga importa el final.
                if (folder != null) Text(folder.path, color = Tone.Soft, fontSize = 12.sp, maxLines = 1, overflow = TextOverflow.StartEllipsis)
            }
            if (folder != null) Key({ sorting = true }, icon = R.drawable.ic_sort, description = stringResource(R.string.files_sort), iconSize = 22.dp, vibrate = settings.vibrate)
            Key(
                { allowed(saving = false) { runCatching { picker.launch(arrayOf("*/*")) }.onFailure { browser.say("phone") } } }, icon = R.drawable.ic_upload,
                label = stringResource(R.string.files_send), iconSize = 22.dp, vibrate = settings.vibrate,
            )
        } else Row(Modifier.fillMaxWidth(), Arrangement.spacedBy(6.dp), Alignment.CenterVertically) {
            Key({ chosen = emptySet() }, icon = R.drawable.ic_close, description = stringResource(R.string.cancel), iconSize = 22.dp, vibrate = settings.vibrate)
            Column(Modifier.weight(1f).padding(horizontal = 4.dp)) {
                Text(pluralStringResource(R.plurals.files_chosen, chosen.size, chosen.size), color = Tone.Ink, fontSize = 16.sp, fontWeight = FontWeight.Medium, maxLines = 1)
                Text(Formatter.formatShortFileSize(context, chosen.sumOf { it.size }), color = Tone.Soft, fontSize = 12.sp, maxLines = 1)
            }
            Key(
                { copy(chosen) }, icon = R.drawable.ic_download, label = stringResource(R.string.files_copy), color = Tone.Accent, ink = Tone.OnAccent,
                iconSize = 22.dp, vibrate = settings.vibrate,
            )
        }

        Busy(state.loading)
        Box(Modifier.weight(1f).fillMaxWidth()) {
            if (state.roots == null) {
                if (!state.loading) Column(Modifier.align(Alignment.Center), horizontalAlignment = Alignment.CenterHorizontally) {
                    Key({ browser.refresh() }, label = stringResource(R.string.files_retry), vibrate = settings.vibrate)
                }
            } else if (folder != null && state.items.isEmpty()) Message(stringResource(R.string.files_empty))
            else Contents(browser, state, order, chosen, settings.vibrate, onTouch = { item ->
                when {
                    item.folder -> if (chosen.isEmpty()) browser.enter(Folder(folder!!.child(item), item.name))
                    chosen.isEmpty() -> touched = item
                    else -> chosen = if (item in chosen) chosen - item else chosen + item
                }
            }, onHold = { item -> if (!item.folder) chosen = if (item in chosen) chosen - item else chosen + item })
        }
        // Debajo de la lista: encima, la movería justo cuando se va a tocar algo.
        state.notice?.let { notice ->
            LaunchedEffect(notice) {
                delay(4000)
                browser.hush(notice)
            }
            val good = notice.code == "opened"
            Text(stringResource(if (good) R.string.files_opened else reason(notice.code)), Modifier.padding(horizontal = 4.dp), color = if (good) Tone.Good else Tone.Warn, fontSize = 15.sp)
        }
        TransferBar(model, folder?.path)
    }

    touched?.let { item ->
        Sheet(item.name, onDismiss = { touched = null }) {
            Text(detail(context, item, dates()), Modifier.padding(start = 4.dp, bottom = 4.dp), color = Tone.Soft, fontSize = 14.sp)
            Action(R.drawable.ic_pc, R.string.files_open, settings.vibrate) {
                browser.open(folder!!.child(item))
                touched = null
            }
            Action(R.drawable.ic_download, R.string.files_copy, settings.vibrate) {
                copy(listOf(item))
                touched = null
            }
            Action(R.drawable.ic_check, R.string.files_several, settings.vibrate) {
                chosen = setOf(item)
                touched = null
            }
        }
    }
    if (sorting) Sheet(stringResource(R.string.files_sort), onDismiss = { sorting = false }) {
        Column(Modifier.selectableGroup(), Arrangement.spacedBy(8.dp)) {
            listOf(Order.Name to R.string.files_sort_name, Order.Recent to R.string.files_sort_recent, Order.Size to R.string.files_sort_size).forEach { (one, name) ->
                ChoiceRow(stringResource(name), "", one == order, {
                    model.update { copy(fileOrder = one.id) }
                    browser.sort(one)
                    sorting = false
                }) {}
            }
        }
    }
}

/** Solo si tarda: en una carpeta normal parpadearía. Ocupa siempre lo mismo, para que la lista no baile. */
@Composable
private fun Busy(loading: Boolean) {
    var show by remember { mutableStateOf(false) }
    LaunchedEffect(loading) {
        if (loading) delay(300)
        show = loading
    }
    Box(Modifier.fillMaxWidth().height(3.dp)) { if (show) LinearProgressIndicator(Modifier.fillMaxSize(), trackColor = Tone.Key) }
}

@Composable
private fun Contents(
    browser: Browser, state: BrowserState, order: Order, chosen: Set<PcItem>, vibrate: Boolean, onTouch: (PcItem) -> Unit, onHold: (PcItem) -> Unit,
) {
    val context = LocalContext.current
    val haptic = LocalHapticFeedback.current
    val dates = dates()
    val folder = state.trail.lastOrNull()
    val scroll = remember(state.trail, order) { browser.scrolls[folder?.path.orEmpty()].let { LazyGridState(it?.first ?: 0, it?.second ?: 0) } }
    DisposableEffect(scroll) {
        onDispose { browser.scrolls[folder?.path.orEmpty()] = scroll.firstVisibleItemIndex to scroll.firstVisibleItemScrollOffset }
    }
    // En horizontal salen dos columnas o más.
    LazyVerticalGrid(
        GridCells.Adaptive(300.dp), Modifier.fillMaxSize(), scroll, verticalArrangement = Arrangement.spacedBy(6.dp), horizontalArrangement = Arrangement.spacedBy(8.dp),
    ) {
        if (folder == null) {
            val roots = state.roots ?: return@LazyVerticalGrid
            title(R.string.files_folders)
            items(roots.places) { place ->
                val next = Folder(place.path, place.path.substringAfterLast('\\'), place.kind)
                FileRow(placeIcon(place.kind), next.title(), null, Tone.Accent, { browser.enter(next) })
            }
            title(R.string.files_drives)
            items(roots.drives) { drive ->
                val name = "${drive.label.ifEmpty { stringResource(R.string.files_drive) }} (${drive.path.trimEnd('\\')})"
                val free = if (drive.size <= 0) null
                else stringResource(R.string.files_free, Formatter.formatShortFileSize(context, drive.free), Formatter.formatShortFileSize(context, drive.size))
                FileRow(R.drawable.ic_drive, name, free, Tone.Accent, { browser.enter(Folder(drive.path, name)) })
            }
        } else {
            items(state.items) { item ->
                FileRow(
                    if (item.folder) R.drawable.ic_folder else fileIcon(item.name), item.name, if (item.folder) null else remember(item) { detail(context, item, dates) },
                    if (item.folder) Tone.Accent else Tone.Soft, { onTouch(item) }, on = item in chosen,
                    onHold = {
                        if (vibrate) haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                        onHold(item)
                    },
                )
            }
            if (state.cut) item(span = { GridItemSpan(maxLineSpan) }) {
                Text(stringResource(R.string.files_cut, state.items.size), Modifier.padding(8.dp), color = Tone.Warn, fontSize = 14.sp)
            }
        }
    }
}

private fun LazyGridScope.title(name: Int) = item(span = { GridItemSpan(maxLineSpan) }) {
    Text(stringResource(name), Modifier.padding(start = 4.dp, top = 6.dp), color = Tone.Soft, fontSize = 13.sp, fontWeight = FontWeight.Medium)
}

@Composable
private fun FileRow(icon: Int, name: String, detail: String?, tint: Color, onClick: () -> Unit, on: Boolean = false, onHold: (() -> Unit)? = null) = Row(
    Modifier.fillMaxWidth().heightIn(min = 56.dp).clip(RoundedCornerShape(14.dp)).background(if (on) Tone.Accent else Tone.Key)
        .combinedClickable(onLongClick = onHold, onClick = onClick).semantics { if (on) selected = true }.padding(horizontal = 14.dp, vertical = 7.dp),
    Arrangement.spacedBy(14.dp), Alignment.CenterVertically,
) {
    val ink = if (on) Tone.OnAccent else Tone.Ink
    Icon(painterResource(if (on) R.drawable.ic_check else icon), null, Modifier.size(24.dp), tint = if (on) ink else tint)
    Column(Modifier.weight(1f)) {
        // El final del nombre dice qué capítulo o qué tipo de archivo es: si no cabe, se quita del medio.
        Text(name, color = ink, fontSize = 15.sp, maxLines = 1, overflow = TextOverflow.MiddleEllipsis)
        if (detail != null) Text(detail, color = if (on) ink else Tone.Soft, fontSize = 12.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
    }
}

// --- Copias ---

/** Resumen de las copias, debajo de la lista. Al tocarlo se ven una por una. */
@Composable
private fun TransferBar(model: MainViewModel, folder: String?) {
    val list by model.transfers.state.collectAsStateWithLifecycle()
    var open by remember { mutableStateOf(false) }
    val arrived = list.count { !it.toPhone && it.step == Step.Done && it.path == folder }
    LaunchedEffect(arrived) { if (arrived > 0) model.browser.refresh() } // Que lo enviado aparezca en la carpeta que se está viendo.
    LaunchedEffect(list.isEmpty()) { if (list.isEmpty()) open = false } // Si no, la siguiente copia abriría la hoja sola.
    if (list.isEmpty()) return

    val now = list.find { it.step == Step.Running } ?: list.find { it.step == Step.Waiting }
    val failed = list.count { it.step == Step.Failed }
    val done = list.count { it.step == Step.Done }
    Column(
        Modifier.fillMaxWidth().clip(RoundedCornerShape(14.dp)).background(Tone.Pad).clickable { open = true }.padding(start = 14.dp, end = 6.dp, top = 4.dp, bottom = 4.dp),
    ) {
        Row(Modifier.fillMaxWidth().heightIn(min = 48.dp), Arrangement.spacedBy(10.dp), Alignment.CenterVertically) {
            val one = now ?: list.singleOrNull()
            Icon(painterResource(if (one?.toPhone ?: list.last().toPhone) R.drawable.ic_download else R.drawable.ic_upload), null, Modifier.size(22.dp), tint = Tone.Accent)
            Column(Modifier.weight(1f)) {
                val left = list.count { it.step == Step.Waiting } - if (now?.step == Step.Waiting) 1 else 0
                Text(
                    when {
                        one != null -> one.name
                        done > 0 -> pluralStringResource(R.plurals.transfers_count, done, done)
                        else -> pluralStringResource(R.plurals.transfers_failed, failed, failed)
                    },
                    color = Tone.Ink, fontSize = 15.sp, fontWeight = FontWeight.Medium, maxLines = 1, overflow = TextOverflow.MiddleEllipsis,
                )
                when {
                    one != null -> Status(one, if (left > 0) " · " + pluralStringResource(R.plurals.transfers_left, left, left) else "")
                    done > 0 && failed > 0 -> Text(pluralStringResource(R.plurals.transfers_failed, failed, failed), color = Tone.Warn, fontSize = 13.sp)
                }
            }
            if (now == null) {
                list.singleOrNull()?.let { End(model, it) }
                Key({ model.transfers.clear() }, icon = R.drawable.ic_close, description = stringResource(R.string.close), color = Color.Transparent, ink = Tone.Soft, iconSize = 20.dp)
            }
        }
        if (now != null) Progress(now)
    }

    if (open) Sheet(stringResource(R.string.transfers), onDismiss = { open = false }) {
        LazyColumn(Modifier.weight(1f, fill = false), verticalArrangement = Arrangement.spacedBy(6.dp)) {
            items(list, key = { it.id }) { one ->
                Column(Modifier.fillMaxWidth().clip(RoundedCornerShape(14.dp)).background(Tone.Key).padding(start = 14.dp, end = 6.dp, top = 4.dp, bottom = 4.dp)) {
                    Row(Modifier.fillMaxWidth().heightIn(min = 48.dp), Arrangement.spacedBy(10.dp), Alignment.CenterVertically) {
                        Icon(painterResource(if (one.toPhone) R.drawable.ic_download else R.drawable.ic_upload), null, Modifier.size(20.dp), tint = Tone.Soft)
                        Column(Modifier.weight(1f)) {
                            Text(one.name, color = Tone.Ink, fontSize = 15.sp, maxLines = 1, overflow = TextOverflow.MiddleEllipsis)
                            Status(one)
                        }
                        End(model, one)
                    }
                    if (one.step == Step.Running) Progress(one)
                }
            }
        }
        if (now != null) Key({ model.transfers.cancelAll() }, Modifier.fillMaxWidth(), label = stringResource(R.string.files_cancel_all))
    }
}

@Composable
private fun Status(one: Transfer, more: String = "") {
    val context = LocalContext.current
    fun size(bytes: Long) = Formatter.formatShortFileSize(context, bytes)
    val text = when (one.step) {
        Step.Waiting -> stringResource(R.string.files_waiting)
        Step.Running -> if (one.size > 0) stringResource(R.string.files_progress, size(one.done), size(one.size)) else size(one.done)
        Step.Done -> if (one.toPhone) stringResource(R.string.files_saved_in)
        else stringResource(R.string.files_sent, one.path.trimEnd('\\').substringAfterLast('\\').ifEmpty { stringResource(R.string.files_downloads) })
        Step.Failed -> stringResource(reason(one.why))
    }
    Text(text + more, color = if (one.step == Step.Failed) Tone.Warn else Tone.Soft, fontSize = 13.sp, maxLines = 2, overflow = TextOverflow.Ellipsis)
}

@Composable
private fun Progress(one: Transfer) {
    val bar = Modifier.fillMaxWidth().padding(end = 8.dp, bottom = 6.dp).height(4.dp)
    if (one.size > 0) LinearProgressIndicator({ (one.done.toFloat() / one.size).coerceIn(0f, 1f) }, bar, trackColor = Tone.KeyOn, drawStopIndicator = {})
    else LinearProgressIndicator(bar, trackColor = Tone.KeyOn)
}

/** Lo que se puede hacer con una copia según cómo esté. */
@Composable
private fun End(model: MainViewModel, one: Transfer) {
    val context = LocalContext.current
    when (one.step) {
        Step.Waiting, Step.Running ->
            Key({ model.transfers.cancel(one.id) }, icon = R.drawable.ic_close, description = stringResource(R.string.cancel), color = Color.Transparent, ink = Tone.Soft, iconSize = 20.dp)
        Step.Failed -> Key({ model.transfers.retry(one.id) }, label = stringResource(R.string.files_retry), color = Tone.KeyOn)
        Step.Done -> if (one.saved != null) Key({ if (!show(context, one)) model.browser.say("noapp") }, label = stringResource(R.string.files_open_phone), color = Tone.KeyOn)
    }
}

private fun show(context: Context, one: Transfer) = try {
    context.startActivity(Intent(Intent.ACTION_VIEW).setDataAndType(one.saved, mimeOf(one.name)).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION))
    true
} catch (_: ActivityNotFoundException) {
    false
} catch (_: SecurityException) {
    false
}

// --- Piezas ---

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun Sheet(title: String, onDismiss: () -> Unit, content: @Composable ColumnScope.() -> Unit) = ModalBottomSheet(
    onDismiss, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = Tone.Back, contentColor = Tone.Ink,
) {
    Column(Modifier.fillMaxWidth().padding(start = 16.dp, end = 16.dp, bottom = 16.dp), Arrangement.spacedBy(8.dp)) {
        Text(title, color = Tone.Ink, fontSize = 20.sp, lineHeight = 26.sp, fontWeight = FontWeight.SemiBold, maxLines = 3, overflow = TextOverflow.Ellipsis)
        content()
    }
}

@Composable
private fun Action(icon: Int, name: Int, vibrate: Boolean, onPress: () -> Unit) =
    Key(onPress, Modifier.fillMaxWidth().heightIn(min = 54.dp), icon = icon, label = stringResource(name), iconSize = 22.dp, vibrate = vibrate)

@Composable
internal fun Message(text: String) = Box(Modifier.fillMaxSize().padding(24.dp), Alignment.Center) {
    Text(text, color = Tone.Soft, fontSize = 16.sp, lineHeight = 23.sp, textAlign = TextAlign.Center)
}

@Composable
private fun Folder.title() = when (kind) {
    "desktop" -> stringResource(R.string.files_desktop)
    "downloads" -> stringResource(R.string.files_downloads)
    "documents" -> stringResource(R.string.files_documents)
    "pictures" -> stringResource(R.string.files_pictures)
    "videos" -> stringResource(R.string.files_videos)
    "music" -> stringResource(R.string.files_music)
    else -> name
}

@Composable
private fun dates(): DateFormat {
    val locale = LocalConfiguration.current.locales[0]
    return remember(locale) { DateFormat.getDateInstance(DateFormat.MEDIUM, locale) }
}

private fun detail(context: Context, item: PcItem, dates: DateFormat) =
    "${Formatter.formatShortFileSize(context, item.size)} · ${dates.format(Date(item.modified))}"

private fun placeIcon(kind: String) = when (kind) {
    "desktop" -> R.drawable.ic_pc
    "downloads" -> R.drawable.ic_download
    "documents" -> R.drawable.ic_file
    "pictures" -> R.drawable.ic_image
    "videos" -> R.drawable.ic_film
    "music" -> R.drawable.ic_song
    else -> R.drawable.ic_folder
}

private fun fileIcon(name: String) = when (name.substringAfterLast('.', "").lowercase()) {
    "jpg", "jpeg", "png", "gif", "webp", "bmp", "heic", "heif", "tif", "tiff", "svg", "avif", "raw", "dng" -> R.drawable.ic_image
    "mp4", "mkv", "avi", "mov", "wmv", "webm", "m4v", "ts", "flv", "mpg", "mpeg", "3gp" -> R.drawable.ic_film
    "mp3", "flac", "wav", "ogg", "opus", "m4a", "aac", "wma" -> R.drawable.ic_song
    else -> R.drawable.ic_file
}

private fun reason(why: String?) = when (why) {
    "access" -> R.string.error_access
    "missing" -> R.string.error_missing
    "busy" -> R.string.error_busy
    "locked" -> R.string.error_locked
    "full" -> R.string.error_full
    "toobig" -> R.string.error_toobig
    "changed" -> R.string.error_changed
    "open" -> R.string.error_open
    "offline" -> R.string.error_offline
    "phone" -> R.string.error_phone
    "phonefull" -> R.string.error_phonefull
    "permission" -> R.string.error_permission
    "noapp" -> R.string.files_no_app
    else -> R.string.error_disk
}
