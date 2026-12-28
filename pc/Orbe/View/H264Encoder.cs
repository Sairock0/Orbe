using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D11;
using Windows.Win32.Graphics.Dxgi.Common;
using Windows.Win32.Media.MediaFoundation;
using Windows.Win32.System.Com;
using Windows.Win32.System.Variant;

namespace Orbe.View;

/// <summary>
/// Convierte las imágenes en vídeo H.264 con el codificador de la tarjeta gráfica o, si no tiene, con el de Windows, que gasta más.
/// Está puesto para que cada imagen salga en cuanto entra: nada de guardar varias para comprimir mejor.
/// </summary>
internal sealed unsafe class H264Encoder : IDisposable
{
    /// <summary>Imágenes a la vez dentro del codificador. Menos que las que guarda <see cref="FrameConverter"/>: así no se pisan.</summary>
    private const int MaxInside = 3;
    private const uint NeedInput = 601, HaveOutput = 602; // METransformNeedInput, METransformHaveOutput

    private readonly Gpu _gpu;
    private readonly int _width, _height, _fps;
    private readonly Action<byte[], int, bool> _output;
    private readonly Com<IMFTransform> _transform;
    private readonly Com<ICodecAPI>? _settings;
    private readonly Com<IMFDXGIDeviceManager>? _manager;
    private readonly Com<IMFMediaEventGenerator>? _events;
    private readonly Com<ID3D11Texture2D>? _readable;
    private readonly bool _makesSamples;
    private readonly uint _sampleSize;
    private byte[] _buffer = new byte[256 * 1024], _header = [];
    private int _wanted, _inside;
    private long _frames;
    private volatile bool _failed, _closing;

    /// <param name="output">Recibe cada imagen comprimida: el búfer, cuánto ocupa y si es completa. Llega desde otro hilo.</param>
    public H264Encoder(Gpu gpu, int width, int height, int fps, int bitrate, Action<byte[], int, bool> output, bool software = false)
    {
        (_gpu, _width, _height, _fps, _output) = (gpu, width, height, fps, output);
        _transform = (software ? null : Find(hardware: true)) ?? Find(hardware: false) ?? throw new NotSupportedException("H.264");
        using var attributes = Attributes();
        uint async = 0;
        try { if (attributes is not null) attributes.Ptr->GetUINT32(PInvoke.MF_TRANSFORM_ASYNC, out async); } catch (COMException) { }
        Hardware = async != 0;
        if (attributes is not null)
        {
            if (Hardware) attributes.Ptr->SetUINT32(PInvoke.MF_TRANSFORM_ASYNC_UNLOCK, 1);
            try { attributes.Ptr->SetUINT32(PInvoke.MF_LOW_LATENCY, 1); } catch (COMException) { }
        }
        if (Hardware)
        {
            IMFDXGIDeviceManager* manager;
            PInvoke.MFCreateDXGIDeviceManager(out var token, &manager).ThrowOnFailure();
            _manager = new(manager);
            manager->ResetDevice(gpu.Device.Unknown, token);
            _transform.Ptr->ProcessMessage(MFT_MESSAGE_TYPE.MFT_MESSAGE_SET_D3D_MANAGER, (nuint)manager);
        }
        else
        {
            _readable = gpu.Texture(width, height, DXGI_FORMAT.DXGI_FORMAT_NV12, 0, D3D11_USAGE.D3D11_USAGE_STAGING, D3D11_CPU_ACCESS_FLAG.D3D11_CPU_ACCESS_READ);
        }

        _settings = _transform.TryAs<ICodecAPI>();
        Set<CODECAPI_AVEncCommonRateControlMode>((uint)eAVEncCommonRateControlMode.eAVEncCommonRateControlMode_CBR);
        Set<CODECAPI_AVEncCommonMeanBitRate>((uint)bitrate);
        Set<CODECAPI_AVLowLatencyMode>(true);
        Set<CODECAPI_AVEncMPVDefaultBPictureCount>(0u);
        Set<CODECAPI_AVEncMPVGOPSize>(1u << 20); // Imágenes completas solo cuando se piden: por TCP no se pierde ninguna.

        using (var type = MediaType(PInvoke.MFVideoFormat_H264))
        {
            type.Ptr->SetUINT32(PInvoke.MF_MT_AVG_BITRATE, (uint)bitrate);
            type.Ptr->SetUINT32(PInvoke.MF_MT_MPEG2_PROFILE, (uint)eAVEncH264VProfile.eAVEncH264VProfile_Main); // El que todo Android entiende.
            _transform.Ptr->SetOutputType(0, type.Ptr, 0);
        }
        using (var type = MediaType(PInvoke.MFVideoFormat_NV12)) _transform.Ptr->SetInputType(0, type.Ptr, 0);

        MFT_OUTPUT_STREAM_INFO info;
        _transform.Ptr->GetOutputStreamInfo(0, &info);
        _makesSamples = (info.dwFlags & 0x300) != 0; // MFT_OUTPUT_STREAM_PROVIDES_SAMPLES o CAN_PROVIDE_SAMPLES
        _sampleSize = Math.Max(info.cbSize, (uint)(width * height * 3 / 2));

        _transform.Ptr->ProcessMessage(MFT_MESSAGE_TYPE.MFT_MESSAGE_NOTIFY_BEGIN_STREAMING, 0);
        _transform.Ptr->ProcessMessage(MFT_MESSAGE_TYPE.MFT_MESSAGE_NOTIFY_START_OF_STREAM, 0);
        if (!Hardware) return;
        _events = _transform.As<IMFMediaEventGenerator>();
        new Thread(Listen) { IsBackground = true, Name = "Orbe vídeo" }.Start();
    }

