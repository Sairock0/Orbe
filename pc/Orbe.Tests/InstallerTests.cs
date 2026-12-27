using Orbe.Platform;

namespace Orbe.Tests;

public sealed class InstallerTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("orbe instalar").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void Copia_el_programa_aunque_el_de_antes_siga_abierto_y_sin_la_marca_de_descargado()
    {
        var download = Path.Combine(_dir, "Orbe-Windows-9.exe");
        File.WriteAllText(download, "nuevo");
        File.WriteAllText(download + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3");
        var target = Path.Combine(_dir, "Programas", "Orbe", "Orbe.exe");
        Installer.Copy(download, target);
        Assert.Equal("nuevo", File.ReadAllText(target));
        Assert.False(File.Exists(target + ":Zone.Identifier"));

        File.WriteAllText(download, "más nuevo");
        using (new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete)) // Como un programa abierto
        {
            Installer.Copy(download, target);
            Assert.Equal("más nuevo", File.ReadAllText(target));
        }
        Installer.Copy(download, target);
        Assert.Equal(["Orbe.exe"], Directory.GetFiles(Path.GetDirectoryName(target)!).Select(Path.GetFileName));
        Installer.Copy(target, target); // Desde el ya instalado no hay nada que copiar.
        Assert.Equal("más nuevo", File.ReadAllText(target));
    }

    [Fact]
    public void El_acceso_directo_se_crea()
    {
        var link = Path.Combine(_dir, "Orbe.lnk");
        Installer.CreateShortcut(link, Environment.ProcessPath!);
        Assert.True(new FileInfo(link).Length > 100);
    }

    [Theory]
    [InlineData(@"C:\Users\José Luis\AppData\Roaming\Orbe")]
    [InlineData(@"D:\Orbe\")]
    public void El_servicio_recupera_sus_opciones_de_la_orden_que_guarda_Windows(string data)
    {
        var line = WindowsService.CommandLine(@"C:\Program Files\Orbe\Orbe.exe", data, 48777, "S-1-5-21-1-2-3-1001");
        Assert.StartsWith("\"C:\\Program Files\\Orbe\\Orbe.exe\" --service ", line);
        var options = StartupOptions.Parse(Upgrade.Split(line));
        Assert.Equal((data.TrimEnd('\\'), 48777, "S-1-5-21-1-2-3-1001"), (options.DataDirectory, options.Port, options.User));
    }

    [Fact]
    public void Preguntar_por_el_servicio_no_falla_si_no_esta() => Assert.False(WindowsService.Serves(StartupOptions.Parse(["--data", _dir])));

    [Theory]
    [InlineData("""{"tag_name":"v0.9.1","name":"Orbe 0.9.1"}""", "0.9.1")]
    [InlineData("""{"tag_name":"0.10.0"}""", "0.10.0")]
    [InlineData("""{"tag_name":"v1.0/../../otro"}""", null)]
    [InlineData("""{"tag_name":"v1"}""", null)]
    [InlineData("""{"message":"API rate limit exceeded"}""", null)]
    [InlineData("<html>", null)]
    public void Entiende_la_respuesta_de_GitHub(string json, string? version) => Assert.Equal(version, UpdateCheck.Parse(json)?.ToString(3));

    [Fact]
    public void La_pagina_de_descarga_es_la_de_esa_version() =>
        Assert.Equal("https://github.com/Sairock0/Orbe/releases/tag/v0.9.1", UpdateCheck.PageOf(new Version(0, 9, 1)));
}
