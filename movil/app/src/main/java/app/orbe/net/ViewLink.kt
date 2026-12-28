package app.orbe.net

import org.json.JSONObject
import java.io.DataInputStream
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.nio.ByteBuffer

/** Lo que se va a ver: el monitor, el tamaño del vídeo y el del monitor en píxeles, que es en lo que se cuenta el puntero. */
data class ViewSize(val screen: String, val width: Int, val height: Int, val screenWidth: Int, val screenHeight: Int)

/** Lo que llega del PC. Se llama desde el hilo de la red. */
interface ViewListener {
    fun onSize(size: ViewSize)
    /** [data] se reutiliza: hay que usarlo antes de volver. [whole]: se entiende sin las anteriores. */
    fun onVideo(data: ByteArray, offset: Int, length: Int, whole: Boolean)
    /** Esquina de arriba a la izquierda del dibujo del puntero, en píxeles del monitor. */
    fun onPointer(visible: Boolean, x: Int, y: Int)
    /** Dibujo del puntero, en RGBA con la transparencia aplicada. */
    fun onCursor(width: Int, height: Int, pixels: ByteBuffer)
    /** Ahora Windows no deja mirar: un aviso de permisos o un cambio de resolución. */
    fun onWaiting()
}

/** El PC no puede enviar su pantalla. [why]: "unsupported" o "error". */
class ViewError(val why: String) : IOException(why)

/** Conexión por la que llega la pantalla del PC. Leer bloquea; las órdenes se pueden dar desde cualquier hilo menos el de la pantalla. */
class ViewLink(input: InputStream, private val output: OutputStream, private val clock: () -> Long = { System.nanoTime() / 1_000_000 }) {
    private val input = DataInputStream(input.buffered(64 * 1024))
    private var buffer = ByteArray(128 * 1024)
    private var received = 0L
    private var answeredAt = 0L

    fun greet(device: String, secret: String, screen: String?, maxWidth: Int, maxHeight: Int) {
        send(JSONObject().put("t", "view").put("v", 1).put("id", device).put("secret", secret).put("d", screen.orEmpty()).put("w", maxWidth).put("h", maxHeight))
        while (true) {
            val length = next()
            if (type != JSON) continue
            val reply = JSONObject(String(buffer, 0, length))
            if (reply.optString("t") == "view") return
            throw Denied(reply.optString("why"))
        }
    }

    /** Lee hasta que la conexión se corta. Lanza IOException al terminar. */
    fun run(listener: ViewListener) {
        while (true) {
            val length = next()
            when (type) {
                JSON -> {
                    val m = JSONObject(String(buffer, 0, length))
                    when (m.optString("t")) {
                        "size" -> {
                            received = 0 // El PC también empieza a contar.
                            listener.onSize(ViewSize(m.optString("d"), m.getInt("w"), m.getInt("h"), m.getInt("pw"), m.getInt("ph")))
                        }
                        "wait" -> listener.onWaiting()
                        "fail" -> throw ViewError(m.optString("why"))
                    }
                }
                VIDEO -> if (length > 1) {
                    listener.onVideo(buffer, 1, length - 1, buffer[0].toInt() != 0)
                    received++
                    answer()
                }
                POINTER -> if (length >= 9) ByteBuffer.wrap(buffer).let { listener.onPointer(it.get().toInt() != 0, it.getInt(), it.getInt()) }
                CURSOR -> if (length >= 4) {
                    val b = ByteBuffer.wrap(buffer, 0, length)
                    val width = b.getShort().toInt() and 0xFFFF
                    val height = b.getShort().toInt() and 0xFFFF
                    if (width in 1..512 && height in 1..512 && b.remaining() == width * height * 4) listener.onCursor(width, height, b.slice())
                }
            }
            // Con la pantalla quieta el PC manda algo cada par de segundos; contestarle le dice que seguimos aquí.
            if (clock() - answeredAt > 2000) answer()
        }
    }

    private fun answer() {
        answeredAt = clock()
        send(JSONObject().put("t", "got").put("n", received))
    }

    fun show(screen: String) = send(JSONObject().put("t", "show").put("d", screen))

    /** Pide una imagen completa: el descodificador empieza de cero. */
    fun whole() = send(JSONObject().put("t", "whole"))

    private var type: Byte = 0

    private fun next(): Int {
        val length = input.readInt() - 1
        if (length !in 0..MAX_FRAME) throw IOException("Mensaje demasiado grande")
        type = input.readByte()
        if (buffer.size < length) buffer = ByteArray(length * 5 / 4)
        input.readFully(buffer, 0, length)
        return length
    }

    @Synchronized
    private fun send(message: JSONObject) {
        val body = message.toString().toByteArray()
        output.write(ByteBuffer.allocate(5 + body.size).putInt(body.size + 1).put(JSON).put(body).array())
        output.flush()
    }

    private companion object {
        const val JSON: Byte = 1
        const val VIDEO: Byte = 3
        const val POINTER: Byte = 4
        const val CURSOR: Byte = 5
        const val MAX_FRAME = 8 shl 20
    }
}
