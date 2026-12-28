package app.orbe.ui

import android.content.Intent
import androidx.activity.compose.LocalActivity
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Slider
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalResources
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.net.toUri
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import app.orbe.BuildConfig
import app.orbe.MainViewModel
import app.orbe.R

private const val RELEASES = "https://github.com/Sairock0/Orbe/releases/latest"

@Composable
fun SettingsTab(model: MainViewModel) {
    val s by model.settings.collectAsStateWithLifecycle()
    val latest by model.client.latest.collectAsStateWithLifecycle()
    val latency by model.client.latency.collectAsStateWithLifecycle()

    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(horizontal = 4.dp), Arrangement.spacedBy(6.dp)) {
        latest?.let { version ->
            val context = LocalContext.current
            Row(
                Modifier.fillMaxWidth().clip(RoundedCornerShape(14.dp)).background(Tone.Key).padding(start = 16.dp, top = 6.dp, bottom = 6.dp, end = 6.dp),
                Arrangement.spacedBy(10.dp), Alignment.CenterVertically,
            ) {
                Text(stringResource(R.string.new_version, version), Modifier.weight(1f), color = Tone.Ink, fontSize = 15.sp)
                Key(
                    { runCatching { context.startActivity(Intent(Intent.ACTION_VIEW, RELEASES.toUri())) } }, label = stringResource(R.string.download),
                    color = Tone.Accent, ink = Tone.OnAccent,
                )
            }
        }
        latency?.let { Text(stringResource(R.string.latency, it), color = Tone.Good, fontSize = 14.sp) }
        Range(stringResource(R.string.set_speed), s.speed, 0.4f..3f) { model.update { copy(speed = it) } }
        Range(stringResource(R.string.set_scroll), s.scroll, 0.3f..3f) { model.update { copy(scroll = it) } }
        Toggle(stringResource(R.string.set_natural), s.natural) { model.update { copy(natural = it) } }
        Toggle(stringResource(R.string.set_phone_volume), s.phoneVolume) { model.update { copy(phoneVolume = it) } }
        Toggle(stringResource(R.string.set_vibrate), s.vibrate) { model.update { copy(vibrate = it) } }
        Toggle(stringResource(R.string.set_awake), s.awake) { model.update { copy(awake = it) } }
        Title(R.string.tab_control)
        Toggle(stringResource(R.string.set_arrows), s.arrows) { model.update { copy(arrows = it) } }
        Toggle(stringResource(R.string.set_buttons), s.clickButtons) { model.update { copy(clickButtons = it) } }
        Text(stringResource(R.string.set_shortcuts, Shortcut.MAX), Modifier.padding(top = 8.dp), color = Tone.Ink, fontSize = 16.sp)
        FlowRow(Modifier.fillMaxWidth().padding(top = 4.dp, bottom = 8.dp), Arrangement.spacedBy(8.dp), Arrangement.spacedBy(8.dp)) {
            Shortcut.entries.forEach { shortcut ->
                val on = shortcut.id in s.shortcuts
                val full = !on && s.shortcuts.size >= Shortcut.MAX
                Key(
                    { if (!full) model.update { copy(shortcuts = if (on) shortcuts - shortcut.id else shortcuts + shortcut.id) } },
                    Modifier.semantics { selected = on }, icon = shortcut.icon, label = stringResource(shortcut.label), iconSize = 20.dp,
                    color = if (on) Tone.Accent else Tone.Key, ink = if (on) Tone.OnAccent else if (full) Tone.Off else Tone.Ink,
                )
            }
        }
        Title(R.string.tab_screen)
        Toggle(stringResource(R.string.set_tap_clicks), s.tapClicks) { model.update { copy(tapClicks = it) } }
        Title(R.string.set_other)
        Row(Modifier.fillMaxWidth().heightIn(min = 56.dp), Arrangement.spacedBy(8.dp), Alignment.CenterVertically) {
            val activity = LocalActivity.current
            val current = LocalConfiguration.current.locales[0].language
            Text(stringResource(R.string.set_language), Modifier.weight(1f), color = Tone.Ink, fontSize = 16.sp)
            listOf("es" to "Español", "en" to "English").forEach { (code, name) ->
                Key(
                    {
                        if (code != current) {
                            model.update { copy(language = code) }
                            activity?.recreate()
                        }
                    },
                    label = name, color = if (code == current) Tone.KeyOn else Tone.Key,
                )
            }
        }
        Title(R.string.set_gestures)
        Text(stringResource(R.string.gestures_list), color = Tone.Soft, fontSize = 15.sp, lineHeight = 24.sp)
        Row(Modifier.fillMaxWidth().padding(vertical = 18.dp), Arrangement.SpaceBetween, Alignment.CenterVertically) {
            Key({ model.client.disconnect() }, label = stringResource(R.string.change_pc))
            var licenses by remember { mutableStateOf(false) }
            Key({ licenses = true }, label = "Orbe ${BuildConfig.VERSION_NAME} · ${stringResource(R.string.licenses)}", color = Color.Transparent, ink = Tone.Soft)
            if (licenses) Licenses { licenses = false }
        }
    }
}

/** Las licencias de lo que la app lleva dentro. Por párrafos: el texto entero de una vez se atasca en teléfonos modestos. */
@Composable
private fun Licenses(onClose: () -> Unit) {
    val resources = LocalResources.current
    val parts = remember { resources.openRawResource(R.raw.licencias).bufferedReader().use { it.readText() }.split(Regex("\\R\\s*\\R")) }
    AlertDialog(
        onDismissRequest = onClose, containerColor = Tone.Key, title = { Text(stringResource(R.string.licenses)) },
        text = { LazyColumn(verticalArrangement = Arrangement.spacedBy(10.dp)) { items(parts) { Text(it.trimIndent(), color = Tone.Soft, fontSize = 12.sp, lineHeight = 17.sp) } } },
        confirmButton = { TextButton(onClose) { Text(stringResource(R.string.close)) } },
    )
}

@Composable
private fun Title(name: Int) =
    Text(stringResource(name), Modifier.padding(top = 14.dp), color = Tone.Ink, fontSize = 18.sp, fontWeight = FontWeight.SemiBold)

@Composable
private fun Range(name: String, value: Float, range: ClosedFloatingPointRange<Float>, onChange: (Float) -> Unit) =
    Column(Modifier.padding(top = 8.dp)) {
        Text(name, color = Tone.Ink, fontSize = 16.sp)
        Slider(value, onChange, Modifier.semantics { contentDescription = name }, valueRange = range)
    }

@Composable
internal fun Toggle(name: String, on: Boolean, onChange: (Boolean) -> Unit) = Row(
    Modifier.fillMaxWidth().heightIn(min = 56.dp).toggleable(on, role = Role.Switch, onValueChange = onChange),
    Arrangement.spacedBy(12.dp), Alignment.CenterVertically,
) {
    Text(name, Modifier.weight(1f), color = Tone.Ink, fontSize = 16.sp)
    Switch(on, null)
}
