package app.orbe.net

import android.content.Context
import android.net.wifi.WifiManager
import android.os.Build
import android.os.SystemClock
import app.orbe.BuildConfig
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.currentCoroutineContext
import kotlinx.coroutines.delay
import kotlinx.coroutines.channels.BufferOverflow
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharedFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import org.json.JSONArray
import org.json.JSONObject
import org.json.JSONException
import java.io.Closeable
import java.io.IOException
import java.util.concurrent.atomic.AtomicBoolean
import java.util.concurrent.atomic.AtomicInteger
import javax.net.ssl.SSLSocket

enum class Failure { Unreachable, Token, Removed, Identity, Version }

sealed interface Link {
    data object Idle : Link
    /** [waking]: se acaba de pedir al PC que se encienda; se espera más antes de rendirse. */
    data class Connecting(val name: String, val again: Boolean, val waking: Boolean = false) : Link
    data class Online(val pc: Pc) : Link
    data class Failed(val name: String, val why: Failure) : Link
}

/** Mantiene la conexión con un PC: la abre, la recupera si se corta y expone su estado. */
class OrbeClient(context: Context, private val store: PcStore) {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val network = LocalNetwork(context)
    private val wifiLock = (context.applicationContext.getSystemService(Context.WIFI_SERVICE) as? WifiManager)?.createWifiLock(
        // Sin esto el Wi-Fi del teléfono "duerme" entre paquetes y el puntero va a tirones.
        @Suppress("DEPRECATION")
        if (Build.VERSION.SDK_INT >= 29) WifiManager.WIFI_MODE_FULL_LOW_LATENCY else WifiManager.WIFI_MODE_FULL_HIGH_PERF, "orbe",
    )?.apply { setReferenceCounted(false) }

    private val _link = MutableStateFlow<Link>(Link.Idle)
    private val _screens = MutableStateFlow<List<Screen>>(emptyList())
    private val _disabled = MutableStateFlow<List<Screen>?>(null)
    private val _cursor = MutableStateFlow<String?>(null)
    private val _latency = MutableStateFlow<Int?>(null)
    private val _media = MutableStateFlow<Media?>(null)
    private val _sound = MutableStateFlow<Sound?>(null)
    private val _progress = MutableStateFlow<Progress?>(null)
    private val _files = MutableStateFlow(false)
    private val _programVolume = MutableSharedFlow<ProgramVolume>(extraBufferCapacity = 1, onBufferOverflow = BufferOverflow.DROP_OLDEST)
    private val _screenReply = MutableSharedFlow<ScreenReply>(extraBufferCapacity = 8, onBufferOverflow = BufferOverflow.DROP_OLDEST)
    private val _lock = MutableStateFlow<PcLock?>(null)
    private val _latest = MutableStateFlow<String?>(null)
    private val _signInReply = MutableSharedFlow<String>(extraBufferCapacity = 1, onBufferOverflow = BufferOverflow.DROP_OLDEST)
    val link: StateFlow<Link> = _link.asStateFlow()
    val screens: StateFlow<List<Screen>> = _screens.asStateFlow()
    /** Pantallas enchufadas que Windows no usa. Null si el PC es anterior a 0.8.0: no sabe apagarlas ni desactivarlas. */
    val disabled: StateFlow<List<Screen>?> = _disabled.asStateFlow()
    /** Monitor donde está ahora el puntero. */
    val cursor: StateFlow<String?> = _cursor.asStateFlow()
    val latency: StateFlow<Int?> = _latency.asStateFlow()
    /** Null si el PC es anterior a 0.4.0 y no lo dice. */
    val media: StateFlow<Media?> = _media.asStateFlow()
    /** Null si el PC es anterior a 0.5.0 y no lo dice. */
    val sound: StateFlow<Sound?> = _sound.asStateFlow()
    /** Null si el PC es anterior a 0.6.0 o el programa no dice por dónde va. */
    val progress: StateFlow<Progress?> = _progress.asStateFlow()
    /** El PC sabe enseñar sus archivos (desde 0.7.0). */
    val files: StateFlow<Boolean> = _files.asStateFlow()
    /** Lo que contesta el PC a cada cambio de volumen de un programa. */
    val programVolume: SharedFlow<ProgramVolume> = _programVolume.asSharedFlow()
    /** Lo que contesta el PC a cada orden sobre una pantalla. Las listas nuevas llegan antes. */
    val screenReply: SharedFlow<ScreenReply> = _screenReply.asSharedFlow()

