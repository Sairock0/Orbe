using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Windows.Win32;
using Windows.Win32.System.Power;
using Orbe.Input;
using Orbe.Net;
using Orbe.Platform;

namespace Orbe.View;

/// <summary>
/// El proceso que mira la pantalla: existe solo mientras el teléfono la está viendo. Va aparte para que el programa de fondo siga
/// igual de ligero y para que un fallo de la tarjeta gráfica no llegue nunca al puntero. Recibe órdenes por la entrada
/// estándar, saca el vídeo por la salida y termina en cuanto se la cierran.
/// </summary>
internal sealed class ScreenStreamer : IDisposable
{
    public const string Argument = "--view";
    /// <summary>Imagen de vídeo, posición del puntero y dibujo del puntero.</summary>
    public const byte VideoType = 3, PointerType = 4, CursorType = 5;
    private const int Fps = 60, IdleMs = 100, LostMs = 250, RefineMs = 120, Refines = 2, AliveMs = 2000;

    private readonly Stream _output;
    private readonly Lock _writing = new();
    private readonly byte[] _pointer = new byte[Frames.HeaderSize + 9];
    private readonly DisplayMap _displays = new();
    private readonly int _maxWidth, _maxHeight;
    private readonly bool _software;
#if DEBUG
    private readonly bool _pattern;
#endif
    private volatile string _wanted;
    private volatile bool _closing, _restart, _whole;
    private volatile Pace? _pace;
    private volatile H264Encoder? _encoder;

    private Gpu? _gpu;
    private IScreenSource? _source;
    private FrameConverter? _converter;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private long _lastSent;
    private int _failures;

    private ScreenStreamer(string[] args, Stream output)
    {
        string? Value(string name) => Array.IndexOf(args, name) is >= 0 and var i && i + 1 < args.Length ? args[i + 1] : null;
        int Limit(string name, int usual) => int.TryParse(Value(name), out var n) ? Math.Clamp(n, 320, usual) : usual;
        _output = output;
        _wanted = Value("--display") ?? "";
        (_maxWidth, _maxHeight) = (Limit("--width", 1920), Limit("--height", 1920));
        _software = args.Contains("--software"); // Para probar en un PC con gráfica lo que hará uno sin ella.
#if DEBUG
        _pattern = args.Contains("--pattern");
#endif
    }

    public static int Run(string[] args)
    {
        // La salida no pasa por Console: aquí van bytes, no texto.
        using var output = Console.OpenStandardOutput();
        using var streamer = new ScreenStreamer(args, output);
        try
        {
            PInvoke.MFStartup(PInvoke.MF_VERSION, 1).ThrowOnFailure(); // MFSTARTUP_LITE: sin red ni archivos.
            PInvoke.timeBeginPeriod(1);
            // Mientras alguien mira, la pantalla no se apaga sola; en cuanto termina este proceso, vuelve a mandar Windows.
            PInvoke.SetThreadExecutionState(EXECUTION_STATE.ES_CONTINUOUS | EXECUTION_STATE.ES_DISPLAY_REQUIRED | EXECUTION_STATE.ES_SYSTEM_REQUIRED);
            _ = Task.Run(() => streamer.ListenAsync(Console.OpenStandardInput()));
            streamer.Loop();
            return 0;
        }
        catch (IOException)
        {
            return 0; // El teléfono se fue mientras se le mandaba una imagen.
        }
        catch (Exception e) when (e is NotSupportedException or DllNotFoundException or EntryPointNotFoundException)
        {
            streamer.Tell(new() { ["t"] = "fail", ["why"] = "unsupported", ["code"] = e.Message });
            return 1;
        }
        catch (Exception e)
        {
            streamer.Tell(new() { ["t"] = "fail", ["why"] = "error", ["code"] = $"{e.GetType().Name} 0x{e.HResult:X8}" });
            return 1;
        }
    }

