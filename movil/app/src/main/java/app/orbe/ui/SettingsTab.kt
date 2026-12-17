package app.orbe.ui

import androidx.activity.compose.LocalActivity
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Slider
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import app.orbe.BuildConfig
import app.orbe.MainViewModel
import app.orbe.R
import app.orbe.net.Pc

@Composable
fun SettingsTab(model: MainViewModel, pc: Pc) {
    val s by model.settings.collectAsStateWithLifecycle()
    val screens by model.client.screens.collectAsStateWithLifecycle()
    val latency by model.client.latency.collectAsStateWithLifecycle()
    var picking by remember { mutableStateOf(false) }

    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState()).padding(horizontal = 4.dp), Arrangement.spacedBy(6.dp)) {
        latency?.let { Text(stringResource(R.string.latency, it), color = Tone.Good, fontSize = 14.sp) }
        Range(stringResource(R.string.set_speed), s.speed, 0.4f..3f) { model.update { copy(speed = it) } }
        Range(stringResource(R.string.set_scroll), s.scroll, 0.3f..3f) { model.update { copy(scroll = it) } }
        Toggle(stringResource(R.string.set_natural), s.natural) { model.update { copy(natural = it) } }
        Toggle(stringResource(R.string.set_buttons), s.clickButtons) { model.update { copy(clickButtons = it) } }
        Toggle(stringResource(R.string.set_vibrate), s.vibrate) { model.update { copy(vibrate = it) } }
        Toggle(stringResource(R.string.set_awake), s.awake) { model.update { copy(awake = it) } }
        if (screens.size > 1) Row(Modifier.fillMaxWidth().heightIn(min = 56.dp), Arrangement.spacedBy(12.dp), Alignment.CenterVertically) {
            Text(stringResource(R.string.set_tv), Modifier.weight(1f), color = Tone.Ink, fontSize = 16.sp)
            Key({ picking = true }, label = (screens.find { it.id == pc.tv } ?: screens.find { it.tv })?.name ?: stringResource(R.string.pick_tv))
        }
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
        Text(
            stringResource(R.string.set_gestures), Modifier.padding(top = 14.dp), color = Tone.Ink, fontSize = 18.sp, fontWeight = FontWeight.SemiBold,
        )
        Text(stringResource(R.string.gestures_list), color = Tone.Soft, fontSize = 15.sp, lineHeight = 24.sp)
        Row(Modifier.fillMaxWidth().padding(vertical = 18.dp), Arrangement.SpaceBetween, Alignment.CenterVertically) {
            Key({ model.client.disconnect() }, label = stringResource(R.string.change_pc))
            Text("Orbe ${BuildConfig.VERSION_NAME}", color = Tone.Soft, fontSize = 13.sp)
        }
    }
    if (picking) TvPicker(screens, { picking = false }) {
        picking = false
        model.client.setTv(it.id)
    }
}

@Composable
private fun Range(name: String, value: Float, range: ClosedFloatingPointRange<Float>, onChange: (Float) -> Unit) =
    Column(Modifier.padding(top = 8.dp)) {
        Text(name, color = Tone.Ink, fontSize = 16.sp)
        Slider(value, onChange, Modifier.semantics { contentDescription = name }, valueRange = range)
    }

@Composable
private fun Toggle(name: String, on: Boolean, onChange: (Boolean) -> Unit) = Row(
    Modifier.fillMaxWidth().heightIn(min = 56.dp).toggleable(on, role = Role.Switch, onValueChange = onChange),
    Arrangement.spacedBy(12.dp), Alignment.CenterVertically,
) {
    Text(name, Modifier.weight(1f), color = Tone.Ink, fontSize = 16.sp)
    Switch(on, null)
}
