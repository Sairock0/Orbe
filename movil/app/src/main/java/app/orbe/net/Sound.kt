package app.orbe.net

import org.json.JSONObject

/** Una salida de sonido del PC. [device] distingue dos con el mismo nombre. [kind]: "screen", "headphones", "speakers" o "digital". */
data class Output(val id: String, val name: String, val device: String, val kind: String)

/** [now]: salida en uso. [level]: su volumen general, de 0 a 100. */
data class Sound(val outputs: List<Output>, val now: String?, val level: Int, val muted: Boolean) {

    /** La salida de una pantalla: Windows llama igual al sonido por HDMI y al monitor. */
    fun of(screen: Screen?) = outputs.find { it.kind == "screen" && it.name.equals(screen?.name, ignoreCase = true) }

    /**
     * A qué salida pasar para que el sonido acompañe al puntero, o null si no hay que cambiar nada.
     * Al ir a la TV, la suya; al volver, la de [before], pero solo si aún suena la TV: si se eligió otra a mano, se respeta.
     */
    fun follow(tv: Screen, toTv: Boolean, before: String?): String? {
        val its = of(tv)?.id ?: return null
        return if (toTv) its.takeIf { it != now } else before?.takeIf { now == its && it != its && outputs.any { o -> o.id == it } }
    }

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
