package app.orbe.net

import android.content.Context
import android.net.ConnectivityManager
import android.net.Network
import android.net.NetworkCapabilities
import android.util.Base64
import java.io.IOException
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.Inet4Address
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.Socket
import java.net.SocketTimeoutException
import java.nio.ByteBuffer
import java.security.MessageDigest
import java.security.SecureRandom
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import javax.net.ssl.SSLContext
import javax.net.ssl.SSLSocket
import javax.net.ssl.X509TrustManager

/** El PC que respondió no tiene el certificado que vimos en el QR. */
class IdentityMismatch : IOException()

fun ByteArray.base64(): String = Base64.encodeToString(this, Base64.URL_SAFE or Base64.NO_PADDING or Base64.NO_WRAP)
fun String.unbase64(): ByteArray = Base64.decode(this, Base64.URL_SAFE or Base64.NO_PADDING or Base64.NO_WRAP)

/** Conexiones por la red local, aunque el teléfono prefiera los datos móviles. */
class LocalNetwork(context: Context) {
    private val manager = context.getSystemService(Context.CONNECTIVITY_SERVICE) as ConnectivityManager

    @Suppress("DEPRECATION")
    private fun wifi(): Network? = manager.allNetworks.firstOrNull {
        val c = manager.getNetworkCapabilities(it) ?: return@firstOrNull false
        !c.hasTransport(NetworkCapabilities.TRANSPORT_VPN) &&
            (c.hasTransport(NetworkCapabilities.TRANSPORT_WIFI) || c.hasTransport(NetworkCapabilities.TRANSPORT_ETHERNET))
    }

    /** TLS que solo acepta el certificado con esa huella: nadie en la red puede hacerse pasar por el PC. */
    fun connect(host: String, port: Int, fingerprint: String, timeoutMs: Int, onCreated: (Socket) -> Unit): SSLSocket {
        val raw = Socket()
        onCreated(raw)
        try {
            runCatching { wifi()?.bindSocket(raw) }
            raw.tcpNoDelay = true
            raw.connect(InetSocketAddress(host, port), timeoutMs)
            raw.soTimeout = 6000
            val pin = PinnedCertificate(fingerprint)
            val tls = SSLContext.getInstance("TLS").apply { init(null, arrayOf(pin), null) }
                .socketFactory.createSocket(raw, host, port, true) as SSLSocket
            onCreated(tls)
            try {
                tls.startHandshake()
            } catch (e: IOException) {
                throw if (pin.rejected) IdentityMismatch() else e
            }
            return tls
        } catch (e: Exception) {
            raw.close()
            throw e as? IOException ?: IOException(e)
        }
    }

    fun datagramSocket() = DatagramSocket().also { s ->
        runCatching { wifi()?.bindSocket(s) }
        runCatching { s.trafficClass = 0xB8 } // Prioridad de tiempo real en los routers que la respetan.
    }

    /** Pregunta a la red dónde está un PC conocido cuya dirección cambió. */
    fun find(pcId: String, port: Int): Pair<String, Int>? {
        val id = runCatching { pcId.unbase64() }.getOrNull()?.takeIf { it.size == 16 } ?: return null
        val nonce = ByteArray(8).also(SecureRandom()::nextBytes)
        val ask = ByteBuffer.allocate(28).put('O'.code.toByte()).put('R'.code.toByte()).put(1).put(PointerPacket.TYPE_FIND)
            .put(id).put(nonce).array()
        return datagramSocket().use { socket ->
            socket.broadcast = true
            socket.soTimeout = 350
            repeat(4) {
                broadcastAddresses().forEach { runCatching { socket.send(DatagramPacket(ask, ask.size, it, port)) } }
                try {
                    while (true) {
                        val reply = DatagramPacket(ByteArray(64), 64)
                        socket.receive(reply)
                        val b = reply.data
                        val same = reply.length == 30 && b[3] == PointerPacket.TYPE_FOUND && (4 until 28).all { i -> b[i] == ask[i] }
                        val host = reply.address.hostAddress
                        if (same && host != null) return host to ByteBuffer.wrap(b, 28, 2).short.toInt().and(0xFFFF)
                    }
                } catch (_: SocketTimeoutException) {
                }
            }
            null
        }
    }

    /** Paquete mágico de Wake-on-LAN: lo escucha la tarjeta de red del PC aunque esté apagado o suspendido. */
    fun wake(mac: String, broadcast: String?) {
        val packet = magicPacket(mac) ?: return
        val targets = (listOfNotNull(broadcast?.let { runCatching { InetAddress.getByName(it) }.getOrNull() }) + broadcastAddresses()).distinct()
        datagramSocket().use { socket ->
            socket.broadcast = true
            repeat(3) {
                targets.forEach { to -> intArrayOf(9, 7).forEach { port -> runCatching { socket.send(DatagramPacket(packet, packet.size, to, port)) } } }
                Thread.sleep(150)
            }
        }
    }

    private fun broadcastAddresses(): List<InetAddress> {
        val local = wifi()?.let(manager::getLinkProperties)?.linkAddresses.orEmpty().mapNotNull { link ->
            val address = link.address as? Inet4Address ?: return@mapNotNull null
            val bits = ByteBuffer.wrap(address.address).int
            val host = if (link.prefixLength >= 32) 0 else -1 ushr link.prefixLength
            InetAddress.getByAddress(ByteBuffer.allocate(4).putInt(bits or host).array())
        }
        return local + InetAddress.getByAddress(byteArrayOf(-1, -1, -1, -1))
    }
}

private class PinnedCertificate(private val fingerprint: String) : X509TrustManager {
    @Volatile var rejected = false
        private set

    override fun checkServerTrusted(chain: Array<out X509Certificate>, authType: String) {
        val actual = MessageDigest.getInstance("SHA-256").digest(chain[0].encoded)
        if (!MessageDigest.isEqual(actual, fingerprint.unbase64())) {
            rejected = true
            throw CertificateException("Huella distinta")
        }
    }

    override fun checkClientTrusted(chain: Array<out X509Certificate>, authType: String) = throw CertificateException()
    override fun getAcceptedIssuers(): Array<X509Certificate> = emptyArray()
}

/** Seis bytes 0xFF y la dirección física repetida 16 veces. */
fun magicPacket(mac: String): ByteArray? {
    val hex = mac.filter(Char::isLetterOrDigit)
    if (hex.length != 12 || !hex.all { it.isDigit() || it.lowercaseChar() in 'a'..'f' }) return null
    val bytes = hex.chunked(2).map { it.toInt(16).toByte() }
    return ByteArray(6) { -1 } + (1..16).flatMap { bytes }.toByteArray()
}
