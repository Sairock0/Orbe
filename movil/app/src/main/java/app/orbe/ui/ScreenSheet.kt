package app.orbe.ui

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import app.orbe.MainViewModel
import app.orbe.R
import app.orbe.net.Screen
import kotlinx.coroutines.delay

/**
 * A qué pantalla del PC llevar el puntero. Manteniendo una pulsada, apagarla o desactivarla.
 * [disabled]: las que Windows no usa; null si el PC es anterior a 0.8.0 y no sabe hacerlo.
 */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun ScreenSheet(model: MainViewModel, screens: List<Screen>, disabled: List<Screen>?, onDismiss: () -> Unit) = ModalBottomSheet(
    onDismiss, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = Tone.Back, contentColor = Tone.Ink,
) {
    val cursor by model.client.cursor.collectAsStateWithLifecycle()
    var options by remember { mutableStateOf<String?>(null) }
    var waiting by remember { mutableStateOf<String?>(null) }
    var failed by remember { mutableStateOf<String?>(null) }
    LaunchedEffect(Unit) {
        // El monitor pudo encenderse o apagarse con su botón: se le pregunta cada vez que se abre el panel.
        if (disabled != null) model.client.lookAtScreens()
        model.client.screenReply.collect {
            if (it.id != waiting) return@collect
            waiting = null
            if (!it.done) failed = it.id
        }
    }
    LaunchedEffect(waiting) {
        val id = waiting ?: return@LaunchedEffect
        delay(10_000) // Se cortó la conexión, o la orden se perdió.
        waiting = null
        failed = id
    }
    fun order(screen: Screen, action: String) {
        options = null
        failed = null
        waiting = screen.id
        model.client.screen(screen.id, action)
    }

    Column(
        Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(start = 16.dp, end = 16.dp, bottom = 16.dp), Arrangement.spacedBy(8.dp),
    ) {
        Text(stringResource(R.string.screens_title), Modifier.padding(bottom = 4.dp), color = Tone.Ink, fontSize = 20.sp, fontWeight = FontWeight.SemiBold)
        val wait = stringResource(R.string.screens_wait)
        val hold = stringResource(R.string.screens_options)
        Column(Modifier.selectableGroup(), Arrangement.spacedBy(8.dp)) {
            screens.forEach { screen ->
                val here = screen.id == cursor
                val detail = if (screen.id == waiting) wait else listOfNotNull(
                    if (screen.on == false) stringResource(R.string.screens_off) else null,
                    if (here) stringResource(R.string.screens_here) else null,
                    if (screen.primary && !here) stringResource(R.string.screens_primary) else null,
                    if (screen.width > 0 && !here && screen.on != false) stringResource(R.string.screens_size, screen.width, screen.height) else null,
                ).joinToString(" · ")
                ChoiceRow(
                    screen.title(), detail, here, {
                        onDismiss()
                        model.client.jump(screen.id)
                    }, if (disabled != null) ({ if (waiting == null) options = screen.id }) else null, hold,
                ) { ink ->
                    if (screens.all { it.placed }) Desk(screens, screen, ink) else Picture(screen, ink)
                }
            }
        }
        if (!disabled.isNullOrEmpty()) {
            Text(stringResource(R.string.screens_disabled), Modifier.padding(start = 4.dp, top = 6.dp), color = Tone.Soft, fontSize = 13.sp, fontWeight = FontWeight.Medium)
            disabled.forEach { screen ->
                // No se le puede llevar el puntero: tocarla abre lo mismo que mantenerla pulsada.
                val open = { if (waiting == null) options = screen.id }
                OptionRow(screen.title(), if (screen.id == waiting) wait else stringResource(R.string.screens_disabled_detail), open, onHold = open) { Picture(screen, it) }
            }
        }
        failed?.let { id ->
            (screens + disabled.orEmpty()).find { it.id == id }?.let {
                Text(stringResource(R.string.screens_failed, it.title()), Modifier.padding(start = 4.dp), color = Tone.Warn, fontSize = 14.sp)
            }
        }
        if (disabled != null) Text(
            stringResource(if (screens.any { it.on != null }) R.string.screens_hold else R.string.screens_hold_disable),
            Modifier.padding(start = 4.dp, top = 2.dp, bottom = 2.dp), color = Tone.Soft, fontSize = 13.sp,
        )
        OptionRow(stringResource(R.string.screens_all_off), stringResource(R.string.screens_all_off_detail), {
            onDismiss()
            model.client.power("screen")
        }) { OptionIcon(R.drawable.ic_screen_off, it) }
    }

    val active = screens.find { it.id == options }
    (active ?: disabled?.find { it.id == options })?.let { screen ->
        ScreenOptions(screen, active != null, last = screens.size < 2, here = screen.id == cursor, onDismiss = { options = null }, onGo = {
            onDismiss()
            model.client.jump(screen.id)
        }) { order(screen, it) }
    }
}

