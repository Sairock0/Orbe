namespace Orbe.Input;

/// <summary>Teclas que el teléfono puede pedir por nombre. Lo que no está aquí se ignora.</summary>
public static class Keys
{
    private static readonly Dictionary<string, ushort> Named = Build();

    private static Dictionary<string, ushort> Build()
    {
        var map = new Dictionary<string, ushort>(StringComparer.Ordinal)
        {
            ["backspace"] = 0x08, ["tab"] = 0x09, ["enter"] = 0x0D, ["shift"] = 0x10, ["ctrl"] = 0x11, ["alt"] = 0x12,
            ["capslock"] = 0x14, ["esc"] = 0x1B, ["space"] = 0x20, ["pgup"] = 0x21, ["pgdn"] = 0x22, ["end"] = 0x23,
            ["home"] = 0x24, ["left"] = 0x25, ["up"] = 0x26, ["right"] = 0x27, ["down"] = 0x28, ["printscreen"] = 0x2C,
            ["insert"] = 0x2D, ["delete"] = 0x2E, ["win"] = 0x5B, ["menu"] = 0x5D,
            ["mute"] = 0xAD, ["voldown"] = 0xAE, ["volup"] = 0xAF, ["next"] = 0xB0, ["prev"] = 0xB1, ["stop"] = 0xB2, ["play"] = 0xB3
        };
        for (var i = 0; i < 12; i++) map[$"f{i + 1}"] = (ushort)(0x70 + i);
        for (var c = 'a'; c <= 'z'; c++) map[c.ToString()] = (ushort)char.ToUpperInvariant(c);
        for (var c = '0'; c <= '9'; c++) map[c.ToString()] = c;
        return map;
    }

    public static ushort? Find(string? name) => name is not null && Named.TryGetValue(name, out var vk) ? vk : null;

    public static bool IsExtended(ushort vk) => vk is (>= 0x21 and <= 0x28) or 0x2C or 0x2D or 0x2E or 0x5B or 0x5D or (>= 0xAD and <= 0xB3);
}
