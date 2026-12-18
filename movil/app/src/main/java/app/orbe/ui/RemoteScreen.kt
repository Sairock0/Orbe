package app.orbe.ui

import android.app.Activity
import androidx.activity.compose.BackHandler
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.foundation.background
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.gestures.waitForUpOrCancellation
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.displayCutout
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.ime
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.systemBars
import androidx.compose.foundation.layout.union
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.systemGestureExclusion
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import app.orbe.MainViewModel
import app.orbe.R
import app.orbe.input.TouchpadView
import app.orbe.net.Pc
import app.orbe.net.Screen

private enum class Tab { Control, Media, Keyboard, Settings }

@Composable
fun RemoteScreen(model: MainViewModel, pc: Pc, reconnecting: Boolean) {
    var tab by rememberSaveable { mutableStateOf(Tab.Control) }
    BackHandler(tab != Tab.Control) { tab = Tab.Control }
    HideSystemBars(tab == Tab.Control)

    // Solo la pestaña de teclado deja sitio al teclado de Android: en versiones antiguas el sistema no avisa al cerrarlo.
    val edges = WindowInsets.systemBars.union(WindowInsets.displayCutout)
    BoxWithConstraints(Modifier.fillMaxSize().windowInsetsPadding(if (tab == Tab.Keyboard) edges.union(WindowInsets.ime) else edges)) {
        val wide = maxWidth > maxHeight && maxWidth >= 480.dp || maxWidth >= 600.dp
        Column(Modifier.fillMaxSize().padding(12.dp), verticalArrangement = Arrangement.spacedBy(10.dp)) {
            TopBar(model, pc, reconnecting) { if (wide) Tabs(tab, Modifier) { tab = it } }
            Box(Modifier.weight(1f).fillMaxWidth()) {
                when (tab) {
                    Tab.Control -> ControlTab(model, wide)
                    Tab.Media -> MediaTab(model, wide)
                    Tab.Keyboard -> KeyboardTab(model, Modifier.fillMaxSize(), wide)
                    Tab.Settings -> SettingsTab(model, pc)
                }
            }
            if (!wide) Row(Modifier.fillMaxWidth()) { Tabs(tab, Modifier.weight(1f)) { tab = it } }
        }
    }
}

/** En el panel se ocultan las barras de Android: así deslizar cerca del borde no activa "volver". */
@Composable
private fun HideSystemBars(hide: Boolean) {
    val view = LocalView.current
    DisposableEffect(hide) {
        val bars = (view.context as? Activity)?.window?.let { WindowCompat.getInsetsController(it, view) }
        if (hide) bars?.run {
            systemBarsBehavior = WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
            hide(WindowInsetsCompat.Type.systemBars())
        }
        onDispose { bars?.show(WindowInsetsCompat.Type.systemBars()) }
    }
}

@Composable
private fun TopBar(model: MainViewModel, pc: Pc, reconnecting: Boolean, tabs: @Composable RowScope.() -> Unit) {
    val screens by model.client.screens.collectAsStateWithLifecycle()
    val cursor by model.client.cursor.collectAsStateWithLifecycle()
    var choosing by remember { mutableStateOf(false) }
    var power by remember { mutableStateOf(false) }
    val tv = screens.find { it.id == pc.tv } ?: screens.find { it.tv }

    Row(Modifier.fillMaxWidth().heightIn(min = 48.dp), Arrangement.spacedBy(6.dp), Alignment.CenterVertically) {
        Column(Modifier.weight(1f).padding(start = 4.dp)) {
            Text(pc.name, color = Tone.Ink, fontSize = 16.sp, fontWeight = FontWeight.Medium, maxLines = 1, overflow = TextOverflow.Ellipsis)
            Text(
                stringResource(if (reconnecting) R.string.reconnecting else R.string.connected),
                color = if (reconnecting) Tone.Warn else Tone.Soft, fontSize = 13.sp, maxLines = 1,
            )
        }
        if (screens.size > 1) {
            val onTv = tv != null && cursor == tv.id
            Key(
                {
                    val target = if (onTv) screens.find { it.primary && it.id != tv.id } ?: screens.first { it.id != tv.id } else tv
                    if (target == null) choosing = true else model.client.jump(target.id)
                },
                icon = R.drawable.ic_tv, label = stringResource(if (onTv) R.string.go_back_from_tv else R.string.go_to_tv),
                iconSize = 22.dp, color = if (onTv) Tone.KeyOn else Tone.Key,
            )
        }
        Key({ power = true }, icon = R.drawable.ic_power, description = stringResource(R.string.power), iconSize = 22.dp)
        tabs()
    }
    if (power) PowerMenu(pc.name, onDismiss = { power = false }) {
        power = false
        model.client.power(it)
    }
    if (choosing) TvPicker(screens, onDismiss = { choosing = false }) {
        choosing = false
        model.client.setTv(it.id)
        model.client.jump(it.id)
    }
}

/** Bloquear, suspender, apagar… Lo que cierra programas pide confirmación. */
@Composable
private fun PowerMenu(name: String, onDismiss: () -> Unit, onPick: (String) -> Unit) {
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
                ).forEach { (action, icon, label) ->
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
fun TvPicker(screens: List<Screen>, onDismiss: () -> Unit, onPick: (Screen) -> Unit) = AlertDialog(
    onDismissRequest = onDismiss, containerColor = Tone.Key,
    title = { Text(stringResource(R.string.pick_tv)) },
    text = {
        Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
            Text(stringResource(R.string.pick_tv_body))
            screens.forEach { s -> Key({ onPick(s) }, Modifier.fillMaxWidth(), icon = R.drawable.ic_tv, label = s.name, color = Tone.KeyOn) }
        }
    },
    confirmButton = { TextButton(onDismiss) { Text(stringResource(R.string.cancel)) } },
)

