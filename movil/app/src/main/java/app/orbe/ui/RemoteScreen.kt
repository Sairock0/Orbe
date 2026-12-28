package app.orbe.ui

import androidx.activity.compose.BackHandler
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.displayCutout
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.ime
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.systemBars
import androidx.compose.foundation.layout.union
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.TextAutoSize
import androidx.compose.foundation.systemGestureExclusion
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawWithContent
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.center
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import app.orbe.MainViewModel
import app.orbe.R
import app.orbe.Settings
import app.orbe.input.PadTouch
import app.orbe.input.TouchpadView
import app.orbe.net.Pc

private enum class Tab { Control, Media, Keyboard, Screen, Files, Settings }

@Composable
fun RemoteScreen(model: MainViewModel, pc: Pc, reconnecting: Boolean) {
    var tab by rememberSaveable { mutableStateOf(Tab.Control) }
    val lock by model.client.lock.collectAsStateWithLifecycle()
    val latest by model.client.latest.collectAsStateWithLifecycle()
    val signIn = lock?.let { it.on && it.canType } == true
    var full by rememberSaveable { mutableStateOf(false) }
    var typing by rememberSaveable { mutableStateOf(false) }
    val screen = tab == Tab.Screen && !signIn
    val alone = screen && full // Solo la imagen del PC, sin nada alrededor.
    BackHandler(tab != Tab.Control && !signIn) { tab = Tab.Control }

    // Solo donde se escribe se deja sitio al teclado de Android: en versiones antiguas el sistema no avisa al cerrarlo.
    val edges = WindowInsets.systemBars.union(WindowInsets.displayCutout)
    val writing = tab == Tab.Keyboard || signIn || screen && typing
    val around = if (alone) WindowInsets(0) else edges
    BoxWithConstraints(Modifier.fillMaxSize().background(if (alone) Color.Black else Tone.Back).windowInsetsPadding(if (writing) around.union(WindowInsets.ime) else around)) {
        val wide = maxWidth > maxHeight && maxWidth >= 480.dp || maxWidth >= 600.dp
        val tight = wide && maxWidth < 720.dp
        Column(Modifier.fillMaxSize().padding(if (alone) 0.dp else 12.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
            if (!alone) TopBar(model, pc, reconnecting, tight, locked = lock?.on == true, signIn) {
                if (signIn) Unit // Mientras Windows pide la contraseña no hay programas que manejar.
                else if (tight) Row { Tabs(tab, latest != null, Modifier, PaddingValues(10.dp)) { tab = it } }
                else if (wide) Tabs(tab, latest != null, Modifier) { tab = it }
            }
            if (lock?.on == true && !signIn && !alone) LockedNotice()
            Box(Modifier.weight(1f).fillMaxWidth()) {
                if (signIn) SignInPanel(model, wide)
                else when (tab) {
                    Tab.Control -> NavigationTab(model, wide)
                    Tab.Media -> MediaTab(model, wide)
                    Tab.Keyboard -> KeyboardTab(model, Modifier.fillMaxSize(), wide)
                    Tab.Screen -> ScreenTab(model, pc, !reconnecting, wide, full, { full = it }, typing) { typing = it }
                    Tab.Files -> FilesTab(model, pc)
                    Tab.Settings -> SettingsTab(model)
                }
            }
            if (!wide && !signIn && !alone && !(screen && typing)) Row(Modifier.fillMaxWidth()) { Tabs(tab, latest != null, Modifier.weight(1f)) { tab = it } }
        }
    }
}

@Composable
private fun TopBar(model: MainViewModel, pc: Pc, reconnecting: Boolean, tight: Boolean, locked: Boolean, signIn: Boolean, tabs: @Composable RowScope.() -> Unit) {
    val screens by model.client.screens.collectAsStateWithLifecycle()
    val disabled by model.client.disabled.collectAsStateWithLifecycle()
    val sound by model.client.sound.collectAsStateWithLifecycle()
    var choosing by remember { mutableStateOf(false) }
    var power by remember { mutableStateOf(false) }
    var hearing by remember { mutableStateOf(false) }

    Row(Modifier.fillMaxWidth().heightIn(min = 48.dp), Arrangement.spacedBy(6.dp), Alignment.CenterVertically) {
        Column(Modifier.weight(1f).padding(start = 4.dp)) {
            Text(pc.name, color = Tone.Ink, fontSize = 16.sp, fontWeight = FontWeight.Medium, maxLines = 1, overflow = TextOverflow.Ellipsis)
            Text(
                stringResource(if (reconnecting) R.string.reconnecting else if (locked) R.string.locked else R.string.connected),
                color = if (reconnecting) Tone.Warn else Tone.Soft, autoSize = TextAutoSize.StepBased(9.sp, 13.sp, 0.5.sp), maxLines = 1, overflow = TextOverflow.Ellipsis,
            )
        }
        // Un teléfono pequeño en horizontal no tiene sitio para el nombre y las pestañas a la vez.
        val screensName = stringResource(R.string.screens)
        if (screens.size + disabled.orEmpty().size > 1) Key({ choosing = true }, icon = R.drawable.ic_screens, label = if (tight) null else screensName, description = screensName, iconSize = 22.dp)
        if (sound != null) Key({ hearing = true }, icon = R.drawable.ic_speaker, description = stringResource(R.string.sound_title), iconSize = 22.dp)
        Key({ power = true }, icon = R.drawable.ic_power, description = stringResource(R.string.power), iconSize = 22.dp)
        tabs()
    }
    sound?.let { if (hearing) SoundSheet(model, it, screens) { hearing = false } }
    if (power) PowerMenu(pc.name, signIn, onDismiss = { power = false }) {
        power = false
        model.client.power(it)
    }
    if (choosing) ScreenSheet(model, screens, disabled) { choosing = false }
}

/** Bloquear, suspender, apagar… Lo que cierra programas pide confirmación. */
@Composable
private fun PowerMenu(name: String, signIn: Boolean, onDismiss: () -> Unit, onPick: (String) -> Unit) {
    var asking by remember { mutableStateOf<String?>(null) }
    val question = when (asking) {
        "restart" -> R.string.power_question_restart
        "shutdown" -> R.string.power_question_shutdown
        "signout" -> R.string.power_question_signout
        else -> null
    }
    if (question != null) AlertDialog(
        onDismissRequest = onDismiss, containerColor = Tone.Key,
        title = { Text(stringResource(question, name)) },
        text = { Text(stringResource(R.string.power_body)) },
        confirmButton = { TextButton({ onPick(asking!!) }) { Text(stringResource(R.string.power_confirm_yes)) } },
        dismissButton = { TextButton(onDismiss) { Text(stringResource(R.string.cancel)) } },
    ) else AlertDialog(
        onDismissRequest = onDismiss, containerColor = Tone.Key,
        title = { Text(stringResource(R.string.power)) },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                listOf(
                    Triple("lock", R.drawable.ic_lock, R.string.power_lock),
                    Triple("screen", R.drawable.ic_screen_off, R.string.power_screen),
                    Triple("sleep", R.drawable.ic_sleep, R.string.power_sleep),
                    Triple("restart", R.drawable.ic_restart, R.string.power_restart),
                    Triple("shutdown", R.drawable.ic_power, R.string.power_shutdown),
                    Triple("signout", R.drawable.ic_signout, R.string.power_signout),
                ).filter { !signIn || it.first != "lock" && it.first != "signout" }.forEach { (action, icon, label) ->
                    Key(
                        { if (action in setOf("restart", "shutdown", "signout")) asking = action else onPick(action) },
                        Modifier.fillMaxWidth(), icon = icon, label = stringResource(label), color = Tone.KeyOn, iconSize = 22.dp,
                    )
                }
            }
        },
        confirmButton = { TextButton(onDismiss) { Text(stringResource(R.string.cancel)) } },
    )
}

