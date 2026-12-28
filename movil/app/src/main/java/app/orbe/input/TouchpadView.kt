package app.orbe.input

import android.annotation.SuppressLint
import android.content.Context
import android.view.MotionEvent
import android.view.View
import app.orbe.net.OrbeClient

/** Superficie táctil. Usa una vista clásica para recibir cada muestra del panel sin esperar al dibujo. */
@SuppressLint("ViewConstructor")
class TouchpadView(context: Context, client: OrbeClient) : View(context) {
    val pad = PadTouch(this, client)

    @SuppressLint("ClickableViewAccessibility") // Es un panel de movimiento libre; los clics también están como botones opcionales.
    override fun onTouchEvent(e: MotionEvent) = pad.onTouchEvent(e)

    override fun onGenericMotionEvent(e: MotionEvent) = pad.onGenericMotionEvent(e) || super.onGenericMotionEvent(e)

    override fun onDetachedFromWindow() {
        pad.stop()
        super.onDetachedFromWindow()
    }
}
