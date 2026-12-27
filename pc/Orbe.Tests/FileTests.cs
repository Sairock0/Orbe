using System.Net;
using System.Text.Json.Nodes;
using Orbe.Files;
using Orbe.Net;
using Orbe.Security;

namespace Orbe.Tests;

public sealed class FileTests : IAsyncLifetime
{
    private readonly string _dir = Directory.CreateTempSubdirectory("orbe-test").FullName;
    private readonly string _files;
    private readonly RecordingInput _sink = new() { CurrentDisplay = FakeDisplays.Main };
    private readonly List<string> _opened = [];
    private readonly OrbeServer _server;
    private TestPhone _phone = null!, _link = null!;
    private string _secret = "";

    public FileTests()
    {
        _files = Directory.CreateDirectory(Path.Combine(_dir, "cosas")).FullName;
        _server = Servers.Listen(() => new OrbeServer(new AppConfig(_dir), Identity.LoadOrCreate(_dir), _sink, new FakeDisplays(), 0, IPAddress.Loopback, new FakeMedia(), new FakeSound(),
            path => { _opened.Add(path); return Task.FromResult(!path.EndsWith(".raro")); }));
        _server.Start();
    }

    public async Task InitializeAsync()
    {
        _phone = new TestPhone(new Uri(_server.PairingUri()));
        var hello = (await _phone.PairAsync())!;
        Assert.Equal(1, (int)hello["files"]!); // Así sabe el teléfono que este PC tiene la pestaña.
        _secret = (string)hello["secret"]!;
        _link = await LinkAsync();
    }

    public Task DisposeAsync()
    {
        _link.Dispose();
        _phone.Dispose();
        _server.Dispose();
        Directory.Delete(_dir, true);
        return Task.CompletedTask;
    }

    private async Task<TestPhone> LinkAsync()
    {
        var link = new TestPhone(new Uri(_server.PairingUri())) { Id = _phone.Id };
        Assert.Equal("files", (string?)(await link.FilesAsync(_secret))!["t"]);
        return link;
    }

    private string Create(string name, byte[]? content = null)
    {
        var path = Path.Combine(_files, name);
        File.WriteAllBytes(path, content ?? [1, 2, 3]);
        return path;
    }

    private async Task<JsonObject> AskAsync(JsonObject request)
    {
        await _link.SendAsync(request);
        return (await _link.ReadAsync())!;
    }

    private async Task<List<JsonObject>> ListAsync(string path)
    {
        var all = new List<JsonObject>();
        var page = await AskAsync(new() { ["t"] = "list", ["path"] = path });
        while (true)
        {
            Assert.Equal("list", (string?)page["t"]);
            all.AddRange(page["items"]!.AsArray().Select(i => i!.AsObject()));
            if (page["more"] is null) return all;
            page = (await _link.ReadAsync())!;
        }
    }

