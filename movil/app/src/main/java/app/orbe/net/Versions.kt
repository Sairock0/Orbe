package app.orbe.net

/** La más nueva de [others] si es posterior a [mine]; si no, null. Lo que no sean números separados por puntos no cuenta. */
fun newerVersion(mine: String, vararg others: String?): String? {
    fun numbers(text: String) = text.split('.').map { it.toIntOrNull() ?: return null }.takeIf { it.size == 3 }
    fun compare(a: List<Int>, b: List<Int>) = a.zip(b).firstOrNull { it.first != it.second }?.let { it.first.compareTo(it.second) } ?: 0
    val current = numbers(mine) ?: return null
    return others.filterNotNull().mapNotNull { text -> numbers(text)?.let { text to it } }
        .filter { compare(it.second, current) > 0 }.maxWithOrNull { a, b -> compare(a.second, b.second) }?.first
}
