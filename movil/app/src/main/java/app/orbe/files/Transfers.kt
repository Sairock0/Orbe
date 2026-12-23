package app.orbe.files

import android.annotation.SuppressLint
import android.content.Context
import android.net.Uri
import android.net.wifi.WifiManager
import android.os.PowerManager
import android.provider.DocumentsContract
import android.provider.OpenableColumns
import app.orbe.net.FileError
import app.orbe.net.FileLink
import app.orbe.net.FileLinks
import app.orbe.net.Pc
import app.orbe.net.PcItem
import app.orbe.net.PointerStream
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch
import org.json.JSONException
import java.io.IOException
import java.util.concurrent.atomic.AtomicLong

enum class Step { Waiting, Running, Done, Failed }

/** Una copia pedida. [size] negativo: no se sabe. [why]: motivo del fallo. [saved]: dónde quedó en el teléfono. */
data class Transfer(
    val id: Long, val name: String, val toPhone: Boolean, val size: Long, val pc: Pc,
    /** El archivo del PC, o la carpeta a la que va (vacía: Descargas). */
    val path: String, val source: Uri? = null, val modified: Long = 0,
    val done: Long = 0, val step: Step = Step.Waiting, val why: String? = null, val saved: Uri? = null,
)

/**
 * La cola de copias, de una en una. Vive lo que la app y no la pantalla, para que una copia larga siga con el teléfono
 * bloqueado; [TransferService] es quien le pide a Android que la deje trabajar.
 */
class Transfers private constructor(private val app: Context) {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val links = FileLinks(app)
    private val ids = AtomicLong()
    private val _state = MutableStateFlow<List<Transfer>>(emptyList())
    val state = _state.asStateFlow()

    private var working = false
    @Volatile private var current: Pair<Long, FileLink?>? = null

    fun download(pc: Pc, files: List<Pair<String, PcItem>>) =
        add(files.map { (path, item) -> Transfer(ids.incrementAndGet(), item.name, true, item.size, pc, path) })

    fun upload(pc: Pc, folder: String, sources: List<Uri>) {
        scope.launch { add(sources.map { describe(it, pc, folder) }) } // Preguntar el nombre puede tardar si el archivo está en la nube.
    }

    fun retry(id: Long) {
        change(id) { copy(step = Step.Waiting, done = 0, why = null) }
        work()
    }

    fun cancel(id: Long) {
        synchronized(this) {
            _state.update { list -> list.filterNot { it.id == id } }
            current?.takeIf { it.first == id }?.second
        }?.let { scope.launch { it.abort() } }
    }

    fun cancelAll() = _state.value.filter { it.step == Step.Waiting || it.step == Step.Running }.forEach { cancel(it.id) }
    fun clear() = _state.update { list -> list.filter { it.step == Step.Waiting || it.step == Step.Running } }

    private fun add(new: List<Transfer>) {
        if (new.isEmpty()) return
        // Lo ya copiado deja sitio a lo nuevo; lo que falló se queda a la vista para poder repetirlo.
        _state.update { list -> (if (list.any { it.step == Step.Waiting || it.step == Step.Running }) list else list.filter { it.step == Step.Failed }) + new }
        work()
    }

    private fun change(id: Long, how: Transfer.() -> Transfer) = _state.update { list -> list.map { if (it.id == id) it.how() else it } }
    private fun wanted(id: Long) = _state.value.any { it.id == id }

    private fun work() {
        synchronized(this) {
            if (working) return
            working = true
        }
        TransferService.start(app)
        scope.launch {
            awake {
                while (true) {
                    val next = synchronized(this@Transfers) {
                        _state.value.firstOrNull { it.step == Step.Waiting }?.also { current = it.id to null } ?: run {
                            working = false
                            current = null
                            null
                        }
                    } ?: break
                    run(next)
                }
            }
        }
    }

