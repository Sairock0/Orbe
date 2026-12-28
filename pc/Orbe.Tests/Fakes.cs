using System.Net.Sockets;
using Orbe.Input;
using Orbe.Media;
using Orbe.Net;

namespace Orbe.Tests;

internal static class Servers
{
    /// <summary>Windows elige un puerto TCP libre, pero el UDP del mismo número puede estar ocupado: se prueba con otro.</summary>
    public static OrbeServer Listen(Func<OrbeServer> create)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return create();
            }
            catch (SocketException e) when (attempt < 10 && e.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied)
            {
            }
        }
    }
}

/// <summary>Anota las órdenes en vez de mover el ratón de verdad.</summary>
public sealed class RecordingInput : IInputSink
{
    private readonly List<string> _log = [];
    public double X, Y;

    public string[] Log { get { lock (_log) return [.. _log]; } }
    private void Add(string s) { lock (_log) _log.Add(s); }

    public void MoveBy(double dx, double dy) { X += dx; Y += dy; }
    public void Wheel(int v, int h) => Add($"wheel {v} {h}");
    public void Button(MouseButton b, bool down) => Add($"{b} {(down ? "down" : "up")} @{X:0},{Y:0}");
    public void Key(ushort vk, bool down) => Add($"{vk:X2}{(down ? "+" : "-")}");
    public void Text(string text) => Add($"text {text}");
    public (ushort Vk, bool Shift)? KeyFor(char c) => c == '€' ? null : (char.ToUpperInvariant(c), char.IsAsciiLetterUpper(c));
    public void JumpTo(Display display) { CurrentDisplay = display; Add($"jump {display.Name}"); }
    public void MoveTo(int x, int y) => Add($"at {x} {y}");
    public Display? CurrentDisplay { get; set; }
    public void Power(string action) => Add($"power {action}");
    public bool WokeAlone { get; set; }
    public void Awaken() => Add("awaken");
}

public sealed class FakeDisplays : IDisplayMap
{
    // La disposición real de este tipo de mesa: TV 4K, monitor 1080p y principal 1440p, a distintas alturas.
    public static readonly Display Tv = new("tv", "TCL TV", -5760, 86, -1920, 2246, 2.5, false);
    public static readonly Display Side = new("side", "MONITOR2", -1920, 90, 0, 1170, 1, false);
    public static readonly Display Main = new("main", "MONITOR1", 0, 0, 2560, 1440, 1.25, true);
    public IReadOnlyList<Display> All { get; private set; } = [Tv, Side, Main];
    public IReadOnlyList<DisabledDisplay> Disabled { get; private set; } = [];
    public event Action? Changed;
    public void RaiseChanged() => Changed?.Invoke();

    /// <summary>Mientras esté cerrada, las órdenes de pantalla se quedan esperando, como un monitor lento.</summary>
    public readonly ManualResetEventSlim Gate = new(true);

    // Como en la mesa de verdad: solo el principal obedece por el cable.
    public bool Look() => Change(() => All = [.. All.Select(d => d.Id == "main" ? d with { On = d.On ?? true } : d)]);
    public bool Power(string id, bool on) => id == "main" && Change(() => All = [.. All.Select(d => d.Id == id ? d with { On = on } : d)]);
    public bool Enable(string id, bool on)
    {
        if (on ? Disabled.All(d => d.Id != id) : All.Count < 2 || All.All(d => d.Id != id)) return false;
        return Change(() =>
        {
            var display = new[] { Tv, Side, Main }.First(d => d.Id == id);
            All = on ? [.. All, display] : [.. All.Where(d => d.Id != id)];
            Disabled = on ? [.. Disabled.Where(d => d.Id != id)] : [.. Disabled, new(id, display.Name)];
        });
    }

    private bool Change(Action what)
    {
        Gate.Wait();
        what();
        Changed?.Invoke();
        return true;
    }
}

/// <summary>Un reproductor fijo delante, sin mirar el PC de verdad.</summary>
public sealed class FakeMedia : IMediaWatcher
{
    public Player Player = Players.Other;
    public string? Title;
    public Combo? Act(string action) => Player.Keys.TryGetValue(action, out var combo) ? combo : null;
    public MediaTime? Time;
    public MediaState Read() => new(Player, Title, null, Time);
    public void Seek(int id, TimeSpan position) { if (Time is { } t && t.Id == id) Time = t with { Position = position }; }
    public readonly List<string> Volumes = [];
    public string? Behind;
    public ProgramVolume? Volume(string action, bool background)
    {
        var name = Player.OwnVolume ? Player.Name : background ? Behind : null;
        if (name is null) return null;
        lock (Volumes) Volumes.Add($"{action} {name}");
        return new(name, 45, false);
    }
}

/// <summary>Dos salidas de mentira, sin tocar el sonido del PC.</summary>
public sealed class FakeSound : IAudioOutputs
{
    private readonly Lock _gate = new();
    private SoundState _state = new([new("tele", "TCL TV", "HDMI", "screen"), new("cascos", "Headphones", "HEADSET", "headphones")], "cascos", 40, false);
    public bool Broken;

    private T Do<T>(Func<T> what)
    {
        if (Broken) throw new System.Runtime.InteropServices.COMException("El servicio de audio no responde");
        lock (_gate) return what();
    }

    public SoundState Read() => Do(() => _state);
    public bool Select(string id) => Do(() =>
    {
        if (_state.Outputs.All(o => o.Id != id)) return false;
        _state = _state with { Current = id };
        return true;
    });
    public void SetLevel(int percent) => Do(() => _state = _state with { Level = percent });
    public void SetMuted(bool muted) => Do(() => _state = _state with { Muted = muted });
    public void Unplug(string id) => Do(() => _state = _state with { Outputs = [.. _state.Outputs.Where(o => o.Id != id)], Current = _state.Outputs.First(o => o.Id != id).Id });
}
