using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using Orbe.Platform;
using Windows.Media.Control;

namespace Orbe.Media;

/// <summary>Qué reproductor hay delante y qué suena, para adaptar los botones del teléfono.</summary>
public sealed record MediaState(Player Player, string? Title, string? Artist)
{
    public JsonObject ToJson() => new()
    {
        ["t"] = "media", ["app"] = Player.Id, ["name"] = Player.Name,
        ["can"] = new JsonArray([.. Player.Can.Select(a => (JsonNode)a)]), ["title"] = Title, ["artist"] = Artist
    };
}

public interface IMediaWatcher
{
    /// <summary>Se lee en el momento: el reproductor de delante ahora mismo.</summary>
    Player Foreground();
    MediaState Read();
    /// <summary>Cambia el volumen de un programa: el reproductor de delante o, con <paramref name="background"/>, también el que suene de fondo.</summary>
    /// <returns>Null si no hay ninguno.</returns>
    ProgramVolume? Volume(string action, bool background);
}

/// <param name="simulate">En pruebas: recibe la acción y el programa en vez de cambiarle el volumen.</param>
public sealed class MediaWatcher(Action<string, string>? simulate = null) : IMediaWatcher
{
    private readonly Lock _gate = new();
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private (string Source, string Title, string Artist)? _playing;
    private long _askedAt;
    private int _asking;
    private (uint Pid, string Name) _process;

    public Player Foreground()
    {
        var (process, title) = ForegroundWindow();
        return Players.Match(process, title);
    }

    public ProgramVolume? Volume(string action, bool background)
    {
        var (process, title) = ForegroundWindow();
        try
        {
            return AppVolume.Change(action, process, Players.Match(process, title), background, simulate is null ? null : p => simulate(action, p));
        }
        catch (Exception e)
        {
            Log.Error("No se pudo cambiar el volumen del programa", e);
            return null;
        }
    }

    public MediaState Read()
    {
        var (process, title) = ForegroundWindow();
        var player = Players.Match(process, title);
        AskWindows();
        string? shownTitle = Players.TitleFrom(player, title), artist = null;
        if (shownTitle is null && Playing() is { } playing && Belongs(playing.Source, player, process))
            (shownTitle, artist) = (Blank(playing.Title), Blank(playing.Artist));
        return new MediaState(player, shownTitle, artist);
    }

    private static string? Blank(string s) => string.IsNullOrWhiteSpace(s) ? null : s;

    /// <summary>Lo que Windows dice que suena solo vale si es del programa de delante (o si delante no hay un reproductor).</summary>
    private static bool Belongs(string source, Player player, string process)
    {
        bool Has(string part) => source.Contains(part, StringComparison.OrdinalIgnoreCase);
        bool Is(string name) => process.Equals(name, StringComparison.OrdinalIgnoreCase);
        return player == Players.Other || (player.Id.Length > 0 && Has(player.Id)) || Has(process) ||
            (Is("msedge") && Has("edge")) ||
            (Is("firefox") && source == "308046B0AF4A39CB"); // Firefox se presenta a Windows con este identificador.
    }

    private (string Source, string Title, string Artist)? Playing()
    {
        lock (_gate) return _playing;
    }

    /// <summary>Pregunta a Windows qué suena, como mucho una vez por segundo y sin esperar la respuesta.</summary>
    private void AskWindows()
    {
        if (Stopwatch.GetElapsedTime(Interlocked.Read(ref _askedAt)) < TimeSpan.FromSeconds(1)) return;
        if (Interlocked.Exchange(ref _asking, 1) != 0) return;
        Interlocked.Exchange(ref _askedAt, Stopwatch.GetTimestamp());
        _ = Task.Run(async () =>
        {
            try
            {
                _manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                var session = _manager.GetCurrentSession();
                var now = session is null ? ((string, string, string)?)null : await Describe(session);
                lock (_gate) _playing = now;
            }
            catch (Exception e)
            {
                lock (_gate) _playing = null;
                Log.Error("No se pudo saber qué suena", e);
                Interlocked.Exchange(ref _askedAt, Stopwatch.GetTimestamp() + Stopwatch.Frequency * 30); // No insistir enseguida.
            }
            finally
            {
                Interlocked.Exchange(ref _asking, 0);
            }
        });
    }

    private static async Task<(string, string, string)> Describe(GlobalSystemMediaTransportControlsSession session)
    {
        var p = await session.TryGetMediaPropertiesAsync();
        return (session.SourceAppUserModelId ?? "", p.Title ?? "", p.Artist ?? "");
    }

    private (string Process, string Title) ForegroundWindow()
    {
        var window = GetForegroundWindow();
        if (window == 0) return ("", "");
        GetWindowThreadProcessId(window, out var pid);
        var text = new StringBuilder(512);
        GetWindowText(window, text, text.Capacity);
        string name;
        lock (_gate)
        {
            if (_process.Pid != pid)
            {
                try { using var p = Process.GetProcessById((int)pid); _process = (pid, p.ProcessName); }
                catch (ArgumentException) { _process = (pid, ""); }
            }
            name = _process.Name;
        }
        return (name, text.ToString());
    }

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint window, StringBuilder text, int max);
}
