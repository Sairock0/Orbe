using Orbe.Media;

namespace Orbe.Tests;

public sealed class MediaTimeTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);
    private static MediaTime At(double seconds, bool playing = true, int id = 1) => new(id, S(seconds), S(2400), playing, 1, true);
    private static MediaTrack Track(string source, string title, bool playing) => new(source, title, "", playing, 1, S(10), S(100), true);

    [Fact]
    public void Solo_se_avisa_cuando_el_telefono_no_puede_calcularlo()
    {
        Assert.True(MediaTime.Expected(At(100), S(30), At(130.4)));
        Assert.False(MediaTime.Expected(At(100), S(30), At(140)));                 // Saltó.
        Assert.False(MediaTime.Expected(At(100), S(30), At(130, playing: false))); // Se pausó.
        Assert.True(MediaTime.Expected(At(100, false), S(30), At(100, false)));    // Sigue en pausa.
        Assert.False(MediaTime.Expected(At(100), S(30), At(130, id: 2)));          // Otro video.
        Assert.False(MediaTime.Expected(At(100), S(0), null));
        Assert.True(MediaTime.Expected(null, S(0), null));
    }

    [Fact]
    public void La_posicion_no_pasa_del_final() => Assert.Equal(S(2400), At(2390).After(S(60)).Position);

    [Fact]
    public void Tras_un_salto_la_barra_no_vuelve_atras_mientras_el_programa_lo_confirma()
    {
        var jump = new MediaJump(1, S(900));
        Assert.Equal(S(901), jump.Correct(At(61), S(1))!.Position);     // Aún cuenta la posición vieja.
        Assert.Equal(S(900.6), jump.Correct(At(900.6), S(1))!.Position); // Ya llegó.
        Assert.Equal(S(64), jump.Correct(At(64), S(4))!.Position);      // No hizo caso: se enseña la verdad.
        Assert.Equal(2, jump.Correct(At(5, id: 2), S(1))!.Id);          // Pasó al siguiente video.
        Assert.Null(jump.Correct(null, S(1)));
    }

    [Theory]
    [InlineData("stremio-shell-ng", "Stremio", "stremio-shell-ng.exe")]                              // El de delante, aunque suene otro.
    [InlineData("firefox", "(2) Una  canción - YouTube — Mozilla Firefox", "308046B0AF4A39CB")]
    [InlineData("firefox", "Otro video - YouTube — Mozilla Firefox", null)]                          // Suena otra pestaña: su barra no es de este video.
    [InlineData("vlc", "peli.mkv - VLC media player", null)]                                         // VLC no se lo cuenta a Windows.
    [InlineData("explorer", "Descargas", "308046B0AF4A39CB")]                                        // Sin reproductor delante, lo que suene.
    public void Elige_el_video_que_se_esta_manejando(string process, string title, string? expected)
    {
        MediaTrack[] tracks = [Track("stremio-shell-ng.exe", "Serie", false), Track("308046B0AF4A39CB", "Una canción", true)];
        Assert.Equal(expected, MediaWatcher.Choose(tracks, Players.Match(process, title), process, title)?.Source);
    }

    [Fact]
    public void Si_no_suena_nada_vale_lo_que_Windows_tiene_por_principal() =>
        Assert.Equal("a", MediaWatcher.Choose([Track("a", "A", false), Track("b", "B", false)], Players.Other, "explorer", "")?.Source);

    [Fact]
    public void En_Netflix_la_barra_solo_informa() => Assert.False(Players.Netflix.CanSeek);
}
