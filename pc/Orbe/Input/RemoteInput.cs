namespace Orbe.Input;

/// <summary>
/// Entrada de una sesión. El teléfono manda el total acumulado de movimiento, no cada paso:
/// si se pierde un paquete por Wi-Fi, el siguiente recupera lo que faltaba.
/// </summary>
public sealed class RemoteInput(IInputSink sink)
{
    /// <summary>El movimiento viaja en 1/64 de "cuenta" de ratón.</summary>
    public const double Units = 64.0;
    private const int MinWheel = 8;

    private readonly Lock _gate = new();
    private readonly HashSet<MouseButton> _buttons = [];
    private readonly HashSet<ushort> _keys = [];
    private ulong _seq;
    private int _x, _y, _wheelX, _wheelY, _restWheelX, _restWheelY;
    private bool _closed;

    public bool ApplyTotals(ulong seq, int x, int y, int wheelX, int wheelY)
    {
        lock (_gate)
        {
            if (_closed || seq <= _seq) return false;
            _seq = seq;
            int dx = unchecked(x - _x), dy = unchecked(y - _y);
            (_x, _y) = (x, y);
            if (dx != 0 || dy != 0) sink.MoveBy(dx / Units, dy / Units);

            _restWheelX += unchecked(wheelX - _wheelX);
            _restWheelY += unchecked(wheelY - _wheelY);
            (_wheelX, _wheelY) = (wheelX, wheelY);
            int v = Take(ref _restWheelY), h = Take(ref _restWheelX);
            if (v != 0 || h != 0) sink.Wheel(v, h);
            return true;
        }
    }

    private static int Take(ref int rest)
    {
        if (Math.Abs(rest) < MinWheel) return 0;
        var value = rest;
        rest = 0;
        return value;
    }

    public void Button(MouseButton button, bool down)
    {
        lock (_gate)
        {
            if (_closed || (down ? !_buttons.Add(button) : !_buttons.Remove(button))) return;
            sink.Button(button, down);
        }
    }

    public void Click(MouseButton button)
    {
        lock (_gate)
        {
            if (_closed || _buttons.Contains(button)) return;
            sink.Button(button, true);
            sink.Button(button, false);
        }
    }

    public void Zoom(int steps)
    {
        lock (_gate)
        {
            if (_closed) return;
            sink.Key(0x11, true);
            sink.Wheel(Math.Clamp(steps, -10, 10) * 120, 0);
            sink.Key(0x11, false);
        }
    }

    public void Press(ushort key, IReadOnlyList<ushort> modifiers)
    {
        lock (_gate)
        {
            if (_closed) return;
            foreach (var m in modifiers) sink.Key(m, true);
            sink.Key(key, true);
            sink.Key(key, false);
            foreach (var m in modifiers.Reverse()) sink.Key(m, false);
        }
    }

    public void Hold(ushort key, bool down)
    {
        lock (_gate)
        {
            if (_closed || (down ? !_keys.Add(key) : !_keys.Remove(key))) return;
            sink.Key(key, down);
        }
    }

    public void Type(string text, IReadOnlyList<ushort> modifiers)
    {
        if (modifiers.Count == 0)
        {
            lock (_gate) if (!_closed) sink.Text(text);
            return;
        }
        foreach (var c in text)
        {
            if (sink.KeyFor(c) is not { } k) continue;
            Press(k.Vk, k.Shift && !modifiers.Contains<ushort>(0x10) ? [.. modifiers, 0x10] : modifiers);
        }
    }

    public void Jump(Display display)
    {
        lock (_gate) if (!_closed) sink.JumpTo(display);
    }

    /// <param name="x">De 0 (borde izquierdo) a 65535 (borde derecho).</param>
    public void Place(Display display, int x, int y)
    {
        lock (_gate)
            if (!_closed) sink.MoveTo(Point(display.Left, display.Right, x), Point(display.Top, display.Bottom, y));

        static int Point(int from, int to, int part) => from + (int)((long)(to - from) * Math.Clamp(part, 0, 65535) / 65536);
    }

    /// <summary>Si el teléfono se desconecta a mitad de un arrastre, nada queda pulsado.</summary>
    public void Close()
    {
        lock (_gate)
        {
            _closed = true;
            foreach (var b in _buttons) sink.Button(b, false);
            foreach (var k in _keys) sink.Key(k, false);
            _buttons.Clear();
            _keys.Clear();
        }
    }
}
