using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Orbe.Platform;
using Windows.Media.Control;

namespace Orbe.Media;

/// <summary>Qué reproductor se maneja y qué suena, para adaptar los botones del teléfono.</summary>
/// <param name="More">Acciones que no tienen tecla, pero la página que suena sí ofrece.</param>
public sealed record MediaState(Player Player, string? Title, string? Artist, MediaTime? Time = null, IReadOnlyList<string>? More = null)
{
    public JsonObject ToJson() => new()
    {
        ["t"] = "media", ["app"] = Player.Id, ["name"] = Player.Name,
        ["can"] = new JsonArray([.. Player.Can.Concat(More ?? []).Select(a => (JsonNode)a)]), ["title"] = Title, ["artist"] = Artist
    };
}

public interface IMediaWatcher
{
    /// <summary>
    /// Hace <paramref name="action"/> en el reproductor. Se mira cuál es en el momento, no el último que se avisó.
    /// </summary>
    /// <returns>El atajo que falta pulsar, con el reproductor ya delante. Null: no hay nada que pulsar.</returns>
    Combo? Act(string action);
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
    /// <summary>El programa (o la página del navegador) deja pasar al siguiente o al anterior desde fuera.</summary>
    public bool CanNext { get; init; }
    public bool CanPrevious { get; init; }
    /// <summary>A quién pedirle los saltos: dos ventanas del mismo programa comparten <see cref="Source"/>.</summary>
    internal GlobalSystemMediaTransportControlsSession? Session { get; init; }
}

/// <param name="simulate">En pruebas: recibe la acción y el programa en vez de hacer el cambio.</param>
public sealed class MediaWatcher(Action<string, string>? simulate = null, IOpenWindows? windows = null) : IMediaWatcher
{
    private static readonly TimeSpan Jump = TimeSpan.FromSeconds(10);

    private readonly IOpenWindows _windows = windows ?? new OpenWindows();
    private readonly Lock _gate = new();
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    internal MediaTrack[] _tracks = []; // La primera es la que Windows considera principal.
    private (string Source, string Title) _shown;
    private int _id;
    private (MediaJump Jump, long At)? _jump;
    private long _askedAt;
    private int _asking;

    /// <summary>El reproductor que se maneja: el de delante o, si delante no hay ninguno, el que tenga un video detrás o en otra pantalla.</summary>
    private (Player Player, AppWindow Window, bool Behind) Target()
    {
        var front = _windows.Front();
        var player = Players.Match(front.Process, front.Title);
        if (player != Players.Other) return (player, front, false);
        MediaTrack[] tracks;
        lock (_gate) tracks = _tracks;
        return Behind(tracks, _windows.All()) is { } behind ? (behind.Player, behind.Window, true) : (player, front, false);
    }

    internal static (Player Player, AppWindow Window)? Behind(IReadOnlyList<MediaTrack> tracks, IReadOnlyList<AppWindow> windows)
    {
        var players = windows.Select(w => (Player: Players.Match(w.Process, w.Title), Window: w)).Where(p => p.Player != Players.Other).ToList();
        if (Choose(tracks, Players.Other, "", "") is { } track)
        {
            // Primero YouTube, que se reconoce por el título del video: Netflix valdría para cualquier pestaña del navegador.
            foreach (var p in players.OrderBy(p => p.Player == Players.YouTube ? 0 : 1))
                if (Belongs(track, p.Player, p.Window.Process, p.Window.Title)) return p;
            if (track.Playing) return null; // Suena un programa que no se conoce.
        }
        // VLC no le cuenta a Windows lo que reproduce, pero lo pone en su título.
        var vlc = players.FirstOrDefault(p => p.Player == Players.Vlc && Players.TitleFrom(p.Player, p.Window.Title) is not null);
        return vlc.Window is null ? null : vlc;
    }

    public Combo? Act(string action)
    {
        var (player, window, behind) = Target();
        var known = player.Keys.TryGetValue(action, out var combo);
        // Lo que se pueda pedir a través de Windows no le quita la ventana de delante a nadie.
        if ((behind || !known) && Ask(action, known, player, window)) return null;
        if (!known) return null;
        if (!behind || combo.Anywhere) return combo;
        if (simulate is not null) simulate("front", window.Process);
        else if (!_windows.BringToFront(window)) return null; // El atajo caería en otro programa.
        return combo;
    }

