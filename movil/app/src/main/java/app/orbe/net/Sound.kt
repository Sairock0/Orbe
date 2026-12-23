package app.orbe.net

import org.json.JSONObject

/** Una salida de sonido del PC. [device] distingue dos con el mismo nombre. [kind]: "screen", "headphones", "speakers" o "digital". */
data class Output(val id: String, val name: String, val device: String, val kind: String)

/** [now]: salida en uso. [level]: su volumen general, de 0 a 100. */
data class Sound(val outputs: List<Output>, val now: String?, val level: Int, val muted: Boolean) {

    /** Las salidas que son una tele. Windows llama igual al sonido por HDMI y al monitor. */
    fun isTv(output: Output, screens: List<Screen>) =
        output.kind == "screen" && screens.any { it.tv && it.name.equals(output.name, ignoreCase = true) }

    companion object {
        fun from(o: JSONObject): Sound {
            val list = o.getJSONArray("outputs")
            return Sound(
                (0 until list.length()).map { i -> list.getJSONObject(i).run { Output(getString("id"), optString("name"), optString("device"), optString("kind")) } },
                if (o.isNull("now")) null else o.getString("now"), o.optInt("level").coerceIn(0, 100), o.optBoolean("muted"),
            )
        }
    }
}
