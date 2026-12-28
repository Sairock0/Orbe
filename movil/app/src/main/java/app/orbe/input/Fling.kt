package app.orbe.input

import android.os.SystemClock
import android.view.View
import kotlin.math.abs
import kotlin.math.exp

/** Inercia al soltar: sigue desplazando cada vez más despacio, al ritmo de la pantalla. */
class Fling(private val view: View, private val step: (dx: Float, dy: Float) -> Unit) {
    private var x = 0f
    private var y = 0f
    private var at = 0L

    /** Velocidad en dp/ms. */
    fun start(vx: Float, vy: Float) {
        x = vx
        y = vy
        if (abs(x) < MIN && abs(y) < MIN) return
        at = SystemClock.uptimeMillis()
        view.postOnAnimation(::go)
    }

    fun stop() {
        at = 0
    }

    private fun go() {
        if (at == 0L) return
        val now = SystemClock.uptimeMillis()
        val dt = (now - at).coerceIn(1, 50)
        at = now
        step(x * dt, y * dt)
        val decay = exp(-dt / 280f)
        x *= decay
        y *= decay
        if (abs(x) + abs(y) > 0.03f) view.postOnAnimation(::go) else at = 0
    }

    private companion object {
        const val MIN = 0.25f
    }
}
