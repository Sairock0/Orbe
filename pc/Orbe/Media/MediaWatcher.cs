using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using Orbe.Platform;
using Windows.Media.Control;

namespace Orbe.Media;

/// <summary>Qué reproductor hay delante y qué suena, para adaptar los botones del teléfono.</summary>
public sealed record MediaState(Player Player, string? Title, string? Artist, MediaTime? Time = null)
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
    /// <summary>Lleva el video <paramref name="id"/> a otro punto. No hace nada si ya no es el que se enseña.</summary>
    void Seek(int id, TimeSpan position);
}

/// <summary>Lo que un programa le cuenta a Windows que está reproduciendo.</summary>
/// <param name="Source">Identificador del programa.</param>
/// <param name="Duration">Cero si no la dice (o es un directo).</param>
public sealed record MediaTrack(string Source, string Title, string Artist, bool Playing, double Rate, TimeSpan Position, TimeSpan Duration, bool CanSeek)
{
    public long ReadAt { get; init; } = Stopwatch.GetTimestamp();
    /// <summary>A quién pedirle los saltos: dos ventanas del mismo programa comparten <see cref="Source"/>.</summary>
    internal GlobalSystemMediaTransportControlsSession? Session { get; init; }
}

/// <param name="simulate">En pruebas: recibe la acción y el programa en vez de hacer el cambio.</param>
/// <param name="front">En pruebas: programa y título de la ventana de delante.</param>
public sealed class MediaWatcher(Action<string, string>? simulate = null, Func<(string Process, string Title)>? front = null) : IMediaWatcher
{
    private readonly Lock _gate = new();
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private MediaTrack[] _tracks = []; // La primera es la que Windows considera principal.
    private (string Source, string Title) _shown;
    private int _id;
    private (MediaJump Jump, long At)? _jump;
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
        AskWindows();
        var (process, title) = ForegroundWindow();
        var player = Players.Match(process, title);
        var (track, time) = Shown(player, process, title);
        var shownTitle = Players.TitleFrom(player, title);
        return shownTitle is not null || track is null
            ? new MediaState(player, shownTitle, null, time)
            : new MediaState(player, Blank(track.Title), Blank(track.Artist), time);
    }

    public void Seek(int id, TimeSpan position)
    {
        var (process, title) = ForegroundWindow();
        var (track, time) = Shown(Players.Match(process, title), process, title);
        if (track is null || time is not { CanSeek: true } || time.Id != id) return;
        // Justo en el final, el programa cerraría el video o pasaría al siguiente: se deja un segundo.
        var end = time.Duration - TimeSpan.FromSeconds(1);
        position = time.Clamp(position < end ? position : end);
        lock (_gate) _jump = (new MediaJump(id, position), Stopwatch.GetTimestamp());
        if (simulate is not null) simulate($"seek {position:h\\:mm\\:ss}", track.Source);
        else _ = SeekAsync(track.Session, position);
    }

    private async Task SeekAsync(GlobalSystemMediaTransportControlsSession? session, TimeSpan position)
    {
        var done = false;
        try
        {
            done = session is not null && await session.TryChangePlaybackPositionAsync(position.Ticks);
        }
        catch (Exception e)
        {
            Log.Error("No se pudo saltar en el video", e);
        }
        if (!done) lock (_gate) _jump = null; // La barra vuelve a donde está de verdad.
    }

    /// <summary>Lo que se enseña en el teléfono y por dónde va.</summary>
    private (MediaTrack? Track, MediaTime? Time) Shown(Player player, string process, string windowTitle)
    {
        lock (_gate)
        {
            if (Choose(_tracks, player, process, windowTitle) is not { } track) return (null, null);
            if (_shown != (track.Source, track.Title))
            {
                _shown = (track.Source, track.Title);
                _id++;
            }
            if (track.Duration < TimeSpan.FromSeconds(1)) return (track, null);
            var time = new MediaTime(_id, track.Position, track.Duration, track.Playing, track.Rate, track.CanSeek && player.CanSeek)
                .After(Stopwatch.GetElapsedTime(track.ReadAt));
            return (track, _jump is { } jump ? jump.Jump.Correct(time, Stopwatch.GetElapsedTime(jump.At)) : time);
        }
    }

    /// <summary>
    /// De todo lo que suena en el PC, lo del reproductor de delante; si delante no hay ninguno, lo que esté en marcha.
    /// </summary>
    internal static MediaTrack? Choose(IReadOnlyList<MediaTrack> tracks, Player player, string process, string windowTitle)
    {
        var mine = player == Players.Other ? tracks : tracks.Where(t => Belongs(t, player, process, windowTitle)).ToList();
        return mine.FirstOrDefault(t => t.Playing) ?? (mine.Count > 0 ? mine[0] : null);
    }

    private static string? Blank(string s) => string.IsNullOrWhiteSpace(s) ? null : s;

    private static bool Belongs(MediaTrack track, Player player, string process, string windowTitle)
    {
        bool Has(string part) => track.Source.Contains(part, StringComparison.OrdinalIgnoreCase);
        bool Is(string name) => process.Equals(name, StringComparison.OrdinalIgnoreCase);
        // El navegador solo cuenta una de sus pestañas. Si no es la que se ve, mover su barra saltaría en otro video.
        if (player == Players.YouTube && !Words(windowTitle).Contains(Words(track.Title), StringComparison.OrdinalIgnoreCase)) return false;
        return Has(player.Id) || Has(process) ||
            (Is("msedge") && Has("edge")) ||
            (Is("firefox") && track.Source == "308046B0AF4A39CB"); // Firefox se presenta a Windows con este identificador.
    }

    private static string Words(string s) => string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Pregunta a Windows qué suena, una vez por vuelta y sin esperar la respuesta.</summary>
    private void AskWindows()
    {
        if (Stopwatch.GetElapsedTime(Interlocked.Read(ref _askedAt)) < TimeSpan.FromMilliseconds(450)) return;
        if (Interlocked.Exchange(ref _asking, 1) != 0) return;
        Interlocked.Exchange(ref _askedAt, Stopwatch.GetTimestamp());
        _ = Task.Run(async () =>
        {
            try
            {
                _manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                var main = _manager.GetCurrentSession()?.SourceAppUserModelId;
                var tracks = new List<MediaTrack>();
                foreach (var session in _manager.GetSessions())
                {
                    if (await Describe(session) is not { } track) continue;
                    if (track.Source == main) tracks.Insert(0, track);
                    else tracks.Add(track);
                }
                lock (_gate) _tracks = [.. tracks];
            }
            catch (Exception e)
            {
                lock (_gate) _tracks = [];
                Log.Error("No se pudo saber qué suena", e);
                Interlocked.Exchange(ref _askedAt, Stopwatch.GetTimestamp() + Stopwatch.Frequency * 30); // No insistir enseguida.
            }
            finally
            {
                Interlocked.Exchange(ref _asking, 0);
            }
        });
    }

    private static async Task<MediaTrack?> Describe(GlobalSystemMediaTransportControlsSession session)
    {
        try
        {
            var (title, artist) = await About(session);
            var line = session.GetTimelineProperties();
            var state = session.GetPlaybackInfo();
            var playing = state.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var rate = state.PlaybackRate is > 0 and var r ? r : 1;
            // Los programas solo avisan de su posición de vez en cuando: hay que sumar lo que ha pasado desde entonces.
            var age = playing && line.LastUpdatedTime.Year > 2000 ? DateTimeOffset.UtcNow - line.LastUpdatedTime : TimeSpan.Zero;
            return new MediaTrack(session.SourceAppUserModelId ?? "", title, artist, playing, rate,
                line.Position - line.StartTime + (age > TimeSpan.Zero ? age * rate : TimeSpan.Zero), line.EndTime - line.StartTime,
                state.Controls.IsPlaybackPositionEnabled) { Session = session };
        }
        catch (COMException)
        {
            return null; // Se cerró justo mientras se le preguntaba.
        }
    }

    private static async Task<(string Title, string Artist)> About(GlobalSystemMediaTransportControlsSession session)
    {
        try
        {
            var about = await session.TryGetMediaPropertiesAsync();
            return (about.Title ?? "", about.Artist ?? "");
        }
        catch (COMException)
        {
            return ("", ""); // Aún no ha dicho qué reproduce, pero su posición ya vale.
        }
    }

    private (string Process, string Title) ForegroundWindow()
    {
        if (front is not null) return front();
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
