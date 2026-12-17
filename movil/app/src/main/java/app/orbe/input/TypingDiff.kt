package app.orbe.input

import java.text.BreakIterator

/** Qué hay que borrar y escribir en el PC para pasar de un texto a otro. Así funcionan el corrector y el teclado deslizante. */
data class TypingDiff(val backspaces: Int, val insert: String) {
    companion object {
        fun between(old: String, new: String): TypingDiff {
            var same = old.commonPrefixWith(new).length
            // Nunca partir una letra compuesta o un emoji: en el PC se borra entero con una sola pulsación.
            val breaks = BreakIterator.getCharacterInstance().apply { setText(old) }
            if (same < old.length && same > 0 && !breaks.isBoundary(same)) same = breaks.preceding(same)
            val removed = old.substring(same)
            val units = BreakIterator.getCharacterInstance().apply { setText(removed) }
            var count = 0
            while (units.next() != BreakIterator.DONE) count++
            return TypingDiff(count, new.substring(same))
        }
    }
}
