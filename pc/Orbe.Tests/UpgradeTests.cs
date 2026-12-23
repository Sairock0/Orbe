using Orbe.Platform;

namespace Orbe.Tests;

public sealed class UpgradeTests
{
    [Theory]
    [InlineData("0.7.0.0", "0.7.1", true)]
    [InlineData("0.9.0", "0.10.0.0", true)]
    [InlineData("0.7.1", "0.7.1.0", false)] // La misma: solo se enseña su ventana.
    [InlineData("0.8.0.0", "0.7.1.0", false)] // Una más nueva no se cierra.
    [InlineData(null, "0.7.1", false)]
    public void Solo_se_sustituye_una_version_anterior(string? other, string mine, bool older) =>
        Assert.Equal(older, Upgrade.IsOlder(other is null ? null : Version.Parse(other), Version.Parse(mine)));

    [Theory]
    [InlineData("\"C:\\Mis cosas\\Orbe-Windows-0.7.0.exe\" --minimized", true)]
    [InlineData("\"C:\\Mis cosas\\Orbe-Windows-0.7.1.exe\" --minimized", false)]
    [InlineData("\"C:\\Mis cosas\\Orbe-Windows-0.9.0.exe\" --minimized", false)]
    [InlineData("\"C:\\borrado\\Orbe.exe\" --minimized", true)]
    public void El_inicio_con_Windows_pasa_a_la_version_nueva(string command, bool stale) =>
        Assert.Equal(stale, Autostart.IsStale(command, new Version(0, 7, 1, 0), p => p.Contains("Mis cosas"), p => Version.Parse(p[^9..^4])));

    [Fact]
    public void Distingue_dos_Orbe_por_su_carpeta_de_datos()
    {
        var other = StartupOptions.Parse(Upgrade.Split("\"C:\\un sitio\\Orbe.exe\" --minimized --data \"C:\\otros datos\""));
        Assert.Equal(@"C:\otros datos", other.DataDirectory);
        Assert.False(other.IsReal);
        Assert.True(StartupOptions.Parse(Upgrade.Split("\"C:\\un sitio\\Orbe.exe\" --minimized")).IsReal);
    }
}