    /// <summary>Lo hace la tarjeta gráfica.</summary>
    public bool Hardware { get; }

    /// <summary>Se estropeó (por ejemplo, se reinició el controlador de la gráfica): hay que hacer otro.</summary>
    public bool Failed => _failed;

    public bool Ready => !_failed && Volatile.Read(ref _inside) < MaxInside && (!Hardware || Volatile.Read(ref _wanted) > 0);

    /// <summary>Calidad del vídeo, sin volver a empezar.</summary>
    public void SetBitrate(int bitrate) => Set<CODECAPI_AVEncCommonMeanBitRate>((uint)bitrate);

    /// <param name="whole">Una imagen completa, que se entiende sin las anteriores.</param>
    public void Encode(ID3D11Texture2D* image, bool whole)
    {
        if (whole) Set<CODECAPI_AVEncVideoForceKeyFrame>(1u);
        using var buffer = Hardware ? Shared(image) : Copied(image);
        IMFSample* made;
        PInvoke.MFCreateSample(&made).ThrowOnFailure();
        using var sample = new Com<IMFSample>(made);
        made->AddBuffer(buffer.Ptr);
        made->SetSampleTime(_frames++ * 10_000_000 / _fps);
        made->SetSampleDuration(10_000_000 / _fps);
        Interlocked.Increment(ref _inside);
        Interlocked.Decrement(ref _wanted);
        if (_transform.Ptr->ProcessInput(0, made, 0).Failed)
        {
            _failed = true;
            return;
        }
        if (!Hardware) while (Take()) { }
    }

    private static Com<IMFMediaBuffer> Shared(ID3D11Texture2D* image)
    {
        IMFMediaBuffer* buffer;
        PInvoke.MFCreateDXGISurfaceBuffer(ID3D11Texture2D.IID_Guid, (IUnknown*)image, 0, false, &buffer).ThrowOnFailure();
        var shared = new Com<IMFMediaBuffer>(buffer);
        using var flat = shared.As<IMF2DBuffer>();
        flat.Ptr->GetContiguousLength(out var length);
        buffer->SetCurrentLength(length);
        return shared;
    }

    /// <summary>El codificador de Windows trabaja con el procesador: la imagen tiene que salir de la tarjeta.</summary>
    private Com<IMFMediaBuffer> Copied(ID3D11Texture2D* image)
    {
        var size = _width * _height * 3 / 2;
        IMFMediaBuffer* made;
        PInvoke.MFCreateMemoryBuffer((uint)size, &made).ThrowOnFailure();
        var buffer = new Com<IMFMediaBuffer>(made);
        var context = _gpu.Context.Ptr;
        context->CopyResource((ID3D11Resource*)_readable!.Ptr, (ID3D11Resource*)image);
        D3D11_MAPPED_SUBRESOURCE map;
        context->Map((ID3D11Resource*)_readable.Ptr, 0, D3D11_MAP.D3D11_MAP_READ, 0, &map);
        byte* to;
        made->Lock(&to, null, null);
        for (var y = 0; y < _height * 3 / 2; y++) // Primero el brillo y debajo el color, a la mitad de altura.
            Buffer.MemoryCopy((byte*)map.pData + y * (long)map.RowPitch, to + y * (long)_width, _width, _width);
        made->Unlock();
        context->Unmap((ID3D11Resource*)_readable.Ptr, 0);
        made->SetCurrentLength((uint)size);
        return buffer;
    }

    private void Listen()
    {
        while (!_closing)
        {
            IMFMediaEvent* raw;
            if (_events!.Ptr->GetEvent(0, &raw).Failed) break;
            using var e = new Com<IMFMediaEvent>(raw);
            raw->GetType(out var kind);
            if (kind == NeedInput) Interlocked.Increment(ref _wanted);
            else if (kind == HaveOutput)
            {
                try
                {
                    Take();
                }
                catch (Exception x) when (x is COMException or IOException)
                {
                    break;
                }
            }
        }
        _failed = true;
    }