    /** Si el PC está pidiendo la contraseña. Null si es anterior a 0.9.0 y no lo dice. */
    val lock: StateFlow<PcLock?> = _lock.asStateFlow()
    /** Hay una versión de Orbe más nueva que esta app. Lo cuenta el PC: el teléfono no pregunta a Internet. */
    val latest: StateFlow<String?> = _latest.asStateFlow()
    /** Por qué no se pudo entrar con la contraseña enviada: "wrong", "field", "open" o "busy". Vacío: Windows la aceptó. */
    val signInReply: SharedFlow<String> = _signInReply.asSharedFlow()

    private var attempt: Attempt? = null
    @Volatile private var session: Session? = null

    fun connect(pc: Pc) = start(pc, null)

    /** Vuelve con el PC de antes de salir de la app, sin que la pantalla cambie mientras tanto. */
    fun resume(pc: Pc) = start(pc, null, again = true)

    /** Enciende el PC desde la red (Wake-on-LAN) y espera a que arranque. */
    fun wake(pc: Pc) = start(pc, null, waking = true)

    fun pair(link: PairingLink) = store.all().find { it.id == link.pcId }.let { known ->
        start(Pc(link.pcId, link.name, link.hosts, link.port, link.fingerprint, "", known?.mac, known?.broadcast), link.token)
    }

    @Synchronized
    private fun start(pc: Pc, token: String?, waking: Boolean = false, again: Boolean = false) {
        stopCurrent()
        _link.value = Link.Connecting(pc.name, again, waking)
        attempt = Attempt(pc, token, waking, again)
    }

    @Synchronized
    fun disconnect() {
        stopCurrent()
        _link.value = Link.Idle
    }

    private fun stopCurrent() {
        attempt?.stop()
        attempt = null
        session = null
        _latency.value = null
        runCatching { wifiLock?.release() }
    }

    // --- Órdenes ---

    fun move(dx: Float, dy: Float) { session?.pointer?.move(dx, dy) }
    fun wheel(dx: Float, dy: Float) { session?.pointer?.wheel(dx, dy) }

    private fun send(type: String, build: JSONObject.() -> Unit) {
        session?.send(JSONObject().put("t", type).apply(build))
    }

    /** [action]: "click", "down" o "up". */
    fun button(button: String, action: String) {
        val s = session ?: return
        s.send(s.pointer.stamp(JSONObject().put("t", "btn").put("b", button).put("a", action)))
    }

    fun zoom(steps: Int) = send("zoom") { put("d", steps) }
    fun key(name: String, vararg modifiers: String) = key(name, modifiers.toSet())
    fun key(name: String, modifiers: Set<String>) = send("key") { put("k", name).put("m", JSONArray(modifiers.toList())) }
    fun text(text: String, modifiers: Set<String> = emptySet()) =
        text.chunked(1000).forEach { part -> send("text") { put("text", part).put("m", JSONArray(modifiers.toList())) } }
    fun jump(screen: String) = send("jump") { put("d", screen) }

    /** Escribe la contraseña de Windows en el PC. No se guarda aquí ni allí. */
    fun signIn(password: String) = send("signin") { put("text", password) }

    /** Pide al PC que pregunte a cada monitor si está encendido. */
    fun lookAtScreens() = send("screen") { put("a", "look") }
    /** [action]: "on" y "off" encienden y apagan el monitor; "enable" y "disable", que Windows lo use o no. */
    fun screen(id: String, action: String) = send("screen") { put("a", action).put("d", id) }

    /** El PC traduce la acción a los atajos del reproductor. Con un PC antiguo, teclas multimedia y flechas. */
    fun media(action: String) {
        if (_media.value != null) return send("media") { put("a", action) }
        when (action) {
            "play", "prev", "next" -> key(action)
            "back" -> key("left")
            "forward" -> key("right")
        }
    }

    /**
     * "volup", "voldown" o "mute". Cambia el volumen del reproductor de delante y, si no hay, el general.
     * Con [program] nunca el general: vale también el programa que suene de fondo (PC desde 0.5.1; uno anterior hace lo de siempre).
     */
    fun volume(action: String, program: Boolean = false) {
        if (_media.value?.can?.contains(action) == true) send("media") { put("a", action).apply { if (program) put("app", 1) } } else key(action)
    }

