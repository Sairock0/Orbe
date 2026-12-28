package app.orbe.input

import kotlin.math.abs
import kotlin.math.hypot

/** Lo que el panel táctil pide hacer en el PC. */
interface PadOutput {
    fun move(dx: Float, dy: Float)
    fun scroll(dx: Float, dy: Float)
    fun zoom(steps: Int)
    fun click(button: String)
    fun hold(button: String, down: Boolean)
    fun swipe(direction: Swipe)
    /** Bajo los dedos hay una imagen: pellizcar la amplía aquí mismo, con [stretch], en vez de pedirle zoom al PC. */
    val picture get() = false
    fun stretch(factor: Float, x: Float, y: Float, dx: Float, dy: Float) = Unit
    /** El toque se convirtió en arrastre. */
    fun dragStarted()
}

enum class Swipe { Up, Down, Left, Right }

class Finger(val id: Int, val x: Float, val y: Float)

/**
 * Convierte dedos en órdenes de ratón. Distancias en dp y tiempos en ms, sin depender de Android
 * para poder probarlo entero.
 */
class GestureEngine(private val out: PadOutput) {
    var speed = 1f

    private enum class Mode { None, Move, Drag, Two, Scroll, Zoom, Three, Done }

    private val last = HashMap<Int, Finger>()
    private var mode = Mode.None
    private var startTime = 0L
    private var maxFingers = 0
    private var startX = 0f
    private var startY = 0f
    private var lastTime = 0L
    private var startSpread = 0f
    private var zoomSpread = 0f
    private var anchorX = 0f
    private var anchorY = 0f

    private var lastTapAt = NEVER
    private var lastTapX = 0f
    private var lastTapY = 0f
    private var dragCandidate = false
    private var pressed = false
    private var bufferedX = 0f
    private var bufferedY = 0f

    /** Velocidad de desplazamiento al soltar, en dp/ms, para la inercia. */
    var flingX = 0f
        private set
    var flingY = 0f
        private set

    /** Momento en que hay que volver a llamar a [tick], o null. */
    val wakeAt: Long?
        get() = when {
            mode == Mode.Drag && !pressed -> dragPressAt()
            mode == Mode.None && dragCandidate && last.size == 1 -> maxOf(startTime + HOLD_TO_DRAG, dragPressAt())
            else -> null
        }

    fun down(f: Finger, now: Long) {
        if (last.isEmpty()) {
            mode = Mode.None
            startTime = now
            lastTime = now
            maxFingers = 0
            flingX = 0f
            flingY = 0f
            startX = f.x
            startY = f.y
            dragCandidate = now - lastTapAt < DOUBLE_TAP && hypot(f.x - lastTapX, f.y - lastTapY) < 48
        }
        last[f.id] = f
        maxFingers = maxOf(maxFingers, last.size)
        if (mode == Mode.Drag || mode == Mode.Done) return
        when (last.size) {
            2 -> beginGroup(Mode.Two)
            3 -> beginGroup(Mode.Three)
        }
    }

    private fun beginGroup(m: Mode) {
        mode = m
        dragCandidate = false
        startSpread = spread()
        zoomSpread = startSpread
        anchorX = centerX()
        anchorY = centerY()
    }

    fun move(fingers: List<Finger>, now: Long) {
        val oldX = centerX()
        val oldY = centerY()
        for (f in fingers) if (last.containsKey(f.id)) last[f.id] = f
        if (last.isEmpty()) return
        val dx = centerX() - oldX
        val dy = centerY() - oldY
        val dt = (now - lastTime).coerceAtLeast(1)
        lastTime = now

        when (mode) {
            Mode.None -> if (last.size == 1) {
                val slop = if (now - startTime < 120) 6f else 2f
                if (hypot(centerX() - startX, centerY() - startY) > slop) {
                    if (dragCandidate) startDrag() else mode = Mode.Move
                    emitMove(dx, dy, now)
                }
            }
            Mode.Move, Mode.Drag -> emitMove(dx, dy, now)
            Mode.Two -> if (last.size == 2) decideTwo() // Al levantar un dedo el centro salta: no es movimiento.
            Mode.Scroll -> {
                out.scroll(dx, dy)
                flingX += (dx / dt - flingX) * 0.4f
                flingY += (dy / dt - flingY) * 0.4f
            }
            Mode.Zoom -> {
                val apart = spread()
                val steps = ((apart - zoomSpread) / ZOOM_STEP).toInt()
                if (out.picture) {
                    if (zoomSpread > 1 && apart > 1) out.stretch(apart / zoomSpread, centerX(), centerY(), dx, dy)
                    zoomSpread = apart
                } else if (steps != 0) {
                    out.zoom(steps)
                    zoomSpread += steps * ZOOM_STEP
                }
            }
            Mode.Three -> if (last.size == 3) {
                val sx = centerX() - anchorX
                val sy = centerY() - anchorY
                if (maxOf(abs(sx), abs(sy)) > SWIPE) {
                    out.swipe(if (abs(sx) > abs(sy)) (if (sx > 0) Swipe.Right else Swipe.Left) else if (sy > 0) Swipe.Down else Swipe.Up)
                    mode = Mode.Done
                }
            }
            Mode.Done -> Unit
        }
        tick(now)
    }

