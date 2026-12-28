#if DEBUG
namespace Orbe.Input;

/// <summary>Anota en un archivo lo que haría, sin tocar el PC. Para probar con el emulador.</summary>
public sealed class LogInput(string path, IDisplayMap displays) : IInputSink
{
    private readonly Lock _gate = new();
    private Display? _display = displays.All.FirstOrDefault(d => d.Primary);

    private void Log(string line)
    {
        lock (_gate) File.AppendAllText(path, $"{DateTime.Now:HH:mm:ss.fff} {line}\n");
    }

    public void MoveBy(double dx, double dy) => Log(FormattableString.Invariant($"move {dx:0.##} {dy:0.##}"));
    public void Wheel(int vertical, int horizontal) => Log($"wheel {vertical} {horizontal}");
    public void Button(MouseButton button, bool down) => Log($"button {button} {(down ? "down" : "up")}");
    public void Key(ushort vk, bool down) => Log($"key 0x{vk:X2} {(down ? "down" : "up")}");
    public void Text(string text) => Log($"text [{text.Replace("\n", "\\n")}]");
    public (ushort Vk, bool Shift)? KeyFor(char c) => char.IsAsciiLetterOrDigit(c) ? (char.ToUpperInvariant(c), char.IsAsciiLetterUpper(c)) : null;
    public void JumpTo(Display display) { _display = display; Log($"jump {display.Name}"); }
    public void MoveTo(int x, int y) => Log($"at {x} {y}");
    public Display? CurrentDisplay => _display;
    public void Power(string action) => Log($"power {action}");
    public bool WokeAlone => false;
    public void Awaken() => Log("awaken");
}
#endif
