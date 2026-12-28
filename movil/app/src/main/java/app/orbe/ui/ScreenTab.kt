package app.orbe.ui

import android.app.Activity
import android.content.pm.ActivityInfo
import androidx.activity.compose.BackHandler
import androidx.activity.compose.LocalActivity
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.systemGestureExclusion
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import androidx.lifecycle.compose.LifecycleStartEffect
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import app.orbe.MainViewModel
import app.orbe.R
import app.orbe.net.Pc
import app.orbe.view.ScreenView
import app.orbe.view.Sight
import app.orbe.view.WatchState

/**
 * Ver la pantalla del PC y manejarla: la propia imagen es el panel del ratón. Se ve siempre el monitor donde está el puntero, así
 * que se cambia con el mismo botón de Pantallas de siempre.
 */
@Composable
fun ScreenTab(model: MainViewModel, pc: Pc, online: Boolean, wide: Boolean, full: Boolean, onFull: (Boolean) -> Unit, typing: Boolean, onTyping: (Boolean) -> Unit) {
    val supported by model.client.view.collectAsStateWithLifecycle()
    if (!supported) return Message(stringResource(R.string.view_old_pc))
    val state by model.watcher.state.collectAsStateWithLifecycle()
    val screens by model.client.screens.collectAsStateWithLifecycle()
    val disabled by model.client.disabled.collectAsStateWithLifecycle()
    val cursor by model.client.cursor.collectAsStateWithLifecycle()
    var choosing by remember { mutableStateOf(false) }
    var used by rememberSaveable { mutableStateOf(false) }

    LifecycleStartEffect(pc.id, online) {
        if (online) model.watcher.start(pc, model.client.cursor.value)
        onStopOrDispose { model.watcher.stop() }
    }
    LaunchedEffect(cursor) { cursor?.let(model.watcher::show) }
    BackHandler(typing) { onTyping(false) }
    BackHandler(full && !typing) { onFull(false) }
    if (full) Immersive(landscape = state.size?.let { it.screenWidth > it.screenHeight } != false)

    @Composable
    fun Buttons(each: Modifier, color: Color, padding: PaddingValues = PaddingValues(horizontal = 10.dp, vertical = 10.dp), named: Boolean = false) {
        if (full && screens.size > 1) Key({ choosing = true }, each, R.drawable.ic_screens, description = stringResource(R.string.screens), color = color, iconSize = 22.dp, padding = padding)
        Key(
            { onTyping(!typing) }, each, R.drawable.ic_keyboard, if (named) stringResource(R.string.tab_keyboard) else null, stringResource(R.string.tab_keyboard),
            iconSize = 22.dp, padding = padding, color = color,
        )
        Key(
            { onFull(!full) }, each, if (full) R.drawable.ic_close else R.drawable.ic_fullscreen, if (named) stringResource(R.string.view_full_short) else null,
            stringResource(if (full) R.string.view_full_exit else R.string.view_full), iconSize = 22.dp, padding = padding, color = color,
        )
    }

    // El orden de aquí dentro no cambia con el modo: si la imagen se moviera a otro sitio, el vídeo tendría que empezar de cero.
    Box(Modifier.fillMaxSize()) {
        val side = !full && wide && !typing
        Row(Modifier.fillMaxSize(), Arrangement.spacedBy(if (side) 10.dp else 0.dp)) {
            Column(Modifier.weight(1f).fillMaxHeight(), Arrangement.spacedBy(10.dp)) {
                Box(
                    Modifier.weight(1f).fillMaxWidth()
                        .then(if (full) Modifier else Modifier.clip(RoundedCornerShape(12.dp))).background(Color.Black).clipToBounds(),
                    Alignment.Center,
                ) {
                    Picture(model, state, typing) { used = true }
                    Status(state, online)
                    if (online && !used && !typing && state.sight == Sight.Showing) Hints(model, Modifier.align(Alignment.BottomCenter))
                    if (full && !typing) Column(Modifier.align(Alignment.CenterEnd).padding(end = 6.dp), Arrangement.spacedBy(10.dp)) {
                        Buttons(Modifier.size(48.dp), Tone.Key.copy(alpha = 0.7f), PaddingValues(0.dp))
                    }
                }
                if (typing) TypingBar(model) { onTyping(false) }
                if (!full && !wide && !typing) Row(Modifier.fillMaxWidth().height(52.dp), Arrangement.spacedBy(10.dp)) {
                    Buttons(Modifier.weight(1f).fillMaxHeight(), Tone.Key, named = true)
                }
            }
            if (side) Column(Modifier.width(56.dp).fillMaxHeight(), Arrangement.spacedBy(10.dp, Alignment.CenterVertically)) {
                Buttons(Modifier.size(56.dp), Tone.Key, PaddingValues(0.dp))
            }
        }
    }
    if (choosing) ScreenSheet(model, screens, disabled) { choosing = false }
}

