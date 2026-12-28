using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D11;
using Windows.Win32.Graphics.Dxgi;
using Windows.Win32.Graphics.Dxgi.Common;

namespace Orbe.View;

internal enum Seen { Nothing, Pointer, Image, Lost }

/// <summary>De dónde salen las imágenes: un monitor o, en las pruebas, un dibujo.</summary>
internal unsafe interface IScreenSource : IDisposable
{
    /// <summary>Cómo sale de la tarjeta; en un monitor girado, tumbada.</summary>
    Size Raw { get; }
    /// <summary>Tal como se ve.</summary>
    Size Size { get; }
    D3D11_VIDEO_PROCESSOR_ROTATION Turned { get; }
    /// <summary>Siempre la última imagen.</summary>
    ID3D11Texture2D* Image { get; }

    /// <summary>Espera a que cambie algo. El puntero va aparte: moverlo no obliga a mandar otra imagen.</summary>
    Seen Wait(uint timeoutMs);
    (bool Visible, int X, int Y) Pointer { get; }
    /// <summary>El dibujo del puntero si cambió desde la última vez.</summary>
    CursorImage? TakeCursor();
}

/// <summary>
/// Copia un monitor con Desktop Duplication: Windows solo avisa cuando algo cambia y la imagen no sale de la tarjeta gráfica.
/// Con la pantalla quieta no cuesta nada.
/// </summary>
internal sealed unsafe class MonitorSource : IScreenSource
{
    private readonly Gpu _gpu;
    private readonly Com<IDXGIOutputDuplication> _duplication;
    private readonly Com<ID3D11Texture2D> _image;
    private CursorImage? _cursor;
    private byte[] _shape = [];
    private bool _seen;

    private MonitorSource(Gpu gpu, Com<IDXGIOutputDuplication> duplication)
    {
        (_gpu, _duplication) = (gpu, duplication);
        DXGI_OUTDUPL_DESC desc;
        duplication.Ptr->GetDesc(&desc);
        Raw = new((int)desc.ModeDesc.Width, (int)desc.ModeDesc.Height);
        Turned = desc.Rotation switch
        {
            DXGI_MODE_ROTATION.DXGI_MODE_ROTATION_ROTATE90 => D3D11_VIDEO_PROCESSOR_ROTATION.D3D11_VIDEO_PROCESSOR_ROTATION_90,
            DXGI_MODE_ROTATION.DXGI_MODE_ROTATION_ROTATE180 => D3D11_VIDEO_PROCESSOR_ROTATION.D3D11_VIDEO_PROCESSOR_ROTATION_180,
            DXGI_MODE_ROTATION.DXGI_MODE_ROTATION_ROTATE270 => D3D11_VIDEO_PROCESSOR_ROTATION.D3D11_VIDEO_PROCESSOR_ROTATION_270,
            _ => D3D11_VIDEO_PROCESSOR_ROTATION.D3D11_VIDEO_PROCESSOR_ROTATION_IDENTITY
        };
        var sideways = desc.Rotation is DXGI_MODE_ROTATION.DXGI_MODE_ROTATION_ROTATE90 or DXGI_MODE_ROTATION.DXGI_MODE_ROTATION_ROTATE270;
        Size = sideways ? new(Raw.Height, Raw.Width) : Raw;
        _image = gpu.Texture(Raw.Width, Raw.Height, DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM, D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET | D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE);
    }

    /// <summary>Null: ahora Windows no deja (un aviso de permisos, la pantalla de la contraseña, un cambio de resolución).</summary>
    public static MonitorSource? Open(Gpu gpu)
    {
        IDXGIOutputDuplication* duplication;
        var result = gpu.Output.Ptr->DuplicateOutput(gpu.Device.Unknown, &duplication);
        if (result.Succeeded) return new(gpu, new(duplication));
        if (result == HRESULT.DXGI_ERROR_UNSUPPORTED) throw new NotSupportedException("Desktop Duplication");
        return null;
    }

    public Size Raw { get; }
    public Size Size { get; }
    public D3D11_VIDEO_PROCESSOR_ROTATION Turned { get; }
    public ID3D11Texture2D* Image => _image.Ptr;
    public (bool, int, int) Pointer { get; private set; }

    public Seen Wait(uint timeoutMs)
    {
        DXGI_OUTDUPL_FRAME_INFO info;
        IDXGIResource* raw;
        var result = _duplication.Ptr->AcquireNextFrame(timeoutMs, &info, &raw);
        if (result == HRESULT.DXGI_ERROR_WAIT_TIMEOUT) return Seen.Nothing;
        if (result.Failed) return Seen.Lost;
        using var resource = new Com<IDXGIResource>(raw);
        // La primera trae la pantalla entera aunque nada haya cambiado: con el PC quieto no habría otra en mucho rato.
        var changed = info.LastPresentTime != 0 || !_seen;
        _seen = true;
        if (changed)
        {
            using var texture = resource.As<ID3D11Texture2D>();
            _gpu.Context.Ptr->CopyResource((ID3D11Resource*)_image.Ptr, (ID3D11Resource*)texture.Ptr);
        }
        if (info.PointerShapeBufferSize > 0) ReadShape(info.PointerShapeBufferSize);
        if (info.LastMouseUpdateTime != 0) Pointer = (info.PointerPosition.Visible, info.PointerPosition.Position.X, info.PointerPosition.Position.Y);
        _duplication.Ptr->ReleaseFrame();
        return changed ? Seen.Image : Seen.Pointer;
    }

    private void ReadShape(uint size)
    {
        if (_shape.Length < size) _shape = new byte[size];
        DXGI_OUTDUPL_POINTER_SHAPE_INFO info;
        uint needed;
        fixed (byte* bytes = _shape) _duplication.Ptr->GetFramePointerShape(size, bytes, &needed, &info);
        _cursor = CursorImage.From((int)info.Type, (int)info.Width, (int)info.Height, (int)info.Pitch, _shape.AsSpan(0, (int)size));
    }

    public CursorImage? TakeCursor() => Interlocked.Exchange(ref _cursor, null);

    public void Dispose()
    {
        _image.Dispose();
        _duplication.Dispose();
    }
}
