package app.orbe.net

import android.content.Context
import java.io.Closeable
import java.io.IOException
import java.net.Socket
import javax.net.ssl.SSLSocket

/** Una conexión con el PC aparte de la de las órdenes: así ni un archivo enorme ni el vídeo hacen esperar a un clic. */
class SideLink(val socket: SSLSocket, private val raw: Socket?) : Closeable {
    override fun close() {
        runCatching { socket.close() }
    }

    /** Corta en seco, también si otro hilo está esperando dentro: cerrar TLS espera a que acabe la escritura en curso; esto, no. */
    fun abort() {
        runCatching { raw?.close() }
    }
}

/** Abre conexiones aparte con un PC ya emparejado. Todo lo de aquí bloquea: nunca en el hilo de la pantalla. */
class SideLinks(context: Context) {
    private val network = LocalNetwork(context)
    private val store = PcStore(context)
    val device: String get() = store.deviceId

    /** [greet] saluda y devuelve la conexión lista; si falla, se cierra. */
    fun <T> open(pc: Pc, trafficClass: Int, greet: (SideLink) -> T): T = try {
        dial(pc, pc.hosts.first(), pc.port, trafficClass, greet)
    } catch (e: IOException) {
        if (e is Denied || e is IdentityMismatch || e is FileError) throw e
        val (host, port) = network.find(pc.id, pc.port) ?: throw e // El router pudo darle otra dirección a mitad de camino.
        dial(pc, host, port, trafficClass, greet)
    }

    private fun <T> dial(pc: Pc, host: String, port: Int, trafficClass: Int, greet: (SideLink) -> T): T {
        var raw: Socket? = null
        val socket = network.connect(host, port, pc.fingerprint, 3000) {
            if (raw == null) raw = it
            runCatching { it.trafficClass = trafficClass }
        }
        val link = SideLink(socket, raw)
        try {
            return greet(link)
        } catch (e: Exception) {
            link.abort()
            throw e as? IOException ?: IOException(e)
        }
    }
}
