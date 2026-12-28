package app.orbe.view

import android.annotation.SuppressLint
import android.content.Context
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.RectF
import android.os.SystemClock
import android.view.HapticFeedbackConstants
import android.view.MotionEvent
import android.view.SurfaceHolder
import android.view.SurfaceView
import android.view.View
import android.view.ViewGroup
import app.orbe.input.Finger
import app.orbe.input.Fling
import app.orbe.input.ScreenGestures
import app.orbe.input.ScreenOutput
import app.orbe.net.OrbeClient
import app.orbe.net.ViewSize

/**
 * La imagen del PC. El vídeo va directo a su propia superficie, que es lo que menos gasta; ampliarla y moverla lo hace
 * Android sin volver a pintar nada. Encima se dibuja solo el puntero.
 */
@SuppressLint("ViewConstructor")
class ScreenView(context: Context, private val client: OrbeClient, private val watcher: Watcher) : ViewGroup(context), ScreenOutput, SurfaceHolder.Callback {
    var scrollSpeed = 1f
    var natural = true
    var vibrate = true
    /** El teclado está abierto. */
    var typing = false
        set(value) {
            if (field == value) return
            field = value
            requestLayout()
        }
    /** Se tocó la imagen. */
    var onUse: () -> Unit = {}

    private val density = resources.displayMetrics.density
    private val viewport = Viewport()
    private val video = SurfaceView(context)
    private val pointer = PointerView(context)
    private val gestures = ScreenGestures(this)
    private val fling = Fling(this, ::scroll)
    private val wake = Runnable { gestures.tick(SystemClock.uptimeMillis()); schedule() }
    private var size: ViewSize? = null
    private var placedAt = 0L
    private var touching = false

    init {
        video.holder.addCallback(this)
        video.pivotX = 0f
        video.pivotY = 0f
        addView(video)
        addView(pointer)
        clipChildren = true
        clipToPadding = true
    }

    fun show(size: ViewSize?) {
        if (size == null || size == this.size) return
        val before = this.size
        this.size = size
        video.holder.setFixedSize(size.width, size.height)
        if (before == null || before.screen != size.screen || before.screenWidth != size.screenWidth || before.screenHeight != size.screenHeight)
            viewport.picture(size.screenWidth, size.screenHeight)
        requestLayout()
        place()
    }

    override fun onAttachedToWindow() {
        super.onAttachedToWindow()
        watcher.onPointer = { visible, x, y -> post { pointer.at(visible, x, y) } }
        watcher.onCursor = { post { pointer.shape(it) } }
    }

    override fun onDetachedFromWindow() {
        watcher.onPointer = { _, _, _ -> }
        watcher.onCursor = {}
        gestures.cancel()
        fling.stop()
        removeCallbacks(wake)
        super.onDetachedFromWindow()
    }

    override fun onMeasure(widthSpec: Int, heightSpec: Int) {
        val width = MeasureSpec.getSize(widthSpec)
        val height = MeasureSpec.getSize(heightSpec)
        setMeasuredDimension(width, height)
        viewport.view(width.toFloat(), height.toFloat())
        val (x, y) = pointer.spot()
        viewport.strip(typing, x, y)
        video.measure(exactly(viewport.fitWidth), exactly(viewport.fitHeight))
        pointer.measure(exactly(width.toFloat()), exactly(height.toFloat()))
    }

    private fun exactly(side: Float) = MeasureSpec.makeMeasureSpec(side.toInt().coerceAtLeast(1), MeasureSpec.EXACTLY)

    override fun onLayout(changed: Boolean, l: Int, t: Int, r: Int, b: Int) {
        video.layout(0, 0, video.measuredWidth, video.measuredHeight)
        pointer.layout(0, 0, r - l, b - t)
        place()
    }

    /** Coloca el vídeo según lo ampliado y movido. */
    private fun place() {
        video.scaleX = viewport.zoom
        video.scaleY = viewport.zoom
        video.translationX = viewport.left
        video.translationY = viewport.top
        pointer.invalidate()
    }

    // --- La superficie del vídeo ---

    override fun surfaceCreated(holder: SurfaceHolder) = watcher.attach(holder.surface)
    override fun surfaceChanged(holder: SurfaceHolder, format: Int, width: Int, height: Int) = Unit
    override fun surfaceDestroyed(holder: SurfaceHolder) = watcher.detach()

    // --- Los dedos ---

