package app.orbe.net

import android.os.Process
import android.util.Log
import app.orbe.BuildConfig
import org.json.JSONObject
import java.io.IOException
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
import java.util.concurrent.locks.ReentrantLock
import kotlin.concurrent.thread
import kotlin.concurrent.withLock

/**
 * Manda el movimiento del puntero. Los dedos solo suman a un total; este hilo envía el último total
 * disponible, así que una red lenta junta pasos en vez de acumular retraso.
 */
class PointerStream(
    private val socket: DatagramSocket, private val address: InetAddress, private val port: Int,
    private val packet: PointerPacket, private val fallback: (JSONObject) -> Unit,
) {
    private val lock = ReentrantLock()
    private val changed = lock.newCondition()
    private var seq = 0L
    private var x = 0
    private var y = 0
    private var wheelX = 0
    private var wheelY = 0
    private var restX = 0f
    private var restY = 0f
    private var restWheelX = 0f
    private var restWheelY = 0f
    private var dirty = true // El primer paquete, sin movimiento, comprueba si el UDP llega.
    private var closed = false

    /** Mientras el PC no confirme que recibe UDP, el movimiento va también por la conexión principal. */
    @Volatile var udpWorks = false
        set(value) {
            if (BuildConfig.DEBUG && field != value) Log.d("Orbe", "UDP ${if (value) "activo" else "sin respuesta"}")
            field = value
        }
    @Volatile var lastSent = 0L
        private set

    private val thread = thread(name = "Orbe puntero", isDaemon = true) { run() }

    /** [dx] y [dy] en píxeles lógicos del PC. */
    fun move(dx: Float, dy: Float) = lock.withLock {
        restX += dx * UNITS
        restY += dy * UNITS
        val ix = restX.toInt()
        val iy = restY.toInt()
        restX -= ix
        restY -= iy
        if (ix != 0 || iy != 0) {
            x += ix
            y += iy
            wake()
        }
    }

    /** 120 equivale a un paso de rueda. */
    fun wheel(dx: Float, dy: Float) = lock.withLock {
        restWheelX += dx
        restWheelY += dy
        val ix = restWheelX.toInt()
        val iy = restWheelY.toInt()
        restWheelX -= ix
        restWheelY -= iy
        if (ix != 0 || iy != 0) {
            wheelX += ix
            wheelY += iy
            wake()
        }
    }

    /** Añade a un mensaje el total actual, para que un clic nunca se adelante al movimiento. */
    fun stamp(message: JSONObject): JSONObject = lock.withLock { totals(message, ++seq) }

    fun probe() = lock.withLock { wake() }

    fun close() {
        lock.withLock {
            closed = true
            changed.signalAll()
        }
        socket.close()
    }

    private fun wake() {
        dirty = true
        changed.signal()
    }

    private fun totals(m: JSONObject, s: Long) = m.put("s", s).put("x", x).put("y", y).put("wx", wheelX).put("wy", wheelY)

    private fun run() {
        runCatching { Process.setThreadPriority(Process.THREAD_PRIORITY_URGENT_DISPLAY) }
        var repeats = 0
        while (true) {
            var tcp: JSONObject? = null
            val bytes = lock.withLock {
                while (!dirty && !closed) {
                    if (repeats == 0) changed.await()
                    // Al parar el dedo se repite el último total: si justo ese paquete se perdió, el puntero llega igual.
                    else if (changed.awaitNanos(REPEAT_NANOS) <= 0) {
                        repeats--
                        break
                    }
                }
                if (closed) return
                if (dirty) repeats = 2
                dirty = false
                val s = ++seq
                lastSent = s
                if (!udpWorks) tcp = totals(JSONObject().put("t", "ptr"), s)
                packet.seal(s, x, y, wheelX, wheelY)
            }
            movedAt = System.nanoTime()
            try {
                socket.send(DatagramPacket(bytes, bytes.size, address, port))
            } catch (_: IOException) {
                udpWorks = false // Red cambiando: sigue por la conexión principal.
            }
            tcp?.let {
                fallback(it)
                Thread.sleep(8)
            }
        }
    }

    companion object {
        private const val UNITS = 64f
        private const val REPEAT_NANOS = 25_000_000L

        /** Última vez que se movió el puntero. Mientras se usa, las copias de archivos aflojan. */
        @Volatile var movedAt = 0L
            private set
    }
}