    /// <summary>Recoge una imagen ya comprimida. False: aún no hay.</summary>
    private bool Take()
    {
        using var mine = _makesSamples ? null : EmptySample();
        var result = new MFT_OUTPUT_DATA_BUFFER { pSample = mine is null ? null : mine.Ptr };
        uint status;
        var hr = _transform.Ptr->ProcessOutput(0, 1, &result, &status);
        if (result.pEvents != null) ((IUnknown*)result.pEvents)->Release();
        if (hr == HRESULT.MF_E_TRANSFORM_STREAM_CHANGE)
        {
            IMFMediaType* next;
            _transform.Ptr->GetOutputAvailableType(0, 0, &next);
            using var type = new Com<IMFMediaType>(next);
            _transform.Ptr->SetOutputType(0, next, 0);
            return !Hardware; // El de la tarjeta avisará otra vez cuando la tenga.
        }
        if (hr == HRESULT.MF_E_TRANSFORM_NEED_MORE_INPUT) return false;
        hr.ThrowOnFailure();
        using var made = mine is null ? new Com<IMFSample>(result.pSample) : null;
        Interlocked.Decrement(ref _inside);
        Deliver(result.pSample);
        return true;
    }

    private void Deliver(IMFSample* sample)
    {
        IMFMediaBuffer* joined;
        sample->ConvertToContiguousBuffer(&joined);
        using var buffer = new Com<IMFMediaBuffer>(joined);
        uint clean = 0;
        try { sample->GetUINT32(PInvoke.MFSampleExtension_CleanPoint, out clean); } catch (COMException) { }
        byte* data;
        uint size;
        joined->Lock(&data, null, &size);
        int length;
        bool whole;
        try
        {
            var frame = new ReadOnlySpan<byte>(data, (int)size);
            whole = clean != 0 || H264.IsWhole(frame);
            // Unos codificadores ponen la cabecera delante de cada imagen completa y otros la dan aparte, una vez.
            var header = whole && !H264.HasHeader(frame) ? Header() : [];
            length = header.Length + frame.Length;
            if (_buffer.Length < length) _buffer = new byte[length * 5 / 4];
            header.CopyTo(_buffer, 0);
            frame.CopyTo(_buffer.AsSpan(header.Length));
        }
        finally
        {
            joined->Unlock();
        }
        _output(_buffer, length, whole);
    }

    private byte[] Header()
    {
        if (_header.Length > 0) return _header;
        IMFMediaType* current;
        _transform.Ptr->GetOutputCurrentType(0, &current);
        using var type = new Com<IMFMediaType>(current);
        try
        {
            current->GetBlobSize(PInvoke.MF_MT_MPEG_SEQUENCE_HEADER, out var size);
            var blob = new byte[size];
            current->GetBlob(PInvoke.MF_MT_MPEG_SEQUENCE_HEADER, blob);
            _header = blob;
        }
        catch (COMException)
        {
        }
        return _header;
    }

    private Com<IMFSample> EmptySample()
    {
        IMFSample* sample;
        PInvoke.MFCreateSample(&sample).ThrowOnFailure();
        IMFMediaBuffer* buffer;
        PInvoke.MFCreateMemoryBuffer(_sampleSize, &buffer).ThrowOnFailure();
        using var owned = new Com<IMFMediaBuffer>(buffer);
        sample->AddBuffer(buffer);
        return new(sample);
    }

    private Com<IMFMediaType> MediaType(Guid format)
    {
        IMFMediaType* type;
        PInvoke.MFCreateMediaType(&type).ThrowOnFailure();
        type->SetGUID(PInvoke.MF_MT_MAJOR_TYPE, PInvoke.MFMediaType_Video);
        type->SetGUID(PInvoke.MF_MT_SUBTYPE, format);
        type->SetUINT64(PInvoke.MF_MT_FRAME_SIZE, (ulong)_width << 32 | (uint)_height);
        type->SetUINT64(PInvoke.MF_MT_FRAME_RATE, (ulong)_fps << 32 | 1);
        type->SetUINT64(PInvoke.MF_MT_PIXEL_ASPECT_RATIO, 1UL << 32 | 1);
        type->SetUINT32(PInvoke.MF_MT_INTERLACE_MODE, (uint)MFVideoInterlaceMode.MFVideoInterlace_Progressive);
        type->SetUINT32(PInvoke.MF_MT_YUV_MATRIX, (uint)MFVideoTransferMatrix.MFVideoTransferMatrix_BT709);
        type->SetUINT32(PInvoke.MF_MT_VIDEO_PRIMARIES, (uint)MFVideoPrimaries.MFVideoPrimaries_BT709);
        type->SetUINT32(PInvoke.MF_MT_TRANSFER_FUNCTION, (uint)MFVideoTransferFunction.MFVideoTransFunc_709);
        type->SetUINT32(PInvoke.MF_MT_VIDEO_NOMINAL_RANGE, (uint)MFNominalRange.MFNominalRange_16_235);
        return new(type);
    }

