package app.orbe.view

/** Qué parte de la imagen se ve y a qué tamaño. Todo en píxeles del teléfono; los puntos de la imagen van de 0 a 1. */
class Viewport {
    private var viewWidth = 1f
    private var viewHeight = 1f
    private var aspect = 16f / 9
    /** 1: la imagen entera. */
    var zoom = 1f
        private set
    /** Esquina de arriba a la izquierda de la imagen. */
    var left = 0f
        private set
    var top = 0f
        private set

    val zoomed get() = zoom > 1.01f
    /** Tamaño de la imagen entera, sin ampliar. */
    val fitWidth get() = minOf(viewWidth, viewHeight * aspect)
    val fitHeight get() = fitWidth / aspect
    val width get() = fitWidth * zoom
    val height get() = fitHeight * zoom

    fun view(width: Float, height: Float) {
        if (width <= 0 || height <= 0 || width == viewWidth && height == viewHeight) return
        val (x, y) = at(viewWidth / 2, viewHeight / 2)
        viewWidth = width
        viewHeight = height
        put(x, y, viewWidth / 2, viewHeight / 2)
    }

    /** Otra pantalla o el mismo monitor girado: se empieza viéndola entera. */
    fun picture(width: Int, height: Int) {
        aspect = width.toFloat() / height
        zoom = 1f
        before = null
        settle()
    }

    /**
     * Con el teclado abierto y el teléfono tumbado queda una franja muy baja: en vez de encoger la imagen hasta no leerse,
     * se ve a todo lo ancho la parte que rodea a un punto, el puntero. Al cerrar el teclado vuelve lo de antes.
     */
    fun strip(on: Boolean, px: Float, py: Float) {
        if (on) {
            // El teclado sube poco a poco: con cada alto nuevo hay que volver a llenar el ancho.
            if (fitWidth > viewWidth * 0.6f || before != null && viewHeight == stripHeight) return
            before = before ?: zoom
            stripHeight = viewHeight
            zoom = (viewWidth / fitWidth).coerceIn(zoom, MAX_ZOOM)
        } else {
            zoom = before ?: return
            before = null
        }
        put(px, py, viewWidth / 2, viewHeight / 2)
    }

    private var before: Float? = null
    private var stripHeight = 0f

    /** A qué punto de la imagen corresponde uno del teléfono. Fuera de la imagen, al borde más cercano. */
    fun at(x: Float, y: Float): Pair<Float, Float> = ((x - left) / width).coerceIn(0f, 1f) to ((y - top) / height).coerceIn(0f, 1f)

    /** Amplía dejando quieto lo que hay bajo los dedos. */
    fun pinch(factor: Float, x: Float, y: Float) {
        val px = (x - left) / width
        val py = (y - top) / height
        zoom = (zoom * factor).coerceIn(1f, MAX_ZOOM)
        put(px, py, x, y)
    }

    fun pan(dx: Float, dy: Float) {
        left += dx
        top += dy
        settle()
    }

    /** Mueve la imagen lo justo para que un punto, el puntero, no se salga de la vista. True si hizo falta. */
    fun follow(px: Float, py: Float): Boolean {
        if (!zoomed) return false
        val marginX = viewWidth * MARGIN
        val marginY = viewHeight * MARGIN
        val x = left + px * width
        val y = top + py * height
        val (oldLeft, oldTop) = left to top
        pan(x.coerceIn(marginX, viewWidth - marginX) - x, y.coerceIn(marginY, viewHeight - marginY) - y)
        return left != oldLeft || top != oldTop
    }

    private fun put(px: Float, py: Float, x: Float, y: Float) {
        left = x - px * width
        top = y - py * height
        settle()
    }

    /** Sin huecos: si la imagen es más pequeña que la vista, va centrada; si es más grande, no se separa de los bordes. */
    private fun settle() {
        left = if (width <= viewWidth) (viewWidth - width) / 2 else left.coerceIn(viewWidth - width, 0f)
        top = if (height <= viewHeight) (viewHeight - height) / 2 else top.coerceIn(viewHeight - height, 0f)
    }

    private companion object {
        const val MAX_ZOOM = 6f
        const val MARGIN = 0.15f
    }
}
