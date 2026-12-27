using Orbe.Platform;

namespace Orbe.Tests;

public sealed class LogTests
{
    [Fact]
    public void No_lleva_direcciones_ni_el_nombre_de_la_cuenta()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.Equal("x.x.x.20: conectado", Log.Clean("192.168.0.20: conectado"));
        Assert.Equal("127.0.0.1: conectado", Log.Clean("127.0.0.1: conectado"));
        Assert.Equal(@"Access to the path '%USERPROFILE%\cosa.txt' is denied.", Log.Clean($@"Access to the path '{profile}\cosa.txt' is denied."));
        Assert.Equal("Orbe 0.9.1 arranca", Log.Clean("Orbe 0.9.1 arranca"));
        Assert.Equal("una dos", Log.Clean("una\r\ndos")); // Nadie puede colar líneas falsas.
        Assert.Equal(500, Log.Clean(new string('a', 9000)).Length);
    }

    [Fact]
    public void No_crece_sin_limite()
    {
        var directory = Directory.CreateTempSubdirectory("orbe-test").FullName;
        try
        {
            Log.Open(directory, "prueba");
            for (var i = 0; i < 2500; i++) Log.Write(new string('x', 480));
            var files = new DirectoryInfo(directory).GetFiles();
            Assert.Equal(["prueba-anterior.txt", "prueba.txt"], files.Select(f => f.Name).Order());
            Assert.True(files.Sum(f => f.Length) < 2 * Log.MaxBytes + 4096);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}

public sealed class LicenseTests
{
    [Fact]
    public void El_programa_lleva_las_licencias_de_lo_que_incluye()
    {
        using var text = new StreamReader(typeof(Log).Assembly.GetManifestResourceStream("licencias.txt")!);
        var all = text.ReadToEnd();
        Assert.All(["GPL-3.0-or-later", "QRCoder", ".NET Foundation", "THIRD-PARTY NOTICES"], one => Assert.Contains(one, all));
    }
}
