using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Orbe.Input;

/// <summary>
/// Cuánto movimiento soltar en cada momento. Por Wi-Fi los paquetes llegan a golpes (nada, nada, tres juntos)
/// y aplicarlos tal cual se ve como saltos; aquí cada llegada se reparte en unos milisegundos.
/// </summary>
public sealed class PointerPacer
{
    /// <summary>Constante de tiempo del reparto: más alta es más suave, pero el puntero va más por detrás del dedo.</summary>
    public const double SmoothMs = 8;

    private double _x, _y;

    public bool Idle => _x == 0 && _y == 0;

    public void Add(double dx, double dy)
    {
        _x += dx;
        _y += dy;
    }

    public void Clear() => _x = _y = 0;

    /// <summary>Lo que toca mover pasados <paramref name="elapsedMs"/> desde la última vez.</summary>
    public (double X, double Y) Take(double elapsedMs)
    {
        var part = 1 - Math.Exp(-Math.Max(0, elapsedMs) / SmoothMs);
        double x = _x * part, y = _y * part;
        // La cola de la curva nunca acaba: menos de media cuenta se suelta de una vez.
        if (Math.Abs(_x - x) < 0.5 && Math.Abs(_y - y) < 0.5) (x, y) = (_x, _y);
        _x -= x;
        _y -= y;
        return (x, y);
    }

    public (double X, double Y) TakeAll()
    {
        var all = (_x, _y);
        Clear();
        return all;
    }
}

/// <summary>Hilo que suelta el movimiento a ritmo fijo, en cuentas enteras de ratón.</summary>
public sealed class PacedPointer(Action<int, int> emit, Func<bool> accelerated) : IDisposable
{
    private readonly Lock _gate = new();
    private readonly PointerPacer _pacer = new();
    private readonly AutoResetEvent _wake = new(false);
    private double _restX, _restY;
    private Thread? _thread;
    private volatile bool _stop;

    public void Move(double dx, double dy)
    {
        lock (_gate)
        {
            _pacer.Add(dx, dy);
            _thread ??= StartThread();
        }
        _wake.Set();
    }

    /// <summary>Suelta ya lo pendiente: un clic debe caer donde el dedo dejó el puntero.</summary>
    public void Flush()
    {
        lock (_gate)
        {
            var (x, y) = _pacer.TakeAll();
            Emit(x, y);
        }
    }

    /// <summary>Tras un salto de monitor, lo pendiente ya no tiene sentido.</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _pacer.Clear();
            _restX = _restY = 0;
        }
    }

    private Thread StartThread()
    {
        var thread = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "Orbe ritmo del puntero" };
        thread.Start();
        return thread;
    }

    private void Run()
    {
        using var timer = new PreciseTimer();
        var last = Stopwatch.GetTimestamp();
        double tick = 2;
        while (!_stop)
        {
            bool idle;
            lock (_gate) idle = _pacer.Idle;
            if (idle)
            {
                _wake.WaitOne();
                if (_stop) return;
                last = Stopwatch.GetTimestamp();
                // Con "Mejorar la precisión del puntero", Windows acelera según el tamaño de cada paso: se suelta
                // al ritmo de un ratón normal (125 por segundo) para que acelere igual que uno.
                tick = accelerated() ? 8 : 2;
            }
            timer.Wait(tick);
            lock (_gate)
            {
                var now = Stopwatch.GetTimestamp();
                var (x, y) = _pacer.Take(Stopwatch.GetElapsedTime(last, now).TotalMilliseconds);
                last = now;
                Emit(x, y);
            }
        }
    }

    private void Emit(double x, double y)
    {
        _restX += x;
        _restY += y;
        int stepX = (int)_restX, stepY = (int)_restY;
        if (stepX == 0 && stepY == 0) return;
        _restX -= stepX;
        _restY -= stepY;
        emit(stepX, stepY);
    }

    public void Dispose()
    {
        _stop = true;
        _wake.Set();
    }
}

/// <summary>Espera de milisegundos de verdad: Thread.Sleep en Windows va a saltos de 15 ms.</summary>
internal sealed class PreciseTimer : IDisposable
{
    private readonly nint _handle = CreateWaitableTimerExW(0, null, HighResolution, AllAccess);

    public void Wait(double ms)
    {
        if (_handle == 0)
        {
            Thread.Sleep(1);
            return;
        }
        var due = -(long)(ms * 10_000); // Negativo: relativo, en unidades de 100 ns.
        if (SetWaitableTimer(_handle, ref due, 0, 0, 0, false)) WaitForSingleObject(_handle, uint.MaxValue);
        else Thread.Sleep(1);
    }

    public void Dispose()
    {
        if (_handle != 0) CloseHandle(_handle);
    }

    private const uint HighResolution = 0x2, AllAccess = 0x1F0003;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateWaitableTimerExW(nint attributes, string? name, uint flags, uint access);
    [DllImport("kernel32.dll")]
    private static extern bool SetWaitableTimer(nint timer, ref long due, int period, nint routine, nint arg, bool resume);
    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(nint handle, uint ms);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
}
