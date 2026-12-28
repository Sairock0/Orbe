using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D;
using Windows.Win32.Graphics.Direct3D11;
using Windows.Win32.Graphics.Dxgi;
using Windows.Win32.Graphics.Dxgi.Common;
using Windows.Win32.Media.MediaFoundation;
using Orbe.Input;

namespace Orbe.View;

/// <summary>La tarjeta gráfica a la que está enchufado un monitor, y ese monitor.</summary>
internal sealed unsafe class Gpu : IDisposable
{
    public required Com<ID3D11Device> Device { get; init; }
    public required Com<ID3D11DeviceContext> Context { get; init; }
    public required Com<IDXGIOutput1> Output { get; init; }
    /// <summary>Cuál es, para pedir el codificador de esa misma tarjeta: así la imagen no sale de ella.</summary>
    public required LUID Adapter { get; init; }

    /// <summary>Null si ese monitor ya no está.</summary>
    public static Gpu? For(Display display)
    {
        void* raw;
        fixed (Guid* id = &IDXGIFactory1.IID_Guid) PInvoke.CreateDXGIFactory1(id, &raw).ThrowOnFailure();
        using var factory = new Com<IDXGIFactory1>((IDXGIFactory1*)raw);
        for (uint a = 0; ; a++)
        {
            IDXGIAdapter1* found;
            if (factory.Ptr->EnumAdapters1(a, &found).Failed) return null;
            using var adapter = new Com<IDXGIAdapter1>(found);
            for (uint o = 0; ; o++)
            {
                IDXGIOutput* screen;
                if (adapter.Ptr->EnumOutputs(o, &screen).Failed) break;
                using var output = new Com<IDXGIOutput>(screen);
                var r = output.Ptr->GetDesc().DesktopCoordinates;
                if ((r.left, r.top, r.right, r.bottom) != (display.Left, display.Top, display.Right, display.Bottom)) continue;
                return Open(adapter, output.As<IDXGIOutput1>());
            }
        }
    }

    private static Gpu Open(Com<IDXGIAdapter1> adapter, Com<IDXGIOutput1> output)
    {
        ID3D11Device* device;
        ID3D11DeviceContext* context;
        PInvoke.D3D11CreateDevice((IDXGIAdapter*)adapter.Ptr, D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_UNKNOWN, default,
            D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT | D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_VIDEO_SUPPORT,
            null, 0, PInvoke.D3D11_SDK_VERSION, &device, null, &context).ThrowOnFailure();
        var gpu = new Gpu { Device = new(device), Context = new(context), Output = output, Adapter = adapter.Ptr->GetDesc1().AdapterLuid };
        using var threads = gpu.Context.As<ID3D11Multithread>(); // El codificador usa la tarjeta desde sus propios hilos.
        threads.Ptr->SetMultithreadProtected(true);
        return gpu;
    }

    public Com<ID3D11Texture2D> Texture(int width, int height, DXGI_FORMAT format, D3D11_BIND_FLAG bind, D3D11_USAGE usage = D3D11_USAGE.D3D11_USAGE_DEFAULT,
        D3D11_CPU_ACCESS_FLAG cpu = 0)
    {
        var desc = new D3D11_TEXTURE2D_DESC
        {
            Width = (uint)width, Height = (uint)height, MipLevels = 1, ArraySize = 1, Format = format, SampleDesc = new() { Count = 1 },
            Usage = usage, BindFlags = bind, CPUAccessFlags = cpu
        };
        ID3D11Texture2D* texture;
        Device.Ptr->CreateTexture2D(&desc, null, &texture);
        return new(texture);
    }

    public void Dispose()
    {
        Output.Dispose();
        Context.Dispose();
        Device.Dispose();
    }
}

/// <summary>Encoge la imagen y la pasa a los colores del vídeo, todo dentro de la tarjeta gráfica.</summary>
internal sealed unsafe class FrameConverter : IDisposable
{
    /// <summary>Imágenes que puede tener a la vez el codificador entre manos.</summary>
    private const int Slots = 4;

    private readonly Gpu _gpu;
    private readonly Com<ID3D11VideoContext1> _context;
    private readonly Com<ID3D11VideoProcessorEnumerator> _kinds;
    private readonly Com<ID3D11VideoProcessor> _processor;
    private readonly Com<ID3D11VideoProcessorInputView> _input;
    private readonly Com<ID3D11Texture2D>[] _targets = new Com<ID3D11Texture2D>[Slots];
    private readonly Com<ID3D11VideoProcessorOutputView>[] _views = new Com<ID3D11VideoProcessorOutputView>[Slots];
    private int _next;

