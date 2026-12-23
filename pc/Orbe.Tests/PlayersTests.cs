using Orbe.Media;

namespace Orbe.Tests;

public sealed class PlayersTests
{
    [Theory]
    [InlineData("chrome", "(3) Canción - YouTube - Google Chrome", "youtube", "Canción")]
    [InlineData("msedge", "Netflix y 2 páginas más - Personal: Microsoft\u200b Edge", "netflix", null)]
    [InlineData("firefox", "Spotify – Web Player — Mozilla Firefox", "spotify", null)]
    [InlineData("stremio", "Stremio - All you can watch", "stremio", null)]
    [InlineData("stremio-shell-ng", "Stremio", "stremio", null)]
    [InlineData("vlc", "peli.mkv - Reproductor multimedia VLC", "vlc", "peli.mkv")]
    [InlineData("vlc", "peli.mkv - VLC media player", "vlc", "peli.mkv")]
    [InlineData("ApplicationFrameHost", "Netflix", "netflix", null)]
    [InlineData("explorer", "YouTube", "", null)]
    public void Reconoce_el_reproductor_y_lo_que_suena(string process, string title, string player, string? shown)
    {
        var match = Players.Match(process, title);
        Assert.Equal(player, match.Id);
        Assert.Equal(shown, Players.TitleFrom(match, title));
    }

    [Fact]
    public void Stremio_no_tiene_anterior_pero_si_siguiente_y_la_lista_de_capitulos()
    {
        Assert.DoesNotContain("prev", Players.Stremio.Can);
        Assert.Contains("episodes", Players.Stremio.Can);
        Assert.Equal((ushort)'I', Players.Stremio.Keys["episodes"].Key);
        var next = Players.Stremio.Keys["next"];
        Assert.Equal((ushort)'N', next.Key);
        Assert.Equal([(ushort)0x10], next.Modifiers); // Mayús+N
    }
}