@Composable
private fun Picture(model: MainViewModel, state: WatchState, typing: Boolean, onUse: () -> Unit) {
    val settings by model.settings.collectAsStateWithLifecycle()
    val description = stringResource(R.string.view_description)
    AndroidView(
        factory = { ScreenView(it, model.client, model.watcher) },
        modifier = Modifier.fillMaxSize().systemGestureExclusion().semantics { contentDescription = description },
        update = {
            it.pad.set(settings)
            it.direct = settings.tapClicks
            it.chosenZoom = settings.viewZoom
            it.onZoom = { zoom -> model.update { copy(viewZoom = zoom) } }
            it.onUse = onUse
            it.typing = typing
            it.show(state.size)
        },
    )
}

/** Cómo se maneja, hasta que se toca por primera vez. */
@Composable
private fun Hints(model: MainViewModel, modifier: Modifier) {
    val settings by model.settings.collectAsStateWithLifecycle()
    val lines = if (settings.tapClicks) listOf(R.string.view_hint_tap, R.string.view_hint_hold, R.string.view_hint_pinch)
    else listOf(R.string.view_hint_move, R.string.view_hint_two)
    Column(
        modifier.padding(12.dp).clip(RoundedCornerShape(12.dp)).background(Tone.Back.copy(alpha = 0.85f)).padding(horizontal = 16.dp, vertical = 10.dp),
        Arrangement.spacedBy(4.dp), Alignment.CenterHorizontally,
    ) { lines.forEach { Text(stringResource(it), color = Tone.Ink, fontSize = 14.sp, textAlign = TextAlign.Center) } }
}

/** Por qué no se ve nada todavía. */
@Composable
private fun Status(state: WatchState, online: Boolean) {
    val text = when {
        !online -> R.string.reconnecting
        state.sight == Sight.Showing -> return
        state.sight == Sight.Connecting -> R.string.view_connecting
        state.sight == Sight.Waiting -> R.string.view_waiting
        state.sight == Sight.Unsupported -> R.string.view_unsupported
        else -> R.string.view_failed
    }
    Text(
        stringResource(text), Modifier.padding(16.dp).clip(RoundedCornerShape(12.dp)).background(Tone.Back.copy(alpha = 0.85f)).padding(horizontal = 16.dp, vertical = 10.dp),
        color = Tone.Ink, fontSize = 15.sp, lineHeight = 21.sp, textAlign = TextAlign.Center,
    )
}

/** Lo que se escribe va al programa que se ve encima, con las teclas que más se echan de menos en un teclado de teléfono. */
@Composable
private fun TypingBar(model: MainViewModel, onClose: () -> Unit) {
    val typing = remember { Typing(model.client) }
    Row(Modifier.fillMaxWidth(), Arrangement.spacedBy(8.dp), Alignment.CenterVertically) {
        TypingField(typing, Modifier.weight(1f), maxHeight = 24.dp)
        val tight = PaddingValues(0.dp)
        Key({ typing.press("esc") }, Modifier.size(52.dp), label = "Esc", padding = tight)
        Key({ typing.press("tab") }, Modifier.size(52.dp), label = "Tab", padding = tight)
        Key({ typing.press("enter") }, Modifier.size(52.dp), R.drawable.ic_enter, description = stringResource(R.string.key_enter), padding = tight)
        Key(onClose, Modifier.size(52.dp), R.drawable.ic_down, description = stringResource(R.string.view_keyboard_close), padding = tight)
    }
}

/** Sin barras de Android y, si el monitor es apaisado, con el teléfono tumbado. */
@Composable
private fun Immersive(landscape: Boolean) {
    val activity: Activity = LocalActivity.current ?: return
    DisposableEffect(Unit) {
        val bars = WindowCompat.getInsetsController(activity.window, activity.window.decorView)
        bars.systemBarsBehavior = WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
        bars.hide(WindowInsetsCompat.Type.systemBars())
        onDispose {
            bars.show(WindowInsetsCompat.Type.systemBars())
            activity.requestedOrientation = ActivityInfo.SCREEN_ORIENTATION_UNSPECIFIED
        }
    }
    LaunchedEffect(landscape) {
        activity.requestedOrientation = if (landscape) ActivityInfo.SCREEN_ORIENTATION_SENSOR_LANDSCAPE else ActivityInfo.SCREEN_ORIENTATION_UNSPECIFIED
    }
}
