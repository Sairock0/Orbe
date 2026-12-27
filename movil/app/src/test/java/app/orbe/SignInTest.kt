package app.orbe

import app.orbe.net.FileError
import app.orbe.net.FileLink
import app.orbe.net.PcLock
import app.orbe.net.newerVersion
import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Test
import java.io.ByteArrayOutputStream
import java.nio.ByteBuffer

class SignInTest {
    @Test
    fun `sabe si el PC esta bloqueado y si se puede escribir la contrasena`() {
        assertEquals(PcLock(on = true, canType = true), PcLock.from(JSONObject("""{"on":true,"type":true}""")))
        assertEquals(PcLock(on = true, canType = false), PcLock.from(JSONObject("""{"t":"lock","on":true}""")))
    }

    @Test
    fun `una copia con el PC bloqueado dice por que no se puede`() {
        val body = """{"t":"denied","why":"locked"}""".toByteArray()
        val reply = ByteBuffer.allocate(5 + body.size).putInt(body.size + 1).put(1).put(body).array()
        val link = FileLink(reply.inputStream(), ByteArrayOutputStream())
        assertEquals("locked", assertThrows(FileError::class.java) { link.greet("telefono", "clave") }.why)
    }

    @Test
    fun `avisa solo de una version posterior`() {
        assertEquals("0.9.1", newerVersion("0.9.0", "0.9.0", "0.9.1"))
        assertEquals("0.10.0", newerVersion("0.9.9", "0.10.0", null)) // El PC ya se actualizó y el teléfono no.
        assertNull(newerVersion("0.9.1", "0.9.0", "0.9.1"))
        assertNull(newerVersion("0.9.1", "", "null", "1.x.0", "2.0"))
    }
}
