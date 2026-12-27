package app.orbe

import app.orbe.files.Folder
import app.orbe.files.Order
import app.orbe.files.safeName
import app.orbe.net.FileError
import app.orbe.net.FileLink
import app.orbe.net.Listing
import app.orbe.net.PcItem
import org.json.JSONObject
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.EOFException
import java.io.IOException
import java.io.InputStream
import java.nio.ByteBuffer
import kotlin.random.Random

class FilesTest {
    private fun frame(type: Byte, body: ByteArray): ByteArray = ByteBuffer.allocate(5 + body.size).putInt(body.size + 1).put(type).put(body).array()
    private fun json(text: String) = frame(1, text.toByteArray())
    private fun data(bytes: ByteArray) = frame(2, bytes)

    /** Lo que contestaría el PC, ya preparado, y lo que el teléfono mandó. */
    private class Pc(vararg replies: ByteArray) {
        val sent = ByteArrayOutputStream()
        val link = FileLink(ByteArrayInputStream(replies.fold(ByteArray(0)) { all, one -> all + one }), sent)

        /** Los mensajes mandados: tipo y contenido. */
        fun frames(): List<Pair<Byte, ByteArray>> {
            val all = ByteBuffer.wrap(sent.toByteArray())
            return buildList { while (all.hasRemaining()) add(ByteArray(all.getInt() - 1).let { body -> all.get() to body.also(all::get) }) }
        }
    }

    @Test fun `junta una carpeta que llega por partes`() {
        val pc = Pc(json("""{"t":"list","items":[{"n":"Año","d":1,"m":5}],"more":1}"""), json("""{"t":"list","items":[{"n":"a.txt","s":7000000000,"m":6}],"cut":1}"""))
        assertEquals(Listing(listOf(PcItem("Año", true, 0, 5), PcItem("a.txt", false, 7_000_000_000, 6)), true), pc.link.list("C:\\"))
        assertEquals("C:\\", JSONObject(String(pc.frames().single().second)).getString("path"))
    }

    @Test fun `un fallo del PC trae su motivo`() {
        assertEquals("access", assertThrows(FileError::class.java) { Pc(json("""{"t":"error","why":"access"}""")).link.list("C:\\x") }.why)
    }

    @Test fun `recibe un archivo desde donde se quedo`() {
        val content = Random.nextBytes(FileLink.CHUNK + 500)
        val pc = Pc(json("""{"t":"file","s":${content.size + 100},"m":9}"""), data(content.copyOf(FileLink.CHUNK)), data(content.copyOfRange(FileLink.CHUNK, content.size)))
        val got = ByteArrayOutputStream()
        var told = 0L to 0L
        pc.link.get("C:\\v.mkv", 100, { size, date -> told = size to date }) { bytes, offset, length -> got.write(bytes, offset, length) }
        assertArrayEquals(content, got.toByteArray())
        assertEquals(content.size + 100L to 9L, told)
        assertEquals(100, JSONObject(String(pc.frames().single().second)).getInt("from"))
    }

    @Test fun `una copia cortada no se da por buena`() {
        assertThrows(EOFException::class.java) { Pc(json("""{"t":"file","s":10,"m":0}"""), data(ByteArray(4))).link.get("x", 0, { _, _ -> }) { _, _, _ -> } }
        val changed = Pc(json("""{"t":"file","s":10,"m":0}"""), data(ByteArray(4)), json("""{"t":"error","why":"changed"}"""))
        assertEquals("changed", assertThrows(FileError::class.java) { changed.link.get("x", 0, { _, _ -> }) { _, _, _ -> } }.why)
        val tooMuch = Pc(json("""{"t":"file","s":3,"m":0}"""), data(ByteArray(4)))
        assertThrows(IOException::class.java) { tooMuch.link.get("x", 0, { _, _ -> }) { _, _, _ -> } }
    }

    @Test fun `manda un archivo entero y lo cierra con un trozo vacio`() {
        val content = Random.nextBytes(FileLink.CHUNK * 2 + 33)
        val drops = object : InputStream() { // Muchas apps entregan sus archivos a trocitos.
            val all = ByteArrayInputStream(content)
            override fun read() = all.read()
            override fun read(b: ByteArray, off: Int, len: Int) = all.read(b, off, minOf(len, 1000))
        }
        val pc = Pc(json("""{"t":"go"}"""), json("""{"t":"done","name":"foto (1).jpg"}"""))
        var sent = 0
        assertEquals("foto (1).jpg", pc.link.put("C:\\Fotos", "foto.jpg", content.size.toLong(), 5, drops) { sent += it })
        assertEquals(content.size, sent)
        val parts = pc.frames().drop(1)
        assertEquals(listOf(FileLink.CHUNK, FileLink.CHUNK, 33, 0), parts.map { it.second.size })
        assertTrue(parts.all { it.first == 2.toByte() })
        assertArrayEquals(content, parts.fold(ByteArray(0)) { all, one -> all + one.second })
    }

    @Test fun `si no cabe en el PC no manda nada`() {
        val pc = Pc(json("""{"t":"error","why":"full"}"""))
        assertEquals("full", assertThrows(FileError::class.java) { pc.link.put("", "x", 1, 0, ByteArrayInputStream(ByteArray(1))) {} }.why)
        assertEquals(1, pc.frames().size)
    }

    @Test fun `un nombre con trampa no sale de la carpeta`() {
        assertEquals("foto 1.jpg", safeName("foto 1.jpg"))
        assertEquals(".._.._fuera.txt", safeName("../../fuera.txt"))
        assertEquals("C:_Windows_a.txt", safeName("C:\\Windows\\a.txt"))
        assertEquals("archivo", safeName(".."))
        assertEquals("foto_gpj.apk", safeName("foto\u202Egpj.apk"))
        assertEquals("archivo", safeName(" "))
        assertEquals(200, safeName("a".repeat(900)).length)
    }

    private fun items(vararg names: String) = names.mapIndexed { i, name -> PcItem(name.removeSuffix("/"), name.endsWith("/"), i * 10L, i.toLong()) }
    private fun List<PcItem>.names() = map { it.name }

    @Test fun `ordena los nombres como el Explorador`() {
        val sorted = Order.Name.sort(items("Episodio 10.mkv", "episodio 2.mkv", "zeta/", "Ácido.txt", "Álbum/", "bola.txt", "Episodio 02b.mkv", "10.txt", "9.txt"))
        assertEquals(listOf("Álbum", "zeta", "9.txt", "10.txt", "Ácido.txt", "bola.txt", "episodio 2.mkv", "Episodio 02b.mkv", "Episodio 10.mkv"), sorted.names())
    }

    @Test fun `ordena por fecha y por tamano`() {
        val some = items("a.txt", "carpeta/", "b.txt")
        assertEquals(listOf("b.txt", "carpeta", "a.txt"), Order.Recent.sort(some).names())
        assertEquals(listOf("carpeta", "b.txt", "a.txt"), Order.Size.sort(some).names())
        assertEquals(Order.Name, Order.of("algo que ya no existe"))
    }

    @Test fun `la ruta de lo que hay dentro`() {
        val item = PcItem("Fotos", true, 0, 0)
        assertEquals("C:\\Fotos", Folder("C:\\", "Windows (C:)").child(item))
        assertEquals("D:\\Casa\\Fotos", Folder("D:\\Casa", "Casa").child(item))
    }
}
