using Orbe.Media;

namespace Orbe.Tests;

/// <summary>Los botones de Multimedia manejan el video aunque su ventana no sea la de delante.</summary>
public sealed class MediaTargetTests
{
    private const string Firefox = "308046B0AF4A39CB";
    private static readonly AppWindow Desk = new(1, "explorer", "Descargas"), Stremio = new(2, "stremio-shell-ng", "Stremio"),
        YouTube = new(3, "firefox", "Una canción - YouTube — Mozilla Firefox"), Netflix = new(4, "firefox", "Netflix — Mozilla Firefox"),
        Vlc = new(5, "vlc", "peli.mkv - VLC media player"), EmptyVlc = new(6, "vlc", "VLC media player");

    private sealed class FakeWindows(AppWindow start, params AppWindow[] others) : IOpenWindows
    {
        public bool Allowed = true;
        public AppWindow Now { get; private set; } = start;
        public AppWindow Front() => Now;
        public IReadOnlyList<AppWindow> All() => [Now, .. others];
        public bool BringToFront(AppWindow window) { if (Allowed) Now = window; return Allowed; }
    }

    private static MediaTrack Track(string source, string title, bool playing) =>
        new(source, title, "", playing, 1, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(20), true);

    private static MediaTrack SeriesPlaying => Track("stremio-shell-ng.exe", "Serie", true);

    [Fact]
    public void Con_el_video_en_otra_pantalla_siguen_sus_botones()
    {
        var media = new MediaWatcher((_, _) => { }, new FakeWindows(Desk, Stremio)) { _tracks = [SeriesPlaying] };
        var state = media.Read();
        Assert.Equal(Players.Stremio, state.Player);
        Assert.NotNull(state.Time);
        var can = state.ToJson()["can"]!.AsArray().Select(n => (string?)n).ToArray();
        Assert.All(["fullscreen", "subtitles", "audio", "episodes"], a => Assert.Contains(a, can));
    }

    [Fact]
    public void Pausar_y_saltar_no_quitan_la_ventana_de_delante()
    {
        var asked = new List<string>();
        var windows = new FakeWindows(Desk, Stremio);
        var media = new MediaWatcher((a, p) => asked.Add($"{a} {p}"), windows) { _tracks = [SeriesPlaying] };
        Assert.Null(media.Act("play"));
        Assert.Null(media.Act("forward"));
        Assert.Null(media.Act("forward")); // Dos toques seguidos suman 20 segundos, aunque el programa aún no haya contestado.
        Assert.Equal(["play stremio-shell-ng.exe", "seek 0:05:10 stremio-shell-ng.exe", "seek 0:05:20 stremio-shell-ng.exe"], asked);
        Assert.Equal(Desk, windows.Now);
    }

    [Theory]
    [InlineData("subtitles", 'S')]
    [InlineData("episodes", 'I')]
    [InlineData("next", 'N')]
    public void Lo_que_va_por_teclado_pone_antes_el_video_delante(string action, char key)
    {
        var windows = new FakeWindows(Desk, Stremio);
        var media = new MediaWatcher(null, windows) { _tracks = [SeriesPlaying] };
        Assert.Equal((ushort)key, media.Act(action)?.Key);
        Assert.Equal(Stremio, windows.Now);

        windows = new FakeWindows(Desk, Stremio) { Allowed = false };
        Assert.Null(new MediaWatcher(null, windows) { _tracks = [SeriesPlaying] }.Act(action)); // Si no, la tecla se escribiría en otro programa.
    }

    [Fact]
    public void Con_el_reproductor_delante_no_cambia_nada()
    {
        var asked = 0;
        var media = new MediaWatcher((_, _) => asked++, new FakeWindows(Stremio, Desk)) { _tracks = [SeriesPlaying] };
        Assert.Equal((ushort)0x20, media.Act("play")?.Key);
        Assert.Equal((ushort)0x27, media.Act("forward")?.Key);
        Assert.Null(media.Act("prev"));
        Assert.Equal(0, asked);
    }

    [Fact]
    public void Elige_bien_entre_varias_ventanas()
    {
        AppWindow? Find(MediaTrack[] tracks, params AppWindow[] windows) => MediaWatcher.Behind(tracks, windows)?.Window;
        var song = Track(Firefox, "Una canción", true);
        Assert.Equal(YouTube, Find([song], Desk, Netflix, YouTube, Stremio));
        Assert.Equal(Stremio, Find([song with { Playing = false }, SeriesPlaying], YouTube, Stremio)); // Manda lo que está sonando.
        Assert.Null(Find([Track("zune", "Otra cosa", true)], Stremio, Vlc));                          // Suena un programa sin atajos conocidos.
        Assert.Null(Find([], Stremio, YouTube, EmptyVlc));                                            // Abiertos, pero sin video.
        Assert.Equal(Vlc, Find([], Desk, EmptyVlc, Vlc));
    }

    [Fact]
    public void Netflix_pasa_de_capitulo_solo_si_su_pagina_lo_ofrece()
    {
        var asked = new List<string>();
        MediaWatcher Watch(bool next) => new((a, _) => asked.Add(a), new FakeWindows(Netflix)) { _tracks = [Track(Firefox, "Serie", true) with { CanNext = next }] };
        Assert.Empty(Watch(false).Read().More!);
        Assert.Null(Watch(false).Act("next"));
        Assert.Empty(asked);
        Assert.Equal(["next"], Watch(true).Read().More!);
        Assert.Null(Watch(true).Act("next"));
        Assert.Equal(["next"], asked);
    }
}