@Composable
private fun Tabs(current: Tab, each: Modifier, onSelect: (Tab) -> Unit) = listOf(
    Triple(Tab.Control, R.drawable.ic_pad, R.string.tab_control),
    Triple(Tab.Media, R.drawable.ic_media, R.string.tab_media),
    Triple(Tab.Keyboard, R.drawable.ic_keyboard, R.string.tab_keyboard),
    Triple(Tab.Settings, R.drawable.ic_settings, R.string.tab_settings),
).forEach { (tab, icon, name) ->
    Key(
        { onSelect(tab) }, each, icon = icon, description = stringResource(name),
        color = Color.Transparent, ink = if (tab == current) Tone.Accent else Tone.Soft,
    )
}

@Composable
private fun ControlTab(model: MainViewModel, wide: Boolean) {
    val settings by model.settings.collectAsStateWithLifecycle()
    var used by rememberSaveable { mutableStateOf(false) }
    val gap = Arrangement.spacedBy(10.dp)
    if (wide) {
        Row(Modifier.fillMaxSize(), gap) {
            Column(Modifier.width(76.dp).fillMaxHeight(), gap) { PlaybackKeys(model, Modifier.weight(1f).fillMaxWidth()) }
            Column(Modifier.weight(1f).fillMaxHeight(), gap) {
                Pad(model, hints = !used, onUse = { used = true }, Modifier.weight(1f))
                if (settings.clickButtons) ClickButtons(model)
            }
            Column(Modifier.width(76.dp).fillMaxHeight(), gap) { VolumeKeys(model, Modifier.weight(1f).fillMaxWidth(), loudFirst = true) }
        }
    } else {
        Column(Modifier.fillMaxSize(), gap) {
            Pad(model, hints = !used, onUse = { used = true }, Modifier.weight(1f))
            if (settings.clickButtons) ClickButtons(model)
            Row(Modifier.fillMaxWidth().height(62.dp), gap) { PlaybackKeys(model, Modifier.weight(1f).fillMaxHeight()) }
            Row(Modifier.fillMaxWidth().height(62.dp), gap) { VolumeKeys(model, Modifier.weight(1f).fillMaxHeight(), loudFirst = false) }
        }
    }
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
                it.speed = settings.speed
                it.scrollSpeed = settings.scroll
                it.natural = settings.natural
                it.vibrate = settings.vibrate
                it.onTouching = { on ->
                    touching = on
                    if (on) onUse()
                }
            },
        )
    }
}

@Composable
internal fun PlaybackKeys(model: MainViewModel, each: Modifier) {
    val settings by model.settings.collectAsStateWithLifecycle()
    val playing by model.client.media.collectAsStateWithLifecycle()
    @Composable
    fun media(action: String, icon: Int, name: Int, main: Boolean = false, repeat: Boolean = false) = Key(
        { model.client.media(action) }, each, icon = icon, description = stringResource(name), repeat = repeat, vibrate = settings.vibrate,
        color = if (main) Tone.Accent else Tone.Key,
        // Atenuado si el programa de delante no lo tiene (por ejemplo, "anterior" en Stremio).
        ink = if (main) Tone.OnAccent else if (playing?.can?.contains(action) == false) Tone.Off else Tone.Ink,
    )
    // El PC traduce cada botón al atajo del programa de delante: J y L en YouTube, Alt+flechas en VLC…
    media("prev", R.drawable.ic_prev, R.string.previous)
    media("back", R.drawable.ic_back10, R.string.back10, repeat = true)
    media("play", R.drawable.ic_play_pause, R.string.play_pause, main = true)
    media("forward", R.drawable.ic_forward10, R.string.forward10, repeat = true)
    media("next", R.drawable.ic_next, R.string.next)
}

@Composable
internal fun VolumeKeys(model: MainViewModel, each: Modifier, loudFirst: Boolean) {
    val settings by model.settings.collectAsStateWithLifecycle()
    @Composable
    fun volume(key: String, icon: Int, name: Int, repeat: Boolean) =
        Key({ model.client.volume(key) }, each, icon = icon, description = stringResource(name), repeat = repeat, vibrate = settings.vibrate)

    if (loudFirst) volume("volup", R.drawable.ic_vol_up, R.string.volume_up, repeat = true)
    volume("voldown", R.drawable.ic_vol_down, R.string.volume_down, repeat = true)
    volume("mute", R.drawable.ic_mute, R.string.mute, repeat = false)
    if (!loudFirst) volume("volup", R.drawable.ic_vol_up, R.string.volume_up, repeat = true)
}

/** Botones de clic opcionales: se pueden mantener pulsados para arrastrar con otro dedo en el panel. */
@Composable
private fun ClickButtons(model: MainViewModel) = Row(Modifier.fillMaxWidth().height(52.dp), Arrangement.spacedBy(10.dp)) {
    listOf("l" to R.string.left_click, "r" to R.string.right_click).forEach { (button, name) ->
        var pressed by remember { mutableStateOf(false) }
        val description = stringResource(name)
        Box(
            Modifier.weight(1f).fillMaxHeight().clip(RoundedCornerShape(14.dp)).background(if (pressed) Tone.KeyOn else Tone.Key)
                .semantics { contentDescription = description }
                .pointerInput(button) {
                    awaitEachGesture {
                        awaitFirstDown().consume()
                        pressed = true
                        model.client.button(button, "down")
                        try {
                            waitForUpOrCancellation()
                        } finally {
                            pressed = false
                            model.client.button(button, "up")
                        }
                    }
                },
        )
    }
}
