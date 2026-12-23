package app.orbe.ui

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Text
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import app.orbe.R
import app.orbe.net.Screen

/** A qué pantalla del PC llevar el puntero. [cursor]: en la que está ahora. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun ScreenSheet(screens: List<Screen>, cursor: String?, onDismiss: () -> Unit, onPick: (Screen) -> Unit) = ModalBottomSheet(
    onDismiss, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = Tone.Back, contentColor = Tone.Ink,
) {
    Column(
        Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(start = 16.dp, end = 16.dp, bottom = 16.dp), Arrangement.spacedBy(8.dp),
    ) {
        Text(stringResource(R.string.screens_title), Modifier.padding(bottom = 4.dp), color = Tone.Ink, fontSize = 20.sp, fontWeight = FontWeight.SemiBold)
        Column(Modifier.selectableGroup(), Arrangement.spacedBy(8.dp)) {
            screens.forEach { screen ->
                val here = screen.id == cursor
                val detail = if (here) stringResource(R.string.screens_here) else listOfNotNull(
                    if (screen.primary) stringResource(R.string.screens_primary) else null,
                    if (screen.width > 0) stringResource(R.string.screens_size, screen.width, screen.height) else null,
                ).joinToString(" · ")
                // Algunos monitores no dicen su modelo y el PC manda el nombre interno de Windows, "DISPLAY2".
                val number = screen.name.removePrefix("DISPLAY").toIntOrNull()
                ChoiceRow(if (number != null) stringResource(R.string.screens_unnamed, number) else screen.name, detail, here, { onPick(screen) }) { ink ->
                    if (screens.all { it.placed }) Desk(screens, screen, ink)
                    else Icon(painterResource(if (screen.tv) R.drawable.ic_tv else R.drawable.ic_pc), null, Modifier.size(26.dp), tint = ink)
                }
            }
        }
    }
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
