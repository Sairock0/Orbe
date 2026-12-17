using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Orbe.Input;

public enum MouseButton { Left, Right, Middle }

/// <summary>Lo que un teléfono puede hacer sobre el PC. Las pruebas usan una versión que solo anota.</summary>
public interface IInputSink
{
    /// <summary>Mueve el puntero en píxeles "lógicos" (96 ppp); se escala según el monitor.</summary>
    void MoveBy(double dx, double dy);
    void Wheel(int vertical, int horizontal);
    void Button(MouseButton button, bool down);
    void Key(ushort vk, bool down);
    void Text(string text);
    /// <summary>Tecla que produce un carácter en la distribución activa, para atajos como Ctrl+C.</summary>
    (ushort Vk, bool Shift)? KeyFor(char c);
    void JumpTo(Display display);
    Display? CurrentDisplay { get; }
}

public sealed class WindowsInput(IDisplayMap displays) : IInputSink
{
    private static readonly int InputSize = Marshal.SizeOf<Native.INPUT>();
    private readonly Lock _gate = new();
    private double _restX, _restY;
    private (int X, int Y) _last;
    private long _lastAt;

    /// <summary>Se lanza tras un salto de monitor, con la posición en píxeles físicos.</summary>
    public event Action<int, int, Display>? Jumped;

    public Display? CurrentDisplay
    {
        get
        {
            var all = displays.All;
            return all.Count > 0 && Native.GetCursorPos(out var p) ? PointerMath.Nearest(all, p.X, p.Y) : null;
        }
    }

    public void MoveBy(double dx, double dy)
    {
        lock (_gate)
        {
            var all = displays.All;
            if (all.Count == 0) return;
            var (x, y) = Position();
            var scale = PointerMath.Nearest(all, x, y).Scale;
            _restX += dx * scale;
            _restY += dy * scale;
            int stepX = (int)_restX, stepY = (int)_restY;
            if (stepX == 0 && stepY == 0) return;
            _restX -= stepX;
            _restY -= stepY;
            MoveTo(all, x + stepX, y + stepY);
        }
    }

    public void JumpTo(Display display)
    {
        var (x, y) = display.Center;
        lock (_gate)
        {
            _restX = _restY = 0;
            MoveTo(displays.All, x, y);
        }
        Jumped?.Invoke(x, y, display);
    }

    // Justo después de mover, Windows puede devolver aún la posición anterior: usamos la nuestra.
    private (int X, int Y) Position()
    {
        if (_lastAt != 0 && Stopwatch.GetElapsedTime(_lastAt).TotalMilliseconds < 100) return _last;
        return Native.GetCursorPos(out var p) ? (p.X, p.Y) : _last;
    }

    private void MoveTo(IReadOnlyList<Display> all, int x, int y)
    {
        (x, y) = PointerMath.Clamp(all, x, y);
        if (Native.GetClipCursor(out var clip) && clip.Right > clip.Left && clip.Bottom > clip.Top)
        {
            x = Math.Clamp(x, clip.Left, clip.Right - 1);
            y = Math.Clamp(y, clip.Top, clip.Bottom - 1);
        }
        int vx = Native.GetSystemMetrics(76), vy = Native.GetSystemMetrics(77);
        int vw = Math.Max(1, Native.GetSystemMetrics(78)), vh = Math.Max(1, Native.GetSystemMetrics(79));
        Mouse(Native.MouseMove | Native.Absolute | Native.VirtualDesk,
            PointerMath.Normalize(x, vx, vw), PointerMath.Normalize(y, vy, vh));
        _last = (x, y);
        _lastAt = Stopwatch.GetTimestamp();
    }

    public void Wheel(int vertical, int horizontal)
    {
        if (vertical != 0) Mouse(Native.WheelV, data: vertical);
        if (horizontal != 0) Mouse(Native.WheelH, data: horizontal);
    }

    public void Button(MouseButton button, bool down) => Mouse(button switch
    {
        MouseButton.Left => down ? Native.LeftDown : Native.LeftUp,
        MouseButton.Right => down ? Native.RightDown : Native.RightUp,
        _ => down ? Native.MiddleDown : Native.MiddleUp
    });

    public void Key(ushort vk, bool down)
    {
        var flags = (down ? 0 : Native.KeyUp) | (Keys.IsExtended(vk) ? Native.KeyExtended : 0);
        Send([Keyboard(vk, (ushort)Native.MapVirtualKeyW(vk, 0), flags)]);
    }

    public void Text(string text)
    {
        var inputs = new List<Native.INPUT>(text.Length * 2);
        foreach (var c in text)
        {
            // Enter y Tab como teclas reales: muchos programas ignoran su versión "texto".
            ushort vk = c switch { '\n' => 0x0D, '\t' => 0x09, _ => 0 };
            if (c == '\r') continue;
            if (vk != 0)
            {
                var scan = (ushort)Native.MapVirtualKeyW(vk, 0);
                inputs.Add(Keyboard(vk, scan, 0));
                inputs.Add(Keyboard(vk, scan, Native.KeyUp));
            }
            else
            {
                inputs.Add(Keyboard(0, c, Native.KeyUnicode));
                inputs.Add(Keyboard(0, c, Native.KeyUnicode | Native.KeyUp));
            }
        }
        if (inputs.Count > 0) Send([.. inputs]);
    }

    public (ushort Vk, bool Shift)? KeyFor(char c)
    {
        var thread = Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out _);
        var scan = Native.VkKeyScanExW(c, Native.GetKeyboardLayout(thread));
        return scan == -1 ? null : ((ushort)(scan & 0xFF), (scan & 0x100) != 0);
    }

    private static Native.INPUT Keyboard(ushort vk, ushort scan, uint flags) => new()
    {
        type = Native.InputKeyboard,
        u = new() { ki = new() { wVk = vk, wScan = scan, dwFlags = flags } }
    };

    private static void Mouse(uint flags, int x = 0, int y = 0, int data = 0) => Send([new()
    {
        type = Native.InputMouse,
        u = new() { mi = new() { dx = x, dy = y, mouseData = unchecked((uint)data), dwFlags = flags } }
    }]);

    private static void Send(Native.INPUT[] inputs) => Native.SendInput((uint)inputs.Length, inputs, InputSize);
}