    /// <summary>Pide la acción por los controles multimedia de Windows. False: no se puede, hace falta el atajo.</summary>
    private bool Ask(string action, bool known, Player player, AppWindow window)
    {
        var (track, time) = Shown(player, window);
        if (track is null) return false;
        switch (action)
        {
            case "play" when known:
                Ask(s => s.TryTogglePlayPauseAsync());
                return true;
            case "back" or "forward" when known && time is { CanSeek: true }:
                SeekTo(track, time, time.Position + (action == "back" ? -Jump : Jump));
                return true;
            case "next" or "prev" when Skips(track, player, window).Contains(action):
                Ask(s => action == "next" ? s.TrySkipNextAsync() : s.TrySkipPreviousAsync());
                return true;
            default:
                return false;
        }

        void Ask(Func<GlobalSystemMediaTransportControlsSession, Windows.Foundation.IAsyncOperation<bool>> what)
        {
            if (simulate is not null) simulate(action, track.Source);
            else if (track.Session is { } session) _ = AskAsync(session, what);
        }
    }

    private static async Task AskAsync(GlobalSystemMediaTransportControlsSession session, Func<GlobalSystemMediaTransportControlsSession, Windows.Foundation.IAsyncOperation<bool>> what)
    {
        try
        {
            await what(session);
        }
        catch (Exception e)
        {
            Log.Error("El reproductor no contestó", e);
        }
    }

    /// <summary>
    /// "next" y "prev" si la página los ofrece, por ejemplo el siguiente capítulo. Solo en navegadores: es la página quien decide
    /// qué hacen. Stremio no los ofrece.
    /// </summary>
    private static IReadOnlyList<string> Skips(MediaTrack? track, Player player, AppWindow window)
    {
        if (track is null || player == Players.Other || !Players.IsBrowser(window.Process)) return [];
        return (track.CanPrevious, track.CanNext) switch { (true, true) => ["prev", "next"], (true, _) => ["prev"], (_, true) => ["next"], _ => [] };
    }

    public ProgramVolume? Volume(string action, bool background)
    {
        var (_, process, title) = _windows.Front();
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
        var (player, window, _) = Target();
        var (track, time) = Shown(player, window);
        var title = Players.TitleFrom(player, window.Title);
        var more = Skips(track, player, window).Where(a => !player.Keys.ContainsKey(a)).ToArray();
        return title is not null || track is null
            ? new MediaState(player, title, null, time, more)
            : new MediaState(player, Blank(track.Title), Blank(track.Artist), time, more);
    }

    public void Seek(int id, TimeSpan position)
    {
        var (player, window, _) = Target();
        var (track, time) = Shown(player, window);
        if (track is not null && time is { CanSeek: true } && time.Id == id) SeekTo(track, time, position);
    }

    private void SeekTo(MediaTrack track, MediaTime time, TimeSpan position)
    {
        // Justo en el final, el programa cerraría el video o pasaría al siguiente: se deja un segundo.
        var end = time.Duration - TimeSpan.FromSeconds(1);
        position = time.Clamp(position < end ? position : end);
        lock (_gate) _jump = (new MediaJump(time.Id, position), Stopwatch.GetTimestamp());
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
    private (MediaTrack? Track, MediaTime? Time) Shown(Player player, AppWindow window)
    {
        lock (_gate)
        {
            if (Choose(_tracks, player, window.Process, window.Title) is not { } track) return (null, null);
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
    /// De todo lo que suena en el PC, lo de ese reproductor; con <see cref="Players.Other"/>, lo que esté en marcha.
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
            var controls = state.Controls;
            return new MediaTrack(session.SourceAppUserModelId ?? "", title, artist, playing, rate,
                line.Position - line.StartTime + (age > TimeSpan.Zero ? age * rate : TimeSpan.Zero), line.EndTime - line.StartTime,
                controls.IsPlaybackPositionEnabled) { Session = session, CanNext = controls.IsNextEnabled, CanPrevious = controls.IsPreviousEnabled };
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
}
