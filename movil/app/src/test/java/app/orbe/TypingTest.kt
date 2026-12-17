package app.orbe

import app.orbe.input.TypingDiff
import org.junit.Assert.assertEquals
import org.junit.Test

class TypingTest {
    private fun check(old: String, new: String, backspaces: Int, insert: String) =
        assertEquals(TypingDiff(backspaces, insert), TypingDiff.between(old, new))

    @Test fun `escribir y borrar`() {
        check("", "h", 0, "h")
        check("hol", "hola", 0, "a")
        check("hola", "hol", 1, "")
        check("hola", "hola", 0, "")
    }

    @Test fun `el corrector cambia la palabra`() = check("que tla", "que tal", 2, "al")

    @Test fun `editar en medio reescribe lo que sigue`() = check("gato", "gasto", 2, "sto")

    @Test fun `un emoji se borra con una sola pulsacion`() {
        check("a😀", "a", 1, "")
        check("😀", "😃", 1, "😃") // comparten la mitad del código: no se puede partir
        check("", "😀", 0, "😀")
    }

    @Test fun `una letra con acento suelto cuenta como una`() = check("café", "caf", 1, "")
}
