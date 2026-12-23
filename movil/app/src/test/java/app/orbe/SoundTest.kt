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
    @Test fun `lee lo que manda el PC`() {
        val sound = Sound.from(JSONObject("""{"t":"sound","now":"a","level":42,"muted":true,"outputs":[{"id":"a","name":"TCL TV","device":"HDMI","kind":"screen"}]}"""))
        assertEquals(Sound(listOf(Output("a", "TCL TV", "HDMI", "screen")), "a", 42, true), sound)
        assertNull(Sound.from(JSONObject("""{"now":null,"level":0,"muted":false,"outputs":[]}""")).now)
    }

    @Test fun `reconoce la salida de la tele por el nombre de la pantalla`() {
        val screens = listOf(Screen("t", "TCL TV", primary = false, tv = true), Screen("m", "MONITOR1", primary = true, tv = false))
        val outputs = listOf(Output("tele", "Tcl TV", "HDMI", "screen"), Output("monitor", "MONITOR1", "HDMI", "screen"), Output("cascos", "TCL TV", "HEADSET", "headphones"))
        val sound = Sound(outputs, "cascos", 40, false)
        assertEquals(listOf("tele"), outputs.filter { sound.isTv(it, screens) }.map { it.id })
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
