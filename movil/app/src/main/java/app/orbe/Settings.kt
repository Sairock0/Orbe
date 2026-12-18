package app.orbe

import android.content.Context
import androidx.core.content.edit

data class Settings(
    val speed: Float = 1f, val scroll: Float = 1f, val natural: Boolean = true, val clickButtons: Boolean = false,
    val vibrate: Boolean = true, val awake: Boolean = true,
    /** "es", "en" o vacío para seguir al teléfono. */
    val language: String = "",
)

class SettingsStore(context: Context) {
    private val prefs = context.getSharedPreferences("ajustes", Context.MODE_PRIVATE)

    fun load() = Settings().let {
        Settings(
            prefs.getFloat("pointerSpeed", it.speed), prefs.getFloat("scroll", it.scroll), prefs.getBoolean("natural", it.natural),
            prefs.getBoolean("clickButtons", it.clickButtons), prefs.getBoolean("vibrate", it.vibrate), prefs.getBoolean("awake", it.awake),
            prefs.getString("language", null) ?: it.language,
        )
    }

    fun save(s: Settings) = prefs.edit {
        putFloat("pointerSpeed", s.speed).putFloat("scroll", s.scroll).putBoolean("natural", s.natural)
            .putBoolean("clickButtons", s.clickButtons).putBoolean("vibrate", s.vibrate).putBoolean("awake", s.awake).putString("language", s.language)
    }
}
