package app.orbe.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import app.orbe.MainViewModel
import app.orbe.R
import app.orbe.net.ProgramVolume
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.collectLatest

/**
 * Mando a distancia: qué suena, los botones que entiende el reproductor de delante y un panel pequeño.
 * El panel hace falta porque los menús de subtítulos y audio de Stremio solo se manejan con el ratón.
 */
@Composable
fun MediaTab(model: MainViewModel, wide: Boolean) {
    val settings by model.settings.collectAsStateWithLifecycle()
    val media by model.client.media.collectAsStateWithLifecycle()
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
    val gap = Arrangement.spacedBy(10.dp)
    // Con un PC antiguo no se sabe qué entiende: se muestran solo los botones de siempre.
    val can = media?.can ?: setOf("play", "prev", "next", "back", "forward")
    val extras = listOf(
        Triple("fullscreen", R.drawable.ic_fullscreen, R.string.media_fullscreen),
        Triple("subtitles", R.drawable.ic_subtitles, R.string.media_subtitles),
        Triple("audio", R.drawable.ic_audio, R.string.media_audio),
        Triple("skip", R.drawable.ic_skip, R.string.media_skip),
    ).filter { it.first in can }

    @Composable
    fun NowPlaying(modifier: Modifier) = Column(
        modifier.clip(RoundedCornerShape(20.dp)).background(Tone.Pad).padding(horizontal = 18.dp, vertical = 14.dp),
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
            maxLines = 2, overflow = TextOverflow.Ellipsis,
        )
        media?.artist?.let { Text(it, color = Tone.Soft, fontSize = 14.sp, maxLines = 1, overflow = TextOverflow.Ellipsis) }
    }

    @Composable
    fun Extras() {
        if (extras.isEmpty()) return
        Row(Modifier.fillMaxWidth().height(74.dp), gap) {
            extras.forEach { (action, icon, name) ->
                ToolKey({ model.client.media(action) }, icon, stringResource(name), settings.vibrate, Modifier.weight(1f).fillMaxHeight())
            }
        }
    }

    @Composable
    fun MiniPad(modifier: Modifier) =
        Pad(model, hints = !used, onUse = { used = true }, modifier, lines = listOf(R.string.media_pad_hint))

    if (wide) {
        Row(Modifier.fillMaxSize(), gap) {
            Column(Modifier.weight(1f).fillMaxHeight(), gap) {
                NowPlaying(Modifier.fillMaxWidth())
                Row(Modifier.fillMaxWidth().weight(1f), gap) { PlaybackKeys(model, Modifier.weight(1f).fillMaxHeight()) }
                Extras()
                Row(Modifier.fillMaxWidth().height(56.dp), gap) { VolumeKeys(model, Modifier.weight(1f).fillMaxHeight()) }
            }
            MiniPad(Modifier.weight(1f).fillMaxHeight())
        }
    } else {
        Column(Modifier.fillMaxSize(), gap) {
            NowPlaying(Modifier.fillMaxWidth())
            Row(Modifier.fillMaxWidth().height(72.dp), gap) { PlaybackKeys(model, Modifier.weight(1f).fillMaxHeight()) }
            Extras()
            Row(Modifier.fillMaxWidth().height(56.dp), gap) { VolumeKeys(model, Modifier.weight(1f).fillMaxHeight()) }
            MiniPad(Modifier.weight(1f))
        }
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
        // Atenuado si el programa de delante no lo tiene (por ejemplo, "anterior" en Stremio).
        ink = if (main) Tone.OnAccent else if (playing?.can?.contains(action) == false) Tone.Off else Tone.Ink,
    )
    // El PC traduce cada botón al atajo del programa de delante: J y L en YouTube, Alt+flechas en VLC…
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
