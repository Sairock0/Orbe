package app.orbe.ui

import android.os.SystemClock
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import app.orbe.MainViewModel
import app.orbe.R
import app.orbe.net.ProgramVolume
import app.orbe.net.Progress
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.collectLatest

/**
 * Mando a distancia: qué suena, los botones que entiende el reproductor y un panel pequeño.
 * El panel hace falta porque los menús de subtítulos, audio y capítulos de Stremio solo se manejan con el ratón.
 */
@Composable
fun MediaTab(model: MainViewModel, wide: Boolean) = BoxWithConstraints(Modifier.fillMaxSize()) {
    // En un teléfono bajo o puesto en horizontal todo se encoge un poco: si no, no caben los botones o el panel.
    val small = maxHeight < 500.dp
    val settings by model.settings.collectAsStateWithLifecycle()
    val media by model.client.media.collectAsStateWithLifecycle()
    val progress by model.client.progress.collectAsStateWithLifecycle()
    var used by rememberSaveable { mutableStateOf(false) }
    // Sin una barra en la pantalla del PC, esto es lo único que dice qué programa cambió y cuánto.
    var volume by remember { mutableStateOf<ProgramVolume?>(null) }
    LaunchedEffect(Unit) {
        model.client.programVolume.collectLatest {
            volume = it
            delay(2500)
            volume = null
        }
    }
    val gap = Arrangement.spacedBy(if (small) 8.dp else 10.dp)
    // Con un PC antiguo no se sabe qué entiende: se muestran solo los botones de siempre.
    val can = media?.can ?: setOf("play", "prev", "next", "back", "forward")
    val extras = listOf(
        Triple("fullscreen", R.drawable.ic_fullscreen, R.string.media_fullscreen),
        Triple("subtitles", R.drawable.ic_subtitles, R.string.media_subtitles),
        Triple("audio", R.drawable.ic_audio, R.string.media_audio),
        Triple("episodes", R.drawable.ic_episodes, R.string.media_episodes),
        Triple("skip", R.drawable.ic_skip, R.string.media_skip),
    ).filter { it.first in can }

    @Composable
    fun NowPlaying(modifier: Modifier) = Column(
        modifier.clip(RoundedCornerShape(20.dp)).background(Tone.Pad).padding(horizontal = 18.dp, vertical = if (small) 10.dp else 14.dp),
        verticalArrangement = Arrangement.spacedBy(2.dp),
    ) {
        val app = media?.name?.ifEmpty { null }
        val now = volume
        Text(
            when {
                now == null -> app ?: stringResource(R.string.media_any)
                now.name == null -> stringResource(R.string.program_volume_none)
                now.muted -> stringResource(R.string.program_volume_muted, now.name)
                else -> stringResource(R.string.program_volume, now.name, now.level)
            },
            color = Tone.Accent, fontSize = 14.sp, fontWeight = FontWeight.Medium, maxLines = 1, overflow = TextOverflow.Ellipsis,
        )
        Text(
            media?.title ?: stringResource(if (app == null) R.string.media_any_body else R.string.media_unknown_title),
            color = if (media?.title != null) Tone.Ink else Tone.Soft, fontSize = if (media?.title != null) 18.sp else 15.sp,
            lineHeight = 23.sp, fontWeight = if (media?.title != null) FontWeight.SemiBold else FontWeight.Normal,
            maxLines = if (small && media?.title != null) 1 else 2, overflow = TextOverflow.Ellipsis,
        )
        media?.artist?.let { Text(it, color = Tone.Soft, fontSize = 14.sp, maxLines = 1, overflow = TextOverflow.Ellipsis) }
        progress?.let { SeekBar(it) { to -> model.client.seek(it.id, to) } }
    }

    @Composable
    fun Extras() {
        if (extras.isEmpty()) return
        Row(Modifier.fillMaxWidth().height(if (small) 58.dp else 74.dp), gap) {
            extras.forEach { (action, icon, name) ->
                ToolKey({ model.client.media(action) }, icon, stringResource(name), settings.vibrate, Modifier.weight(1f).fillMaxHeight(), small)
            }
        }
    }

    @Composable
    fun MiniPad(modifier: Modifier) =
        Pad(model, hints = !used && (wide || !small), onUse = { used = true }, modifier, lines = listOf(R.string.media_pad_hint))

    @Composable
    fun Volume() = Row(Modifier.fillMaxWidth().height(if (small) 48.dp else 56.dp), gap) { VolumeKeys(model, Modifier.weight(1f).fillMaxHeight()) }

    // El panel, arriba o a la izquierda, como en Navegación; los botones quedan abajo, donde llega el pulgar.
    if (wide) {
        Row(Modifier.fillMaxSize(), gap) {
            Column(Modifier.weight(1f).fillMaxHeight(), gap) {
                MiniPad(Modifier.weight(1f))
                if (small) Volume()
            }
            Column(Modifier.weight(1f).fillMaxHeight(), gap) {
                NowPlaying(Modifier.fillMaxWidth())
                Row(Modifier.fillMaxWidth().weight(1f), gap) { PlaybackKeys(model, Modifier.weight(1f).fillMaxHeight()) }
                Extras()
                if (!small) Volume()
            }
        }
    } else {
        Column(Modifier.fillMaxSize(), gap) {
            MiniPad(Modifier.weight(1f))
            NowPlaying(Modifier.fillMaxWidth())
            Row(Modifier.fillMaxWidth().height(if (small) 60.dp else 72.dp), gap) { PlaybackKeys(model, Modifier.weight(1f).fillMaxHeight()) }
            Extras()
            Volume()
        }
    }
}

