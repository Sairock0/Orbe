package app.orbe.view

import android.content.Context
import android.graphics.Bitmap
import android.view.Surface
import app.orbe.net.Denied
import app.orbe.net.IdentityMismatch
import app.orbe.net.Pc
import app.orbe.net.SideLink
import app.orbe.net.SideLinks
import app.orbe.net.ViewError
import app.orbe.net.ViewLink
import app.orbe.net.ViewListener
import app.orbe.net.ViewSize
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import org.json.JSONException
import java.io.IOException
import java.nio.ByteBuffer
import kotlin.concurrent.thread

enum class Sight { Connecting, Showing, Waiting, Unsupported, Failed }

/** [size] es lo último que se supo, para no descolocar la imagen mientras se vuelve a conectar. */
data class WatchState(val sight: Sight = Sight.Connecting, val size: ViewSize? = null)

/** Mira la pantalla de un PC mientras alguien la tenga delante: con la pestaña cerrada no hay ni conexión ni descodificador. */
class Watcher(context: Context, private val scope: CoroutineScope) {
    private val links = SideLinks(context)
    private val _state = MutableStateFlow(WatchState())
    val state = _state.asStateFlow()

    /** El puntero se dibuja aparte del vídeo. Se llama desde el hilo de la red. */
    @Volatile var onPointer: (visible: Boolean, x: Int, y: Int) -> Unit = { _, _, _ -> }
    @Volatile var onCursor: (Bitmap) -> Unit = {}

    private val gate = Any() // Protege el descodificador: la superficie puede desaparecer en cualquier momento.
    private var surface: Surface? = null
    private var decoder: VideoDecoder? = null
    private var watch: Watch? = null

    fun start(pc: Pc, screen: String?) {
        stop()
        _state.update { it.copy(sight = Sight.Connecting) }
        watch = Watch(pc, screen)
    }

    fun stop() {
        watch?.stop()
        watch = null
        synchronized(gate) { dropDecoder() }
    }

    fun show(screen: String) {
        watch?.show(screen)
    }

    fun attach(surface: Surface) {
        synchronized(gate) {
            dropDecoder()
            this.surface = surface
        }
        watch?.whole()
    }

    /** Al volver, nadie usa ya la superficie. */
    fun detach() = synchronized(gate) {
        dropDecoder()
        surface = null
    }

    private fun dropDecoder() {
        decoder?.close()
        decoder = null
    }

    private inner class Watch(private val pc: Pc, private var screen: String?) : ViewListener {
        @Volatile private var stopped = false
        @Volatile private var side: SideLink? = null
        @Volatile private var link: ViewLink? = null
        private var size: ViewSize? = null
        private val reader = thread(name = "Orbe pantalla", isDaemon = true, block = ::run)

        fun stop() {
            stopped = true
            reader.interrupt()
            side?.abort()
        }

        fun show(id: String) {
            if (screen == id) return
            screen = id
            tell { show(id) }
        }

        fun whole() = tell { whole() }

        private fun tell(order: ViewLink.() -> Unit) {
            val link = link ?: return
            scope.launch(Dispatchers.IO) { runCatching { link.order() } }
        }

        private fun set(sight: Sight) {
            if (!stopped) _state.update { it.copy(sight = sight) }
        }

        private fun run() {
            var failures = 0
            while (!stopped) {
                try {
                    links.open(pc, trafficClass = 0x88) { // Vídeo: detrás del puntero y delante de los archivos.
                        side = it
                        if (stopped) throw IOException()
                        val asked = screen
                        val (width, height) = VideoDecoder.maxSize()
                        val open = ViewLink(it.socket.inputStream, it.socket.outputStream)
                        open.greet(links.device, pc.secret, asked, width, height)
                        it.socket.soTimeout = 8000
                        link = open
                        screen?.let { now -> if (now != asked) open.show(now) }
                        open
                    }.run(this)
                } catch (e: ViewError) {
                    if (e.why == "unsupported") return set(Sight.Unsupported)
                    failures++
                } catch (_: Denied) {
                    failures++ // El PC se está bloqueando, o ya no conoce a este teléfono: la conexión principal lo dirá.
                } catch (_: IdentityMismatch) {
                    return set(Sight.Failed)
                } catch (_: IOException) {
                    failures++
                } catch (_: JSONException) {
                    failures++
                } finally {
                    link = null
                    side?.abort()
                    side = null
                }
                if (size != null) failures = 1 // Se veía y se cortó: se empieza a contar otra vez.
                size = null
                if (failures >= 6) return set(Sight.Failed)
                set(Sight.Connecting)
                try {
                    Thread.sleep(300L * failures)
                } catch (_: InterruptedException) {
                }
            }
        }

        override fun onSize(size: ViewSize) {
            this.size = size
            synchronized(gate) { if (!stopped) dropDecoder() }
            if (!stopped) _state.value = WatchState(Sight.Connecting, size)
        }

        override fun onVideo(data: ByteArray, offset: Int, length: Int, whole: Boolean) {
            val size = size ?: return
            val stuck = synchronized(gate) {
                val surface = surface
                if (stopped || surface == null) return
                if (decoder == null) {
                    if (!whole) return
                    val header = H264Header.find(data, offset, length) ?: return
                    decoder = try {
                        VideoDecoder(size.width, size.height, header, surface) { set(Sight.Showing) }
                    } catch (_: RuntimeException) {
                        null // La superficie se fue justo ahora, o no quedan descodificadores libres.
                    } catch (_: IOException) {
                        null
                    }
                }
                val ok = decoder?.feed(data, offset, length, whole) == true
                if (!ok) dropDecoder()
                !ok
            }
            if (!stuck) return
            Thread.sleep(200)
            link?.whole()
        }

        override fun onPointer(visible: Boolean, x: Int, y: Int) = this@Watcher.onPointer(visible, x, y)

        override fun onCursor(width: Int, height: Int, pixels: ByteBuffer) =
            this@Watcher.onCursor(Bitmap.createBitmap(width, height, Bitmap.Config.ARGB_8888).apply { copyPixelsFromBuffer(pixels) })

        override fun onWaiting() = set(Sight.Waiting)
    }
}
