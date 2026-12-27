package app.orbe.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Slider
import androidx.compose.material3.Text
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.runtime.snapshotFlow
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import app.orbe.MainViewModel
import app.orbe.R
import app.orbe.net.Output
import app.orbe.net.Screen
import app.orbe.net.Sound
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.conflate
import kotlinx.coroutines.flow.distinctUntilChanged
import kotlinx.coroutines.flow.filterNotNull
import kotlinx.coroutines.flow.map
import kotlin.math.roundToInt

/** Volumen general y salidas de sonido del PC. Todo pasa en el teléfono: en la pantalla del PC no se abre nada. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun SoundSheet(model: MainViewModel, sound: Sound, screens: List<Screen>, onDismiss: () -> Unit) = ModalBottomSheet(
    onDismiss, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = Tone.Back, contentColor = Tone.Ink,
) {
    val settings by model.settings.collectAsStateWithLifecycle()
    val haptic = LocalHapticFeedback.current
    var asked by remember { mutableStateOf<Output?>(null) }
    var failed by remember { mutableStateOf<Output?>(null) }
    LaunchedEffect(asked, sound.now) {
        val wanted = asked ?: return@LaunchedEffect
        if (sound.now != wanted.id) {
            delay(2500)
            failed = wanted
        }
        asked = null
    }

    Column(
        Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(start = 16.dp, end = 16.dp, bottom = 16.dp), Arrangement.spacedBy(8.dp),
    ) {
        Text(stringResource(R.string.sound_title), color = Tone.Ink, fontSize = 20.sp, fontWeight = FontWeight.SemiBold)
        if (sound.now != null) Level(model, sound)
        Text(
            stringResource(if (sound.outputs.isEmpty()) R.string.sound_none else R.string.sound_outputs),
            Modifier.padding(start = 4.dp, top = 6.dp), color = Tone.Soft, fontSize = 13.sp, fontWeight = FontWeight.Medium,
        )
        Column(Modifier.selectableGroup(), Arrangement.spacedBy(8.dp)) {
            sound.outputs.forEach { output ->
                ChoiceRow(output.name, output.device.takeIf { it != output.name }.orEmpty(), output.id == sound.now, {
                    if (settings.vibrate) haptic.performHapticFeedback(HapticFeedbackType.KeyboardTap)
                    failed = null
                    asked = output
                    model.client.output(output.id)
                }) { ink ->
                    val icon = when (output.kind) {
                        "screen" -> if (sound.isTv(output, screens)) R.drawable.ic_tv else R.drawable.ic_pc
                        "headphones" -> R.drawable.ic_headphones
                        "digital" -> R.drawable.ic_digital
                        else -> R.drawable.ic_speaker
                    }
                    Icon(painterResource(icon), null, Modifier.size(26.dp), tint = ink)
                }
            }
        }
        failed?.let { Text(stringResource(R.string.sound_failed, it.name), Modifier.padding(start = 4.dp), color = Tone.Warn, fontSize = 14.sp) }
    }
}

@Composable
private fun Level(model: MainViewModel, sound: Sound) {
    // Mientras se arrastra manda el dedo; al soltar se espera un momento a que el PC confirme, para que la barra no salte atrás.
    var mine by remember { mutableStateOf<Float?>(null) }
    var dragging by remember { mutableStateOf(false) }
    var released by remember { mutableIntStateOf(0) }
    val name = stringResource(R.string.sound_level)
    LaunchedEffect(Unit) {
        snapshotFlow { mine }.filterNotNull().map { it.roundToInt() }.distinctUntilChanged().conflate().collect {
            model.client.level(it)
            delay(40)
        }
    }
    LaunchedEffect(released) {
        delay(700)
        if (!dragging) mine = null
    }
    Row(Modifier.fillMaxWidth(), Arrangement.spacedBy(10.dp), Alignment.CenterVertically) {
        Key(
            { model.client.muted(!sound.muted) }, icon = if (sound.muted) R.drawable.ic_mute else R.drawable.ic_vol_up,
            description = stringResource(if (sound.muted) R.string.unmute else R.string.mute), color = if (sound.muted) Tone.KeyOn else Tone.Key,
        )
        Slider(
            mine ?: sound.level.toFloat(),
            {
                if (mine == null && sound.muted) model.client.muted(false) // Mover la barra en silencio se haría a ciegas.
                dragging = true
                mine = it
            },
            Modifier.weight(1f).semantics { contentDescription = name }, valueRange = 0f..100f, onValueChangeFinished = {
                dragging = false
                released++
            },
        )
        Text(
            stringResource(R.string.percent, (mine ?: sound.level.toFloat()).roundToInt()), Modifier.widthIn(min = 48.dp),
            color = if (sound.muted) Tone.Off else Tone.Ink, fontSize = 15.sp, textAlign = TextAlign.End, maxLines = 1,
        )
    }
}

/** Una opción de un panel, con la elegida resaltada. [onHold]: al mantenerla pulsada; [holdLabel] se lo cuenta al lector de pantalla. */
@Composable
internal fun ChoiceRow(
    name: String, detail: String, on: Boolean, onPick: () -> Unit, onHold: (() -> Unit)? = null, holdLabel: String? = null, picture: @Composable (Color) -> Unit,
) {
    val ink = if (on) Tone.OnAccent else Tone.Ink
    val press = if (onHold == null) Modifier.selectable(on, role = Role.RadioButton, onClick = onPick)
    else Modifier.combinedClickable(role = Role.RadioButton, onLongClickLabel = holdLabel, onLongClick = onHold, onClick = onPick).semantics { selected = on }
    Row(
        Modifier.fillMaxWidth().heightIn(min = 60.dp).clip(RoundedCornerShape(14.dp)).background(if (on) Tone.Accent else Tone.Key)
            .then(press).padding(horizontal = 14.dp, vertical = 8.dp),
        Arrangement.spacedBy(14.dp), Alignment.CenterVertically,
    ) {
        picture(ink)
        Column(Modifier.weight(1f)) {
            Text(name, color = ink, fontSize = 16.sp, fontWeight = FontWeight.Medium, maxLines = 1, overflow = TextOverflow.Ellipsis)
            if (detail.isNotEmpty()) Text(detail, color = if (on) Tone.OnAccent else Tone.Soft, fontSize = 13.sp, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
        if (on) Icon(painterResource(R.drawable.ic_check), null, Modifier.size(22.dp), tint = ink)
    }
}