/** Por dónde va el video. Al arrastrar se ve a qué minuto irá, y el salto se hace al soltar: así no se carga a trompicones. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun SeekBar(progress: Progress, onSeek: (Long) -> Unit) {
    var mine by remember(progress.id) { mutableStateOf<Float?>(null) }
    var dragging by remember(progress.id) { mutableStateOf(false) }
    var asked by remember { mutableIntStateOf(0) }
    val now by produceState(progress.at(SystemClock.elapsedRealtime()), progress) {
        do {
            val time = SystemClock.elapsedRealtime()
            value = progress.at(time)
            delay(progress.untilNextSecond(time))
        } while (progress.playing)
    }
    // El PC contesta a cada salto con la posición en la que queda. Si no llega nada, se vuelve a la de antes.
    LaunchedEffect(progress) { if (!dragging) mine = null }
    LaunchedEffect(asked) {
        delay(2500)
        if (!dragging) mine = null
    }
    val shown = mine?.toLong() ?: now
    val name = stringResource(R.string.media_progress)
    val time = stringResource(R.string.media_progress_of, Progress.clock(shown), Progress.clock(progress.duration))
    val colors = SliderDefaults.colors(inactiveTrackColor = Tone.Key, disabledActiveTrackColor = Tone.Accent, disabledInactiveTrackColor = Tone.Key)
    Row(Modifier.fillMaxWidth().padding(top = 2.dp), Arrangement.spacedBy(10.dp), Alignment.CenterVertically) {
        Text(Progress.clock(shown), color = if (dragging) Tone.Accent else Tone.Ink, fontSize = 14.sp, fontWeight = FontWeight.Medium, maxLines = 1)
        Slider(
            shown.toFloat().coerceAtMost(progress.duration.toFloat()),
            {
                dragging = true
                mine = it
            },
            Modifier.weight(1f).height(40.dp).semantics {
                contentDescription = name
                stateDescription = time
            },
            enabled = progress.canSeek, valueRange = 0f..progress.duration.toFloat(),
            onValueChangeFinished = {
                dragging = false
                mine?.let { onSeek(it.toLong()) }
                asked++
            },
            colors = colors,
            thumb = { if (progress.canSeek) Box(Modifier.size(18.dp).background(Tone.Ink, CircleShape)) },
            track = { SliderDefaults.Track(it, Modifier.height(6.dp), progress.canSeek, colors = colors, drawStopIndicator = null, thumbTrackGapSize = 0.dp) },
        )
        Text(Progress.clock(progress.duration), color = Tone.Soft, fontSize = 14.sp, maxLines = 1)
    }
}

@Composable
private fun PlaybackKeys(model: MainViewModel, each: Modifier) {
    val settings by model.settings.collectAsStateWithLifecycle()
    val playing by model.client.media.collectAsStateWithLifecycle()
    @Composable
    fun media(action: String, icon: Int, name: Int, main: Boolean = false, repeat: Boolean = false) = Key(
        { model.client.media(action) }, each, icon = icon, description = stringResource(name), repeat = repeat, vibrate = settings.vibrate,
        color = if (main) Tone.Accent else Tone.Key,
        // Atenuado si el programa no lo tiene (por ejemplo, "anterior" en Stremio).
        ink = if (main) Tone.OnAccent else if (playing?.can?.contains(action) == false) Tone.Off else Tone.Ink,
    )
    // El PC traduce cada botón al atajo de cada programa: J y L en YouTube, Alt+flechas en VLC…
    media("prev", R.drawable.ic_prev, R.string.previous)
    media("back", R.drawable.ic_back10, R.string.back10, repeat = true)
    media("play", R.drawable.ic_play_pause, R.string.play_pause, main = true)
    media("forward", R.drawable.ic_forward10, R.string.forward10, repeat = true)
    media("next", R.drawable.ic_next, R.string.next)
}

/** Solo el volumen del programa: el general está en el botón del altavoz. */
@Composable
private fun VolumeKeys(model: MainViewModel, each: Modifier) {
    val settings by model.settings.collectAsStateWithLifecycle()
    @Composable
    fun volume(key: String, icon: Int, name: Int, repeat: Boolean) =
        Key({ model.client.volume(key, program = true) }, each, icon = icon, description = stringResource(name), repeat = repeat, vibrate = settings.vibrate)

    volume("voldown", R.drawable.ic_vol_down, R.string.volume_down, repeat = true)
    volume("mute", R.drawable.ic_mute, R.string.mute, repeat = false)
    volume("volup", R.drawable.ic_vol_up, R.string.volume_up, repeat = true)
}
