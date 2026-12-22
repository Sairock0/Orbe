package app.orbe

import app.orbe.net.Output
import app.orbe.net.ProgramVolume
import app.orbe.net.Screen
import app.orbe.net.Sound
import app.orbe.ui.Shortcut
import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class SoundTest {
    private val tv = Screen("t", "SONY TV", primary = false, tv = true)
    private val outputs = listOf(
        Output("tele", "Sony TV", "NVIDIA", "screen"), Output("monitor", "H27T27", "NVIDIA", "screen"),
        Output("cascos", "Headphones", "CORSAIR", "headphones"), Output("otros", "Headphones", "UGREEN", "headphones"),
    )
    private fun now(id: String?) = Sound(outputs, id, 40, false)

    @Test fun `lee lo que manda el PC`() {
        val sound = Sound.from(JSONObject("""{"t":"sound","now":"a","level":42,"muted":true,"outputs":[{"id":"a","name":"SONY TV","device":"NVIDIA","kind":"screen"}]}"""))
        assertEquals(Sound(listOf(Output("a", "SONY TV", "NVIDIA", "screen")), "a", 42, true), sound)
        assertNull(Sound.from(JSONObject("""{"now":null,"level":0,"muted":false,"outputs":[]}""")).now)
    }

    @Test fun `el sonido va a la TV y vuelve a la salida de antes`() {
        assertEquals("tele", now("cascos").follow(tv, toTv = true, before = null))
        assertEquals("cascos", now("tele").follow(tv, toTv = false, before = "cascos"))
    }

    @Test fun `no toca nada si no hace falta o si se eligio otra a mano`() {
        assertNull(now("tele").follow(tv, toTv = true, before = "cascos"))
        assertNull(now("otros").follow(tv, toTv = false, before = "cascos"))
        assertNull(now("tele").follow(tv, toTv = false, before = null))
        assertNull(now("tele").follow(tv, toTv = false, before = "desenchufados"))
    }

    @Test fun `sin una salida con el nombre de la TV no hace nada`() {
        val other = Screen("x", "LG TV", primary = false, tv = true)
        assertNull(now("cascos").of(other))
        assertNull(now("cascos").follow(other, toTv = true, before = null))
        assertNull(now("cascos").of(null))
    }

    @Test fun `lee a que programa se le cambio el volumen`() {
        assertEquals(ProgramVolume("Stremio", 45, false), ProgramVolume.from(JSONObject("""{"t":"volume","name":"Stremio","level":45,"muted":false}""")))
        assertNull(ProgramVolume.from(JSONObject("""{"t":"volume","name":null,"level":0,"muted":false}""")).name)
    }

    @Test fun `los atajos de fabrica existen y caben en la fila`() {
        val chosen = Settings().shortcuts
        assertTrue(chosen.size <= Shortcut.MAX && chosen.all { id -> Shortcut.entries.any { it.id == id } })
        assertEquals(Shortcut.entries.size, Shortcut.entries.map { it.id }.toSet().size)
    }
}
