package app.orbe.net

import android.content.Context
import org.json.JSONObject
import java.io.Closeable
import java.io.DataInputStream
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.net.Socket
import java.nio.ByteBuffer

/** Un archivo o una carpeta del PC. [modified] en milisegundos. */
data class PcItem(val name: String, val folder: Boolean, val size: Long, val modified: Long)

/** Una carpeta conocida: "desktop", "downloads", "documents", "pictures", "videos" o "music". */
data class PcPlace(val kind: String, val path: String)

/** [size] 0: el PC no llegó a saberlo (un disco dormido o una unidad de red apagada). */
data class PcDrive(val path: String, val label: String, val size: Long, val free: Long)
data class Roots(val places: List<PcPlace>, val drives: List<PcDrive>)

/** [cut]: había demasiados y faltan. */
data class Listing(val items: List<PcItem>, val cut: Boolean)

/** Algo no se pudo hacer, y repetirlo no lo arregla. [why]: "access", "missing", "busy", "full"… */
class FileError(val why: String) : IOException(why)

/**
 * Conexión solo para archivos. Va aparte de la de las órdenes: así una copia grande no hace esperar a un clic.
 * Todo lo de aquí bloquea: nunca en el hilo de la pantalla.
 */
class FileLink(input: InputStream, private val output: OutputStream, private val onClose: () -> Unit = {}, private val onAbort: () -> Unit = {}) : Closeable {
    private val input = DataInputStream(input.buffered())
    private val frame by lazy { ByteArray(HEADER + CHUNK) } // Solo hace falta para copiar.

    fun greet(device: String, secret: String) {
        send(JSONObject().put("t", "files").put("v", 1).put("id", device).put("secret", secret))
        val reply = receive()
        if (reply.optString("t") == "files") return
        val why = reply.optString("why")
        throw if (why == "locked") FileError(why) else Denied(why)
    }

    fun roots(): Roots {
        send(JSONObject().put("t", "roots"))
        val m = expect("roots")
        return Roots(
            m.getJSONArray("places").let { list -> List(list.length()) { i -> list.getJSONObject(i).run { PcPlace(getString("k"), getString("path")) } } },
            m.getJSONArray("drives").let { list ->
                List(list.length()) { i -> list.getJSONObject(i).run { PcDrive(getString("path"), optString("n"), optLong("s"), optLong("f")) } }
            },
        )
    }

    fun list(path: String): Listing {
        send(JSONObject().put("t", "list").put("path", path))
        val items = ArrayList<PcItem>()
        while (true) {
            val m = expect("list")
            val page = m.getJSONArray("items")
            for (i in 0 until page.length()) {
                val o = page.getJSONObject(i)
                items += PcItem(o.getString("n"), o.has("d"), o.optLong("s"), o.optLong("m"))
            }
            if (!m.has("more")) return Listing(items, m.has("cut"))
        }
    }

    /** Lo abre en el PC con su programa de siempre. */
    fun open(path: String) {
        send(JSONObject().put("t", "open").put("path", path))
        expect("done")
    }

    /** Recibe un archivo a partir de [from]. [begin] conoce primero el tamaño y la fecha; [sink] recibe cada trozo. */
    fun get(path: String, from: Long, begin: (size: Long, modified: Long) -> Unit, sink: (bytes: ByteArray, offset: Int, length: Int) -> Unit) {
        send(JSONObject().put("t", "get").put("path", path).put("from", from))
        val file = expect("file")
        val size = file.getLong("s")
        begin(size, file.optLong("m"))
        var left = size - from
        while (left > 0) {
            val length = input.readInt() - 1
            val type = input.readByte()
            if (type != DATA) throw FileError(JSONObject(String(body(length))).optString("why"))
            if (length !in 1..CHUNK || length > left) throw IOException("Trozo inesperado")
            input.readFully(frame, HEADER, length)
            sink(frame, HEADER, length)
            left -= length
        }
    }

