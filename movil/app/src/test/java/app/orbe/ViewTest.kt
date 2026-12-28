package app.orbe

import app.orbe.input.Finger
import app.orbe.input.ScreenGestures
import app.orbe.input.ScreenOutput
import app.orbe.net.Denied
import app.orbe.net.ViewError
import app.orbe.net.ViewLink
import app.orbe.net.ViewListener
import app.orbe.net.ViewSize
import app.orbe.view.H264Header
import app.orbe.view.Viewport
import org.json.JSONObject
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.EOFException
import java.nio.ByteBuffer

class ViewTest {
    // --- La conexión ---

    private fun frame(type: Int, body: ByteArray) = ByteBuffer.allocate(5 + body.size).putInt(body.size + 1).put(type.toByte()).put(body).array()
    private fun json(text: String) = frame(1, text.toByteArray())

    private class Notes : ViewListener {
        val log = ArrayList<String>()
        override fun onSize(size: ViewSize) { log += "size ${size.screen} ${size.width}x${size.height} de ${size.screenWidth}x${size.screenHeight}" }
        override fun onVideo(data: ByteArray, offset: Int, length: Int, whole: Boolean) { log += "video $length ${data[offset]} $whole" }
        override fun onPointer(visible: Boolean, x: Int, y: Int) { log += "puntero $visible $x $y" }
        override fun onCursor(width: Int, height: Int, pixels: ByteBuffer) { log += "dibujo ${width}x$height ${pixels.remaining()}" }
        override fun onWaiting() { log += "espera" }
    }

    private fun sent(out: ByteArrayOutputStream): List<JSONObject> {
        val b = ByteBuffer.wrap(out.toByteArray())
        val list = ArrayList<JSONObject>()
        while (b.hasRemaining()) {
            val body = ByteArray(b.getInt() - 1)
            b.get()
            b.get(body)
            list += JSONObject(String(body))
        }
        return list
    }

    @Test fun `la imagen llega y se contesta cada una`() {
        val size = """{"t":"size","d":"main","w":1920,"h":1080,"pw":2560,"ph":1440}"""
        val big = ByteArray(300_000) { 7 }.also { it[0] = 1 } // Más grande que el búfer de partida.
        val pointer = ByteBuffer.allocate(9).put(1).putInt(-3).putInt(700).array()
        val cursor = ByteBuffer.allocate(4 + 2 * 3 * 4).putShort(2).putShort(3).array()
        val input = json("""{"t":"view","v":1}""") + json(size) + frame(3, big) + frame(3, byteArrayOf(0, 9)) + frame(4, pointer) + frame(5, cursor) +
            frame(99, byteArrayOf(1)) + json("""{"t":"wait"}""") + json(size) + frame(3, big)
        val out = ByteArrayOutputStream()
        val notes = Notes()
        val link = ViewLink(ByteArrayInputStream(input), out) { 0 }
        link.greet("telefono", "clave", "main", 1920, 1080)
        assertThrows(EOFException::class.java) { link.run(notes) }
        assertEquals(
            listOf("size main 1920x1080 de 2560x1440", "video 299999 7 true", "video 1 9 false", "puntero true -3 700", "dibujo 2x3 24", "espera",
                "size main 1920x1080 de 2560x1440", "video 299999 7 true"), notes.log,
        )
        val messages = sent(out)
        assertEquals("view main 1920 1080", messages[0].run { "${getString("t")} ${getString("d")} ${getInt("w")} ${getInt("h")}" })
        assertEquals(listOf(1, 2, 1), messages.drop(1).map { it.getInt("n") }) // Al cambiar de tamaño se cuenta desde el principio.
    }

    @Test fun `con la pantalla quieta se sigue dando señales`() {
        val pointer = frame(4, ByteBuffer.allocate(9).array())
        val out = ByteArrayOutputStream()
        var now = 0L
        val link = ViewLink(ByteArrayInputStream(pointer + pointer + pointer), out) { now += 700; now }
        assertThrows(EOFException::class.java) { link.run(Notes()) }
        assertEquals(1, sent(out).size)
    }

    @Test fun `un rechazo y un PC que no puede`() {
        val locked = ViewLink(ByteArrayInputStream(json("""{"t":"denied","why":"locked"}""")), ByteArrayOutputStream())
        assertEquals("locked", assertThrows(Denied::class.java) { locked.greet("a", "b", null, 1, 1) }.why)
        val broken = ViewLink(ByteArrayInputStream(json("""{"t":"fail","why":"unsupported"}""")), ByteArrayOutputStream())
        assertEquals("unsupported", assertThrows(ViewError::class.java) { broken.run(Notes()) }.why)
    }

    @Test fun `la cabecera del video se separa en sus dos partes`() {
        val b = byteArrayOf(0, 0, 0, 1, 9, 16, 0, 0, 0, 1, 0x67, 1, 2, 0, 0, 0, 1, 0x68, 3, 0, 0, 1, 0x65, 7, 7)
        val header = H264Header.find(byteArrayOf(5) + b, 1, b.size)!!
        assertArrayEquals(byteArrayOf(0, 0, 0, 1, 0x67, 1, 2), header.sps)
        assertArrayEquals(byteArrayOf(0, 0, 0, 1, 0x68, 3), header.pps)
        assertNull(H264Header.find(byteArrayOf(0, 0, 0, 1, 0x65, 7, 7), 0, 7))
    }

