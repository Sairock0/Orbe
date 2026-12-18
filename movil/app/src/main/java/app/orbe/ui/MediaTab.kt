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
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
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

/** Mando a distancia: qué suena y los botones que entiende el reproductor de delante. */
@Composable
fun MediaTab(model: MainViewModel, wide: Boolean) {
    val settings by model.settings.collectAsStateWithLifecycle()
    val media by model.client.media.collectAsStateWithLifecycle()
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
        modifier.clip(RoundedCornerShape(20.dp)).background(Tone.Pad).padding(18.dp), verticalArrangement = Arrangement.spacedBy(4.dp),
    ) {
        val app = media?.name?.ifEmpty { null }
        Text(app ?: stringResource(R.string.media_any), color = Tone.Accent, fontSize = 14.sp, fontWeight = FontWeight.Medium)
        Text(
            media?.title ?: stringResource(if (app == null) R.string.media_any_body else R.string.media_unknown_title),
            color = if (media?.title != null) Tone.Ink else Tone.Soft, fontSize = if (media?.title != null) 20.sp else 15.sp,
            lineHeight = 26.sp, fontWeight = if (media?.title != null) FontWeight.SemiBold else FontWeight.Normal,
            maxLines = 3, overflow = TextOverflow.Ellipsis,
        )
        media?.artist?.let { Text(it, color = Tone.Soft, fontSize = 15.sp, maxLines = 1, overflow = TextOverflow.Ellipsis) }
    }

    @Composable
    fun Extras() = extras.chunked(2).forEach { row ->
        Row(Modifier.fillMaxWidth().height(56.dp), gap) {
            row.forEach { (action, icon, name) ->
                Key(
                    { model.client.media(action) }, Modifier.weight(1f).fillMaxHeight(), icon = icon, label = stringResource(name),
                    iconSize = 22.dp, vibrate = settings.vibrate,
                )
            }
            if (row.size == 1) Column(Modifier.weight(1f)) {}
        }
    }

    if (wide) {
        Row(Modifier.fillMaxSize(), gap) {
            Column(Modifier.weight(1f).fillMaxHeight().verticalScroll(rememberScrollState()), gap) {
                NowPlaying(Modifier.fillMaxWidth())
                Extras()
            }
            Column(Modifier.weight(1f).fillMaxHeight(), gap) {
                Row(Modifier.fillMaxWidth().weight(1f), gap) { PlaybackKeys(model, Modifier.weight(1f).fillMaxHeight()) }
                Row(Modifier.fillMaxWidth().weight(1f), gap) { VolumeKeys(model, Modifier.weight(1f).fillMaxHeight(), loudFirst = false) }
            }
        }
    } else {
        Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()), gap) {
            NowPlaying(Modifier.fillMaxWidth())
            Row(Modifier.fillMaxWidth().height(76.dp), gap) { PlaybackKeys(model, Modifier.weight(1f).fillMaxHeight()) }
            Extras()
            Row(Modifier.fillMaxWidth().height(62.dp), gap) { VolumeKeys(model, Modifier.weight(1f).fillMaxHeight(), loudFirst = false) }
        }
    }
}
