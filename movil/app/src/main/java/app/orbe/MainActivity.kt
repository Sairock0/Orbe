package app.orbe

import android.content.Context
import android.content.Intent
import android.content.res.Configuration
import android.os.Bundle
import android.view.KeyEvent
import android.view.WindowManager
import androidx.activity.ComponentActivity
import androidx.activity.SystemBarStyle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.viewModels
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import app.orbe.net.Link
import app.orbe.ui.OrbeApp
import app.orbe.ui.OrbeTheme
import java.util.Locale

class MainActivity : ComponentActivity() {
    private val model: MainViewModel by viewModels()

    override fun attachBaseContext(base: Context) {
        val language = SettingsStore(base).load().language
        super.attachBaseContext(
            if (language.isEmpty()) base
            else base.createConfigurationContext(Configuration(base.resources.configuration).apply { setLocale(Locale.forLanguageTag(language)) }),
        )
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val dark = SystemBarStyle.dark(android.graphics.Color.TRANSPARENT)
        enableEdgeToEdge(dark, dark)
        if (savedInstanceState == null) open(intent)
        setContent {
            val link by model.client.link.collectAsStateWithLifecycle()
            val settings by model.settings.collectAsStateWithLifecycle()
            val awake = settings.awake && link is Link.Online
            LaunchedEffect(awake) {
                if (awake) window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
                else window.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
            }
            OrbeTheme { OrbeApp(model) }
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        open(intent)
    }

    private fun open(intent: Intent?) {
        if (intent?.action == Intent.ACTION_VIEW) intent.dataString?.let(model::opened)
    }

    private var volumeAt = 0L

    /** Los botones de volumen del teléfono cambian el del PC, a un ritmo parecido al de mantener pulsada una tecla. */
    override fun dispatchKeyEvent(event: KeyEvent): Boolean {
        val action = when (event.keyCode) {
            KeyEvent.KEYCODE_VOLUME_UP -> "volup"
            KeyEvent.KEYCODE_VOLUME_DOWN -> "voldown"
            else -> return super.dispatchKeyEvent(event)
        }
        if (!model.settings.value.phoneVolume || model.client.link.value !is Link.Online) return super.dispatchKeyEvent(event)
        if (event.action == KeyEvent.ACTION_DOWN && (event.repeatCount == 0 || event.eventTime - volumeAt >= 90)) {
            volumeAt = event.eventTime
            model.client.volume(action)
        }
        return true
    }

    override fun onStart() {
        super.onStart()
        model.visible()
    }

    override fun onStop() {
        super.onStop()
        if (!isChangingConfigurations) model.hidden()
    }
}
