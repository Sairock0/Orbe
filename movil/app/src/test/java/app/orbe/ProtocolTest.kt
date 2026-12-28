package app.orbe

import app.orbe.net.PairingLink
import app.orbe.net.PointerPacket
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class ProtocolTest {
    private val good = "orbe://pair?v=1&id=AAAAAAAAAAAAAAAAAAAAAA&n=Mi%20PC&h=192.168.1.20,10.0.0.4&p=48620" +
        "&f=${"x".repeat(43)}&t=BBBBBBBBBBBBBBBBBBBBBB"

    @Test fun `lee el codigo del PC`() {
        val link = PairingLink.parse(good)!!
        assertEquals("Mi PC", link.name)
        assertEquals(listOf("192.168.1.20", "10.0.0.4"), link.hosts)
        assertEquals(48620, link.port)
    }

    @Test fun `rechaza codigos ajenos o incompletos`() {
        for (bad in listOf("https://example.com", "orbe://pair?", good.replace("&p=48620", ""), good.replace("48620", "0"),
            good.replace("xxx", ""), good.replace("&t=B", "&x=B"), good.replace("192.168.1.20,10.0.0.4", "evil.example"))) assertNull(bad, PairingLink.parse(bad))
    }

    /** El mismo vector está en las pruebas del PC: los dos lados cifran idéntico. */
    @Test fun `el paquete cifrado coincide con el del PC`() {
        val packet = PointerPacket(ByteArray(32) { it.toByte() }, 0x0102030405060708).seal(9, 640, -320, 0, 120)
        assertEquals(VECTOR, packet.joinToString("") { "%02x".format(it) })
    }

    private companion object {
        const val VECTOR = "4f520101010203040506070800000000000000093692bba6c13d204f8094c8e4b1e2bdd8be48b7095d1472baa2fd5a225bdca6ae"
    }
}
