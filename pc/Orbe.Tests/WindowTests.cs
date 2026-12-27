using Orbe.Platform;
using Orbe.UI;

namespace Orbe.Tests;

/// <summary>La conversación entre el programa en segundo plano y su ventana, y el anillo que señala el puntero.</summary>
public class WindowTests
{
    [Fact]
    public void El_estado_llega_igual_a_la_ventana()
    {
        var seen = new DateTime(2026, 12, 21, 17, 30, 15, 123, DateTimeKind.Utc);
        var sent = new PcState(true, true, [new("a1", "Teléfono \"de\" José\n📱", true, seen), new("b2", "Otro", false, seen.AddDays(-3))], "orbe://pair?h=1.2.3.4&k=x")
            { Latest = "0.9.1", Portable = true, CheckUpdates = false };

        var line = sent.ToJson().ToJsonString();
        var received = PcState.From(WindowProcess.Parse(line)!);

        Assert.DoesNotContain('\n', line); // Un mensaje por línea: un nombre raro no puede partirlo.
        Assert.Equal((sent.Spanish, sent.Listening, sent.PairingUri), (received.Spanish, received.Listening, received.PairingUri));
        Assert.Equal(sent.Phones, received.Phones);
        Assert.Equal(("0.9.1", true, false), (received.Latest, received.Portable, received.CheckUpdates));
        Assert.Equal(DateTimeKind.Utc, received.Phones[0].LastSeen.Kind);
    }

    [Fact]
    public void Sin_codigo_nuevo_la_ventana_conserva_el_que_tiene()
    {
        var received = PcState.From(WindowProcess.Parse(new PcState(false, false, [], null).ToJson().ToJsonString())!);
        Assert.Null(received.PairingUri);
        Assert.False(received.Listening);
        Assert.Empty(received.Phones);
    }

    [Theory]
    [InlineData("")]
    [InlineData("hola")]
    [InlineData("{\"t\":")]
    [InlineData("[1,2]")]
    public void Una_linea_rara_se_ignora(string line) => Assert.Null(WindowProcess.Parse(line));

    [Fact]
    public void La_ventana_recibe_la_misma_carpeta_y_el_mismo_puerto()
    {
        var options = new StartupOptions(Path.GetFullPath(@"C:\Carpeta con espacios\Orbe"), 48777, true, true, true, null);
        var arguments = options.ForWindow().ToArray();
        var parsed = StartupOptions.Parse(arguments);
        Assert.Contains(WindowProcess.Argument, arguments);
        Assert.Equal(options.DataDirectory, parsed.DataDirectory);
        Assert.Equal(options.Port, parsed.Port);
    }

    [Fact]
    public void El_anillo_se_cierra_y_se_apaga()
    {
        Assert.Equal((1.0, 1.0), CursorHighlight.At(0));
        var steps = Enumerable.Range(0, 21).Select(i => CursorHighlight.At(i / 20.0)).ToList();
        Assert.All(steps.Zip(steps.Skip(1)), p => Assert.True(p.Second.Scale < p.First.Scale && p.Second.Opacity < p.First.Opacity));
        Assert.Equal(0.2, steps[^1].Scale, 6);
        Assert.Equal(0, steps[^1].Opacity, 6);
        Assert.Equal(steps[^1], CursorHighlight.At(3)); // Un dibujo que llega tarde no se sale.
    }

    [Theory]
    [InlineData(260)]
    [InlineData(651)] // Tele con la escala al 250 %, tamaño impar
    public void El_anillo_se_dibuja_centrado_y_hueco(int size)
    {
        var pixels = new uint[size * size];
        CursorHighlight.Draw(pixels, size, 1, 1);
        uint At(int x, int y) => pixels[y * size + x];
        var stroke = (int)(size * (0.5 - 47 / 110.0));
        Assert.Equal(0xFF8FB8D8, At(stroke, size / 2));
        Assert.Equal(0u, At(size / 2, size / 2));
        Assert.Equal(0u, At(0, 0));
        for (var i = 0; i < size; i++) Assert.Equal(At(i, size / 2), At(size - 1 - i, size / 2));

        CursorHighlight.Draw(pixels, size, 0.5, 0.5);
        Assert.All(pixels, p => // Windows exige los colores ya multiplicados por la transparencia.
        {
            var alpha = p >> 24;
            Assert.True((p >> 16 & 255) <= alpha && (p >> 8 & 255) <= alpha && (p & 255) <= alpha && alpha <= 129);
        });
    }
}
