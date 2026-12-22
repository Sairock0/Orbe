package app.orbe.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.gestures.waitForUpOrCancellation
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Text
import androidx.compose.material3.ripple
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import app.orbe.MainViewModel
import app.orbe.R

/** Atajos que se pueden poner en la fila de Navegación. Se eligen en Ajustes. */
enum class Shortcut(val id: String, val icon: Int, val label: Int, val key: String, vararg val modifiers: String) {
    PageUp("pgup", R.drawable.ic_pgup, R.string.key_pgup, "pgup"),
    PageDown("pgdn", R.drawable.ic_pgdn, R.string.key_pgdn, "pgdn"),
    PreviousTab("prevtab", R.drawable.ic_prev_tab, R.string.sc_prev_tab, "tab", "ctrl", "shift"),
    NextTab("nexttab", R.drawable.ic_next_tab, R.string.sc_next_tab, "tab", "ctrl"),
    NewTab("newtab", R.drawable.ic_new_tab, R.string.sc_new_tab, "t", "ctrl"),
    CloseTab("closetab", R.drawable.ic_close_tab, R.string.sc_close_tab, "w", "ctrl"),
    Forward("forward", R.drawable.ic_right, R.string.sc_forward, "right", "alt"),
    Reload("reload", R.drawable.ic_restart, R.string.sc_reload, "f5"),
    FullScreen("fullscreen", R.drawable.ic_fullscreen, R.string.sc_fullscreen, "f11"),
    Desktop("desktop", R.drawable.ic_pc, R.string.show_desktop, "d", "win"),
    Tab("tab", R.drawable.ic_tab_key, R.string.sc_tab, "tab"),
    CloseWindow("closewindow", R.drawable.ic_close, R.string.close_window, "f4", "alt");

    companion object {
        const val MAX = 5
    }
}

/** Moverse por el PC: el panel del ratón y un mando con flechas. Lo multimedia tiene su propia pestaña. */
@Composable
fun NavigationTab(model: MainViewModel, wide: Boolean) {
    val settings by model.settings.collectAsStateWithLifecycle()
    var used by rememberSaveable { mutableStateOf(false) }
    val gap = Arrangement.spacedBy(10.dp)
    val shortcuts = Shortcut.entries.filter { it.id in settings.shortcuts }

    @Composable
    fun Shortcuts() {
        if (shortcuts.isEmpty()) return
        Row(Modifier.fillMaxWidth().height(60.dp), gap) {
            shortcuts.forEach { s ->
                ToolKey(
                    { model.client.key(s.key, *s.modifiers) }, s.icon, stringResource(s.label), settings.vibrate, Modifier.weight(1f).fillMaxHeight(),
                    small = true,
                )
            }
        }
    }

    if (wide) {
        Row(Modifier.fillMaxSize(), gap) {
            Column(Modifier.weight(1f).fillMaxHeight(), gap) {
                Pad(model, hints = !used, onUse = { used = true }, Modifier.weight(1f))
                if (settings.clickButtons) ClickButtons(model)
            }
            if (settings.arrows || shortcuts.isNotEmpty()) Column(Modifier.width(340.dp).fillMaxHeight(), Arrangement.spacedBy(10.dp, Alignment.CenterVertically)) {
                Shortcuts()
                if (settings.arrows) Remote(model, settings.vibrate)
            }
        }
    } else {
        BoxWithConstraints(Modifier.fillMaxSize()) {
            val remote = if (maxHeight < 500.dp) 148.dp else 180.dp // En un teléfono pequeño, el sitio es para el panel.
            Column(Modifier.fillMaxSize(), gap) {
                Pad(model, hints = !used, onUse = { used = true }, Modifier.weight(1f))
                if (settings.clickButtons) ClickButtons(model)
                Shortcuts()
                if (settings.arrows) Remote(model, settings.vibrate, remote)
            }
        }
    }
}

/** Como el mando de una tele: flechas y OK, con lo que más se usa a los lados. */
@Composable
private fun Remote(model: MainViewModel, vibrate: Boolean, size: Dp = 180.dp) {
    val client = model.client
    val gap = Arrangement.spacedBy(10.dp)
    Row(Modifier.fillMaxWidth().height(size), gap) {
        Column(Modifier.weight(1f).fillMaxHeight(), gap) {
            ToolKey({ client.key("left", "alt") }, R.drawable.ic_back, stringResource(R.string.nav_back), vibrate, Modifier.weight(1f).fillMaxWidth())
            ToolKey({ client.key("esc") }, R.drawable.ic_close, "Esc", vibrate, Modifier.weight(1f).fillMaxWidth())
        }
        Box(Modifier.size(size).clip(CircleShape).background(Tone.Key)) {
            @Composable
            fun Arrow(key: String, icon: Int, name: Int, side: Alignment) = Key(
                { client.key(key) }, Modifier.align(side).size(64.dp, 60.dp), icon = icon, description = stringResource(name),
                color = Color.Transparent, repeat = true, vibrate = vibrate,
            )
            Arrow("up", R.drawable.ic_up, R.string.key_up, Alignment.TopCenter)
            Arrow("left", R.drawable.ic_left, R.string.key_left, Alignment.CenterStart)
            Arrow("right", R.drawable.ic_right, R.string.key_right, Alignment.CenterEnd)
            Arrow("down", R.drawable.ic_down, R.string.key_down, Alignment.BottomCenter)
            val haptic = LocalHapticFeedback.current
            val enter = stringResource(R.string.key_enter)
            Box(
                Modifier.align(Alignment.Center).size(58.dp).clip(CircleShape).background(Tone.Accent)
                    .clickable(role = Role.Button, onClickLabel = enter, indication = ripple(), interactionSource = null) {
                        if (vibrate) haptic.performHapticFeedback(HapticFeedbackType.KeyboardTap)
                        client.key("enter")
                    },
                Alignment.Center,
            ) { Text("OK", color = Tone.OnAccent, fontSize = 17.sp, fontWeight = FontWeight.SemiBold) }
        }
        Column(Modifier.weight(1f).fillMaxHeight(), gap) {
            ToolKey({ client.key("win") }, R.drawable.ic_start, stringResource(R.string.nav_start), vibrate, Modifier.weight(1f).fillMaxWidth())
            ToolKey({ client.key("tab", "win") }, R.drawable.ic_windows, stringResource(R.string.nav_windows), vibrate, Modifier.weight(1f).fillMaxWidth())
        }
    }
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
