package app.orbe

import android.app.Application
import android.content.Context
import android.os.PowerManager
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import app.orbe.files.Browser
import app.orbe.files.TransferService
import app.orbe.files.Transfers
import app.orbe.net.Link
import app.orbe.net.OrbeClient
import app.orbe.net.PairingLink
import app.orbe.net.Pc
import app.orbe.net.PcStore
import app.orbe.view.Watcher
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch

class MainViewModel(app: Application) : AndroidViewModel(app) {
    private val store = PcStore(app)
    private val settingsStore = SettingsStore(app)
    private val power = app.getSystemService(Context.POWER_SERVICE) as PowerManager
    val client = OrbeClient(app, store)
    /** Nada de esto existe hasta que se abre la pestaña Archivos. */
    private val lazyBrowser = lazy { Browser(app, viewModelScope) }
    val browser by lazyBrowser
    val transfers by lazy { Transfers.of(app) }
    val watcher by lazy { Watcher(app, viewModelScope) }

    private val _pcs = MutableStateFlow(store.all())
    private val _settings = MutableStateFlow(settingsStore.load())
    private val _pending = MutableStateFlow<PairingLink?>(null)
    private val _badCode = MutableStateFlow(false)
    val pcs = _pcs.asStateFlow()
    val settings = _settings.asStateFlow()
    /** Enlace abierto desde otra app: antes de conectar se pregunta. */
    val pending = _pending.asStateFlow()
    val badCode = _badCode.asStateFlow()

    private var resumeWith: Pc? = null
    private var sleep: Job? = null

    init {
        viewModelScope.launch { client.link.collect { _pcs.value = store.all() } }
        store.all().find { it.id == store.lastPc }?.let(client::connect)
    }

    fun scanned(text: String) {
        val link = PairingLink.parse(text)
        _badCode.value = link == null
        link?.let(client::pair)
    }

    fun opened(text: String) {
        _pending.value = PairingLink.parse(text)
        _badCode.value = _pending.value == null
    }

    fun answerPending(accept: Boolean) {
        val link = _pending.value
        _pending.value = null
        if (accept && link != null) client.pair(link)
    }

    fun connect(pc: Pc) {
        _badCode.value = false
        client.connect(pc)
    }

    fun forget(pc: Pc) {
        store.remove(pc.id)
        if (store.lastPc == pc.id) store.lastPc = null
        _pcs.value = store.all()
    }

    fun update(change: Settings.() -> Settings) {
        _settings.value = _settings.value.change().also(settingsStore::save)
    }

    /**
     * Al salir de la app se conserva la conexión unos segundos, por si solo fue mirar una notificación. Con la pantalla
     * apagada se corta ya: el teléfono se duerme con la cuenta a medias, el PC se cansa de esperar y al cortar él lo
     * despierta; reconectaría y volvería a dormirse una y otra vez, gastando batería.
     */
    fun hidden() {
        Transfers.watched = false
        if (lazyBrowser.isInitialized()) browser.rest()
        sleep?.cancel()
        sleep = viewModelScope.launch {
            var seconds = 30
            while (seconds-- > 0 && power.isInteractive) delay(1000)
            resumeWith = when (val l = client.link.value) {
                is Link.Online -> l.pc
                is Link.Connecting -> store.all().find { it.id == store.lastPc }
                else -> null
            }
            if (resumeWith != null) client.disconnect()
        }
    }

    fun visible() {
        Transfers.watched = true
        TransferService.hush(getApplication())
        sleep?.cancel()
        resumeWith?.let(client::resume)
        resumeWith = null
    }

    override fun onCleared() = client.disconnect()
}