/** Lo que se puede hacer con una pantalla. [onOrder] recibe "on", "off", "enable" o "disable". */
@Composable
private fun ScreenOptions(screen: Screen, active: Boolean, last: Boolean, here: Boolean, onDismiss: () -> Unit, onGo: () -> Unit, onOrder: (String) -> Unit) = AlertDialog(
    onDismissRequest = onDismiss, containerColor = Tone.Key,
    title = { Text(screen.title()) },
    text = {
        Column(Modifier.verticalScroll(rememberScrollState()), Arrangement.spacedBy(8.dp)) {
            @Composable
            fun option(icon: Int, title: Int, detail: Int?, onPress: () -> Unit) =
                OptionRow(stringResource(title), detail?.let { stringResource(it) }.orEmpty(), onPress, color = Tone.KeyOn) { OptionIcon(icon, it) }

            if (!active) option(R.drawable.ic_screens, R.string.screens_enable, R.string.screens_enable_detail) { onOrder("enable") }
            else {
                if (screen.on == true) option(R.drawable.ic_power, R.string.screens_turn_off, R.string.screens_turn_off_detail) { onOrder("off") }
                if (screen.on == false) option(R.drawable.ic_power, R.string.screens_turn_on, null) { onOrder("on") }
                if (!last) option(R.drawable.ic_screen_off, R.string.screens_disable, R.string.screens_disable_detail) { onOrder("disable") }
                if (!here) option(R.drawable.ic_pad, R.string.screens_go, null, onGo)
                val note = if (last) R.string.screens_last else if (screen.on == null) R.string.screens_no_power else null
                if (note != null) Text(stringResource(note), Modifier.padding(horizontal = 4.dp), color = Tone.Soft, fontSize = 13.sp)
            }
        }
    },
    confirmButton = { TextButton(onDismiss) { Text(stringResource(R.string.cancel)) } },
)

@Composable
private fun OptionRow(
    title: String, detail: String, onPress: () -> Unit, color: Color = Tone.Key, onHold: (() -> Unit)? = null, picture: @Composable (Color) -> Unit,
) = Row(
    Modifier.fillMaxWidth().heightIn(min = 56.dp).clip(RoundedCornerShape(14.dp)).background(color)
        .combinedClickable(role = Role.Button, onLongClick = onHold, onClick = onPress).padding(horizontal = 14.dp, vertical = 8.dp),
    Arrangement.spacedBy(14.dp), Alignment.CenterVertically,
) {
    picture(Tone.Ink)
    Column(Modifier.weight(1f)) {
        Text(title, color = Tone.Ink, fontSize = 16.sp, fontWeight = FontWeight.Medium)
        if (detail.isNotEmpty()) Text(detail, color = Tone.Soft, fontSize = 13.sp, lineHeight = 17.sp)
    }
}

@Composable
private fun OptionIcon(icon: Int, ink: Color) = Icon(painterResource(icon), null, Modifier.size(24.dp), tint = ink)

@Composable
private fun Picture(screen: Screen, ink: Color) = OptionIcon(if (screen.tv) R.drawable.ic_tv else R.drawable.ic_pc, ink)

/** Algunos monitores no dicen su modelo y el PC manda el nombre interno de Windows, "DISPLAY2"; las desactivadas, a veces, ninguno. */
@Composable
private fun Screen.title(): String {
    if (name.isBlank()) return stringResource(R.string.screens)
    val number = name.removePrefix("DISPLAY").toIntOrNull()
    return if (number != null) stringResource(R.string.screens_unnamed, number) else name
}

/** Las pantallas tal como están puestas en la mesa, con [one] rellena: el nombre de un monitor no dice cuál es. */
@Composable
private fun Desk(screens: List<Screen>, one: Screen, ink: Color) = Canvas(Modifier.size(76.dp, 40.dp)) {
    val left = screens.minOf { it.x }
    val top = screens.minOf { it.y }
    val wide = screens.maxOf { it.x + it.width } - left
    val high = screens.maxOf { it.y + it.height } - top
    val scale = minOf(size.width / wide, size.height / high)
    val shift = Offset((size.width - wide * scale) / 2, (size.height - high * scale) / 2)
    val gap = 1.5.dp.toPx()
    val round = CornerRadius(2.dp.toPx())
    screens.forEach {
        val corner = shift + Offset((it.x - left) * scale + gap, (it.y - top) * scale + gap)
        val area = Size((it.width * scale - 2 * gap).coerceAtLeast(gap), (it.height * scale - 2 * gap).coerceAtLeast(gap))
        if (it.id == one.id) drawRoundRect(ink, corner, area, round)
        else drawRoundRect(ink.copy(alpha = 0.55f), corner, area, round, Stroke(1.dp.toPx()))
    }
}
