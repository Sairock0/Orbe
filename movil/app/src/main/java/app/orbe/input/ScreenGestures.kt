package app.orbe.input

import kotlin.math.abs
import kotlin.math.hypot

/** Lo que piden los dedos sobre la imagen de la pantalla. Los puntos son los del dedo, en dp. */
interface ScreenOutput {
    val zoomed: Boolean
    fun click(button: String, x: Float, y: Float)
    /** El dedo se quedó quieto: al soltarlo será un clic derecho y, si se mueve, un arrastre. */
    fun held()
    fun press(x: Float, y: Float)
    fun drag(x: Float, y: Float)
    fun release(x: Float, y: Float)
    /** Va a empezar a desplazarse lo que haya en ese punto. */
    fun aim(x: Float, y: Float)
    fun scroll(dx: Float, dy: Float)
    fun pan(dx: Float, dy: Float)
    fun pinch(factor: Float, x: Float, y: Float)
}

/**
 * Tocar la imagen es tocar el PC: un toque es un clic ahí mismo. Distancias en dp y tiempos en ms, sin depender de Android
 * para poder probarlo entero, como [GestureEngine].
 */
class ScreenGestures(private val out: ScreenOutput) {
    private enum class Mode { None, Held, Drag, Pan, Scroll, Two, TwoScroll, Pinch, Done }

    private val last = LinkedHashMap<Int, Finger>()
    private var mode = Mode.None
    private var startTime = 0L
    private var startX = 0f
    private var startY = 0f
    private var anchorX = 0f
    private var anchorY = 0f
    private var spread = 0f
    private var lastTime = 0L
    private var dragging = 0
    private var tapAt = NEVER
    private var tapX = 0f
    private var tapY = 0f

    /** Velocidad al soltar, en dp/ms, para la inercia. */
    var flingX = 0f
        private set
    var flingY = 0f
        private set

    /** Momento en que hay que volver a llamar a [tick], o null. */
    val wakeAt: Long? get() = if (mode == Mode.None && last.size == 1) startTime + HOLD else null

    fun down(f: Finger, now: Long) {
        if (last.isEmpty()) {
            mode = Mode.None
            startTime = now
            lastTime = now
            startX = f.x
            startY = f.y
            flingX = 0f
            flingY = 0f
        }
        last[f.id] = f
        if (last.size != 2 || mode == Mode.Held || mode == Mode.Drag || mode == Mode.Done) {
            if (last.size > 2 && mode != Mode.Drag) mode = Mode.Done
            return
        }
        mode = Mode.Two
        spread = spread()
        anchorX = centerX()
        anchorY = centerY()
    }

    fun move(fingers: List<Finger>, now: Long) {
        if (last.isEmpty()) return
        tick(now) // Antes de mover: si ya pasó el tiempo, este movimiento es un arrastre.
        val oldX = centerX()
        val oldY = centerY()
        for (f in fingers) if (last.containsKey(f.id)) last[f.id] = f
        val dx = centerX() - oldX
        val dy = centerY() - oldY
        val dt = (now - lastTime).coerceAtLeast(1)
        lastTime = now
        val finger = last.values.first()
        val away = hypot(finger.x - startX, finger.y - startY)
        when (mode) {
            Mode.None -> if (away > SLOP) {
                if (out.zoomed) {
                    mode = Mode.Pan
                    out.pan(finger.x - startX, finger.y - startY)
                } else {
                    mode = Mode.Scroll
                    out.aim(startX, startY)
                }
            }
            Mode.Held -> if (away > SLOP) {
                mode = Mode.Drag
                dragging = finger.id
                out.press(startX, startY)
                out.drag(finger.x, finger.y)
            }
            Mode.Drag -> out.drag(finger.x, finger.y)
            Mode.Pan -> out.pan(dx, dy)
            Mode.Scroll, Mode.TwoScroll -> {
                out.scroll(dx, dy)
                flingX += (dx / dt - flingX) * 0.4f
                flingY += (dy / dt - flingY) * 0.4f
            }
            Mode.Two -> if (last.size == 2) {
                val shift = hypot(centerX() - anchorX, centerY() - anchorY)
                val pinched = abs(spread() - spread)
                if (pinched > 12 && pinched > shift * 1.2f) {
                    mode = Mode.Pinch
                    spread = spread()
                } else if (shift > SLOP) {
                    mode = Mode.TwoScroll
                    out.aim(anchorX, anchorY)
                }
            }
            Mode.Pinch -> if (last.size == 2) {
                out.pan(dx, dy)
                val now2 = spread()
                if (spread > 1 && now2 > 1) out.pinch(now2 / spread, centerX(), centerY())
                spread = now2
            }
            Mode.Done -> Unit
        }
    }

    fun tick(now: Long) {
        if (mode != Mode.None || last.size != 1 || now < startTime + HOLD) return
        mode = Mode.Held
        out.held()
    }

    /** Devuelve true si hubo desplazamiento y conviene seguir con inercia. */
    fun up(id: Int, now: Long): Boolean {
        val finger = last.remove(id) ?: return false
        val fling = (mode == Mode.Scroll || mode == Mode.TwoScroll) && now - lastTime < 40
        if (last.isNotEmpty()) {
            if (mode == Mode.Two && now - startTime < TWO_TAP) {
                out.click("r", startX, startY)
                mode = Mode.Done
            } else if (mode != Mode.Drag) {
                mode = Mode.Done // Al levantar un dedo el centro salta: lo que queda no es movimiento.
            } else if (id == dragging) {
                out.release(finger.x, finger.y)
                mode = Mode.Done
            }
            return fling
        }
        when (mode) {
            Mode.None -> tap(now)
            Mode.Held -> out.click("r", startX, startY)
            Mode.Drag -> out.release(finger.x, finger.y)
            else -> Unit
        }
        mode = Mode.None
        return fling
    }

    /** El segundo toque de un doble clic nunca cae justo encima del primero, y Windows lo exige: se repite el mismo punto. */
    private fun tap(now: Long) {
        val again = now - tapAt < DOUBLE_TAP && hypot(startX - tapX, startY - tapY) < SAME_PLACE
        if (!again) {
            tapX = startX
            tapY = startY
        }
        tapAt = if (again) NEVER else now
        out.click("l", tapX, tapY)
    }

    /** Android canceló el gesto: no cuenta como toque y nada queda pulsado. */
    fun cancel() {
        if (mode == Mode.Drag) last.values.firstOrNull()?.let { out.release(it.x, it.y) }
        last.clear()
        mode = Mode.None
    }

    private fun centerX() = last.values.map { it.x }.average().toFloat()
    private fun centerY() = last.values.map { it.y }.average().toFloat()
    private fun spread(): Float {
        if (last.size < 2) return 0f
        val (a, b) = last.values.take(2)
        return hypot(a.x - b.x, a.y - b.y)
    }

    private companion object {
        const val NEVER = -100_000L
        const val SLOP = 8f
        const val HOLD = 380L
        const val DOUBLE_TAP = 420L
        const val TWO_TAP = 320L
        const val SAME_PLACE = 28f
    }
}