    @SuppressLint("WakelockTimeout") // Una película puede tardar más que cualquier límite razonable; se suelta al acabar.
    @Suppress("DEPRECATION")
    private suspend fun awake(work: suspend () -> Unit) {
        val cpu = (app.getSystemService(Context.POWER_SERVICE) as PowerManager).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "orbe:archivos")
        val wifi = (app.getSystemService(Context.WIFI_SERVICE) as? WifiManager)?.createWifiLock(WifiManager.WIFI_MODE_FULL_HIGH_PERF, "orbe:archivos")
        try {
            cpu.acquire()
            runCatching { wifi?.acquire() }
            work()
        } finally {
            runCatching { cpu.release() }
            runCatching { wifi?.release() }
        }
    }

    private suspend fun run(t: Transfer) {
        change(t.id) { copy(step = Step.Running) }
        try {
            val saved = if (t.toPhone) download(t) else upload(t)
            change(t.id) { copy(step = Step.Done, done = maxOf(size, done), saved = saved) }
        } catch (e: FileError) {
            change(t.id) { copy(step = Step.Failed, why = e.why) }
        } catch (_: IOException) {
            change(t.id) { copy(step = Step.Failed, why = "offline") }
        } catch (_: JSONException) {
            change(t.id) { copy(step = Step.Failed, why = "offline") }
        } catch (_: RuntimeException) {
            change(t.id) { copy(step = Step.Failed, why = "phone") } // Otra app retiró el permiso o su archivo ya no está.
        }
    }

    private suspend fun download(t: Transfer): Uri? {
        val file = PhoneFile.create(app, t.name)
        try {
            file.write().use { out ->
                val meter = Meter(t.id)
                var size = -1L
                var date = 0L
                // Si la Wi-Fi se corta, sigue por donde iba.
                insist(t, tries = 8) { link ->
                    link.get(t.path, meter.done, begin = { s, m ->
                        if (size < 0) {
                            if (!PhoneFile.fits(s)) throw FileError("phonefull")
                            size = s
                            date = m
                            change(t.id) { copy(size = s) }
                        } else if (s != size || m != date) throw FileError("changed")
                    }) { bytes, offset, length ->
                        try { out.write(bytes, offset, length) } catch (_: IOException) { throw FileError(if (PhoneFile.fits(0)) "phone" else "phonefull") }
                        meter.add(length)
                    }
                }
            }
            if (!wanted(t.id)) throw IOException("Cancelado")
            return try { file.finish() } catch (_: Exception) { throw FileError("phone") }
        } catch (e: Exception) {
            file.discard()
            throw e
        }
    }

    private suspend fun upload(t: Transfer): Uri? {
        insist(t, tries = 3) { link ->
            val meter = Meter(t.id) // El PC tira lo que quedó a medias: se empieza de nuevo.
            val source = try { app.contentResolver.openInputStream(t.source!!) } catch (_: IOException) { null } ?: throw FileError("phone")
            // Escribir en un socket no tiene límite de tiempo: si el PC desaparece, se corta desde fuera.
            val watch = scope.launch {
                var before = -1L
                while (before != meter.done) {
                    before = meter.done
                    delay(60_000)
                }
                link.abort()
            }
            try {
                source.use { link.put(t.path, t.name, t.size, t.modified, it) { sent -> meter.add(sent) } }
            } finally {
                watch.cancel()
            }
        }
        return null
    }

    /** Repite [copy] con una conexión nueva si falla la red. Un avance entre medias devuelve los intentos gastados. */
    private suspend fun insist(t: Transfer, tries: Int, copy: (FileLink) -> Unit) {
        var failures = 0
        while (true) {
            val before = _state.value.find { it.id == t.id }?.done ?: 0
            var link: FileLink? = null
            try {
                link = links.open(t.pc)
                synchronized(this) {
                    if (!wanted(t.id)) throw FileError("cancelled")
                    current = t.id to link
                }
                copy(link)
                link.close()
                return
            } catch (e: FileError) {
                throw e
            } catch (e: IOException) {
                if (!wanted(t.id)) throw e
                if (t.toPhone && (_state.value.find { it.id == t.id }?.done ?: 0) > before) failures = 0
                if (++failures >= tries) throw e
            } finally {
                link?.abort()
            }
            delay(700L * failures)
        }
    }

    /** Cuenta lo copiado sin avisar a la pantalla en cada trozo, y cede el paso al puntero. */
    private inner class Meter(private val id: Long) {
        @Volatile var done = 0L
            private set
        private var told = 0L

        fun add(length: Int) {
            done += length
            val now = System.nanoTime()
            if (now - told > 250_000_000L) {
                told = now
                change(id) { copy(done = this@Meter.done) }
            }
            // El Wi-Fi es el mismo para los dos: con un dedo en el panel, la copia se queda en unos 4 MB por segundo.
            if (now - PointerStream.movedAt < 400_000_000L) Thread.sleep(15)
        }
    }

    private fun describe(source: Uri, pc: Pc, folder: String): Transfer {
        var name: String? = null
        var size = -1L
        var modified = 0L
        runCatching {
            app.contentResolver.query(source, null, null, null, null)?.use { c ->
                if (!c.moveToFirst()) return@use
                fun column(id: String) = c.getColumnIndex(id).takeIf { it >= 0 && !c.isNull(it) }
                column(OpenableColumns.DISPLAY_NAME)?.let { name = c.getString(it) }
                column(OpenableColumns.SIZE)?.let { size = c.getLong(it) }
                column(DocumentsContract.Document.COLUMN_LAST_MODIFIED)?.let { modified = c.getLong(it) }
            }
        }
        return Transfer(ids.incrementAndGet(), name ?: source.lastPathSegment?.substringAfterLast('/') ?: "archivo", false, size, pc, folder, source, modified)
    }

    companion object {
        /** La app está a la vista: no hace falta avisar de que se terminó. */
        @Volatile var watched = false

        @SuppressLint("StaticFieldLeak") // Guarda el contexto de la app, no el de una pantalla.
        @Volatile private var instance: Transfers? = null

        fun of(context: Context) = instance ?: synchronized(this) { instance ?: Transfers(context.applicationContext).also { instance = it } }
    }
}
