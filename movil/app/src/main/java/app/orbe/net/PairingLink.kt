package app.orbe.net

import java.net.URLDecoder

/** Contenido del código QR que muestra el PC. */
data class PairingLink(
    val pcId: String, val name: String, val hosts: List<String>, val port: Int, val fingerprint: String, val token: String,
) {
    companion object {
        private val ipv4 = Regex("""\d{1,3}(\.\d{1,3}){3}""")
        private val base64 = Regex("[A-Za-z0-9_-]+")

        /** Devuelve null si el texto no es un código de Orbe completo y válido. */
        fun parse(text: String): PairingLink? {
            val prefix = "orbe://pair?"
            if (!text.startsWith(prefix)) return null
            val q = text.removePrefix(prefix).split('&').mapNotNull {
                val i = it.indexOf('=')
                if (i <= 0) null else it.take(i) to runCatching { URLDecoder.decode(it.substring(i + 1), "UTF-8") }.getOrDefault("")
            }.toMap()
            val hosts = q["h"].orEmpty().split(',').filter { it.matches(ipv4) }
            val port = q["p"]?.toIntOrNull()?.takeIf { it in 1..65535 } ?: return null
            val id = q["id"]?.takeIf { it.matches(base64) } ?: return null
            val fingerprint = q["f"]?.takeIf { it.length == 43 && it.matches(base64) } ?: return null
            val token = q["t"]?.takeIf { it.matches(base64) } ?: return null
            if (hosts.isEmpty()) return null
            val name = q["n"].orEmpty().filterNot(Char::isISOControl).take(40).ifBlank { "PC" }
            return PairingLink(id, name, hosts, port, fingerprint, token)
        }
    }
}
