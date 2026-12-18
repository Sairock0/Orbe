package app.orbe.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.height
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.TextRange
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.input.TextFieldValue
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import app.orbe.MainViewModel
import app.orbe.R
import app.orbe.input.TypingDiff

// Carácter invisible al principio del cuadro: si se borra, es que el cuadro ya estaba vacío y hay que borrar en el PC.
private const val ANCHOR = "​"
private fun blank() = TextFieldValue(ANCHOR, TextRange(1))

@Composable
fun KeyboardTab(model: MainViewModel, modifier: Modifier, wide: Boolean) {
    val client = model.client
    var value by remember { mutableStateOf(blank()) }
    var held by remember { mutableStateOf(emptySet<String>()) }
    val focus = remember { FocusRequester() }
    val keyboard = LocalSoftwareKeyboardController.current
    LaunchedEffect(Unit) { focus.requestFocus() }
    DisposableEffect(Unit) { onDispose { keyboard?.hide() } }

    fun press(key: String, vararg extra: String) {
        client.key(key, held + extra)
        held = emptySet()
    }

    fun typed(new: TextFieldValue) {
        val old = value.text.removePrefix(ANCHOR)
        val anchorErased = !new.text.startsWith(ANCHOR)
        val text = new.text.removePrefix(ANCHOR)
        val diff = TypingDiff.between(old, text)

        if (held.isNotEmpty() && diff.insert.isNotEmpty()) {
            client.text(diff.insert, held) // Ctrl, Alt o Win + letra: es un atajo, no texto.
            held = emptySet()
            value = blank()
            return
        }
        repeat(diff.backspaces + if (anchorErased && old.isEmpty()) 1 else 0) { client.key("backspace") }
        if (diff.insert.isNotEmpty()) client.text(diff.insert)

        value = when {
            // Tras un Intro se empieza de cero, para que el corrector no reescriba lo ya enviado.
            diff.insert.endsWith("\n") || text.length > 2000 -> blank()
            anchorErased -> TextFieldValue(ANCHOR + text, TextRange(text.length + 1))
            // El cursor nunca se queda delante del carácter invisible.
            new.selection.min == 0 -> new.copy(selection = TextRange(maxOf(1, new.selection.start), maxOf(1, new.selection.end)))
            else -> new
        }
    }

    @Composable
    fun Field() = Box(Modifier.fillMaxWidth().clip(RoundedCornerShape(16.dp)).background(Tone.Key).padding(16.dp)) {
        BasicTextField(
            value, ::typed, Modifier.fillMaxWidth().heightIn(min = 44.dp, max = 110.dp).focusRequester(focus),
            textStyle = TextStyle(Tone.Ink, 17.sp, lineHeight = 23.sp), cursorBrush = SolidColor(Tone.Accent),
            decorationBox = { field ->
                if (value.text == ANCHOR) Text(stringResource(R.string.type_here), color = Tone.Soft, fontSize = 17.sp)
                field()
            },
        )
    }

    @Composable
    fun Basics() {
        Section(R.string.kb_keys)
        Keys {
            Key({ press("esc") }, it, label = "Esc", padding = tight)
            Key({ press("tab") }, it, label = "Tab", padding = tight)
            Key({ press("delete") }, it, label = stringResource(R.string.key_del), padding = tight)
            Key({ press("backspace") }, it, icon = R.drawable.ic_backspace, description = stringResource(R.string.key_backspace), repeat = true, padding = tight)
            Key({ press("enter") }, it, icon = R.drawable.ic_enter, description = stringResource(R.string.key_enter), padding = tight)
        }
        Keys {
            listOf("ctrl" to "Ctrl", "alt" to "Alt", "shift" to "Shift", "win" to "Win").forEach { (key, name) ->
                val on = key in held
                Key(
                    { held = if (on) held - key else held + key }, it, label = name, padding = tight,
                    color = if (on) Tone.Accent else Tone.Key, ink = if (on) Tone.OnAccent else Tone.Ink,
                )
            }
        }
        Section(R.string.kb_navigation)
        Keys {
            Key({ press("home") }, it, label = stringResource(R.string.key_home), padding = tight)
            Key({ press("up") }, it, icon = R.drawable.ic_up, description = stringResource(R.string.key_up), repeat = true, padding = tight)
            Key({ press("end") }, it, label = stringResource(R.string.key_end), padding = tight)
            Key({ press("pgup") }, it, label = stringResource(R.string.key_pgup), padding = tight)
        }
        Keys {
            Key({ press("left") }, it, icon = R.drawable.ic_left, description = stringResource(R.string.key_left), repeat = true, padding = tight)
            Key({ press("down") }, it, icon = R.drawable.ic_down, description = stringResource(R.string.key_down), repeat = true, padding = tight)
            Key({ press("right") }, it, icon = R.drawable.ic_right, description = stringResource(R.string.key_right), repeat = true, padding = tight)
            Key({ press("pgdn") }, it, label = stringResource(R.string.key_pgdn), padding = tight)
        }
    }

    @Composable
    fun Shortcuts() {
        Section(R.string.kb_shortcuts)
        listOf(
            listOf(R.string.copy to { press("c", "ctrl") }, R.string.paste to { press("v", "ctrl") }),
            listOf(R.string.undo to { press("z", "ctrl") }, R.string.select_all to { press("a", "ctrl") }),
            listOf(R.string.switch_window to { press("tab", "alt") }, R.string.show_desktop to { press("d", "win") }),
            listOf(R.string.fullscreen to { press("f11") }, R.string.close_window to { press("f4", "alt") }),
        ).forEach { row -> Keys { row.forEach { (name, action) -> Key(action, it, label = stringResource(name), padding = tight) } } }
        Section(R.string.kb_function)
        (1..12).chunked(6).forEach { row -> Keys { row.forEach { n -> Key({ press("f$n") }, it, label = "F$n", padding = tight) } } }
    }

    if (wide) {
        Row(modifier, Arrangement.spacedBy(12.dp)) {
            Column(Modifier.weight(1f).fillMaxHeight().verticalScroll(rememberScrollState()), gap) { Field(); Basics() }
            Column(Modifier.weight(1f).fillMaxHeight().verticalScroll(rememberScrollState()), gap) { Shortcuts() }
        }
    } else {
        Column(modifier.verticalScroll(rememberScrollState()), gap) { Field(); Basics(); Shortcuts() }
    }
}

private val gap = Arrangement.spacedBy(8.dp)
private val tight = PaddingValues(horizontal = 4.dp, vertical = 6.dp)

/** Fila de teclas del mismo ancho: todas a la vista, sin desplazar de lado. */
@Composable
private fun Keys(content: @Composable RowScope.(Modifier) -> Unit) =
    Row(Modifier.fillMaxWidth().height(50.dp), gap) { content(Modifier.weight(1f).fillMaxHeight()) }

@Composable
private fun Section(title: Int) = Text(
    stringResource(title), Modifier.padding(start = 4.dp, top = 8.dp), color = Tone.Soft, fontSize = 13.sp, fontWeight = FontWeight.Medium,
)
