package app.orbe.net

import java.nio.ByteBuffer
import javax.crypto.Cipher
import javax.crypto.spec.GCMParameterSpec
import javax.crypto.spec.SecretKeySpec

/** Paquete UDP de movimiento: cabecera de 20 bytes + totales cifrados con AES-256-GCM. Ver docs/PROTOCOLO.md. */
class PointerPacket(key: ByteArray, private val session: Long) {
    private val key = SecretKeySpec(key, "AES")
    private val cipher = Cipher.getInstance("AES/GCM/NoPadding")

    fun seal(seq: Long, x: Int, y: Int, wheelX: Int, wheelY: Int): ByteArray {
        val header = ByteBuffer.allocate(HEADER).put('O'.code.toByte()).put('R'.code.toByte()).put(1).put(TYPE_POINTER)
            .putLong(session).putLong(seq).array()
        val nonce = ByteBuffer.allocate(12).putInt(0).putLong(seq).array()
        val body = ByteBuffer.allocate(16).putInt(x).putInt(y).putInt(wheelX).putInt(wheelY).array()
        cipher.init(Cipher.ENCRYPT_MODE, key, GCMParameterSpec(128, nonce))
        cipher.updateAAD(header)
        return header + cipher.doFinal(body)
    }

    companion object {
        const val HEADER = 20
        const val TYPE_POINTER: Byte = 1
        const val TYPE_FIND: Byte = 2
        const val TYPE_FOUND: Byte = 3
    }
}