    // --- Ampliar y mover ---

    private fun viewport() = Viewport().apply {
        view(1000f, 800f)
        picture(2000, 1000)
    }

    @Test fun `entera va centrada y cada punto corresponde`() {
        val v = viewport()
        assertEquals(0f, v.left, 0.01f)
        assertEquals(150f, v.top, 0.01f)
        assertEquals(0.5f to 0.5f, v.at(500f, 400f))
        assertEquals(0f to 1f, v.at(-20f, 790f)) // En lo negro, el borde más cercano.
        v.pan(50f, 50f) // Entera no se mueve.
        assertEquals(150f, v.top, 0.01f)
    }

    @Test fun `al ampliar no se mueve lo que hay bajo los dedos`() {
        val v = viewport()
        val before = v.at(300f, 400f)
        v.pinch(3f, 300f, 400f)
        val after = v.at(300f, 400f)
        assertEquals(before.first, after.first, 0.001f)
        assertEquals(before.second, after.second, 0.001f)
        v.pan(9999f, 9999f) // Nunca queda hueco al lado.
        assertEquals(0f, v.left, 0.01f)
        assertEquals(0f, v.top, 0.01f)
        v.pinch(0.01f, 0f, 0f)
        assertFalse(v.zoomed)
        v.pinch(99f, 0f, 0f)
        assertEquals(6f, v.zoom, 0.01f)
    }

    @Test fun `la vista ampliada va detras del puntero solo cuando se sale`() {
        val v = viewport()
        assertFalse(v.follow(1f, 1f, 0f, 0f))
        v.pinch(4f, 500f, 400f)
        assertFalse(v.follow(0.5f, 0.5f, 0.45f, 0.5f))
        assertTrue(v.follow(0.9f, 0.5f, 0.5f, 0.5f))
        assertEquals(750f, v.left + 0.9f * v.width, 1f)
        assertFalse(v.follow(0.89f, 0.5f, 0.9f, 0.5f))
    }

    @Test fun `cerca del borde la vista avanza lo mismo que el puntero y no salta`() {
        val v = viewport()
        v.pinch(4f, 500f, 400f) // Se ve de 0,375 a 0,625 a lo ancho.
        val left = v.left
        assertTrue(v.follow(0.605f, 0.5f, 0.6f, 0.5f))
        assertEquals(left - 0.005f * v.width, v.left, 0.5f)
        assertFalse(v.follow(0.6f, 0.5f, 0.605f, 0.5f)) // De vuelta, quieta.
        assertTrue(v.sees(0.6f, 0.5f))
        assertFalse(v.sees(0.9f, 0.5f))
    }

    @Test fun `de pie se empieza ampliada alrededor del puntero y se recuerda lo elegido`() {
        val v = Viewport().apply { view(1000f, 1500f); picture(1600, 900) }
        assertTrue(v.roomy)
        v.start(0f, 0.7f, 0.5f)
        assertEquals(2f, v.zoom, 0.01f)
        assertEquals(0.7f, v.at(500f, 750f).first, 0.001f)
        v.start(1f, 0.7f, 0.5f)
        assertFalse(v.zoomed)
        v.start(3f, 0f, 0f)
        assertEquals(3f, v.zoom, 0.01f)
        assertEquals(0f, v.left, 0.01f)
        v.view(2000f, 1000f) // Tumbado ya se ve grande: entera, se eligiera lo que se eligiera.
        assertFalse(v.roomy)
        v.start(3f, 0.5f, 0.5f)
        assertFalse(v.zoomed)
    }

    @Test fun `con el teclado abierto se ve a lo ancho lo que rodea al puntero`() {
        val v = Viewport().apply { view(2000f, 1000f); picture(2000, 1000) }
        for (height in listOf(900f, 550f, 400f, 250f)) { // El teclado sube poco a poco.
            v.view(2000f, height)
            v.strip(true, 0.5f, 0.9f)
        }
        assertEquals(2000f, v.width, 0.1f)
        assertEquals(0.9f, v.at(1000f, 125f).second, 0.03f)
        v.strip(true, 0.1f, 0.1f) // Mientras siga abierto no se vuelve a mover.
        assertEquals(0.9f, v.at(1000f, 125f).second, 0.03f)
        v.view(2000f, 1000f)
        v.strip(false, 0.5f, 0.9f)
        assertFalse(v.zoomed)
        v.view(1000f, 800f) // En vertical cabe entera de ancho: no hace falta.
        v.strip(true, 0.5f, 0.5f)
        assertFalse(v.zoomed)
    }

    // --- Los dedos ---

