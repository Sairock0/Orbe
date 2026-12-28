namespace Orbe.View;

/// <summary>El puntero de Windows como una imagen normal: RGBA con la transparencia ya aplicada, como la quiere Android.</summary>
internal sealed record CursorImage(int Width, int Height, byte[] Pixels)
{
    private const int Monochrome = 1, Color = 2, MaskedColor = 4;
    private const int MaxSide = 256;

    /// <summary>
    /// Windows da tres formatos. Dos tienen puntos que "invierten" lo que hay debajo (la barra de texto): aquí se pintan
    /// blancos con borde negro, que se ven sobre cualquier fondo.
    /// </summary>
    public static CursorImage? From(int type, int width, int height, int pitch, ReadOnlySpan<byte> data)
    {
        if (type == Monochrome) height /= 2; // Primero una máscara y debajo la otra.
        if (width is <= 0 or > MaxSide || height is <= 0 or > MaxSide || pitch * height * (type == Monochrome ? 2 : 1) > data.Length) return null;
        var pixels = new byte[width * height * 4];
        var inverted = new bool[width * height];
        var any = false;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                byte r, g, b, a;
                var invert = false;
                if (type == Monochrome)
                {
                    var bit = 0x80 >> (x & 7);
                    var keep = (data[y * pitch + (x >> 3)] & bit) != 0;
                    var flip = (data[(y + height) * pitch + (x >> 3)] & bit) != 0;
                    r = g = b = (byte)(flip ? 255 : 0);
                    a = (byte)(keep ? 0 : 255);
                    invert = keep && flip;
                }
                else
                {
                    var p = data.Slice(y * pitch + x * 4, 4);
                    (b, g, r, a) = (p[0], p[1], p[2], p[3]);
                    if (type == MaskedColor)
                    {
                        // Aquí la "transparencia" solo dice si el color se pinta (0) o se mezcla con lo de debajo (255). Mezclar negro no cambia nada.
                        var mix = a != 0;
                        invert = mix && (r | g | b) != 0;
                        a = (byte)(mix ? 0 : 255);
                    }
                }
                var i = y * width + x;
                any |= inverted[i] = invert;
                Put(pixels, i, r, g, b, a);
            }
        }
        if (any) Outline(pixels, inverted, width, height);
        return new(width, height, pixels);
    }

    private static void Outline(byte[] pixels, bool[] inverted, int width, int height)
    {
        for (var i = 0; i < inverted.Length; i++)
        {
            if (!inverted[i]) continue;
            Put(pixels, i, 255, 255, 255, 255);
            int x = i % width, y = i / width;
            for (var ny = Math.Max(0, y - 1); ny <= Math.Min(height - 1, y + 1); ny++)
                for (var nx = Math.Max(0, x - 1); nx <= Math.Min(width - 1, x + 1); nx++)
                {
                    var n = ny * width + nx;
                    if (!inverted[n] && pixels[n * 4 + 3] == 0) Put(pixels, n, 0, 0, 0, 255);
                }
        }
    }

    private static void Put(byte[] pixels, int i, byte r, byte g, byte b, byte a)
    {
        i *= 4;
        pixels[i] = (byte)(r * a / 255);
        pixels[i + 1] = (byte)(g * a / 255);
        pixels[i + 2] = (byte)(b * a / 255);
        pixels[i + 3] = a;
    }
}
