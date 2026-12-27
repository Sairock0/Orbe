namespace Orbe.Input;

/// <summary>Qué hay que pulsar en un teclado para que salga un carácter.</summary>
internal readonly record struct KeyStroke(ushort Vk, bool Shift, bool AltGr)
{
    private const ushort ShiftKey = 0x10, LeftCtrl = 0xA2, RightAlt = 0xA5;

    /// <summary>Null si no sale con una sola tecla: los acentos sueltos esperan a la siguiente, y otros caracteres no están.</summary>
    public static KeyStroke? For(char c, nint layout, bool capsLock)
    {
        var scan = Native.VkKeyScanExW(c, layout);
        if (scan == -1 || (scan & 0x600) is not (0 or 0x600)) return null;
        var vk = (ushort)(scan & 0xFF);
        bool shift = (scan & 0x100) != 0, altGr = (scan & 0x600) != 0;
        // Con Bloq Mayús puesto en el PC, mayúsculas y minúsculas van al revés. Se prueba qué sale de verdad.
        foreach (var s in new[] { shift, !shift })
            if (Result(vk, s, altGr, capsLock, layout) == c) return new(vk, s, altGr);
        return null;
    }

    public IEnumerable<(ushort Vk, bool Down)> Presses
    {
        get
        {
            var held = (ushort[])[.. Shift ? [ShiftKey] : Array.Empty<ushort>(), .. AltGr ? [LeftCtrl, RightAlt] : Array.Empty<ushort>()];
            var key = Vk;
            return [.. held.Select(k => (k, true)), (key, true), (key, false), .. held.Reverse().Select(k => (k, false))];
        }
    }

    /// <summary>El carácter que da esa combinación, sin pulsarla.</summary>
    internal static char? Result(ushort vk, bool shift, bool altGr, bool capsLock, nint layout)
    {
        var state = new byte[256];
        if (shift) state[0x10] = 0x80;
        if (altGr) state[0x11] = state[0x12] = 0x80;
        if (capsLock) state[0x14] = 1;
        var text = new char[8];
        // 4: solo preguntar, sin dejar un acento a medias en el teclado del PC.
        return Native.ToUnicodeEx(vk, Native.MapVirtualKeyW(vk, 0), state, text, text.Length, 4, layout) == 1 ? text[0] : null;
    }
}
