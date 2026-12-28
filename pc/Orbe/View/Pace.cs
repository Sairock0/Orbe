namespace Orbe.View;

/// <summary>
/// Que lo que se ve sea siempre de ahora. El teléfono contesta cada imagen que recibe; con unas pocas sin contestar no se manda
/// ninguna más, así que una Wi-Fi lenta se salta imágenes en vez de ir acumulando retraso. Si va justa, baja la calidad.
/// </summary>
internal sealed class Pace(int best)
{
    /// <summary>Imágenes en camino a la vez.</summary>
    public const int MaxOnTheWay = 3;
    private const int SlowMs = 120, FastMs = 60;
    private const int Lowest = 4; // Hasta la cuarta parte de la calidad de partida.

    private readonly Lock _gate = new();
    private readonly Queue<long> _times = new();
    private long _sent, _received, _goodSince = -1;
    private int _slow, _divisor = 1;

    public int Bitrate { get { lock (_gate) return best / _divisor; } }

    public bool Room { get { lock (_gate) return _sent - _received < MaxOnTheWay; } }

    public void Sent(long now)
    {
        lock (_gate)
        {
            _sent++;
            _times.Enqueue(now);
        }
    }

    /// <param name="count">Cuántas ha recibido en total. True: hay que cambiar la calidad.</param>
    public bool Received(long count, long now)
    {
        lock (_gate)
        {
            if (count <= _received || count > _sent) return false;
            var before = _divisor;
            while (_received < count)
            {
                _received++;
                Judge(now - _times.Dequeue(), now);
            }
            return _divisor != before;
        }
    }

    private void Judge(long took, long now)
    {
        if (took > SlowMs)
        {
            _goodSince = -1;
            if (++_slow < 4) return;
            _slow = 0;
            _divisor = Math.Min(Lowest, _divisor * 2);
        }
        else if (took < FastMs)
        {
            _slow = 0;
            if (_goodSince < 0) _goodSince = now;
            if (_divisor == 1 || now - _goodSince < 8000) return; // Subir, con calma: si no, estaría cambiando todo el rato.
            _goodSince = now;
            _divisor /= 2;
        }
    }
}

/// <summary>Tamaño del vídeo: el del monitor, encogido si no cabe. Siempre par, como pide H.264.</summary>
internal static class VideoSize
{
    public static (int Width, int Height) Fit(int width, int height, int maxWidth, int maxHeight)
    {
        // Un monitor de pie en un teléfono que admite 1920×1080 cabe tumbado: los límites se giran con él.
        if (width < height != maxWidth < maxHeight) (maxWidth, maxHeight) = (maxHeight, maxWidth);
        var scale = Math.Min(1.0, Math.Min((double)maxWidth / width, (double)maxHeight / height));
        return (Even(width * scale), Even(height * scale));
    }

    private static int Even(double side) => Math.Max(64, (int)Math.Round(side / 2) * 2);

    /// <summary>Unos 8 Mbps a 1920×1080: de sobra para leer texto y poco para cualquier Wi-Fi.</summary>
    public static int Bitrate(int width, int height) => (int)Math.Clamp((long)width * height * 4, 2_000_000, 8_000_000);
}
