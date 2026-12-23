package app.orbe.files

import app.orbe.net.PcItem
import java.text.Normalizer

/** Cómo se ordena una carpeta. [id] es lo que se guarda en los ajustes. */
enum class Order(val id: String) {
    Name("name"), Recent("recent"), Size("size");

    fun sort(items: List<PcItem>): List<PcItem> = when (this) {
        Name -> byName(items)
        // Lo último primero, sea carpeta o archivo: es lo que se busca en Descargas.
        Recent -> items.sortedByDescending { it.modified }
        // Windows no dice cuánto ocupa una carpeta: van delante, para seguir pudiendo moverse.
        Size -> byName(items.filter { it.folder }) + items.filterNot { it.folder }.sortedByDescending { it.size }
    }

    companion object {
        private val accents = Regex("\\p{Mn}+")

        fun of(id: String) = entries.find { it.id == id } ?: Name

        private fun byName(items: List<PcItem>): List<PcItem> {
            // La forma de comparar se calcula una vez por nombre, no en cada comparación.
            val keyed = items.map { key(it.name) to it }
            return keyed.sortedWith(compareBy<Pair<String, PcItem>> { !it.second.folder }.then { a, b -> compareNatural(a.first, b.first) }).map { it.second }
        }

        internal fun key(name: String) = Normalizer.normalize(name.lowercase(), Normalizer.Form.NFD).replace(accents, "")

        /** Como el Explorador: "Episodio 2" va antes que "Episodio 10". */
        internal fun compareNatural(a: String, b: String): Int {
            var i = 0
            var j = 0
            while (i < a.length && j < b.length) {
                if (a[i].isDigit() && b[j].isDigit()) {
                    val startA = i
                    val startB = j
                    while (i < a.length && a[i].isDigit()) i++
                    while (j < b.length && b[j].isDigit()) j++
                    val x = a.substring(startA, i).trimStart('0')
                    val y = b.substring(startB, j).trimStart('0')
                    if (x.length != y.length) return x.length - y.length
                    x.compareTo(y).let { if (it != 0) return it }
                } else {
                    if (a[i] != b[j]) return a[i].compareTo(b[j])
                    i++
                    j++
                }
            }
            return (a.length - i) - (b.length - j)
        }
    }
}
