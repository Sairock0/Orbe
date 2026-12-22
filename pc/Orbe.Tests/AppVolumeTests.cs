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

    [Fact]
    public void El_mezclador_y_las_salidas_conviven_en_el_mismo_programa()
    {
        // Windows da el mismo objeto a los dos. Solo se lee: no cambia el sonido de este PC.
        var outputs = new AudioOutputs();
        var before = outputs.Read();
        _ = AppVolume.List();
        Assert.Equal(before.Outputs.Select(o => o.Id), new AudioOutputs().Read().Outputs.Select(o => o.Id));
        _ = AppVolume.List();
        Assert.False(outputs.Select("esta-salida-no-existe"));
    }

    [Theory]
    [InlineData(9, "SONY TV", "screen")]
    [InlineData(5, "Headset Earphone", "headphones")]
    [InlineData(2, "Headphones", "headphones")]
    [InlineData(2, "Wave Link System", "speakers")]
    [InlineData(1, "Speakers", "speakers")]
    [InlineData(8, "Digital Audio (S/PDIF)", "digital")]
    [InlineData(-1, "", "speakers")]
    public void Cada_salida_tiene_su_dibujo(int form, string name, string kind) => Assert.Equal(kind, AudioOutputs.KindOf(form, name));
}