@Composable
private fun Tabs(current: Tab, news: Boolean, each: Modifier, padding: PaddingValues = PaddingValues(horizontal = 14.dp, vertical = 10.dp), onSelect: (Tab) -> Unit) = listOf(
    Triple(Tab.Control, R.drawable.ic_pad, R.string.tab_control),
    Triple(Tab.Media, R.drawable.ic_media, R.string.tab_media),
    Triple(Tab.Keyboard, R.drawable.ic_keyboard, R.string.tab_keyboard),
    Triple(Tab.Screen, R.drawable.ic_pc, R.string.tab_screen),
    Triple(Tab.Files, R.drawable.ic_folder, R.string.tab_files),
    Triple(Tab.Settings, R.drawable.ic_settings, R.string.tab_settings),
).forEach { (tab, icon, name) ->
    Key(
        { onSelect(tab) }, if (news && tab == Tab.Settings) each.dot() else each, icon = icon, description = stringResource(name),
        color = Color.Transparent, ink = if (tab == current) Tone.Accent else Tone.Soft, padding = padding,
    )
}

/** Un punto junto al icono: en Ajustes hay una versión nueva. */
private fun Modifier.dot() = drawWithContent {
    drawContent()
    drawCircle(Tone.Good, 4.dp.toPx(), center + Offset(13.dp.toPx(), -11.dp.toPx()))
}

@Composable
internal fun Pad(
    model: MainViewModel, hints: Boolean, onUse: () -> Unit, modifier: Modifier,
    lines: List<Int> = listOf(R.string.pad_hint_move, R.string.pad_hint_tap, R.string.pad_hint_two),
) {
    val settings by model.settings.collectAsStateWithLifecycle()
    var touching by remember { mutableStateOf(false) }
    val description = stringResource(R.string.pad_description)
    Box(
        modifier.fillMaxWidth().clip(RoundedCornerShape(20.dp)).background(if (touching) Tone.PadTouched else Tone.Pad),
        contentAlignment = Alignment.Center,
    ) {
        AnimatedVisibility(hints, enter = fadeIn(), exit = fadeOut()) {
            Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(6.dp)) {
                lines.forEach {
                    Text(stringResource(it), Modifier.padding(horizontal = 20.dp), color = Tone.Hint, fontSize = 15.sp, textAlign = TextAlign.Center)
                }
            }
        }
        AndroidView(
            factory = { TouchpadView(it, model.client) },
            modifier = Modifier.fillMaxSize().systemGestureExclusion().semantics { contentDescription = description },
            update = {
                it.pad.set(settings)
                it.pad.onTouching = { on ->
                    touching = on
                    if (on) onUse()
                }
            },
        )
    }
}

/** Lo elegido en Ajustes, para cualquier panel. */
internal fun PadTouch.set(settings: Settings) {
    speed = settings.speed
    scrollSpeed = settings.scroll
    natural = settings.natural
    vibrate = settings.vibrate
}
