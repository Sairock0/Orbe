package app.orbe

import app.orbe.input.Finger
import app.orbe.input.GestureEngine
import app.orbe.input.PadOutput
import app.orbe.input.Swipe
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class GestureEngineTest {
    private val log = mutableListOf<String>()
    private var x = 0f
    private var y = 0f
    private var scrolled = 0f
    private var image = false
    private var stretched = 1f
    private val engine = GestureEngine(object : PadOutput {
        override fun move(dx: Float, dy: Float) { x += dx; y += dy }
        override fun scroll(dx: Float, dy: Float) { scrolled += dy }
        override fun zoom(steps: Int) { log += "zoom $steps" }
        override fun click(button: String) { log += "click $button" }
        override fun hold(button: String, down: Boolean) { log += "$button ${if (down) "down" else "up"} @${x.toInt()}" }
        override fun swipe(direction: Swipe) { log += "swipe $direction" }
        override fun dragStarted() { log += "drag" }
        override val picture get() = image
        override fun stretch(factor: Float, x: Float, y: Float, dx: Float, dy: Float) { stretched *= factor }
    }).apply { speed = 1f }
    private var now = 10_000L

    private fun down(id: Int, x: Float, y: Float) = engine.down(Finger(id, x, y), now)
    private fun up(id: Int) = engine.up(id, now)
    private fun pause(ms: Long) { now += ms; engine.tick(now) }

    /** Desliza los dedos en pasos de 10 ms. */
    private fun slide(steps: Int, dx: Float, dy: Float, vararg from: Triple<Int, Float, Float>) {
        for (i in 1..steps) {
            now += 10
            engine.move(from.map { (id, x, y) -> Finger(id, x + dx * i, y + dy * i) }, now)
        }
    }

    private fun tap(x: Float = 50f, y: Float = 50f) { down(0, x, y); pause(60); up(0) }

    @Test fun `un toque hace clic al instante y no mueve el puntero`() {
        down(0, 50f, 50f)
        slide(3, 0.8f, 0f, Triple(0, 50f, 50f)) // temblor normal del dedo
        up(0)
        assertEquals(listOf("click l"), log)
        assertEquals(0f, x)
    }

    @Test fun `deslizar mueve sin hacer clic`() {
        down(0, 0f, 0f)
        slide(20, 2f, 1f, Triple(0, 0f, 0f))
        up(0)
        assertTrue(log.isEmpty())
        assertTrue("movido $x,$y", x > 30 && y > 15)
    }

    @Test fun `dos toques rapidos son doble clic`() {
        tap(); pause(80); tap()
        assertEquals(listOf("click l", "click l"), log)
    }

    @Test fun `tocar y arrastrar espera a que Windows no lo tome por doble clic`() {
        tap()
        val tapped = now
        pause(80)
        down(0, 50f, 50f)
        slide(10, 2f, 0f, Triple(0, 50f, 50f))
        assertEquals(listOf("click l", "drag"), log) // aún sin pulsar, pero ya avisó
        assertEquals(0f, x)
        val wake = engine.wakeAt!!
        assertTrue(wake - tapped > 500)
        now = wake
        engine.tick(now)
        assertEquals("l down @0", log.last()) // agarra donde estaba y luego recupera el movimiento
        assertTrue(x > 15)
        up(0)
        assertTrue(log.last().startsWith("l up"))
    }

    @Test fun `tocar y mantener quieto tambien empieza a arrastrar`() {
        tap(); pause(80); down(0, 50f, 50f)
        now = engine.wakeAt!!
        engine.tick(now)
        assertEquals(listOf("click l", "drag", "l down @0"), log)
        up(0)
    }

    @Test fun `toque con dos dedos es clic derecho aunque se levanten por separado`() {
        down(0, 50f, 50f); pause(15); down(1, 110f, 50f); pause(60)
        up(0)
        now += 10
        engine.move(listOf(Finger(1, 110.5f, 50f)), now)
        up(1)
        assertEquals(listOf("click r"), log)
        assertEquals(0f, x)
    }

    @Test fun `dos dedos desplazan y siguen con inercia`() {
        down(0, 50f, 200f); down(1, 110f, 200f)
        slide(15, 0f, -6f, Triple(0, 50f, 200f), Triple(1, 110f, 200f))
        assertTrue(up(0))
        assertFalse(up(1))
        assertTrue("desplazado $scrolled", scrolled < -60)
        assertTrue("inercia ${engine.flingY}", engine.flingY < -0.4f)
        assertTrue(log.isEmpty())
        assertEquals(0f, y)
    }

    @Test fun `si los dedos paran antes de soltar no hay inercia`() {
        down(0, 50f, 200f); down(1, 110f, 200f)
        slide(15, 0f, -6f, Triple(0, 50f, 200f), Triple(1, 110f, 200f))
        now += 200
        assertFalse(up(0))
    }

    @Test fun `sobre la imagen pellizcar la amplia de seguido y no toca el PC`() {
        image = true
        down(0, 100f, 100f); down(1, 200f, 100f)
        for (i in 1..10) { now += 10; engine.move(listOf(Finger(0, 100f - 5 * i, 100f), Finger(1, 200f + 5 * i, 100f)), now) }
        up(0); up(1)
        assertTrue("$log", log.isEmpty())
        assertEquals(200f / 120f, stretched, 0.01f) // Cuenta desde que quedó claro que era un pellizco.
        assertEquals(0f, scrolled)
        stretched = 1f
        now += 1000
        down(0, 100f, 100f); down(1, 200f, 100f) // Con un dedo quieto también.
        for (i in 1..10) { now += 10; engine.move(listOf(Finger(0, 100f, 100f), Finger(1, 200f + 8 * i, 100f)), now) }
        up(0); up(1)
        assertEquals(180f / 124f, stretched, 0.01f)
        now += 1000
        down(0, 100f, 100f); down(1, 200f, 100f)
        slide(10, 0f, 6f, Triple(0, 100f, 100f), Triple(1, 200f, 100f))
        up(0); up(1)
        assertTrue("$scrolled", scrolled > 40)
    }

    @Test fun `pellizcar hace zoom y no desplaza`() {
        down(0, 100f, 100f); down(1, 140f, 100f)
        for (i in 1..10) { now += 10; engine.move(listOf(Finger(0, 100f - 6 * i, 100f), Finger(1, 140f + 6 * i, 100f)), now) }
        up(0); up(1)
        assertTrue("$log", log.isNotEmpty() && log.all { it == "zoom 1" })
        assertEquals(0f, scrolled)
    }

    @Test fun `tres dedos hacia arriba una sola vez`() {
        for (i in 0..2) down(i, 60f * i, 300f)
        slide(20, 0f, -8f, Triple(0, 0f, 300f), Triple(1, 60f, 300f), Triple(2, 120f, 300f))
        for (i in 0..2) up(i)
        assertEquals(listOf("swipe Up"), log)
    }

    @Test fun `si Android cancela el gesto no queda nada pulsado`() {
        tap(); pause(80); down(0, 50f, 50f)
        now = engine.wakeAt!!
        engine.tick(now)
        engine.cancel()
        assertEquals("l up @0", log.last())
        tap()
        assertEquals("click l", log.last())
    }

    @Test
    fun la_ganancia_es_la_misma_despacio_y_deprisa() {
        var fx = 50f
        fun go(steps: Int, each: Float): Float {
            val before = x
            repeat(steps) { now += 10; fx += each; engine.move(listOf(Finger(0, fx, 50f)), now) }
            return x - before
        }
        down(0, fx, 50f)
        go(2, 10f) // Pasa el margen de arranque.
        val slow = go(40, 1f)
        val fast = go(2, 20f)
        assertEquals(slow, fast, 0.01f)
        assertEquals(40f * 2f, slow, 0.01f)
        up(0)
    }
}
