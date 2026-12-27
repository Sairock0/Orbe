package app.orbe.ui

import android.view.WindowManager
import androidx.activity.compose.LocalActivity
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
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
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.PasswordVisualTransformation
import androidx.compose.ui.text.input.VisualTransformation
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import app.orbe.MainViewModel
import app.orbe.R
import kotlinx.coroutines.delay

/**
 * El PC está en la pantalla de la contraseña. Va en un cuadro de contraseña y no en la pestaña de teclado: así el teclado de Android
 * no la aprende ni la sugiere. Se olvida en cuanto se envía, y tampoco sobrevive a que Android cierre la app.
 */
@Composable
fun SignInPanel(model: MainViewModel, wide: Boolean) {
    var password by remember { mutableStateOf("") }
    var shown by remember { mutableStateOf(false) }
    var entering by remember { mutableStateOf(false) }
    var error by remember { mutableStateOf<Int?>(null) }
    var used by remember { mutableStateOf(false) }
    val keyboard = LocalSoftwareKeyboardController.current
    val window = LocalActivity.current?.window

    // Mientras se escribe la contraseña, ni capturas ni miniatura en la lista de apps recientes.
    DisposableEffect(window) {
        window?.addFlags(WindowManager.LayoutParams.FLAG_SECURE)
        onDispose { window?.clearFlags(WindowManager.LayoutParams.FLAG_SECURE) }
    }
    LaunchedEffect(Unit) {
        model.client.signInReply.collect { why ->
            entering = why.isEmpty() // La aceptó: enseguida contesta el Orbe de siempre y esta pantalla desaparece.
            error = when (why) {
                "wrong" -> R.string.signin_wrong
                "field" -> R.string.signin_field
                else -> null
            }
        }
    }
    LaunchedEffect(entering) {
        if (!entering) return@LaunchedEffect
        delay(25_000)
        entering = false
    }

    fun enter() {
        if (password.isEmpty() || entering) return
        keyboard?.hide()
        error = null
        entering = true
        model.client.signIn(password)
        password = ""
        shown = false
    }

    @Composable
    fun Form(modifier: Modifier) = Column(modifier, Arrangement.spacedBy(10.dp)) {
        Text(stringResource(R.string.signin_title), Modifier.padding(start = 4.dp), color = Tone.Ink, fontSize = 20.sp, fontWeight = FontWeight.SemiBold)
        val name = stringResource(R.string.signin_hint)
        Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(16.dp)).background(Tone.Key).padding(start = 16.dp, end = 4.dp), verticalAlignment = Alignment.CenterVertically) {
            BasicTextField(
                password, { password = it.take(256); error = null }, Modifier.weight(1f).padding(vertical = 16.dp).semantics { contentDescription = name },
                enabled = !entering, singleLine = true, textStyle = TextStyle(Tone.Ink, 18.sp), cursorBrush = SolidColor(Tone.Accent),
                visualTransformation = if (shown) VisualTransformation.None else PasswordVisualTransformation(),
                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Password, autoCorrectEnabled = false, imeAction = ImeAction.Go),
                keyboardActions = KeyboardActions(onGo = { enter() }),
                decorationBox = { field ->
                    Box {
                        if (password.isEmpty()) Text(name, color = Tone.Soft, fontSize = 18.sp)
                        field()
                    }
                },
            )
            Key(
                { shown = !shown }, icon = R.drawable.ic_eye, description = stringResource(if (shown) R.string.signin_hide else R.string.signin_show),
                color = Color.Transparent, ink = if (shown) Tone.Accent else Tone.Soft, iconSize = 22.dp,
            )
        }
        val ready = password.isNotEmpty() && !entering
        Key(
            ::enter, Modifier.fillMaxWidth().height(54.dp), label = stringResource(if (entering) R.string.signin_entering else R.string.signin_enter),
            color = if (ready) Tone.Accent else Tone.Key, ink = if (ready) Tone.OnAccent else Tone.Soft,
        )
        Text(
            stringResource(error ?: R.string.signin_help), Modifier.padding(horizontal = 4.dp),
            color = if (error != null) Tone.Warn else Tone.Soft, fontSize = 14.sp, lineHeight = 20.sp,
        )
    }

    @Composable
    fun Touch(modifier: Modifier) = Pad(model, hints = !used, onUse = { used = true }, modifier, listOf(R.string.signin_pad_hint))

    if (wide) Row(Modifier.fillMaxSize(), Arrangement.spacedBy(12.dp)) {
        Form(Modifier.weight(1f).fillMaxHeight().verticalScroll(rememberScrollState()))
        Touch(Modifier.weight(1f).fillMaxHeight())
    } else Column(Modifier.fillMaxSize(), Arrangement.spacedBy(14.dp)) {
        Form(Modifier.fillMaxWidth())
        Touch(Modifier.weight(1f))
    }
}

/** El PC está bloqueado y desde aquí no se puede escribir la contraseña. */
@Composable
internal fun LockedNotice() = Row(
    Modifier.fillMaxWidth().clip(RoundedCornerShape(14.dp)).background(Tone.Key).padding(14.dp), Arrangement.spacedBy(12.dp), Alignment.CenterVertically,
) {
    Icon(painterResource(R.drawable.ic_lock), null, Modifier.size(22.dp), tint = Tone.Warn)
    Text(stringResource(R.string.locked_notice), color = Tone.Ink, fontSize = 14.sp, lineHeight = 19.sp)
}
