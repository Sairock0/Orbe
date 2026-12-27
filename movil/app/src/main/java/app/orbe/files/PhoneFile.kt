package app.orbe.files

import android.content.ContentValues
import android.content.Context
import android.media.MediaScannerConnection
import android.net.Uri
import android.os.Build
import android.os.Environment
import android.provider.MediaStore
import android.webkit.MimeTypeMap
import androidx.annotation.RequiresApi
import app.orbe.net.FileError
import java.io.File
import java.io.OutputStream
import java.util.concurrent.CompletableFuture
import java.util.concurrent.TimeUnit

fun mimeOf(name: String) = MimeTypeMap.getSingleton().getMimeTypeFromExtension(name.substringAfterLast('.', "").lowercase()) ?: "application/octet-stream"

/** Los signos invisibles que dan la vuelta al texto y sirven para disfrazar la extensión. */
private fun reorders(c: Char) = c == '\u061C' || c in '\u200E'..'\u200F' || c in '\u202A'..'\u202E' || c in '\u2066'..'\u2069'

/** Un nombre que no puede señalar a otra carpeta ni disfrazarse, venga lo que venga del PC. */
fun safeName(name: String): String {
    val clean = name.map { if (it == '/' || it == '\\' || it.isISOControl() || reorders(it)) '_' else it }.joinToString("").trim().take(200)
    return if (clean.isEmpty() || clean.all { it == '.' }) "archivo" else clean
}

/** Un archivo que está llegando a Descargas/Orbe. Las demás apps no lo ven hasta que está entero. */
interface PhoneFile {
    fun write(): OutputStream
    /** Lo da por terminado y devuelve su dirección, para abrirlo. */
    fun finish(): Uri?
    fun discard()

    companion object {
        const val FOLDER = "Orbe"

        fun create(context: Context, name: String): PhoneFile = try {
            if (Build.VERSION.SDK_INT >= 29) SharedFile(context, safeName(name)) else OldFile(context, safeName(name))
        } catch (e: FileError) {
            throw e
        } catch (_: Exception) {
            throw FileError("phone")
        }

        fun fits(size: Long) = runCatching { Environment.getExternalStorageDirectory().usableSpace > size + (20L shl 20) }.getOrDefault(true)
    }
}

/** Android 10 o posterior: Descargas sin pedir ningún permiso. */
@RequiresApi(29)
private class SharedFile(context: Context, name: String) : PhoneFile {
    private val resolver = context.contentResolver
    private val uri = resolver.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, ContentValues().apply {
        put(MediaStore.MediaColumns.DISPLAY_NAME, name)
        put(MediaStore.MediaColumns.MIME_TYPE, mimeOf(name))
        put(MediaStore.MediaColumns.RELATIVE_PATH, "${Environment.DIRECTORY_DOWNLOADS}/${PhoneFile.FOLDER}")
        put(MediaStore.MediaColumns.IS_PENDING, 1)
    }) ?: throw FileError("phone")

    override fun write(): OutputStream = resolver.openOutputStream(uri) ?: throw FileError("phone")

    override fun finish(): Uri {
        resolver.update(uri, ContentValues().apply { put(MediaStore.MediaColumns.IS_PENDING, 0) }, null, null)
        return uri
    }

    override fun discard() {
        runCatching { resolver.delete(uri, null, null) }
    }
}

/** Android 7 a 9: la carpeta de siempre, con el permiso de almacenamiento. */
private class OldFile(private val context: Context, private val name: String) : PhoneFile {
    @Suppress("DEPRECATION")
    private val folder = File(Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_DOWNLOADS), PhoneFile.FOLDER).apply { mkdirs() }
    private val temporary = File.createTempFile("orbe", ".tmp", folder)

    override fun write(): OutputStream = temporary.outputStream()

    override fun finish(): Uri? {
        val dot = name.lastIndexOf('.').takeIf { it > 0 } ?: name.length
        val target = generateSequence(0) { it + 1 }.map { n -> File(folder, if (n == 0) name else "${name.substring(0, dot)} ($n)${name.substring(dot)}") }
            .first { !it.exists() }
        if (!temporary.renameTo(target)) throw FileError("phone")
        val found = CompletableFuture<Uri?>()
        MediaScannerConnection.scanFile(context, arrayOf(target.path), null) { _, uri -> found.complete(uri) }
        return runCatching { found.get(5, TimeUnit.SECONDS) }.getOrNull()
    }

    override fun discard() {
        temporary.delete()
    }
}