    public FrameConverter(Gpu gpu, IScreenSource source, int width, int height)
    {
        _gpu = gpu;
        using var video = gpu.Device.As<ID3D11VideoDevice>();
        _context = gpu.Context.As<ID3D11VideoContext1>();
        var rate = new DXGI_RATIONAL { Numerator = 60, Denominator = 1 };
        var content = new D3D11_VIDEO_PROCESSOR_CONTENT_DESC
        {
            InputFrameFormat = D3D11_VIDEO_FRAME_FORMAT.D3D11_VIDEO_FRAME_FORMAT_PROGRESSIVE, InputFrameRate = rate, OutputFrameRate = rate,
            InputWidth = (uint)source.Raw.Width, InputHeight = (uint)source.Raw.Height, OutputWidth = (uint)width, OutputHeight = (uint)height,
            Usage = D3D11_VIDEO_USAGE.D3D11_VIDEO_USAGE_PLAYBACK_NORMAL
        };
        ID3D11VideoProcessorEnumerator* kinds;
        video.Ptr->CreateVideoProcessorEnumerator(&content, &kinds);
        _kinds = new(kinds);
        ID3D11VideoProcessor* processor;
        video.Ptr->CreateVideoProcessor(kinds, 0, &processor);
        _processor = new(processor);
        _context.Ptr->VideoProcessorSetStreamFrameFormat(processor, 0, D3D11_VIDEO_FRAME_FORMAT.D3D11_VIDEO_FRAME_FORMAT_PROGRESSIVE);
        _context.Ptr->VideoProcessorSetStreamAutoProcessingMode(processor, 0, false); // Sin "mejoras" del fabricante: cambian los colores y cuestan.
        _context.Ptr->VideoProcessorSetStreamColorSpace1(processor, 0, DXGI_COLOR_SPACE_TYPE.DXGI_COLOR_SPACE_RGB_FULL_G22_NONE_P709);
        _context.Ptr->VideoProcessorSetOutputColorSpace1(processor, DXGI_COLOR_SPACE_TYPE.DXGI_COLOR_SPACE_YCBCR_STUDIO_G22_LEFT_P709);
        if (source.Turned != D3D11_VIDEO_PROCESSOR_ROTATION.D3D11_VIDEO_PROCESSOR_ROTATION_IDENTITY)
            _context.Ptr->VideoProcessorSetStreamRotation(processor, 0, true, source.Turned);

        var from = new D3D11_VIDEO_PROCESSOR_INPUT_VIEW_DESC { ViewDimension = D3D11_VPIV_DIMENSION.D3D11_VPIV_DIMENSION_TEXTURE2D };
        ID3D11VideoProcessorInputView* input;
        video.Ptr->CreateVideoProcessorInputView((ID3D11Resource*)source.Image, kinds, &from, &input);
        _input = new(input);
        var to = new D3D11_VIDEO_PROCESSOR_OUTPUT_VIEW_DESC { ViewDimension = D3D11_VPOV_DIMENSION.D3D11_VPOV_DIMENSION_TEXTURE2D };
        for (var i = 0; i < Slots; i++)
        {
            _targets[i] = gpu.Texture(width, height, DXGI_FORMAT.DXGI_FORMAT_NV12, D3D11_BIND_FLAG.D3D11_BIND_RENDER_TARGET);
            ID3D11VideoProcessorOutputView* view;
            video.Ptr->CreateVideoProcessorOutputView((ID3D11Resource*)_targets[i].Ptr, kinds, &to, &view);
            _views[i] = new(view);
        }
    }

    public ID3D11Texture2D* Convert()
    {
        var slot = _next++ % Slots;
        var stream = new D3D11_VIDEO_PROCESSOR_STREAM { Enable = true, pInputSurface = _input.Ptr };
        _context.Ptr->VideoProcessorBlt(_processor.Ptr, _views[slot].Ptr, 0, 1, &stream);
        return _targets[slot].Ptr;
    }

    public void Dispose()
    {
        foreach (var v in _views) v?.Dispose();
        foreach (var t in _targets) t?.Dispose();
        _input.Dispose();
        _processor.Dispose();
        _kinds.Dispose();
        _context.Dispose();
    }
}
