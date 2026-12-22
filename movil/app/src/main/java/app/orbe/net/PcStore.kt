package app.orbe.net

import android.content.Context
import org.json.JSONArray
import org.json.JSONObject
import java.util.UUID
import androidx.core.content.edit

/**
 * Un PC emparejado. [secret] es la clave que nos dio ese PC; [mac] y [broadcast] sirven para encenderlo.
 * [soundBefore]: salida de sonido que tenía antes de pasar a la TV.
 */
data class Pc(
    val id: String, val name: String, val hosts: List<String>, val port: Int, val fingerprint: String,
    val secret: String, val tv: String? = null, val mac: String? = null, val broadcast: String? = null,
    val soundBefore: String? = null,
)

/** PC guardados en el almacenamiento privado de la app, excluido de las copias de seguridad. */
class PcStore(context: Context) {
    private val prefs = context.getSharedPreferences("pcs", Context.MODE_PRIVATE)

    val deviceId: String = prefs.getString("device", null)
        ?: UUID.randomUUID().toString().replace("-", "").also { prefs.edit { putString("device", it) } }

    var lastPc: String?
        get() = prefs.getString("last", null)
        set(value) = prefs.edit { putString("last", value) }

    fun all(): List<Pc> {
        val list = JSONArray(prefs.getString("list", "[]"))
        return (0 until list.length()).map { i ->
            val o = list.getJSONObject(i)
            val hosts = o.getJSONArray("hosts")
            Pc(
                o.getString("id"), o.getString("name"), (0 until hosts.length()).map(hosts::getString), o.getInt("port"),
                o.getString("fingerprint"), o.getString("secret"), o.optString("tv").ifEmpty { null },
                o.optString("mac").ifEmpty { null }, o.optString("broadcast").ifEmpty { null },
                o.optString("soundBefore").ifEmpty { null },
            )
        }
    }

    @Synchronized
    fun save(pc: Pc) = write(all().filterNot { it.id == pc.id } + pc)

    @Synchronized
    fun remove(id: String) = write(all().filterNot { it.id == id })

    private fun write(pcs: List<Pc>) = prefs.edit {
        putString("list", JSONArray(pcs.map {
            JSONObject().put("id", it.id).put("name", it.name).put("hosts", JSONArray(it.hosts)).put("port", it.port)
                .put("fingerprint", it.fingerprint).put("secret", it.secret).put("tv", it.tv)
                .put("mac", it.mac).put("broadcast", it.broadcast).put("soundBefore", it.soundBefore)
        }).toString())
    }
}
