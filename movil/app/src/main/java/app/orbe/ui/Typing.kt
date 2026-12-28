package app.orbe.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.layout.fillMaxWidth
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
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import app.orbe.R
import app.orbe.input.TypingDiff
import app.orbe.net.OrbeClient

// Carácter invisible al principio del cuadro: si se borra, es que el cuadro ya estaba vacío y hay que borrar en el PC.
private const val ANCHOR = "\u200B"
private fun blank() = TextFieldValue(ANCHOR, TextRange(1))

/** Lo que se escribe con el teclado del teléfono pasa al PC según se escribe. */
class Typing(private val client: OrbeClient) {
    var value by mutableStateOf(blank())
        private set
    /** Ctrl, Alt, Mayús y Win puestos para la próxima tecla. */
    var held by mutableStateOf(emptySet<String>())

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

    val empty get() = value.text == ANCHOR
}

/** El cuadro donde se escribe. Abre el teclado al aparecer y lo cierra al irse. */
@Composable
fun TypingField(typing: Typing, modifier: Modifier = Modifier, maxHeight: Dp = 110.dp) {
    val focus = remember { FocusRequester() }
    val keyboard = LocalSoftwareKeyboardController.current
    LaunchedEffect(Unit) { focus.requestFocus() }
    DisposableEffect(Unit) { onDispose { keyboard?.hide() } }
    Box(modifier.clip(RoundedCornerShape(16.dp)).background(Tone.Key).padding(16.dp)) {
        BasicTextField(
            typing.value, typing::typed, Modifier.fillMaxWidth().heightIn(min = minOf(44.dp, maxHeight), max = maxHeight).focusRequester(focus),
            textStyle = TextStyle(Tone.Ink, 17.sp, lineHeight = 23.sp), cursorBrush = SolidColor(Tone.Accent),
            decorationBox = { field ->
                if (typing.empty) Text(stringResource(R.string.type_here), color = Tone.Soft, fontSize = 17.sp)
                field()
            },
        )
    }
}
