package app.orbe.net

import org.json.JSONObject
import java.io.DataInputStream
import java.io.DataOutputStream
import java.io.IOException
import java.util.concurrent.LinkedBlockingQueue
import javax.net.ssl.SSLSocket
import kotlin.concurrent.thread

/**
 * Un monitor del PC, en píxeles. [placed]: se sabe dónde está puesto (PC desde 0.6.0).
 * [on]: encendido o apagado; null si el monitor no obedece al PC o es anterior a 0.8.0.
 */
data class Screen(
    val id: String, val name: String, val primary: Boolean, val tv: Boolean,
    val x: Int = 0, val y: Int = 0, val width: Int = 0, val height: Int = 0, val placed: Boolean = false, val on: Boolean? = null,
) {
    companion object {
        fun from(o: JSONObject) = Screen(
            o.getString("id"), o.getString("name"), o.optBoolean("primary"), o.optBoolean("tv"),
            o.optInt("x"), o.optInt("y"), o.optInt("w"), o.optInt("h"), o.has("x") && o.optInt("w") > 0 && o.optInt("h") > 0,
            if (o.isNull("on")) null else o.getBoolean("on"),
        )
    }
}

/** Cómo acabó una orden sobre una pantalla. [action]: "look", "on", "off", "enable" o "disable". */
data class ScreenReply(val action: String, val id: String, val done: Boolean) {
    companion object {
        fun from(o: JSONObject) = ScreenReply(o.optString("a"), o.optString("d"), o.optBoolean("ok"))
    }
}

/** A qué programa del PC se le cambió el volumen y cómo quedó. [name] null: no suena ninguno. */
data class ProgramVolume(val name: String?, val level: Int, val muted: Boolean) {
    companion object {
        fun from(o: JSONObject) = ProgramVolume(if (o.isNull("name")) null else o.optString("name").ifBlank { null }, o.optInt("level").coerceIn(0, 100), o.optBoolean("muted"))
    }
}

/**
 * El reproductor que se maneja en el PC. [app] vacío: ninguno conocido (se usan las teclas multimedia).
 * [can]: acciones que entiende ("play", "prev", "next", "back", "forward", "fullscreen", "subtitles", "audio", "episodes", "skip").
 */
data class Media(val app: String, val name: String, val can: Set<String>, val title: String?, val artist: String?)

/** El PC pide la contraseña de Windows. [canType]: se puede escribir desde aquí (Orbe instalado en el PC con esa opción, desde 0.9.0). */
data class PcLock(val on: Boolean, val canType: Boolean) {
    companion object {
        fun from(o: JSONObject) = PcLock(o.optBoolean("on"), o.optBoolean("type"))
    }
}

/** El PC rechazó la entrada. [why]: "token", "unknown", "version" o "locked". */
class Denied(val why: String) : IOException()

/** Conexión abierta con un PC. */
class Session(private val socket: SSLSocket, network: LocalNetwork, hello: (JSONObject) -> Unit, first: JSONObject) {
    private val input = DataInputStream(socket.inputStream.buffered())
    private val output = DataOutputStream(socket.outputStream)
    private val outbox = LinkedBlockingQueue<JSONObject>(512)
    private val pings = HashMap<Int, Long>()
    private var lastUdpSeen = 0L
    private var sentAtLastPong = 0L
    val pointer: PointerStream

    init {
        write(first)
        val reply = read()
        when (reply.optString("t")) {
            "hello" -> hello(reply)
            "denied" -> throw Denied(reply.optString("why"))
            else -> throw IOException("Respuesta inesperada")
        }
        val udp = reply.getJSONObject("udp")
        val packet = PointerPacket(udp.getString("key").unbase64(), udp.getString("sid").toULong(16).toLong())
        pointer = PointerStream(network.datagramSocket(), socket.inetAddress, socket.port, packet) { send(it) }
    }

    fun send(message: JSONObject) {
        outbox.offer(message)
    }

    /** Lee hasta que la conexión se corta. Lanza IOException al terminar. */
    fun run(onMessage: (JSONObject) -> Unit, onLatency: (Int) -> Unit) {
        socket.soTimeout = 7000
        val writer = thread(name = "Orbe envío", isDaemon = true) {
            try {
                while (true) write(outbox.take())
            } catch (_: IOException) {
                socket.closeQuietly()
            } catch (_: InterruptedException) {
            }
        }
        val pinger = thread(name = "Orbe pulso", isDaemon = true) {
            try {
                var n = 0
                while (true) {
                    synchronized(pings) { pings[++n] = System.nanoTime() }
                    send(JSONObject().put("t", "ping").put("n", n))
                    Thread.sleep(if (n < 4) 300 else 2000)
                }
            } catch (_: InterruptedException) {
            }
        }
        try {
            while (true) {
                val m = read()
                when (m.optString("t")) {
                    "pong" -> {
                        synchronized(pings) { pings.remove(m.getInt("n")) }?.let { onLatency(((System.nanoTime() - it) / 1_000_000).toInt()) }
                        checkUdp(m.optLong("u"))
                    }
                    "udpok" -> pointer.udpWorks = true
                    else -> onMessage(m)
                }
            }
        } finally {
            writer.interrupt()
            pinger.interrupt()
            close()
        }
    }

    // Si mandamos movimiento por UDP y el PC no ve nada nuevo, se vuelve a la conexión principal.
    private fun checkUdp(seen: Long) {
        if (seen > lastUdpSeen) pointer.udpWorks = true
        else if (sentAtLastPong > seen) pointer.udpWorks = false
        lastUdpSeen = seen
        sentAtLastPong = pointer.lastSent
    }

    fun close() {
        pointer.close()
        socket.closeQuietly()
    }

    private fun write(message: JSONObject) {
        val body = message.toString().toByteArray()
        val frame = java.nio.ByteBuffer.allocate(5 + body.size).putInt(body.size + 1).put(1).put(body).array()
        output.write(frame)
        output.flush()
    }

    private fun read(): JSONObject {
        while (true) {
            val length = input.readInt() - 1
            if (length !in 0..MAX_FRAME) throw IOException("Mensaje demasiado grande")
            val type = input.readByte()
            val body = ByteArray(length).also(input::readFully)
            if (type == 1.toByte()) return JSONObject(String(body))
        }
    }

    private fun SSLSocket.closeQuietly() {
        runCatching { close() }
    }

    private companion object {
        const val MAX_FRAME = 1 shl 20
    }
}
