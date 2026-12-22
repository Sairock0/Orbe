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
    public void Sin_programa_que_suene_no_cambia_nada()
    {
        Assert.Null(AppVolume.Change("volup", "programa-que-no-existe", Players.Vlc, background: false));
        Assert.Null(AppVolume.Change("volup", "", Players.Other, background: false));
        Assert.Null(AppVolume.Choose([], "stremio-shell-ng", true));
    }

    // "*" delante: suena ahora mismo. Lo que hay de fondo en un PC normal: fondo de pantalla, mezclador y llamada.
    [Theory]
    [InlineData("stremio-shell-ng", true, "*WaveLink *Discord stremio-shell-ng *firefox", "stremio-shell-ng")] // Delante, aunque esté en pausa
    [InlineData("firefox", false, "*WaveLink *firefox *spotify", "firefox")] // Un vídeo en otra página, delante
    [InlineData("firefox", false, "*WaveLink firefox *stremio-shell-ng", "stremio-shell-ng")] // Se lee en el monitor con Stremio en la tele
    [InlineData("explorer", false, "*wallpaper64 *WaveLink *Discord *firefox", "firefox")]
    [InlineData("explorer", false, "*firefox *spotify", "spotify")]
    [InlineData("Discord", false, "*Discord *stremio-shell-ng", "stremio-shell-ng")]
    [InlineData("juego", false, "*WaveLink juego", "juego")] // Otro programa solo si está delante
    [InlineData("explorer", false, "*wallpaper64 *WaveLink *Discord firefox", null)]
    public void Elige_el_programa_que_se_esta_oyendo(string front, bool isPlayer, string mixer, string? expected) =>
        Assert.Equal(expected, AppVolume.Choose([.. mixer.Split(' ').Select(p => (p.TrimStart('*'), p[0] == '*'))], front, isPlayer));

    [Fact]
    public void Sabe_quien_abrio_un_proceso()
    {
        using var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c pause") { CreateNoWindow = true, RedirectStandardInput = true })!;
        try { Assert.Equal((uint)Environment.ProcessId, AppVolume.ParentOf((uint)child.Id)); }
        finally { child.Kill(); }
        Assert.Equal(0u, AppVolume.ParentOf(0));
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

    [Fact]
    public void El_aviso_de_Windows_sobrevive_aunque_nadie_use_ya_las_salidas()
    {
        // Si se borrara, el siguiente cambio de sonido en Windows cerraría el programa entero.
        var listener = Abandoned();
        for (var i = 0; i < 3; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Assert.True(listener.IsAlive);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static WeakReference Abandoned()
        {
            var outputs = new AudioOutputs();
            outputs.Read();
            return new WeakReference(outputs.Listener);
        }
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
