using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Orbe.Input;

public enum MouseButton { Left, Right, Middle }

/// <summary>Lo que un teléfono puede hacer sobre el PC. Las pruebas usan una versión que solo anota.</summary>
public interface IInputSink
{
    /// <summary>Mueve el puntero en "cuentas" de ratón; Windows aplica su velocidad y su aceleración.</summary>
    void MoveBy(double dx, double dy);
    void Wheel(int vertical, int horizontal);
    void Button(MouseButton button, bool down);
    void Key(ushort vk, bool down);
    void Text(string text);
    /// <summary>Tecla que produce un carácter en la distribución activa, para atajos como Ctrl+C.</summary>
    (ushort Vk, bool Shift)? KeyFor(char c);
    void JumpTo(Display display);
    /// <summary>Lleva el puntero a un punto exacto, en píxeles. Sin el aro que señala dónde cayó: quien lo pide lo está viendo.</summary>
    void MoveTo(int x, int y);
    Display? CurrentDisplay { get; }
    /// <summary>Una de <see cref="Orbe.Platform.Power.Actions"/>.</summary>
    void Power(string action);
    /// <summary>El PC despertó solo y sigue con la pantalla apagada, sin nadie delante.</summary>
    bool WokeAlone { get; }
    void Awaken();
}

public sealed class WindowsInput(IDisplayMap displays) : IInputSink
{
    public void Power(string action) => Orbe.Platform.Power.Run(action);
    public bool WokeAlone => Orbe.Platform.Power.WokeAlone;
    public void Awaken() => Orbe.Platform.Power.Awaken();

    /// <summary>
    /// Escribe con las teclas de verdad de la distribución del PC en vez de mandar el carácter hecho. Lo usa la pantalla de inicio de
    /// Windows, donde no hay certeza de que lo segundo funcione.
    /// </summary>
    public bool RealKeys { get; init; }

    private static readonly int InputSize = Marshal.SizeOf<Native.INPUT>();
    private readonly Lock _gate = new();
    private readonly PacedPointer _pointer = new((x, y) => Mouse(Native.MouseMove, x, y), Native.PointerAccelerated);

    /// <summary>Se lanza tras un salto de monitor, con la posición en píxeles físicos.</summary>
    public event Action<int, int, Display>? Jumped;

    public Display? CurrentDisplay
    {
        get
        {
            var all = displays.All;
            SignIn.InputDesktop.Attach();
            return all.Count > 0 && Native.GetCursorPos(out var p) ? PointerMath.Nearest(all, p.X, p.Y) : null;
        }
    }

    /// <summary>
    /// Mueve como un ratón de verdad: "tanto a la derecha", no "ve a tal punto". Así Windows aplica su propia
    /// velocidad y aceleración (Mejorar la precisión del puntero) y cruza monitores como con un ratón.
    /// El movimiento sale a ritmo fijo aunque la Wi-Fi lo entregue a golpes.
    /// </summary>
    public void MoveBy(double dx, double dy) => _pointer.Move(dx, dy);

    public void JumpTo(Display display)
    {
        var (x, y) = display.Center;
        _pointer.Reset();
        SignIn.InputDesktop.Attach();
        lock (_gate) MoveTo(displays.All, x, y);
        Jumped?.Invoke(x, y, display);
    }

    public void MoveTo(int x, int y)
    {
        _pointer.Reset();
        SignIn.InputDesktop.Attach();
        lock (_gate) MoveTo(displays.All, x, y);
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
    }

    public void Wheel(int vertical, int horizontal)
    {
        _pointer.Flush();
        if (vertical != 0) Mouse(Native.WheelV, data: vertical);
        if (horizontal != 0) Mouse(Native.WheelH, data: horizontal);
    }

    public void Button(MouseButton button, bool down)
    {
        _pointer.Flush();
        Mouse(button switch
        {
            MouseButton.Left => down ? Native.LeftDown : Native.LeftUp,
            MouseButton.Right => down ? Native.RightDown : Native.RightUp,
            _ => down ? Native.MiddleDown : Native.MiddleUp
        });
    }

    public void Key(ushort vk, bool down)
    {
        var flags = (down ? 0 : Native.KeyUp) | (Keys.IsExtended(vk) ? Native.KeyExtended : 0);
        Send([Keyboard(vk, (ushort)Native.MapVirtualKeyW(vk, 0), flags)]);
    }

    public void Text(string text)
    {
        var inputs = new List<Native.INPUT>(text.Length * 2);
        SignIn.InputDesktop.Attach();
        var layout = RealKeys ? Layout : 0;
        foreach (var c in text)
        {
            if (RealKeys && c >= ' ' && KeyStroke.For(c, layout, capsLock: (Native.GetKeyState(0x14) & 1) != 0) is { } stroke)
            {
                inputs.AddRange(stroke.Presses.Select(p => Keyboard(p.Vk, (ushort)Native.MapVirtualKeyW(p.Vk, 0), (p.Down ? 0 : Native.KeyUp) | (p.Vk == 0xA5 ? Native.KeyExtended : 0))));
                continue;
            }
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
        SignIn.InputDesktop.Attach();
        var scan = Native.VkKeyScanExW(c, Layout);
        return scan == -1 ? null : ((ushort)(scan & 0xFF), (scan & 0x100) != 0);
    }

    /// <summary>La distribución del teclado en la ventana de delante.</summary>
    private static nint Layout => Native.GetKeyboardLayout(Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out _));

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

    private static void Send(Native.INPUT[] inputs)
    {
        SignIn.InputDesktop.Attach();
        Native.SendInput((uint)inputs.Length, inputs, InputSize);
    }
}