    private Com<IMFTransform>? Find(bool hardware)
    {
        var output = new MFT_REGISTER_TYPE_INFO { guidMajorType = PInvoke.MFMediaType_Video, guidSubtype = PInvoke.MFVideoFormat_H264 };
        var input = new MFT_REGISTER_TYPE_INFO { guidMajorType = PInvoke.MFMediaType_Video, guidSubtype = PInvoke.MFVideoFormat_NV12 };
        IMFAttributes* made;
        PInvoke.MFCreateAttributes(&made, 1).ThrowOnFailure();
        using var where = new Com<IMFAttributes>(made);
        if (hardware)
        {
            var luid = _gpu.Adapter;
            made->SetBlob(PInvoke.MFT_ENUM_ADAPTER_LUID, new ReadOnlySpan<byte>(&luid, sizeof(LUID)));
        }
        IMFActivate** found;
        uint count;
        var flags = hardware ? MFT_ENUM_FLAG.MFT_ENUM_FLAG_HARDWARE | MFT_ENUM_FLAG.MFT_ENUM_FLAG_SORTANDFILTER : MFT_ENUM_FLAG.MFT_ENUM_FLAG_SYNCMFT | MFT_ENUM_FLAG.MFT_ENUM_FLAG_SORTANDFILTER;
        if (PInvoke.MFTEnum2(PInvoke.MFT_CATEGORY_VIDEO_ENCODER, flags, &input, &output, hardware ? made : null, &found, &count).Failed) return null;
        Com<IMFTransform>? transform = null;
        for (var i = 0; i < count; i++)
        {
            using var one = new Com<IMFActivate>(found[i]);
            if (transform is not null) continue;
            try
            {
                transform = new((IMFTransform*)found[i]->ActivateObject(IMFTransform.IID_Guid));
            }
            catch (COMException)
            {
            }
        }
        Marshal.FreeCoTaskMem((nint)found);
        return transform;
    }

    private Com<IMFAttributes>? Attributes()
    {
        try
        {
            IMFAttributes* attributes;
            _transform.Ptr->GetAttributes(&attributes);
            return new(attributes);
        }
        catch (Exception e) when (e is COMException or NotImplementedException)
        {
            return null;
        }
    }

    /// <summary>Cada codificador admite unos ajustes: el que no conozca, lo ignora.</summary>
    private void Set<T>(uint value)
    {
        var v = new VARIANT { vt = VARENUM.VT_UI4 };
        v.ulVal = value;
        Set(typeof(T).GUID, v);
    }

    private void Set<T>(bool value)
    {
        var v = new VARIANT { vt = VARENUM.VT_BOOL };
        v.boolVal = value ? VARIANT_BOOL.VARIANT_TRUE : VARIANT_BOOL.VARIANT_FALSE;
        Set(typeof(T).GUID, v);
    }

    private void Set(Guid setting, VARIANT value)
    {
        if (_settings is not null) _settings.Ptr->SetValue(&setting, &value);
    }

    public void Dispose()
    {
        _closing = true;
        try
        {
            _transform.Ptr->ProcessMessage(MFT_MESSAGE_TYPE.MFT_MESSAGE_NOTIFY_END_OF_STREAM, 0);
            _transform.Ptr->ProcessMessage(MFT_MESSAGE_TYPE.MFT_MESSAGE_COMMAND_FLUSH, 0);
        }
        catch (COMException)
        {
        }
        if (_transform.TryAs<IMFShutdown>() is { } end)
        {
            using (end) end.Ptr->Shutdown(); // Despierta al hilo que espera avisos.
        }
        _readable?.Dispose();
        _settings?.Dispose();
        _events?.Dispose();
        _transform.Dispose();
        _manager?.Dispose();
    }
}

/// <summary>Lo justo para reconocer las piezas de una imagen H.264.</summary>
internal static class H264
{
    public static bool HasHeader(ReadOnlySpan<byte> frame) => Has(frame, 7);
    public static bool IsWhole(ReadOnlySpan<byte> frame) => Has(frame, 5);

    private static bool Has(ReadOnlySpan<byte> frame, int kind)
    {
        ReadOnlySpan<byte> mark = [0, 0, 1];
        while (frame.IndexOf(mark) is >= 0 and var at && at + 3 < frame.Length)
        {
            var type = frame[at + 3] & 0x1F;
            if (type == kind) return true;
            if (type is 1 or 5) return false; // Aquí ya empieza la imagen y lo demás iba antes.
            frame = frame[(at + 3)..];
        }
        return false;
    }
}
