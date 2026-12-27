package app.orbe

import app.orbe.net.Screen
import app.orbe.net.ScreenReply
import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class ScreensTest {
    private fun screen(extra: String) = Screen.from(JSONObject("""{"id":"a","name":"MONITOR1","x":0,"y":0,"w":2560,"h":1440,"primary":true,"tv":false$extra}"""))

    @Test
    fun `solo se ofrece apagar el monitor que contesta`() {
        assertEquals(true, screen(""","on":true""").on)
        assertEquals(false, screen(""","on":false""").on)
        assertNull(screen(""","on":null""").on)
        assertNull(screen("").on) // PC anterior a 0.8.0
    }

    @Test
    fun `una pantalla desactivada no tiene sitio en la mesa`() {
        val off = Screen.from(JSONObject("""{"id":"t","name":"TCL TV","tv":true}"""))
        assertTrue(off.tv)
        assertFalse(off.placed)
    }

    @Test
    fun `se entiende la respuesta a una orden`() =
        assertEquals(ScreenReply("disable", "t", false), ScreenReply.from(JSONObject("""{"t":"screen","a":"disable","d":"t","ok":false}""")))
}
