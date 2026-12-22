using System.Diagnostics;
using System.Runtime.InteropServices;
using Orbe.Input;
using Orbe.Platform;

namespace Orbe.UI;

/// <summary>
/// Anillo que se cierra sobre el puntero al saltar de pantalla, para encontrarlo desde el sofá.
/// Se dibuja a mano en una ventana transparente que solo existe mientras dura la animación.
/// </summary>
internal static class CursorHighlight
{
    private const double Size = 260, DurationMs = 700;
    private static int _latest;

    public static void Play(int x, int y, double scale)
    {
        var turn = Interlocked.Increment(ref _latest); // Otro salto a mitad de la animación sustituye a este.
        new Thread(() =>
        {
            try
            {
                Animate(x, y, (int)(Size * scale), turn);
            }
            catch (Exception e)
            {
                Log.Error("anillo", e);
            }
        }) { IsBackground = true, Name = "Orbe anillo" }.Start();
    }

    /// <summary>Tamaño (1 → 0,2) y opacidad (1 → 0) del anillo según avanza la animación, de 0 a 1.</summary>
    internal static (double Scale, double Opacity) At(double progress)
    {
        progress = Math.Clamp(progress, 0, 1);
        return (1 - 0.8 * (1 - Math.Pow(1 - progress, 3)), 1 - Math.Pow(progress, 3));
    }

    /// <summary>Pinta el anillo centrado, con el borde suavizado, en píxeles BGRA con la transparencia ya aplicada.</summary>
    internal static void Draw(Span<uint> pixels, int size, double scale, double opacity)
    {
        pixels.Clear();
        double unit = size / 110.0, outer = 50 * unit * scale, inner = 44 * unit * scale, center = size / 2.0;
        int from = Math.Max(0, (int)(center - outer) - 1), to = Math.Min(size, (int)(center + outer) + 2);
        for (var row = from; row < to; row++)
        {
            var dy = row + 0.5 - center;
            for (var column = from; column < to; column++)
            {
                var dx = column + 0.5 - center;
                var distance = Math.Sqrt(dx * dx + dy * dy);
                var cover = Math.Min(Math.Clamp(outer - distance + 0.5, 0, 1), Math.Clamp(distance - inner + 0.5, 0, 1)) * opacity;
                if (cover <= 0) continue;
                uint Channel(int value) => (uint)Math.Round(value * cover);
                pixels[row * size + column] = Channel(0xFF) << 24 | Channel(0x8F) << 16 | Channel(0xB8) << 8 | Channel(0xD8);
            }
        }
    }

    private static unsafe void Animate(int x, int y, int size, int turn)
    {
        // Encima de todo, sin foco, sin salir en la barra de tareas y dejando pasar los clics.
        const uint exStyle = 0x00080000 | 0x20 | 0x80 | 0x08000000 | 0x8, popup = 0x80000000;
        var window = CreateWindowExW(exStyle, "STATIC", "", popup, 0, 0, size, size, 0, 0, 0, 0);
        if (window == 0) return;
        var screen = GetDC(0);
        var memory = CreateCompatibleDC(screen);
        var header = new BITMAPINFOHEADER { biSize = (uint)sizeof(BITMAPINFOHEADER), biWidth = size, biHeight = -size, biPlanes = 1, biBitCount = 32 };
        var bitmap = CreateDIBSection(memory, ref header, 0, out var bits, 0, 0);
        var previous = SelectObject(memory, bitmap);
        try
        {
            if (bitmap == 0) return;
            var pixels = new Span<uint>((void*)bits, size * size);
            var place = new Native.POINT { X = x - size / 2, Y = y - size / 2 };
            var extent = new Native.POINT { X = size, Y = size };
            var origin = new Native.POINT();
            uint blend = 0x01FF0000; // AC_SRC_ALPHA, opacidad completa
            var started = Stopwatch.GetTimestamp();
            for (var first = true; Volatile.Read(ref _latest) == turn; first = false)
            {
                var progress = Stopwatch.GetElapsedTime(started).TotalMilliseconds / DurationMs;
                if (progress >= 1) break;
                var (scale, opacity) = At(progress);
                Draw(pixels, size, scale, opacity);
                UpdateLayeredWindow(window, screen, ref place, ref extent, memory, ref origin, 0, ref blend, 2);
                if (first) ShowWindow(window, 8); // SW_SHOWNA: sin activarla
                while (PeekMessageW(out var message, 0, 0, 0, 1)) DispatchMessageW(ref message);
                if (DwmFlush() != 0) Thread.Sleep(15); // Un dibujo por cada refresco de la pantalla.
            }
        }
        finally
        {
            SelectObject(memory, previous);
            DeleteObject(bitmap);
            DeleteDC(memory);
            _ = ReleaseDC(0, screen);
            DestroyWindow(window);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth, biHeight;
        public ushort biPlanes, biBitCount;
        public uint biCompression, biSizeImage;
        public int biXPelsPerMeter, biYPelsPerMeter;
        public uint biClrUsed, biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG { public nint hwnd; public uint message; public nint wParam, lParam; public uint time; public int x, y; public uint extra; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowExW(uint exStyle, string type, string name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint module, nint param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint window, int how);
    [DllImport("user32.dll")] private static extern bool PeekMessageW(out MSG message, nint window, uint min, uint max, uint remove);
    [DllImport("user32.dll")] private static extern nint DispatchMessageW(ref MSG message);
    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("user32.dll")]
    private static extern bool UpdateLayeredWindow(nint window, nint screen, ref Native.POINT place, ref Native.POINT size, nint source, ref Native.POINT origin, uint key, ref uint blend, uint flags);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateDIBSection(nint dc, ref BITMAPINFOHEADER info, uint usage, out nint bits, nint section, uint offset);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
}