    private async Task<JsonObject> PutAsync(string name, byte[] content, string? folder = null, long? size = null, long modified = 0)
    {
        var go = await AskAsync(new() { ["t"] = "put", ["path"] = folder ?? _files, ["name"] = name, ["s"] = size ?? content.Length, ["m"] = modified });
        if ((string?)go["t"] != "go") return go;
        foreach (var part in content.Chunk(FileSession.ChunkSize)) await _link.SendDataAsync(part);
        await _link.SendDataAsync([]);
        return (await _link.ReadAsync())!;
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition());
    }

    [Fact]
    public async Task Sin_la_clave_no_se_ve_nada()
    {
        using var liar = new TestPhone(new Uri(_server.PairingUri())) { Id = _phone.Id };
        Assert.Equal("denied", (string?)(await liar.FilesAsync(AppConfig.Encode(new byte[32])))!["t"]);
        using var stranger = new TestPhone(new Uri(_server.PairingUri()));
        Assert.Equal("denied", (string?)(await stranger.FilesAsync(_secret))!["t"]);
    }

    [Fact]
    public async Task Al_quitar_el_telefono_se_cortan_tambien_sus_archivos()
    {
        await ListAsync(_files);
        _server.Forget(_phone.Id);
        await Assert.ThrowsAnyAsync<Exception>(async () =>
        {
            await _link.SendAsync(new() { ["t"] = "list", ["path"] = _files });
            if (await _link.ReadAsync() is null) throw new EndOfStreamException();
        });
    }

    [Fact]
    public async Task Empieza_por_las_carpetas_conocidas_y_los_discos()
    {
        var roots = await AskAsync(new() { ["t"] = "roots" });
        Assert.Contains(roots["places"]!.AsArray(), p => (string?)p!["k"] == "downloads" && Directory.Exists((string)p["path"]!));
        var system = Assert.Single(roots["drives"]!.AsArray(), d => (string?)d!["path"] == Path.GetPathRoot(Environment.SystemDirectory));
        Assert.True((long)system!["s"]! > (long)system["f"]!);
    }

    [Fact]
    public async Task Ensena_la_carpeta_sin_lo_oculto()
    {
        Directory.CreateDirectory(Path.Combine(_files, "Fotos del año"));
        File.SetLastWriteTimeUtc(Create("canción 日本 🎵.mp3", new byte[5000]), new DateTime(2024, 5, 6, 7, 8, 9, DateTimeKind.Utc));
        File.SetAttributes(Create("desktop.ini"), FileAttributes.Hidden | FileAttributes.System);

        var items = await ListAsync(_files);
        Assert.Equal(2, items.Count);
        Assert.Equal(1, (int)items.Single(i => (string?)i["n"] == "Fotos del año")["d"]!);
        var song = items.Single(i => (string?)i["n"] == "canción 日本 🎵.mp3");
        Assert.Null(song["d"]);
        Assert.Equal((5000, 1714979289000), ((int)song["s"]!, (long)song["m"]!));
        Assert.Empty(await ListAsync(Path.Combine(_files, "Fotos del año")));
    }

    [Fact]
    public async Task Una_carpeta_enorme_llega_entera_y_por_partes()
    {
        for (var i = 0; i < 950; i++) Create($"archivo {i}.txt", []);
        var items = await ListAsync(_files);
        Assert.Equal(950, items.Select(i => (string?)i["n"]).Distinct().Count());
    }

    [Theory]
    [InlineData(@"..\..\Windows")]
    [InlineData(@"\Windows")]
    [InlineData(@"C:Windows")]
    [InlineData(@"\\.\PhysicalDrive0")]
    [InlineData(@"\\?\C:\Windows")]
    [InlineData(@"//?/C:/Windows")]
    [InlineData(@"\??\C:\Windows")]
    [InlineData(@"\??\pipe\algo")]
    [InlineData(@"C:\Windows\win.ini:oculto")]
    [InlineData("")]
    public async Task Una_ruta_que_no_es_de_un_disco_se_rechaza(string path)
    {
        foreach (var order in new[] { "list", "get", "open" })
            Assert.Equal("bad", (string?)(await AskAsync(new() { ["t"] = order, ["path"] = path }))["why"]);
        Assert.Empty(_opened);
    }

    [Fact]
    public async Task Un_fallo_se_explica_y_la_conexion_sigue()
    {
        Assert.Equal("missing", (string?)(await AskAsync(new() { ["t"] = "list", ["path"] = Path.Combine(_files, "no está") }))["why"]);
        Assert.Equal("missing", (string?)(await AskAsync(new() { ["t"] = "get", ["path"] = Path.Combine(_files, "no.txt") }))["why"]);
        Assert.Equal("missing", (string?)(await AskAsync(new() { ["t"] = "open", ["path"] = Path.Combine(_files, "no.txt") }))["why"]);
        Assert.Equal("missing", (string?)(await PutAsync("a.txt", [1], Path.Combine(_files, "no está")))["why"]);
        Assert.Equal("access", (string?)(await AskAsync(new() { ["t"] = "list", ["path"] = @"C:\System Volume Information" }))["why"]);
        Assert.Equal("bad", (string?)(await AskAsync(new() { ["t"] = "borrar", ["path"] = _files }))["why"]);
        var locked = Create("ocupado.txt");
        using (new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.Equal("busy", (string?)(await AskAsync(new() { ["t"] = "get", ["path"] = locked }))["why"]);
        Assert.Equal("ocupado.txt", (string?)Assert.Single(await ListAsync(_files))["n"]);
    }

    [Fact]
    public async Task Abre_un_archivo_en_el_PC()
    {
        var film = Create("peli, parte 1 & 2.mkv");
        Assert.Equal("done", (string?)(await AskAsync(new() { ["t"] = "open", ["path"] = film }))["t"]);
        Assert.Equal([film], _opened);
        Assert.Equal("open", (string?)(await AskAsync(new() { ["t"] = "open", ["path"] = Create("algo.raro") }))["why"]);
    }

    [Fact]
    public async Task Copia_del_PC_al_telefono_y_sigue_donde_se_corto()
    {
        var content = new byte[FileSession.ChunkSize * 3 + 777];
        Random.Shared.NextBytes(content);
        var path = Create("video.mkv", content);

        var file = await AskAsync(new() { ["t"] = "get", ["path"] = path });
        Assert.Equal(content.Length, (long)file["s"]!);
        Assert.Equal(content, await _link.ReadDataAsync(content.Length));

        using (var second = await LinkAsync())
        {
            await second.SendAsync(new() { ["t"] = "get", ["path"] = path, ["from"] = 100_000 });
            Assert.Equal(content.Length, (long)(await second.ReadAsync())!["s"]!);
            Assert.Equal(content[100_000..], await second.ReadDataAsync(content.Length - 100_000));
        }

        Assert.Equal(0, (long)(await AskAsync(new() { ["t"] = "get", ["path"] = Create("vacío", []) }))["s"]!);
        Assert.Equal("changed", (string?)(await AskAsync(new() { ["t"] = "get", ["path"] = path, ["from"] = content.Length + 1 }))["why"]);
    }

    [Fact]
    public async Task Recibe_del_telefono_sin_pisar_lo_que_ya_habia()
    {
        var content = new byte[FileSession.ChunkSize + 9];
        Random.Shared.NextBytes(content);
        Assert.Equal("foto.jpg", (string?)(await PutAsync("foto.jpg", content, modified: 1714979289000))["name"]);
        Assert.Equal("foto (1).jpg", (string?)(await PutAsync("foto.jpg", [7]))["name"]);
        Assert.Equal("foto (2).jpg", (string?)(await PutAsync("foto.jpg", [8], size: -1))["name"]); // Android no siempre sabe el tamaño.
        Assert.Equal("corta.jpg", (string?)(await PutAsync("corta.jpg", [1, 2], size: 300))["name"]); // O lo dice mal.
        Assert.Equal([1, 2], File.ReadAllBytes(Path.Combine(_files, "corta.jpg")));
        Assert.Equal(content, File.ReadAllBytes(Path.Combine(_files, "foto.jpg")));
        Assert.Equal([7], File.ReadAllBytes(Path.Combine(_files, "foto (1).jpg")));
        Assert.Equal(2024, File.GetLastWriteTimeUtc(Path.Combine(_files, "foto.jpg")).Year);
        Assert.Equal(4, Directory.GetFiles(_files).Length);
    }

    [Fact]
    public async Task Lo_que_llega_del_telefono_queda_marcado_como_de_fuera()
    {
        await PutAsync("programa.exe", [1], modified: 1714979289000);
        var path = Path.Combine(_files, "programa.exe");
        Assert.Contains("ZoneId=3", File.ReadAllText(path + ":Zone.Identifier")); // Windows avisa antes de abrirlo.
        Assert.Equal([1], File.ReadAllBytes(path));
        Assert.Equal(2024, File.GetLastWriteTimeUtc(path).Year);
    }

    [Fact]
    public async Task Una_copia_a_medias_no_deja_rastro()
    {
        await _link.SendAsync(new() { ["t"] = "put", ["path"] = _files, ["name"] = "grande.bin", ["s"] = 10_000_000 });
        Assert.Equal("go", (string?)(await _link.ReadAsync())!["t"]);
        await _link.SendDataAsync(new byte[1000]);
        await Until(() => Directory.GetFiles(_files).Length == 1);
        Assert.Empty(Folders.List(_files)); // Mientras llega, no aparece en el teléfono.
        _link.Dispose(); // El teléfono se va o cancela.
        await Until(() => Directory.GetFiles(_files).Length == 0);

        _link = await LinkAsync();
        Assert.Equal("full", (string?)(await PutAsync("enorme.bin", [], size: 10L << 40))["why"]); // Se sabe antes de mandar nada.
        Assert.Empty(Directory.GetFiles(_files));
    }

    [Fact]
    public async Task Un_nombre_con_trampa_no_sale_de_la_carpeta()
    {
        await PutAsync(@"..\..\fuera.txt", [1]);
        await PutAsync("C:/Windows/win.ini", [1]);
        await PutAsync("nota.txt:oculto", [1]);
        Assert.Equal([".._.._fuera.txt", "C__Windows_win.ini", "nota.txt_oculto"], Directory.GetFiles(_files).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Empty(Directory.GetFiles(_dir, "fuera*"));
    }

    [Theory]
    [InlineData("foto.jpg", "foto.jpg")]
    [InlineData("  año 1?.pdf. ", "año 1_.pdf")]
    [InlineData("NUL.txt", "_NUL.txt")]
    [InlineData("com1", "_com1")]
    [InlineData(".gitignore", ".gitignore")]
    [InlineData("...", "archivo")]
    [InlineData("foto\u202Egpj.exe", "foto_gpj.exe")]
    [InlineData(null, "archivo")]
    public void Nombres_validos_en_Windows(string? name, string expected) => Assert.Equal(expected, Folders.SafeName(name));

    [Fact]
    public void Un_nombre_larguisimo_se_recorta_sin_perder_la_extension()
    {
        var name = Folders.SafeName(new string('a', 400) + ".jpeg");
        Assert.Equal(200, name.Length);
        Assert.EndsWith(".jpeg", name);
    }

    [Fact]
    public async Task El_puntero_no_espera_a_una_copia_grande()
    {
        var path = Path.Combine(_files, "grande.bin");
        await using (var f = File.Create(path)) f.SetLength(400_000_000);
        await _link.SendAsync(new() { ["t"] = "get", ["path"] = path });
        await _link.ReadAsync();
        var copying = _link.ReadDataSizeAsync(400_000_000);
        await Until(() => _server.IsConnected(_phone.Id));

        var worst = TimeSpan.Zero;
        for (var n = 1; n <= 30; n++)
        {
            var started = System.Diagnostics.Stopwatch.StartNew();
            await _phone.SendAsync(new() { ["t"] = "ping", ["n"] = n });
            while ((int)(await _phone.ReadUntilAsync("pong"))["n"]! != n) { }
            if (started.Elapsed > worst) worst = started.Elapsed;
        }
        Assert.True(worst < TimeSpan.FromMilliseconds(250), $"La respuesta más lenta tardó {worst.TotalMilliseconds:0} ms");
        await copying;
    }
}
