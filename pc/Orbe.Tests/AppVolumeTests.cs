using Orbe.Media;

namespace Orbe.Tests;

public class AppVolumeTests
{
    [Fact]
    public void Se_puede_leer_el_mezclador_de_Windows()
    {
        // Solo lee: en un PC sin sonido la lista sale vacía, pero no debe fallar.
        var sessions = AppVolume.List();
        Assert.All(sessions, s => Assert.InRange(s.Volume, 0f, 1f));
    }

    [Fact]
    public void Un_programa_sin_sonido_usa_el_volumen_general()
    {
        Assert.False(AppVolume.Change("programa-que-no-existe", "volup"));
        Assert.False(AppVolume.Change("", "volup"));
    }
}
