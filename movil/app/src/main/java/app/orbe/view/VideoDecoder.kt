package app.orbe.view

import android.media.MediaCodec
import android.media.MediaCodecList
import android.media.MediaFormat
import android.os.Build
import android.view.Surface
import java.nio.ByteBuffer
import kotlin.concurrent.thread

/** Pasa el vídeo a la pantalla con el descodificador del teléfono. Cada imagen se enseña en cuanto está; si hay varias listas, solo la última. */
class VideoDecoder(width: Int, height: Int, header: H264Header, surface: Surface, private val onShown: () -> Unit) {
    private val codec = MediaCodec.createDecoderByType(MIME)
    @Volatile private var closed = false
    private val shower: Thread

    init {
        val format = MediaFormat.createVideoFormat(MIME, width, height)
        format.setByteBuffer("csd-0", ByteBuffer.wrap(header.sps))
        format.setByteBuffer("csd-1", ByteBuffer.wrap(header.pps))
        format.setInteger(MediaFormat.KEY_PRIORITY, 0) // En tiempo real.
        if (Build.VERSION.SDK_INT >= 30) format.setInteger(MediaFormat.KEY_LOW_LATENCY, 1)
        try {
            codec.configure(format, surface, null, 0)
            codec.setVideoScalingMode(MediaCodec.VIDEO_SCALING_MODE_SCALE_TO_FIT)
            codec.start()
        } catch (e: RuntimeException) {
            codec.release()
            throw e
        }
        shower = thread(name = "Orbe imagen", isDaemon = true, block = ::show)
    }

    /** False: se atascó o falló y hay que hacer otro. */
    fun feed(data: ByteArray, offset: Int, length: Int, whole: Boolean): Boolean = try {
        val i = codec.dequeueInputBuffer(200_000)
        val room = if (i >= 0) codec.getInputBuffer(i) else null
        if (room == null || room.capacity() < length) false
        else {
            room.clear()
            room.put(data, offset, length)
            codec.queueInputBuffer(i, 0, length, System.nanoTime() / 1000, if (whole) MediaCodec.BUFFER_FLAG_KEY_FRAME else 0)
            true
        }
    } catch (_: IllegalStateException) {
        false
    }

    private fun show() {
        val info = MediaCodec.BufferInfo()
        try {
            while (!closed) {
                var ready = codec.dequeueOutputBuffer(info, 20_000)
                if (ready < 0) continue
                while (true) {
                    val newer = codec.dequeueOutputBuffer(info, 0)
                    if (newer < 0) break
                    codec.releaseOutputBuffer(ready, false)
                    ready = newer
                }
                codec.releaseOutputBuffer(ready, true)
                onShown()
            }
        } catch (_: IllegalStateException) { // El siguiente feed() lo notará.
        }
    }

    fun close() {
        closed = true
        shower.join(500)
        runCatching { codec.stop() }
        codec.release()
    }

    companion object {
        private const val MIME = MediaFormat.MIMETYPE_VIDEO_AVC

        /** Lo más grande que admite este teléfono, hasta 1920×1080. */
        fun maxSize(): Pair<Int, Int> {
            val full = 1920 to 1080
            val format = MediaFormat.createVideoFormat(MIME, full.first, full.second)
            return if (runCatching { MediaCodecList(MediaCodecList.REGULAR_CODECS).findDecoderForFormat(format) }.getOrNull() != null) full else 1280 to 720
        }
    }
}

/** Los dos trozos con los que empieza un vídeo H.264 y que Android quiere por separado. */
class H264Header(val sps: ByteArray, val pps: ByteArray) {
    companion object {
        /** Null si esta imagen no los lleva. */
        fun find(data: ByteArray, offset: Int, length: Int): H264Header? {
            var sps: ByteArray? = null
            var pps: ByteArray? = null
            val end = offset + length
            var at = mark(data, offset, end)
            while (at < end) {
                val next = mark(data, at + 3, end)
                when (data.getOrElse(at + 3) { 0 }.toInt() and 0x1F) {
                    7 -> sps = piece(data, at, next)
                    8 -> pps = piece(data, at, next)
                    1, 5 -> break // Aquí ya empieza la imagen.
                }
                at = next
            }
            return H264Header(sps ?: return null, pps ?: return null)
        }

        /** Dónde está la siguiente marca 00 00 01, o [end]. */
        private fun mark(data: ByteArray, from: Int, end: Int): Int {
            for (i in from until end - 3) if (data[i] == ZERO && data[i + 1] == ZERO && data[i + 2] == ONE) return i
            return end
        }

        private fun piece(data: ByteArray, from: Int, to: Int): ByteArray {
            var last = to
            while (last > from && data[last - 1] == ZERO) last-- // El cero de más es de la marca siguiente.
            return byteArrayOf(0) + data.copyOfRange(from, last)
        }

        private const val ZERO: Byte = 0
        private const val ONE: Byte = 1
    }
}
