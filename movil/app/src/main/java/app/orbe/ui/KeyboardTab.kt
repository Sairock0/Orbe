package app.orbe.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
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
fun KeyboardTab(model: MainViewModel, modifier: Modifier) {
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

    val gap = Arrangement.spacedBy(8.dp)
    Column(modifier.verticalScroll(rememberScrollState()), verticalArrangement = Arrangement.spacedBy(10.dp)) {
        Box(Modifier.fillMaxWidth().clip(RoundedCornerShape(16.dp)).background(Tone.Key).padding(16.dp)) {
            BasicTextField(
                value, ::typed, Modifier.fillMaxWidth().heightIn(min = 44.dp, max = 110.dp).focusRequester(focus),
                textStyle = TextStyle(Tone.Ink, 17.sp, lineHeight = 23.sp), cursorBrush = SolidColor(Tone.Accent),
                decorationBox = { field ->
                    if (value.text == ANCHOR) Text(stringResource(R.string.type_here), color = Tone.Soft, fontSize = 17.sp)
                    field()
                },
            )
        }
        Strip {
            Key({ press("esc") }, label = "Esc")
            Key({ press("tab") }, label = "Tab")
            listOf("ctrl" to "Ctrl", "alt" to "Alt", "shift" to "Shift", "win" to "Win").forEach { (key, name) ->
                val on = key in held
                Key(
                    { held = if (on) held - key else held + key }, label = name,
                    color = if (on) Tone.Accent else Tone.Key, ink = if (on) Tone.OnAccent else Tone.Ink,
                )
            }
            Key({ press("enter") }, icon = R.drawable.ic_enter, description = stringResource(R.string.key_enter))
            Key({ press("backspace") }, icon = R.drawable.ic_backspace, description = stringResource(R.string.key_backspace), repeat = true)
        }
        Strip {
            Key({ press("left") }, icon = R.drawable.ic_left, description = stringResource(R.string.key_left), repeat = true)
            Key({ press("up") }, icon = R.drawable.ic_up, description = stringResource(R.string.key_up), repeat = true)
            Key({ press("down") }, icon = R.drawable.ic_down, description = stringResource(R.string.key_down), repeat = true)
            Key({ press("right") }, icon = R.drawable.ic_right, description = stringResource(R.string.key_right), repeat = true)
            listOf("home" to "Home", "end" to "End", "pgup" to "PgUp", "pgdn" to "PgDn", "delete" to "Del").forEach { (key, name) ->
                Key({ press(key) }, label = name)
            }
        }
        FlowRow(horizontalArrangement = gap, verticalArrangement = gap) {
            Key({ press("f11") }, label = stringResource(R.string.fullscreen))
            Key({ press("c", "ctrl") }, label = stringResource(R.string.copy))
            Key({ press("v", "ctrl") }, label = stringResource(R.string.paste))
            Key({ press("z", "ctrl") }, label = stringResource(R.string.undo))
            Key({ press("tab", "alt") }, label = stringResource(R.string.switch_window))
            Key({ press("d", "win") }, label = stringResource(R.string.show_desktop))
            Key({ press("f4", "alt") }, label = stringResource(R.string.close_window))
        }
        Strip { for (n in 1..12) Key({ press("f$n") }, label = "F$n") }
    }
}

@Composable
private fun Strip(content: @Composable RowScope.() -> Unit) =
    Row(Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()), Arrangement.spacedBy(8.dp), content = content)
