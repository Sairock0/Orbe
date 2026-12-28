package app.orbe

import android.content.Context
import android.content.res.Configuration
import androidx.core.content.edit
import java.util.Locale

data class Settings(
    val speed: Float = 1f, val scroll: Float = 1f, val natural: Boolean = true, val clickButtons: Boolean = false,
    val vibrate: Boolean = true, val awake: Boolean = true,
    /** Flechas y OK en Navegación, y los atajos de su fila (identificadores de Shortcut). */
    val arrows: Boolean = true, val shortcuts: Set<String> = setOf("nexttab", "closetab", "reload", "desktop", "tab"),
    /** Los botones de volumen del teléfono cambian el del PC. */
    val phoneVolume: Boolean = true,
    /** Cómo se ordenan las carpetas en Archivos (identificador de Order). */
    val fileOrder: String = "name",
    /** En Ver la pantalla: el clic va a donde se toca, en vez de usar la imagen como panel del ratón. */
    val tapClicks: Boolean = false,
    /** Cuánto se amplió la imagen de la pantalla la última vez; 0, nunca. */
    val viewZoom: Float = 0f,
    /** "es", "en" o vacío para seguir al teléfono. */
    val language: String = "",
)

/** El idioma elegido en Ajustes, o el del teléfono. */
fun Context.inChosenLanguage(): Context {
    val language = SettingsStore(this).load().language
    return if (language.isEmpty()) this
    else createConfigurationContext(Configuration(resources.configuration).apply { setLocale(Locale.forLanguageTag(language)) })
}

class SettingsStore(context: Context) {
    private val prefs = context.getSharedPreferences("ajustes", Context.MODE_PRIVATE)

    fun load() = Settings().let {
        Settings(
            prefs.getFloat("pointerSpeed", it.speed), prefs.getFloat("scroll", it.scroll), prefs.getBoolean("natural", it.natural),
            prefs.getBoolean("clickButtons", it.clickButtons), prefs.getBoolean("vibrate", it.vibrate), prefs.getBoolean("awake", it.awake),
            prefs.getBoolean("arrows", it.arrows), prefs.getStringSet("shortcuts", null)?.toSet() ?: it.shortcuts,
            prefs.getBoolean("phoneVolume", it.phoneVolume), prefs.getString("fileOrder", null) ?: it.fileOrder,
            prefs.getBoolean("tapClicks", it.tapClicks), prefs.getFloat("viewZoom", it.viewZoom),
            prefs.getString("language", null) ?: it.language,
        )
    }

    fun save(s: Settings) = prefs.edit {
        putFloat("pointerSpeed", s.speed).putFloat("scroll", s.scroll).putBoolean("natural", s.natural)
            .putBoolean("clickButtons", s.clickButtons).putBoolean("vibrate", s.vibrate).putBoolean("awake", s.awake).putString("language", s.language)
            .putBoolean("arrows", s.arrows).putStringSet("shortcuts", s.shortcuts).putBoolean("phoneVolume", s.phoneVolume)
            .putString("fileOrder", s.fileOrder).putBoolean("tapClicks", s.tapClicks).putFloat("viewZoom", s.viewZoom)
    }
}
