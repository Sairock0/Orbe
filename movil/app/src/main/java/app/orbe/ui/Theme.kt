package app.orbe.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.defaultMinSize
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.clickable
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.TextAutoSize
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.ripple
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.em
import androidx.compose.ui.unit.sp
import kotlinx.coroutines.delay

/** Colores pensados para usar de noche frente a la tele: nada brilla de más. */
object Tone {
    val Back = Color(0xFF151821)
    val Key = Color(0xFF232838)
    val KeyOn = Color(0xFF3A4560)
    val Pad = Color(0xFF34405A)
    val PadTouched = Color(0xFF3A4765)
    val Ink = Color(0xFFD9DEEA)
    val Soft = Color(0xFFAAB3C7)
    val Hint = Color(0xFFC3CFE4)
    /** Botón sin efecto en el programa de delante. */
    val Off = Color(0xFF5A6378)
    val Accent = Color(0xFF8FB8D8)
    val OnAccent = Color(0xFF10263A)
    val Good = Color(0xFF8CCBA6)
    val Warn = Color(0xFFE5B98A)
}

@Composable
fun OrbeTheme(content: @Composable () -> Unit) = MaterialTheme(
    colorScheme = darkColorScheme(
        primary = Tone.Accent, onPrimary = Tone.OnAccent, secondaryContainer = Tone.KeyOn, onSecondaryContainer = Tone.Ink,
        background = Tone.Back, onBackground = Tone.Ink, surface = Tone.Back, onSurface = Tone.Ink,
        surfaceVariant = Tone.Key, onSurfaceVariant = Tone.Soft, surfaceContainerHigh = Tone.Key, surfaceContainerHighest = Tone.KeyOn,
        outline = Tone.Soft, error = Tone.Warn, onError = Tone.OnAccent,
    ),
    content = content,
)

/** Tecla con icono o texto. Con [repeat], se repite al mantenerla pulsada, como en un teclado real. */
@Composable
fun Key(
    onPress: () -> Unit, modifier: Modifier = Modifier, icon: Int? = null, label: String? = null, description: String? = null,
    color: Color = Tone.Key, ink: Color = Tone.Ink, repeat: Boolean = false, iconSize: Dp = 26.dp,
    padding: PaddingValues = PaddingValues(horizontal = 14.dp, vertical = 10.dp), vibrate: Boolean = true,
) {
    val interaction = remember { MutableInteractionSource() }
    val pressed by interaction.collectIsPressedAsState()
    val current by rememberUpdatedState(onPress)
    val haptic = LocalHapticFeedback.current
    if (repeat) LaunchedEffect(pressed) {
        if (!pressed) return@LaunchedEffect
        delay(420)
        while (true) {
            current()
            delay(90)
        }
    }
    Box(
        modifier.defaultMinSize(minWidth = 48.dp, minHeight = 48.dp).clip(RoundedCornerShape(14.dp)).background(color)
            .clickable(interaction, ripple(), role = Role.Button, onClickLabel = description) {
                if (vibrate) haptic.performHapticFeedback(HapticFeedbackType.KeyboardTap)
                current()
            }.padding(padding),
        contentAlignment = Alignment.Center,
    ) {
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            if (icon != null) Icon(painterResource(icon), if (label == null) description else null, Modifier.size(iconSize), tint = ink)
            if (label != null) Text(label, color = ink, fontSize = 15.sp, fontWeight = FontWeight.Medium, textAlign = TextAlign.Center, maxLines = 1, overflow = TextOverflow.Ellipsis)
        }
    }
}

/** Botón con el icono encima del nombre: así caben varios en una fila sin cortar el texto. */
@Composable
internal fun ToolKey(onPress: () -> Unit, icon: Int, label: String, vibrate: Boolean, modifier: Modifier, small: Boolean = false) {
    val haptic = LocalHapticFeedback.current
    Column(
        modifier.clip(RoundedCornerShape(14.dp)).background(Tone.Key)
            .clickable(role = Role.Button, indication = ripple(), interactionSource = null) {
                if (vibrate) haptic.performHapticFeedback(HapticFeedbackType.KeyboardTap)
                onPress()
            }.padding(horizontal = 4.dp, vertical = if (small) 5.dp else 8.dp),
        verticalArrangement = Arrangement.spacedBy(if (small) 2.dp else 4.dp, Alignment.CenterVertically), horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        Icon(painterResource(icon), null, Modifier.size(if (small) 20.dp else 22.dp), tint = Tone.Ink)
        val words = ' ' in label // Una palabra sola no se parte en dos líneas: si no cabe, se escribe más pequeña.
        val size = if (small) 11.sp else 13.sp
        Text(
            label, color = Tone.Ink, autoSize = TextAutoSize.StepBased(8.sp, size, 0.5.sp), fontWeight = FontWeight.Medium, textAlign = TextAlign.Center,
            lineHeight = 1.13.em, softWrap = words, maxLines = if (words) 2 else 1, overflow = TextOverflow.Ellipsis,
        )
    }
}