    private class Hands(override var zoomed: Boolean = false) : ScreenOutput {
        val log = ArrayList<String>()
        override fun click(button: String, x: Float, y: Float) { log += "clic $button ${x.toInt()},${y.toInt()}" }
        override fun held() { log += "mantiene" }
        override fun press(x: Float, y: Float) { log += "pulsa ${x.toInt()},${y.toInt()}" }
        override fun drag(x: Float, y: Float) { log += "arrastra ${x.toInt()},${y.toInt()}" }
        override fun release(x: Float, y: Float) { log += "suelta ${x.toInt()},${y.toInt()}" }
        override fun aim(x: Float, y: Float) { log += "apunta ${x.toInt()},${y.toInt()}" }
        override fun scroll(dx: Float, dy: Float) { log += "rueda ${dx.toInt()},${dy.toInt()}" }
        override fun pan(dx: Float, dy: Float) { log += "mueve ${dx.toInt()},${dy.toInt()}" }
        override fun pinch(factor: Float, x: Float, y: Float) { log += "amplia %.1f".format(java.util.Locale.ROOT, factor) }
    }

    private fun f(id: Int, x: Int, y: Int) = Finger(id, x.toFloat(), y.toFloat())

    @Test fun `un toque es un clic ahi y dos caen en el mismo punto`() {
        val h = Hands()
        val g = ScreenGestures(h)
        g.down(f(0, 100, 50), 0); g.up(0, 60)
        g.down(f(0, 112, 58), 200); g.up(0, 250)
        g.down(f(0, 118, 60), 400); g.up(0, 450) // El tercero ya es otro.
        assertEquals(listOf("clic l 100,50", "clic l 100,50", "clic l 118,60"), h.log)
    }

    @Test fun `mantener es clic derecho y mantener y mover arrastra`() {
        val h = Hands()
        val g = ScreenGestures(h)
        g.down(f(0, 10, 10), 0)
        assertEquals(380L, g.wakeAt)
        g.tick(380)
        g.up(0, 600)
        assertEquals(listOf("mantiene", "clic r 10,10"), h.log)
        h.log.clear()
        g.down(f(0, 10, 10), 1000)
        g.tick(1400)
        g.move(listOf(f(0, 12, 12)), 1410) // El temblor del dedo no arrastra.
        g.move(listOf(f(0, 40, 10)), 1420)
        g.down(f(1, 200, 200), 1430) // Otro dedo que se apoya no estorba.
        g.move(listOf(f(0, 60, 10), f(1, 200, 200)), 1440)
        g.up(1, 1450)
        g.up(0, 1500)
        assertEquals(listOf("mantiene", "pulsa 10,10", "arrastra 40,10", "arrastra 60,10", "suelta 60,10"), h.log)
    }

    @Test fun `un dedo desplaza y, con la imagen ampliada, la mueve`() {
        val h = Hands()
        val g = ScreenGestures(h)
        fun swipe() {
            g.down(f(0, 100, 100), 0)
            g.move(listOf(f(0, 100, 90)), 20)
            g.move(listOf(f(0, 100, 70)), 40)
            assertEquals(!h.zoomed, g.up(0, 50))
        }
        swipe()
        assertEquals(listOf("apunta 100,100", "rueda 0,-20"), h.log)
        h.log.clear()
        h.zoomed = true
        swipe()
        assertEquals(listOf("mueve 0,-10", "mueve 0,-20"), h.log)
    }

    @Test fun `dos dedos amplian o desplazan y un toque de dos es clic derecho`() {
        val h = Hands(zoomed = true)
        val g = ScreenGestures(h)
        g.down(f(0, 100, 100), 0); g.down(f(1, 200, 100), 10)
        g.move(listOf(f(0, 90, 100), f(1, 210, 100)), 30)
        g.move(listOf(f(0, 60, 100), f(1, 240, 100)), 50)
        g.up(0, 60); g.move(listOf(f(1, 400, 100)), 70); g.up(1, 80)
        assertEquals(listOf("mueve 0,0", "amplia 1.5"), h.log)
        h.log.clear()
        g.down(f(0, 100, 100), 1000); g.down(f(1, 200, 100), 1010)
        g.move(listOf(f(0, 100, 88), f(1, 200, 88)), 1030)
        g.move(listOf(f(0, 100, 70), f(1, 200, 70)), 1050)
        g.up(0, 1060); g.up(1, 1070)
        assertEquals(listOf("apunta 150,100", "rueda 0,-18"), h.log)
        h.log.clear()
        g.down(f(0, 100, 100), 2000); g.down(f(1, 200, 100), 2010); g.up(1, 2100); g.up(0, 2110)
        assertEquals(listOf("clic r 100,100"), h.log)
    }

    @Test fun `si Android corta el gesto nada queda pulsado`() {
        val h = Hands()
        val g = ScreenGestures(h)
        g.down(f(0, 10, 10), 0); g.tick(400); g.move(listOf(f(0, 50, 10)), 420)
        g.cancel()
        assertEquals("suelta 50,10", h.log.last())
        g.down(f(0, 10, 10), 1000); g.cancel()
        assertEquals("suelta 50,10", h.log.last())
    }
}
