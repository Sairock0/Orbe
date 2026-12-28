package app.orbe.input

import android.annotation.SuppressLint
import android.content.Context
import android.view.HapticFeedbackConstants
import android.view.InputDevice
import android.view.MotionEvent
import android.view.View
import app.orbe.net.OrbeClient

/** Superficie táctil. Usa una vista clásica para recibir cada muestra del panel sin esperar al dibujo. */
@SuppressLint("ViewConstructor")
class TouchpadView(context: Context, private val client: OrbeClient) : View(context), PadOutput {
    var scrollSpeed = 1f
    var natural = true
    var vibrate = true
    var onTouching: (Boolean) -> Unit = {}
    private val engine = GestureEngine(this)
    private val density = resources.displayMetrics.density
    private val wake = Runnable { engine.tick(android.os.SystemClock.uptimeMillis()); schedule() }
    private val fling = Fling(this, ::scroll)

    var speed: Float
        get() = engine.speed
        set(value) { engine.speed = value }

    @SuppressLint("ClickableViewAccessibility") // Es un panel de movimiento libre; los clics también están como botones opcionales.
    override fun onTouchEvent(e: MotionEvent): Boolean {
        when (e.actionMasked) {
            MotionEvent.ACTION_DOWN, MotionEvent.ACTION_POINTER_DOWN -> {
                if (e.actionMasked == MotionEvent.ACTION_DOWN) {
                    requestUnbufferedDispatch(e)
                    parent?.requestDisallowInterceptTouchEvent(true)
                    fling.stop()
                    onTouching(true)
                }
                engine.down(finger(e, e.actionIndex), e.eventTime)
            }
            MotionEvent.ACTION_MOVE -> {
                for (h in 0 until e.historySize)
                    engine.move(List(e.pointerCount) { Finger(e.getPointerId(it), e.getHistoricalX(it, h) / density, e.getHistoricalY(it, h) / density) }, e.getHistoricalEventTime(h))
                engine.move(List(e.pointerCount) { finger(e, it) }, e.eventTime)
            }
            MotionEvent.ACTION_POINTER_UP, MotionEvent.ACTION_UP -> {
                if (engine.up(e.getPointerId(e.actionIndex), e.eventTime)) fling.start(engine.flingX, engine.flingY)
                if (e.actionMasked == MotionEvent.ACTION_UP) onTouching(false)
            }
            MotionEvent.ACTION_CANCEL -> {
                engine.cancel()
                onTouching(false)
            }
        }
        schedule()
        return true
    }

    // Un ratón o la rueda conectados a la tableta también sirven.
    override fun onGenericMotionEvent(e: MotionEvent): Boolean {
        if (e.actionMasked != MotionEvent.ACTION_SCROLL || !e.isFromSource(InputDevice.SOURCE_CLASS_POINTER)) return super.onGenericMotionEvent(e)
        client.wheel(e.getAxisValue(MotionEvent.AXIS_HSCROLL) * 120, e.getAxisValue(MotionEvent.AXIS_VSCROLL) * 120)
        return true
    }

    private fun finger(e: MotionEvent, i: Int) = Finger(e.getPointerId(i), e.getX(i) / density, e.getY(i) / density)

    private fun schedule() {
        removeCallbacks(wake)
        engine.wakeAt?.let { postDelayed(wake, (it - android.os.SystemClock.uptimeMillis()).coerceAtLeast(0)) }
    }

    override fun onDetachedFromWindow() {
        engine.cancel()
        fling.stop()
        removeCallbacks(wake)
        super.onDetachedFromWindow()
    }

    override fun move(dx: Float, dy: Float) = client.move(dx, dy)

    override fun scroll(dx: Float, dy: Float) {
        // 40 dp de dedo equivalen a un paso de rueda (120) con la velocidad normal.
        val k = 3f * scrollSpeed * if (natural) 1 else -1
        client.wheel(-dx * k, dy * k)
    }

    override fun zoom(steps: Int) = client.zoom(steps)

    override fun click(button: String) {
        client.button(button, "click")
        buzz(HapticFeedbackConstants.KEYBOARD_TAP)
    }

    override fun hold(button: String, down: Boolean) = client.button(button, if (down) "down" else "up")
    override fun dragStarted() = buzz(HapticFeedbackConstants.LONG_PRESS)

    override fun swipe(direction: Swipe) {
        when (direction) {
            Swipe.Up -> client.key("tab", "win")
            Swipe.Down -> client.key("d", "win")
            Swipe.Left -> client.key("tab", "alt", "shift")
            Swipe.Right -> client.key("tab", "alt")
        }
        buzz(HapticFeedbackConstants.KEYBOARD_TAP)
    }

    private fun buzz(kind: Int) {
        if (vibrate) performHapticFeedback(kind)
    }
}
