package app.orbe

import app.orbe.net.Progress
import app.orbe.net.Screen
import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class ProgressTest {
    private fun read(json: String) = Progress.from(JSONObject(json), now = 1000)

    @Test fun `cuenta solo entre aviso y aviso`() {
        val playing = read("""{"t":"time","n":3,"pos":60000,"dur":120000,"playing":true,"rate":1.5,"seek":true}""")!!
        assertEquals(60_000, playing.at(1000))
        assertEquals(75_000, playing.at(11_000))
        assertEquals(120_000, playing.at(900_000)) // No pasa del final.
        assertEquals(60_000, playing.copy(playing = false).at(11_000))
        assertEquals(3 to true, playing.id to playing.canSeek)
    }

    @Test fun `espera justo hasta que cambia el reloj`() {
        val playing = read("""{"t":"time","n":3,"pos":60400,"dur":120000,"playing":true,"rate":1,"seek":true}""")!!
        assertEquals("1:00", Progress.clock(playing.at(1000)))
        assertEquals(601, playing.untilNextSecond(1000))
        assertEquals("1:01", Progress.clock(playing.at(1000 + playing.untilNextSecond(1000))))
        assertEquals(301, playing.copy(rate = 2.0).untilNextSecond(1000)) // Al doble de velocidad, la mitad de espera.
    }

    @Test fun `sin duracion no hay barra`() {
        assertNull(read("""{"t":"time","n":0,"pos":0,"dur":0,"playing":false,"rate":1,"seek":false}"""))
    }

    @Test fun `escribe la hora solo si hace falta`() {
        assertEquals("0:00", Progress.clock(-5))
        assertEquals("7:05", Progress.clock(425_999))
        assertEquals("1:02:03", Progress.clock(3_723_000))
    }

    @Test fun `lee donde esta puesta cada pantalla y acepta un PC que no lo dice`() {
        val tv = Screen.from(JSONObject("""{"id":"t","name":"SONY TV","x":-5760,"y":86,"w":3840,"h":2160,"primary":false,"tv":true}"""))
        assertEquals(Screen("t", "SONY TV", primary = false, tv = true, x = -5760, y = 86, width = 3840, height = 2160, placed = true), tv)
        assertTrue(tv.placed)
        assertFalse(Screen.from(JSONObject("""{"id":"t","name":"SONY TV","w":3840,"h":2160,"primary":false,"tv":true}""")).placed)
    }
}
