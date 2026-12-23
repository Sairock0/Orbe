package app.orbe.files

import android.content.Context
import app.orbe.net.FileError
import app.orbe.net.FileLink
import app.orbe.net.FileLinks
import app.orbe.net.Pc
import app.orbe.net.PcItem
import app.orbe.net.Roots
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import org.json.JSONException
import java.io.IOException
import java.net.SocketTimeoutException

/** Una carpeta por la que se pasó. [kind]: carpeta conocida, cuyo nombre pone el teléfono en su idioma. */
data class Folder(val path: String, val name: String, val kind: String? = null) {
    fun child(item: PcItem) = "${path.trimEnd('\\')}\\${item.name}"
}

/** Un aviso breve: "opened" o el motivo de un fallo. [id] distingue dos iguales seguidos. */
data class Notice(val code: String, val id: Long = System.nanoTime())

/** [trail] es el camino hasta lo que se ve; vacío, el principio (carpetas conocidas y discos). [items] ya viene ordenado. */
data class BrowserState(
    val trail: List<Folder> = emptyList(), val roots: Roots? = null, val items: List<PcItem> = emptyList(), val cut: Boolean = false,
    val loading: Boolean = false, val notice: Notice? = null,
)

/**
 * Por dónde se va mirando en el PC. Se usa siempre desde el hilo de la pantalla; la red, en otro.
 * Sin la pestaña abierta no mantiene ninguna conexión.
 */
class Browser(context: Context, private val scope: CoroutineScope) {
    private val links = FileLinks(context)
    private val _state = MutableStateFlow(BrowserState())
    val state = _state.asStateFlow()

    /** Por dónde se quedó cada carpeta, para volver al mismo sitio al subir. */
    val scrolls = HashMap<String, Pair<Int, Int>>()

    private var pc: Pc? = null
    private var order = Order.Name
    private var link: FileLink? = null
    private var job: Job? = null

    fun show(pc: Pc, order: Order) {
        if (this.pc?.id != pc.id) {
            rest()
            scrolls.clear()
            _state.value = BrowserState()
        }
        this.pc = pc
        sort(order)
        if (_state.value.roots == null) go(emptyList()) else refresh()
    }

    fun sort(order: Order) {
        if (this.order == order) return
        this.order = order
        scrolls.clear()
        val items = _state.value.items
        if (items.isEmpty()) return
        scope.launch {
            val sorted = withContext(Dispatchers.Default) { order.sort(items) }
            _state.update { if (it.items === items) it.copy(items = sorted) else it }
        }
    }

    fun enter(folder: Folder) {
        scrolls.remove(folder.path)
        go(_state.value.trail + folder)
    }

    fun up() = go(_state.value.trail.dropLast(1))
    fun refresh() = go(_state.value.trail)

    /** Lo que se ve no cambia hasta que llega lo nuevo; si falla, se queda donde estaba y se dice por qué. */
    private fun go(trail: List<Folder>) {
        val order = order
        ask {
            val folder = trail.lastOrNull()
            if (folder == null) {
                val roots = roots()
                change { copy(trail = trail, roots = roots, items = emptyList(), cut = false) }
            } else {
                val listing = list(folder.path)
                val sorted = order.sort(listing.items)
                change { copy(trail = trail, items = sorted, cut = listing.cut) }
            }
        }
    }

    fun open(path: String) = ask {
        open(path)
        change { copy(notice = Notice("opened")) }
    }

    fun say(code: String) = _state.update { it.copy(notice = Notice(code)) }
    fun hush(notice: Notice) = _state.update { if (it.notice == notice) it.copy(notice = null) else it }

    /** Al salir de la pestaña o de la app: se cierra la conexión, pero se recuerda la carpeta. */
    fun rest() {
        job?.cancel()
        job = null
        _state.update { it.copy(loading = false) }
        drop()
    }

    private fun drop() {
        val old = link ?: return
        link = null
        scope.launch(Dispatchers.IO) { old.abort() } // Cerrar escribe en la red: nunca en el hilo de la pantalla.
    }

    private fun ask(work: FileLink.() -> (BrowserState.() -> BrowserState)) {
        val pc = pc ?: return
        // Una petición a medias ya no interesa: se corta su conexión, que es lo que despierta a quien espera.
        if (job?.isActive == true) {
            job?.cancel()
            drop()
        }
        _state.update { it.copy(loading = true) }
        job = scope.launch {
            val result = try {
                talk(pc, work)
            } catch (e: FileError) {
                change { copy(notice = Notice(e.why)) }
            } catch (_: IOException) {
                change { copy(notice = Notice("offline")) }
            } catch (_: JSONException) {
                change { copy(notice = Notice("offline")) }
            }
            if (isActive) _state.update { it.result().copy(loading = false) }
        }
    }

    /** Lo que cambia en la pantalla cuando el PC contesta. */
    private fun change(how: BrowserState.() -> BrowserState) = how

    private suspend fun <T> talk(pc: Pc, work: FileLink.() -> T): T {
        link?.let { known ->
            try {
                return withContext(Dispatchers.IO) { known.work() }
            } catch (e: FileError) {
                throw e
            } catch (e: SocketTimeoutException) {
                drop()
                throw e
            } catch (_: IOException) {
                if (link === known) drop() // El PC cierra las que llevan un minuto quietas: se abre otra.
            }
        }
        val fresh = withContext(Dispatchers.IO) { links.open(pc).also { if (!isActive) it.abort() } }
        link = fresh
        return withContext(Dispatchers.IO) { fresh.work() }
    }
}