    private async Task ListenAsync(Stream input)
    {
        try
        {
            while (await Frames.ReadAsync(input, 4096, CancellationToken.None) is { } order)
            {
                switch (order.Text("t"))
                {
                    case "got":
                        if (_pace is { } pace && pace.Received(order.Long("n"), Environment.TickCount64)) _encoder?.SetBitrate(pace.Bitrate);
                        break;
                    case "show":
                        _wanted = order.Text("d") ?? "";
                        _restart = true;
                        break;
                    case "whole":
                        _whole = true;
                        break;
                }
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException)
        {
        }
        _closing = true;
        await Task.Delay(1000); // Si el otro hilo está atascado escribiendo o en la tarjeta gráfica, no se le espera.
        Environment.Exit(0);
    }

    private void Loop()
    {
        var clock = _clock;
        var waiting = false;
        long lastFrame = -1000, stillSince = 0, lastLook = -1000;
        var (dirty, refines) = (false, 0);
        (bool, int, int) shown = default;
        var ready = false; // Ya hay algo que enseñar.
        while (!_closing)
        {
            if (_restart || _encoder is { Failed: true })
            {
                _restart = false;
                Close();
            }
            if (_source is null)
            {
                if (!Open())
                {
                    if (!waiting || clock.ElapsedMilliseconds - _lastSent > AliveMs) Tell(new() { ["t"] = "wait" });
                    waiting = true;
                    Thread.Sleep(LostMs);
                    continue;
                }
                (waiting, dirty, refines, shown, ready) = (false, false, 0, (false, -1, -1), false);
            }

            // Windows puede avisar cien veces por segundo; con mirar a este ritmo basta.
            var rest = lastLook + 1000 / Fps - clock.ElapsedMilliseconds;
            if (rest > 0) Thread.Sleep((int)rest);
            lastLook = clock.ElapsedMilliseconds;
            var busy = dirty || _whole || refines > 0;
            var seen = _source!.Wait(busy ? 8u : IdleMs);
            if (seen == Seen.Lost)
            {
                Close();
                continue;
            }
            if (_source.TakeCursor() is { } cursor) SendCursor(cursor);
            var now = clock.ElapsedMilliseconds;
            // Aunque no cambie nada, cada par de segundos se da señal de vida: así el teléfono distingue la quietud de un corte.
            if (seen != Seen.Nothing && _source.Pointer != shown || now - _lastSent > AliveMs) SendPointer(shown = _source.Pointer);
            if (seen == Seen.Image) (ready, dirty, refines, stillSince) = (true, true, Refines, now);

            // Al quedarse quieta la imagen se manda un par de veces más: el codificador aprovecha para dejar nítido lo que se veía movido.
            var refine = !dirty && refines > 0 && now - stillSince > RefineMs && now - lastFrame > RefineMs;
            if (!ready || !(dirty || refine || _whole) || !_encoder!.Ready || !_pace!.Room) continue;
            var whole = _whole;
            _whole = false;
            if (refine) refines--;
            dirty = false;
            lastFrame = now;
            Encode(whole);
        }
    }

    private unsafe void Encode(bool whole) => _encoder!.Encode(_converter!.Convert(), whole);

    /// <summary>False: ahora Windows no deja mirar; se vuelve a intentar.</summary>
    private bool Open()
    {
        try
        {
            _displays.RefreshIfChanged();
            var all = _displays.All;
            if (all.Count == 0) return false;
            var display = all.FirstOrDefault(d => d.Id == _wanted) ?? all.FirstOrDefault(d => d.Primary) ?? all[0];
            _gpu = Gpu.For(display);
            if (_gpu is null) return false;
#if DEBUG
            if (_pattern) _source = new TestPattern(_gpu, display.Right - display.Left, display.Bottom - display.Top);
#endif
            _source ??= MonitorSource.Open(_gpu);
            if (_source is null)
            {
                Close();
                return false;
            }
            var (width, height) = VideoSize.Fit(_source.Size.Width, _source.Size.Height, _maxWidth, _maxHeight);
            _converter = new FrameConverter(_gpu, _source, width, height);
            var pace = new Pace(VideoSize.Bitrate(width, height));
            _encoder = new H264Encoder(_gpu, width, height, Fps, pace.Bitrate, SendVideo, _software || _failures > 2);
            // Desde aquí el teléfono empieza a contar imágenes otra vez.
            Tell(new() { ["t"] = "size", ["d"] = display.Id, ["w"] = width, ["h"] = height, ["pw"] = _source.Size.Width, ["ph"] = _source.Size.Height, ["hw"] = _encoder.Hardware });
            _pace = pace;
            _whole = true;
            return true;
        }
        catch (COMException) when (_failures++ < 8)
        {
            Close(); // Justo estaba cambiando la resolución o reiniciándose el controlador.
            return false;
        }
    }

    private void Close()
    {
        _pace = null;
        _encoder?.Dispose();
        _encoder = null;
        _converter?.Dispose();
        _converter = null;
        _source?.Dispose();
        _source = null;
        _gpu?.Dispose();
        _gpu = null;
    }

    private void SendVideo(byte[] data, int length, bool whole)
    {
        Span<byte> header = stackalloc byte[Frames.HeaderSize + 1];
        BinaryPrimitives.WriteInt32BigEndian(header, length + 2);
        header[4] = VideoType;
        header[5] = (byte)(whole ? 1 : 0);
        _failures = 0;
        lock (_writing)
        {
            _pace?.Sent(Environment.TickCount64);
            _output.Write(header);
            _output.Write(data, 0, length);
            _output.Flush();
            _lastSent = _clock.ElapsedMilliseconds;
        }
    }

    private void SendPointer((bool Visible, int X, int Y) at)
    {
        lock (_writing)
        {
            Frames.WriteHeader(_pointer, PointerType);
            _pointer[5] = (byte)(at.Visible ? 1 : 0);
            BinaryPrimitives.WriteInt32BigEndian(_pointer.AsSpan(6), at.X);
            BinaryPrimitives.WriteInt32BigEndian(_pointer.AsSpan(10), at.Y);
            _output.Write(_pointer);
            _output.Flush();
            _lastSent = _clock.ElapsedMilliseconds;
        }
    }

    private void SendCursor(CursorImage cursor)
    {
        var frame = new byte[Frames.HeaderSize + 4 + cursor.Pixels.Length];
        Frames.WriteHeader(frame, CursorType);
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(5), (ushort)cursor.Width);
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(7), (ushort)cursor.Height);
        cursor.Pixels.CopyTo(frame, 9);
        lock (_writing)
        {
            _output.Write(frame);
            _output.Flush();
            _lastSent = _clock.ElapsedMilliseconds;
        }
    }

    private void Tell(JsonObject message)
    {
        try
        {
            lock (_writing)
            {
                _output.Write(Frames.Encode(message));
                _output.Flush();
                _lastSent = _clock.ElapsedMilliseconds;
            }
        }
        catch (IOException)
        {
            _closing = true;
        }
    }

    public void Dispose() => Close();
}
