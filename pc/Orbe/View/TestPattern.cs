#if DEBUG
using System.Drawing;
using System.Runtime.InteropServices;
using Windows.Win32.Graphics.Direct3D11;
using Windows.Win32.Graphics.Dxgi.Common;

namespace Orbe.View;

/// <summary>Para pruebas: un dibujo que se mueve en vez de la pantalla de verdad, que nunca sale en una prueba.</summary>
internal sealed unsafe class TestPattern : IScreenSource
{
    private const int Bar = 80;
    private readonly Gpu _gpu;
    private readonly Com<ID3D11Texture2D> _image;
    private readonly uint[] _pixels;
    private readonly long _start = Environment.TickCount64;
    private bool _drawn, _cursor = true;

    public TestPattern(Gpu gpu, int width, int height)
    {
        (_gpu, Raw) = (gpu, new(width, height));
        _image = gpu.Texture(width, height, DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM, D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET | D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE);
        _pixels = new uint[width * height];
    }

    public Size Raw { get; }
    public Size Size => Raw;
    public D3D11_VIDEO_PROCESSOR_ROTATION Turned => D3D11_VIDEO_PROCESSOR_ROTATION.D3D11_VIDEO_PROCESSOR_ROTATION_IDENTITY;
    public ID3D11Texture2D* Image => _image.Ptr;
    public (bool, int, int) Pointer { get; private set; }

    /// <summary>Seis segundos moviéndose, seis con solo el puntero y seis quieto del todo, para ver los tres casos.</summary>
    public Seen Wait(uint timeoutMs)
    {
        var time = Environment.TickCount64 - _start;
        var stage = time / 6000 % 3;
        if (stage == 2) time -= time % 6000;
        Pointer = (true, (int)(Raw.Width / 2 + Math.Cos(time / 900.0) * Raw.Width / 4), (int)(Raw.Height / 2 + Math.Sin(time / 900.0) * Raw.Height / 4));
        if (_drawn && stage > 0)
        {
            Thread.Sleep(10);
            return stage == 1 ? Seen.Pointer : Seen.Nothing;
        }
        Draw((int)(time / 4));
        _drawn = true;
        return Seen.Image;
    }

    private void Draw(int shift)
    {
        uint[] colors = [0xFFC02020, 0xFF20A040, 0xFF2050C0, 0xFFF0F0F0, 0xFF101010, 0xFFE0A020];
        var moving = Raw.Height * 2 / 3;
        for (var y = _drawn ? moving : 0; y < Raw.Height; y++)
        {
            if (y > moving) // Todas las filas de abajo son iguales.
            {
                _pixels.AsSpan(moving * Raw.Width, Raw.Width).CopyTo(_pixels.AsSpan(y * Raw.Width));
                continue;
            }
            for (var x = 0; x < Raw.Width; x++)
                // Arriba, franjas lisas para mirar los colores; en medio, líneas finas como las del texto; abajo, algo que se mueve.
                _pixels[y * Raw.Width + x] = y < Raw.Height / 3 ? colors[x * colors.Length / Raw.Width]
                    : y < moving ? (x / 2 + y / 2) % 4 == 0 || y % 16 == 0 ? 0xFF000000 : 0xFFFFFFFF
                    : (x + shift) / Bar % 2 == 0 ? 0xFF404040 : 0xFF9060D0;
        }
        fixed (uint* data = _pixels) _gpu.Context.Ptr->UpdateSubresource((ID3D11Resource*)_image.Ptr, 0, null, data, (uint)Raw.Width * 4, 0);
    }

    public CursorImage? TakeCursor()
    {
        if (!_cursor) return null;
        _cursor = false;
        const int side = 32;
        var arrow = new uint[side * side];
        for (var y = 0; y < side; y++)
            for (var x = 0; x <= y * 2 / 3; x++) arrow[y * side + x] = x == 0 || x == y * 2 / 3 || y == side - 1 ? 0xFF000000 : 0xFFFFFFFF;
        return new(side, side, MemoryMarshal.AsBytes<uint>(arrow).ToArray());
    }

    public void Dispose() => _image.Dispose();
}
#endif