    /** Lleva el video [id] a otro punto. El PC contesta siempre con la posición en la que queda. */
    fun seek(id: Int, position: Long) = send("seek") { put("n", id).put("v", position) }

    /** Pasa el sonido del PC a otra salida. El PC contesta con el estado nuevo. */
    fun output(id: String) = send("sound") { put("a", "output").put("d", id) }
    fun level(percent: Int) = send("sound") { put("a", "level").put("v", percent) }
    fun muted(on: Boolean) = send("sound") { put("a", "mute").put("on", if (on) 1 else 0) }

    /** [action]: "lock", "screen", "sleep", "restart", "shutdown" o "signout". */
    fun power(action: String) {
        val pc = (_link.value as? Link.Online)?.pc ?: return
        send("power") { put("a", action) }
        if (action !in setOf("sleep", "restart", "shutdown", "signout")) return
        // Se deja un momento para que la orden salga; luego se espera al reinicio o se vuelve a la lista de PC.
        val current = attempt
        scope.launch {
            delay(1500)
            synchronized(this@OrbeClient) {
                if (attempt !== current) return@launch // Mientras tanto se eligió otro PC o se desconectó.
                if (action == "restart") start(pc, null, waking = true) else disconnect()
            }
        }
    }
    /** Una conexión y sus reintentos. Al pararla se cierran sus sockets, que es lo que despierta a los hilos bloqueados. */
    private inner class Attempt(private var pc: Pc, private var token: String?, private val waking: Boolean, private val again: Boolean) {
        private val open = HashSet<Closeable>()
        private var stopped = false
        private var pcVersion = ""
        private val job: Job = scope.launch { keepConnected() }

        fun stop() {
            job.cancel()
            synchronized(open) { stopped = true }
            scope.launch { closeAll() } // Cerrar TLS escribe en la red: nunca en el hilo de la pantalla.
        }

        private fun closeAll() = synchronized(open) {
            open.forEach { runCatching { it.close() } }
            open.clear()
        }

        private fun track(c: Closeable) = synchronized(open) {
            open += c
            if (stopped) runCatching { c.close() }
        }

        private fun publish(link: Link) = synchronized(this@OrbeClient) { if (!stopped) _link.value = link }

        private fun sendWake() {
            val mac = pc.mac ?: return
            scope.launch { runCatching { network.wake(mac, pc.broadcast) } }
        }

        private suspend fun keepConnected() {
            if (waking) sendWake()
            var failures = 0
            var wasOnline = false
            while (currentCoroutineContext().isActive) {
                try {
                    val socket = dial()
                    val s = Session(socket, network, ::welcome, greeting())
                    synchronized(this@OrbeClient) {
                        if (stopped) return s.close()
                        session = s
                    }
                    wasOnline = true
                    failures = 0
                    publish(Link.Online(pc))
                    runCatching { wifiLock?.acquire() }
                    s.run(::onMessage) { _latency.value = it }
                } catch (e: Denied) {
                    return publish(Link.Failed(pc.name, when (e.why) { "token", "locked" -> Failure.Token; "version" -> Failure.Version; else -> Failure.Removed }))
                } catch (_: IdentityMismatch) {
                    return publish(Link.Failed(pc.name, Failure.Identity))
                } catch (_: IOException) {
                } catch (_: JSONException) {
                } finally {
                    synchronized(this@OrbeClient) {
                        if (!stopped) {
                            session = null
                            _latency.value = null
                            runCatching { wifiLock?.release() }
                        }
                    }
                    closeAll()
                }
                failures++
                // Un PC que arranca tarda en tener Orbe abierto: hasta unos tres minutos.
                if (failures >= if (wasOnline) 20 else if (waking) 60 else 2) return publish(Link.Failed(pc.name, Failure.Unreachable))
                // En cada intento: un PC que aún se está apagando no hace caso a la orden, y así la recibe en cuanto termina.
                if (waking && !wasOnline) sendWake()
                publish(Link.Connecting(pc.name, again = again || wasOnline, waking = waking && !wasOnline))
                delay((250L * failures).coerceAtMost(3000))
            }
        }

        /** Prueba todas las direcciones a la vez y, si tarda, pregunta a la red. Gana la primera que responde. */
        private suspend fun dial(): SSLSocket {
            val winner = CompletableDeferred<SSLSocket>()
            val pending = AtomicInteger(pc.hosts.size + 1)
            val mismatch = AtomicBoolean()
            fun failed(e: IOException) {
                if (e is IdentityMismatch) mismatch.set(true)
                if (pending.decrementAndGet() == 0) winner.completeExceptionally(if (mismatch.get()) IdentityMismatch() else IOException("Sin respuesta"))
            }
            fun tryHost(host: String, port: Int) = try {
                val socket = network.connect(host, port, pc.fingerprint, 3000, ::track)
                if (winner.complete(socket)) pc = pc.copy(hosts = listOf(host) + (pc.hosts - host).take(5), port = port) else socket.close()
            } catch (e: IOException) {
                failed(e)
            }

            val known = pc.hosts
            known.forEach { host -> scope.launch { tryHost(host, pc.port) } }
            scope.launch {
                delay(600)
                if (winner.isCompleted) return@launch
                val found = runCatching { network.find(pc.id, pc.port) }.getOrNull()
                if (found == null || found.first in known) failed(IOException("No encontrado")) else tryHost(found.first, found.second)
            }
            return winner.await()
        }

        private fun greeting(): JSONObject = JSONObject().put("v", 1).put("id", store.deviceId).apply {
            val code = token
            if (code != null) put("t", "pair").put("token", code).put("name", deviceName())
            else put("t", "auth").put("secret", pc.secret)
        }

        private fun welcome(m: JSONObject) {
            val secret = if (m.isNull("secret")) pc.secret else m.getString("secret")
            val wake = m.optJSONObject("wake")
            pc = pc.copy(
                secret = secret, name = m.getJSONObject("pc").getString("name"),
                mac = wake?.optString("mac")?.ifEmpty { null } ?: pc.mac, broadcast = wake?.optString("bcast")?.ifEmpty { null } ?: pc.broadcast,
            )
            token = null
            store.save(pc)
            store.lastPc = pc.id
            _screens.value = readScreens(m.getJSONArray("displays"))
            _disabled.value = m.optJSONArray("disabled")?.let(::readScreens)
            _cursor.value = if (m.isNull("cursor")) null else m.getString("cursor")
            _media.value = m.optJSONObject("media")?.let(::readMedia)
            _sound.value = m.optJSONObject("sound")?.let(Sound::from)
            _progress.value = m.optJSONObject("time")?.let(::readProgress)
            _files.value = m.optInt("files") >= 1
            _lock.value = m.optJSONObject("lock")?.let(PcLock::from)
            pcVersion = m.getJSONObject("pc").optString("version")
            _latest.value = newerVersion(BuildConfig.VERSION_NAME, pcVersion, m.optString("latest"))
        }

        private fun onMessage(m: JSONObject) {
            when (m.optString("t")) {
                "displays" -> {
                    _screens.value = readScreens(m.getJSONArray("list"))
                    _disabled.value = m.optJSONArray("disabled")?.let(::readScreens)
                }
                "screen" -> _screenReply.tryEmit(ScreenReply.from(m))
                "cursor" -> _cursor.value = m.optString("d")
                "media" -> _media.value = readMedia(m)
                "sound" -> _sound.value = Sound.from(m)
                "time" -> _progress.value = readProgress(m)
                "lock" -> _lock.value = PcLock.from(m)
                "latest" -> _latest.value = newerVersion(BuildConfig.VERSION_NAME, pcVersion, m.optString("v"))
                "signin" -> _signInReply.tryEmit(if (m.isNull("why")) "" else m.optString("why"))
                "volume" -> _programVolume.tryEmit(ProgramVolume.from(m))
            }
        }
    }

    private fun readMedia(o: JSONObject): Media {
        val can = o.optJSONArray("can") ?: JSONArray()
        fun text(name: String) = if (o.isNull(name)) null else o.optString(name).ifBlank { null }
        return Media(o.optString("app"), o.optString("name"), (0 until can.length()).map(can::getString).toSet(), text("title"), text("artist"))
    }

    private fun readScreens(list: JSONArray) = (0 until list.length()).map { Screen.from(list.getJSONObject(it)) }

    private fun readProgress(o: JSONObject) = Progress.from(o, SystemClock.elapsedRealtime())

    private fun deviceName(): String {
        val maker = Build.MANUFACTURER.replaceFirstChar(Char::uppercase)
        return if (Build.MODEL.startsWith(maker, ignoreCase = true)) Build.MODEL else "$maker ${Build.MODEL}"
    }
}
