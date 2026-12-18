package app.orbe.ui

import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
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
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import app.orbe.MainViewModel
import app.orbe.R
import app.orbe.net.Failure
import app.orbe.net.Link
import app.orbe.net.Pc
import com.journeyapps.barcodescanner.ScanContract
import com.journeyapps.barcodescanner.ScanOptions

@Composable
fun OrbeApp(model: MainViewModel) {
    val link by model.client.link.collectAsStateWithLifecycle()
    val pending by model.pending.collectAsStateWithLifecycle()
    // Mientras se recupera la conexión se mantiene la misma pantalla, con un aviso.
    var lastOnline by remember { mutableStateOf<Pc?>(null) }
    val shown = when (val l = link) {
        is Link.Online -> l.pc
        is Link.Connecting -> if (l.again) lastOnline else null
        else -> null
    }
    if (shown != lastOnline) lastOnline = shown

    Box(Modifier.fillMaxSize().background(Tone.Back)) {
        if (shown != null) RemoteScreen(model, shown, reconnecting = link !is Link.Online) else HomeScreen(model, link)
    }

    pending?.let {
        Question(stringResource(R.string.pair_question, it.name), stringResource(R.string.pair_body), stringResource(R.string.connect)) { yes ->
            model.answerPending(yes)
        }
    }
}

@Composable
private fun HomeScreen(model: MainViewModel, link: Link) {
    val pcs by model.pcs.collectAsStateWithLifecycle()
    val badCode by model.badCode.collectAsStateWithLifecycle()
    var removing by remember { mutableStateOf<Pc?>(null) }
    val scanner = rememberLauncherForActivityResult(ScanContract()) { result -> result.contents?.let(model::scanned) }
    val prompt = stringResource(R.string.scan_prompt)
    val scan = {
        scanner.launch(ScanOptions().setDesiredBarcodeFormats(ScanOptions.QR_CODE).setPrompt(prompt).setBeepEnabled(false).setOrientationLocked(false))
    }

    Column(
        Modifier.fillMaxSize().safeDrawingPadding().verticalScroll(rememberScrollState()).padding(24.dp),
        horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.Center,
    ) {
        Column(Modifier.widthIn(max = 460.dp).fillMaxWidth()) {
            if (link is Link.Connecting) {
                Connecting(link.name, link.waking) { model.client.disconnect() }
            } else {
                if (pcs.isEmpty()) Welcome() else {
                    Title(stringResource(R.string.your_pcs))
                    Spacer(Modifier.height(16.dp))
                    pcs.forEach { pc ->
                        PcRow(pc, onOpen = { model.connect(pc) }, onWake = { model.wake(pc) }, onRemove = { removing = pc })
                        Spacer(Modifier.height(10.dp))
                    }
                }
                val error = if (link is Link.Failed) failureText(link) else if (badCode) stringResource(R.string.error_not_orbe) else null
                if (error != null) {
                    Spacer(Modifier.height(16.dp))
                    Text(error, color = Tone.Warn, fontSize = 15.sp, lineHeight = 21.sp)
                }
                Spacer(Modifier.height(24.dp))
                Key(
                    scan, Modifier.fillMaxWidth().height(54.dp), icon = R.drawable.ic_scan, label = stringResource(R.string.connect_pc),
                    color = Tone.Accent, ink = Tone.OnAccent,
                )
            }
        }
    }

    removing?.let { pc ->
        Question(stringResource(R.string.forget_question, pc.name), stringResource(R.string.forget_body), stringResource(R.string.forget)) { yes ->
            if (yes) model.forget(pc)
            removing = null
        }
    }
}

@Composable
private fun Welcome() {
    Icon(painterResource(R.drawable.icono_antiguo), null, Modifier.size(72.dp), tint = Color.Unspecified)
    Spacer(Modifier.height(24.dp))
    Title(stringResource(R.string.welcome_title))
    Spacer(Modifier.height(10.dp))
    Text(stringResource(R.string.welcome_body), color = Tone.Soft, fontSize = 16.sp, lineHeight = 23.sp)
}

@Composable
private fun failureText(link: Link.Failed) = when (link.why) {
    Failure.Unreachable -> stringResource(R.string.error_unreachable, link.name)
    Failure.Token -> stringResource(R.string.error_token)
    Failure.Removed -> stringResource(R.string.error_removed, link.name)
    Failure.Identity -> stringResource(R.string.error_identity, link.name)
    Failure.Version -> stringResource(R.string.error_version)
}

@Composable
private fun Connecting(name: String, waking: Boolean, onCancel: () -> Unit) {
    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(16.dp)) {
        CircularProgressIndicator(Modifier.size(28.dp), strokeWidth = 3.dp)
        Text(stringResource(if (waking) R.string.waking else R.string.connecting, name), color = Tone.Ink, fontSize = 18.sp)
    }
    if (waking) {
        Spacer(Modifier.height(12.dp))
        Text(stringResource(R.string.waking_body), color = Tone.Soft, fontSize = 15.sp, lineHeight = 21.sp)
    }
    Spacer(Modifier.height(24.dp))
    Key(onCancel, label = stringResource(R.string.cancel))
}

@Composable
private fun PcRow(pc: Pc, onOpen: () -> Unit, onWake: () -> Unit, onRemove: () -> Unit) {
    Row(
        Modifier.fillMaxWidth().clip(RoundedCornerShape(16.dp)).background(Tone.Key).clickable(onClick = onOpen)
            .padding(start = 16.dp, top = 6.dp, bottom = 6.dp, end = 6.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Icon(painterResource(R.drawable.ic_pc), null, tint = Tone.Accent)
        Text(
            pc.name, Modifier.weight(1f).padding(horizontal = 14.dp), color = Tone.Ink, fontSize = 17.sp,
            fontWeight = FontWeight.Medium, maxLines = 1, overflow = TextOverflow.Ellipsis,
        )
        // Solo si el PC nos dio su dirección física (Orbe 0.3 o posterior).
        if (pc.mac != null) Key(
            onWake, icon = R.drawable.ic_power, description = stringResource(R.string.wake, pc.name),
            color = Color.Transparent, ink = Tone.Accent, iconSize = 22.dp,
        )
        Key(
            onRemove, icon = R.drawable.ic_close, description = stringResource(R.string.forget_question, pc.name),
            color = Color.Transparent, ink = Tone.Soft, iconSize = 20.dp,
        )
    }
}

@Composable
private fun Title(text: String) = Text(text, color = Tone.Ink, fontSize = 26.sp, lineHeight = 32.sp, fontWeight = FontWeight.SemiBold)

@Composable
private fun Question(title: String, body: String, yes: String, onAnswer: (Boolean) -> Unit) = AlertDialog(
    onDismissRequest = { onAnswer(false) },
    title = { Text(title) }, text = { Text(body) }, containerColor = Tone.Key,
    confirmButton = { TextButton({ onAnswer(true) }) { Text(yes) } },
    dismissButton = { TextButton({ onAnswer(false) }) { Text(stringResource(R.string.cancel)) } },
)