    private fun decideTwo() {
        val shift = hypot(centerX() - anchorX, centerY() - anchorY)
        val pinch = abs(spread() - startSpread)
        if (pinch > 16 && pinch > shift * 1.5f) {
            mode = Mode.Zoom
            zoomSpread = spread()
        } else if (shift > 5 && !(out.picture && pinch > shift * 1.5f)) { // Al ampliar una imagen es normal que un dedo se quede quieto.
            mode = Mode.Scroll
        }
    }

    private fun emitMove(dx: Float, dy: Float, now: Long) {
        if (mode == Mode.Move && last.size > 1) return
        // Ganancia fija: la aceleración la aplica Windows, como con un ratón. Una curva propia encima
        // cambiaría la ganancia a mitad de gesto y se notaría como retraso y luego salto.
        val gain = speed * MOVE_GAIN
        if (mode == Mode.Drag && !pressed) {
            bufferedX += dx * gain
            bufferedY += dy * gain
            if (now >= dragPressAt()) press()
        } else {
            out.move(dx * gain, dy * gain)
        }
    }

    private fun startDrag() {
        mode = Mode.Drag
        dragCandidate = false
        pressed = false
        bufferedX = 0f
        bufferedY = 0f
        out.dragStarted()
    }

    /**
     * El primer toque ya hizo clic al momento. Si pulsáramos ahora mismo para arrastrar, Windows lo tomaría
     * por un doble clic y abriría el archivo; por eso se espera a que pase ese plazo, guardando el movimiento.
     */
    private fun dragPressAt() = lastTapAt + WINDOWS_DOUBLE_CLICK

    private fun press() {
        pressed = true
        out.hold("l", true)
        if (bufferedX != 0f || bufferedY != 0f) out.move(bufferedX, bufferedY)
    }

    fun tick(now: Long) {
        if (mode == Mode.None && dragCandidate && last.size == 1 && now >= maxOf(startTime + HOLD_TO_DRAG, dragPressAt())) startDrag()
        if (mode == Mode.Drag && !pressed && now >= dragPressAt()) press()
    }

    /** Devuelve true si hubo desplazamiento y conviene seguir con inercia. */
    fun up(id: Int, now: Long): Boolean {
        if (last.remove(id) == null) return false
        if (last.isNotEmpty()) {
            if (mode == Mode.Scroll || mode == Mode.Zoom) {
                val wasScroll = mode == Mode.Scroll && now - lastTime < 40
                mode = Mode.Done
                return wasScroll
            }
            return false
        }
        val quick = now - startTime < if (maxFingers > 1) 320 else 260
        when (mode) {
            Mode.None -> if (quick) tap("l", now)
            Mode.Two -> if (quick) out.click("r")
            Mode.Three -> if (quick) out.click("m")
            Mode.Drag -> {
                if (!pressed) press()
                out.hold("l", false)
            }
            else -> Unit
        }
        val fling = mode == Mode.Scroll && now - lastTime < 40
        mode = Mode.None
        dragCandidate = false
        return fling
    }

    private fun tap(button: String, now: Long) {
        out.click(button)
        lastTapAt = now
        lastTapX = startX
        lastTapY = startY
    }

    /** Android canceló el gesto: no cuenta como toque y nada queda pulsado. */
    fun cancel() {
        if (mode == Mode.Drag && pressed) out.hold("l", false)
        last.clear()
        mode = Mode.None
        dragCandidate = false
        pressed = false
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
        /** Cuentas de ratón por dp de dedo, antes de la aceleración de Windows. */
        const val MOVE_GAIN = 2f
        const val DOUBLE_TAP = 280L
        const val HOLD_TO_DRAG = 180L
        const val WINDOWS_DOUBLE_CLICK = 510L
        const val ZOOM_STEP = 34f
        const val SWIPE = 42f
    }
}
