package app.orbe.net

import org.json.JSONObject

/**
 * Por dónde va el video del PC, en milisegundos. El PC solo avisa cuando algo cambia: entre avisos, el teléfono cuenta solo.
 * [id] dice de qué video es. [readAt]: reloj del teléfono al recibirlo.
 */
data class Progress(
    val id: Int, val position: Long, val duration: Long, val playing: Boolean, val rate: Double, val canSeek: Boolean, val readAt: Long,
) {
    fun at(now: Long): Long = (if (playing) position + ((now - readAt) * rate).toLong() else position).coerceIn(0, duration)

    /** Lo que falta para que el reloj de la pantalla marque otro segundo: antes no hay nada nuevo que dibujar. */
    fun untilNextSecond(now: Long): Long = ((1000 - at(now) % 1000) / rate.coerceIn(0.1, 10.0)).toLong() + 1

    companion object {
        /** Null si no hay nada que enseñar: el programa no lo dice o es un directo. */
        fun from(o: JSONObject, now: Long): Progress? {
            val duration = o.optLong("dur")
            if (duration <= 0) return null
            return Progress(o.optInt("n"), o.optLong("pos").coerceIn(0, duration), duration, o.optBoolean("playing"), o.optDouble("rate", 1.0), o.optBoolean("seek"), now)
        }

        /** "7:05" o "1:02:03". */
        fun clock(ms: Long): String {
            val s = ms.coerceAtLeast(0) / 1000
            fun two(n: Long) = n.toString().padStart(2, '0')
            return if (s >= 3600) "${s / 3600}:${two(s / 60 % 60)}:${two(s % 60)}" else "${s / 60}:${two(s % 60)}"
        }
    }
}