    @SuppressLint("ClickableViewAccessibility") // Es una imagen que se maneja entera con el dedo; no hay una acción que anunciar.
    override fun onTouchEvent(e: MotionEvent): Boolean {
        when (e.actionMasked) {
            MotionEvent.ACTION_DOWN, MotionEvent.ACTION_POINTER_DOWN -> {
                if (e.actionMasked == MotionEvent.ACTION_DOWN) {
                    parent?.requestDisallowInterceptTouchEvent(true)
                    fling.stop()
                    touching = true
                    onUse()
                }
                gestures.down(finger(e, e.actionIndex), e.eventTime)
            }
            MotionEvent.ACTION_MOVE -> gestures.move(List(e.pointerCount) { finger(e, it) }, e.eventTime)
            MotionEvent.ACTION_POINTER_UP, MotionEvent.ACTION_UP -> {
                if (gestures.up(e.getPointerId(e.actionIndex), e.eventTime)) fling.start(gestures.flingX, gestures.flingY)
                if (e.actionMasked == MotionEvent.ACTION_UP) touching = false
            }
            MotionEvent.ACTION_CANCEL -> {
                gestures.cancel()
                touching = false
            }
        }
        schedule()
        return true
    }

    private fun finger(e: MotionEvent, i: Int) = Finger(e.getPointerId(i), e.getX(i) / density, e.getY(i) / density)

    private fun schedule() {
        removeCallbacks(wake)
        gestures.wakeAt?.let { postDelayed(wake, (it - SystemClock.uptimeMillis()).coerceAtLeast(0)) }
    }

    override val zoomed get() = viewport.zoomed

    /** Lleva el puntero a donde está el dedo. */
    private fun point(x: Float, y: Float) {
        val size = size ?: return
        val (px, py) = viewport.at(x * density, y * density)
        placedAt = SystemClock.uptimeMillis()
        client.place(size.screen, px, py)
    }

    override fun click(button: String, x: Float, y: Float) {
        if (size == null) return
        point(x, y)
        client.button(button, "click")
        buzz(HapticFeedbackConstants.KEYBOARD_TAP)
    }

    override fun held() = buzz(HapticFeedbackConstants.LONG_PRESS)

    override fun press(x: Float, y: Float) {
        if (size == null) return
        point(x, y)
        client.button("l", "down")
    }

    override fun drag(x: Float, y: Float) {
        // El panel táctil da más puntos de los que hacen falta: con unos ochenta por segundo va igual de suave.
        if (SystemClock.uptimeMillis() - placedAt >= 12) point(x, y)
    }

    override fun release(x: Float, y: Float) {
        point(x, y)
        client.button("l", "up")
    }

    override fun aim(x: Float, y: Float) = point(x, y)

    override fun scroll(dx: Float, dy: Float) {
        val k = 3f * scrollSpeed * if (natural) 1 else -1
        client.wheel(-dx * k, dy * k)
    }

    override fun pan(dx: Float, dy: Float) {
        viewport.pan(dx * density, dy * density)
        place()
    }

    override fun pinch(factor: Float, x: Float, y: Float) {
        viewport.pinch(factor, x * density, y * density)
        place()
    }

    private fun buzz(kind: Int) {
        if (vibrate) performHapticFeedback(kind)
    }

    /** Dibuja el puntero con la forma que tiene en el PC: así se mueve sin esperar al vídeo y se ve aunque la imagen esté muy reducida. */
    private inner class PointerView(context: Context) : View(context) {
        private val paint = Paint(Paint.FILTER_BITMAP_FLAG)
        private val box = RectF()
        private var shape: Bitmap? = null
        private var visible = false
        private var x = 0
        private var y = 0

        fun shape(bitmap: Bitmap) {
            shape = bitmap
            invalidate()
        }

        fun at(visible: Boolean, x: Int, y: Int) {
            val moved = x != this.x || y != this.y
            this.visible = visible
            this.x = x
            this.y = y
            val size = size ?: return
            // Con la imagen ampliada, la vista va detrás del puntero cuando se mueve con el panel; con un dedo encima, no.
            if (visible && moved && !touching && viewport.follow(x.toFloat() / size.screenWidth, y.toFloat() / size.screenHeight)) place()
            invalidate()
        }

        /** Dónde está, de 0 a 1. */
        fun spot() = size?.let { x.toFloat() / it.screenWidth to y.toFloat() / it.screenHeight } ?: (0.5f to 0.5f)

        override fun onDraw(canvas: Canvas) {
            val size = size ?: return
            val shape = shape ?: return
            if (!visible) return
            val scale = viewport.width / size.screenWidth
            // Nunca más pequeño de lo que se distingue con el teléfono en la mano.
            val grown = maxOf(scale, MIN_POINTER * density / shape.height)
            val left = viewport.left + x * scale
            val top = viewport.top + y * scale
            box.set(left, top, left + shape.width * grown, top + shape.height * grown)
            canvas.clipRect(viewport.left, viewport.top, viewport.left + viewport.width, viewport.top + viewport.height)
            canvas.drawBitmap(shape, null, box, paint)
        }
    }

    private companion object {
        const val MIN_POINTER = 16f
    }
}