    /** Manda un archivo a [folder] (vacía: Descargas) y devuelve el nombre con el que quedó. [size] negativo: no se sabe. */
    fun put(folder: String, name: String, size: Long, modified: Long, source: InputStream, onSent: (Int) -> Unit): String {
        send(JSONObject().put("t", "put").put("path", folder).put("name", name).put("s", size).put("m", modified))
        expect("go")
        try {
            while (true) {
                var length = 0
                while (length < CHUNK) {
                    val n = try { source.read(frame, HEADER + length, CHUNK - length) } catch (_: IOException) { throw FileError("phone") }
                    if (n < 0) break
                    length += n
                }
                ByteBuffer.wrap(frame).putInt(length + 1).put(DATA)
                output.write(frame, 0, HEADER + length)
                if (length == 0) break // Un trozo vacío: ya está todo.
                onSent(length)
            }
            output.flush()
        } catch (e: FileError) {
            throw e
        } catch (e: IOException) {
            // Si el PC cortó por algo suyo, antes dijo qué.
            throw runCatching { receive() }.getOrNull()?.takeIf { it.optString("t") == "error" }?.let { FileError(it.optString("why")) } ?: e
        }
        return expect("done").optString("name")
    }

    private fun send(message: JSONObject) {
        val body = message.toString().toByteArray()
        output.write(ByteBuffer.allocate(HEADER + body.size).putInt(body.size + 1).put(JSON).put(body).array())
        output.flush()
    }

    private fun expect(type: String): JSONObject {
        val m = receive()
        if (m.optString("t") == "error") throw FileError(m.optString("why"))
        if (m.optString("t") != type) throw IOException("Respuesta inesperada")
        return m
    }

    private fun receive(): JSONObject {
        while (true) {
            val length = input.readInt() - 1
            val type = input.readByte()
            val body = body(length)
            if (type == JSON) return JSONObject(String(body))
        }
    }

    private fun body(length: Int): ByteArray {
        if (length !in 0..MAX_FRAME) throw IOException("Mensaje demasiado grande")
        return ByteArray(length).also(input::readFully)
    }

    override fun close() = onClose()

    /** Corta en seco, también si otro hilo está esperando dentro. Se puede llamar desde cualquiera. */
    fun abort() = onAbort()

    companion object {
        const val CHUNK = 64 * 1024
        private const val HEADER = 5
        private const val JSON: Byte = 1
        private const val DATA: Byte = 2
        private const val MAX_FRAME = 1 shl 20
    }
}

/** Abre conexiones de archivos con un PC ya emparejado. */
class FileLinks(context: Context) {
    private val network = LocalNetwork(context)
    private val store = PcStore(context)

    fun open(pc: Pc): FileLink = try {
        dial(pc, pc.hosts.first(), pc.port)
    } catch (e: IOException) {
        if (e is Denied || e is IdentityMismatch) throw e
        val (host, port) = network.find(pc.id, pc.port) ?: throw e // El router pudo darle otra dirección a media copia.
        dial(pc, host, port)
    }

    private fun dial(pc: Pc, host: String, port: Int): FileLink {
        var raw: Socket? = null
        val socket = network.connect(host, port, pc.fingerprint, 3000) {
            if (raw == null) raw = it
            // Prioridad "de fondo": en el Wi-Fi, el movimiento del puntero pasa delante de los archivos.
            runCatching { it.trafficClass = 0x20 }
        }
        val abort = { runCatching { raw?.close() }; Unit } // Cerrar TLS espera a que acabe la escritura en curso; esto, no.
        try {
            val link = FileLink(socket.inputStream, socket.outputStream, { runCatching { socket.close() } }, abort)
            link.greet(store.deviceId, pc.secret)
            socket.soTimeout = 35_000 // Un disco dormido tarda varios segundos en arrancar.
            return link
        } catch (e: Exception) {
            abort()
            throw e as? IOException ?: IOException(e)
        }
    }
}
