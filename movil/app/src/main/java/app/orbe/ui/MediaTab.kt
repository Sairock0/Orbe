package app.orbe.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.material3.ripple
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import app.orbe.MainViewModel
import app.orbe.R

/**
 * Mando a distancia: qué suena, los botones que entiende el reproductor de delante y un panel pequeño.
 * El panel hace falta porque los menús de subtítulos y audio de Stremio solo se manejan con el ratón.
 */
@Composable
fun MediaTab(model: MainViewModel, wide: Boolean) {
    val settings by model.settings.collectAsStateWithLifecycle()
    val media by model.client.media.collectAsStateWithLifecycle()
    var used by rememberSaveable { mutableStateOf(false) }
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
        Text(app ?: stringResource(R.string.media_any), color = Tone.Accent, fontSize = 14.sp, fontWeight = FontWeight.Medium)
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
                Row(Modifier.fillMaxWidth().height(56.dp), gap) { VolumeKeys(model, Modifier.weight(1f).fillMaxHeight(), loudFirst = false) }
            }
            MiniPad(Modifier.weight(1f).fillMaxHeight())
        }
    } else {
        Column(Modifier.fillMaxSize(), gap) {
            NowPlaying(Modifier.fillMaxWidth())
            Row(Modifier.fillMaxWidth().height(72.dp), gap) { PlaybackKeys(model, Modifier.weight(1f).fillMaxHeight()) }
            Extras()
            Row(Modifier.fillMaxWidth().height(56.dp), gap) { VolumeKeys(model, Modifier.weight(1f).fillMaxHeight(), loudFirst = false) }
            MiniPad(Modifier.weight(1f))
        }
    }
}

/** Botón con el icono encima del nombre: así caben hasta cuatro en una fila sin cortar el texto. */
@Composable
private fun ToolKey(onPress: () -> Unit, icon: Int, label: String, vibrate: Boolean, modifier: Modifier) {
    val haptic = LocalHapticFeedback.current
    Column(
        modifier.clip(RoundedCornerShape(14.dp)).background(Tone.Key)
            .clickable(role = Role.Button, indication = ripple(), interactionSource = null) {
                if (vibrate) haptic.performHapticFeedback(HapticFeedbackType.KeyboardTap)
                onPress()
            }.padding(horizontal = 4.dp, vertical = 8.dp),
        verticalArrangement = Arrangement.spacedBy(4.dp, Alignment.CenterVertically), horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        Icon(painterResource(icon), null, Modifier.size(22.dp), tint = Tone.Ink)
        Text(label, color = Tone.Ink, fontSize = 13.sp, fontWeight = FontWeight.Medium, textAlign = TextAlign.Center, lineHeight = 15.sp, maxLines = 2, overflow = TextOverflow.Ellipsis)
    }
}
