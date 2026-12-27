using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Orbe.Input;
using Orbe.Net;
using Orbe.Platform;
using Orbe.Security;
using Orbe.SignIn;

namespace Orbe.Tests;

/// <summary>La pantalla de la contraseña de Windows: cuándo se atiende al teléfono en ella, qué puede hacer y qué se escribe.</summary>
public sealed class SignInTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("orbe-inicio").FullName;
    private readonly RecordingInput _sink = new() { CurrentDisplay = FakeDisplays.Main };
    private readonly FakeScreen _screen = new();

    public void Dispose() => Directory.Delete(_dir, true);

    private sealed class FakeScreen : ISignInScreen
    {
        public volatile bool Open;
        public bool Waiting => !Open;
        public bool Secure { get; set; } = true;
        public bool? PasswordFocused { get; set; } = true;
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition());
    }

    private PasswordTyper Typer(int answerMs = 60) => new(_screen, _sink, stepMs: 10, answerMs);
    private OrbeServer Normal(int port = 0) => new(new AppConfig(_dir), Identity.LoadOrCreate(_dir), _sink, new FakeDisplays(), port, IPAddress.Loopback, new FakeMedia(), new FakeSound());

    private OrbeServer AtSignIn(int port)
    {
        var access = SignInAccess.Read(_dir)!;
        return new(new AppConfig(access.PcId, access.Devices), Identity.Open(access.Pfx), _sink, new FakeDisplays(), port, IPAddress.Loopback, new FakeMedia(), new FakeSound(), signIn: Typer());
    }

    // --- Cuándo ---

    [Theory]
    [InlineData(false, 1, "SignedOut")]
    [InlineData(false, -1, "SignedOut")]
    [InlineData(true, 0, "Locked")]
    [InlineData(true, 1, "Open")]
    [InlineData(true, -1, "Unknown")]
    public void Entiende_lo_que_dice_Windows_de_la_sesion(bool someone, int flags, string state) => Assert.Equal(state, WindowsSession.Decide(someone, flags).ToString());

    [Fact]
    public void Con_este_PC_abierto_no_se_atiende_la_pantalla_de_inicio() => Assert.NotEqual(SessionState.SignedOut, WindowsSession.Look(WindowsSession.Mine));

    [Fact]
    public void Al_arrancar_atiende_hasta_que_alguien_entra_y_entonces_abre_Orbe_una_vez()
    {
        var watch = new SessionWatch();
        Assert.Equal((true, true, false), watch.Look(1, SessionState.SignedOut));
        Assert.Equal((false, true, false), watch.Look(1, SessionState.Unknown)); // A medio entrar: ante la duda, no.
        Assert.Equal((false, false, true), watch.Look(1, SessionState.Open));
        Assert.Equal((false, false, false), watch.Look(1, SessionState.Open));
        Assert.Equal((true, false, false), watch.Look(1, SessionState.Locked)); // Bloqueado a propósito: no se encienden los monitores.
        Assert.Equal((false, false, false), watch.Look(1, SessionState.Open));
        Assert.Equal((true, true, false), watch.Look(2, SessionState.SignedOut)); // Apagado con "inicio rápido": el servicio es el mismo, la sesión no.
        Assert.Equal((false, false, true), watch.Look(2, SessionState.Open));
    }

    [Fact]
    public void Al_instalarlo_con_la_sesion_abierta_no_abre_otro_Orbe() =>
        Assert.Equal((false, false, false), new SessionWatch().Look(1, SessionState.Open));

    // --- Qué se escribe ---

    [Fact]
    public async Task Escribe_la_contrasena_y_pulsa_Intro()
    {
        var typing = Typer(2000).TypeAsync("Clave 1ñ");
        await Until(() => _sink.Log.Contains("0D-"));
        _screen.Open = true;
        Assert.Null(await typing);
        Assert.Equal(["11+", "41+", "41-", "11-", "text Clave 1ñ", "0D+", "0D-"], _sink.Log);
    }

    [Fact]
    public async Task Si_Windows_no_deja_entrar_lo_dice() => Assert.Equal("wrong", await Typer().TypeAsync("mala"));

    [Fact]
    public async Task Con_el_PC_abierto_no_escribe_nada()
    {
        _screen.Open = true;
        Assert.Equal("open", await Typer().TypeAsync("secreta"));
        Assert.Empty(_sink.Log);
    }

    [Theory]
    [InlineData(false, true)] // Se ve la imagen de bloqueo, que está en el escritorio de los programas.
    [InlineData(true, false)] // El cursor está en un cuadro donde se leería.
    public async Task Sin_el_cuadro_de_la_contrasena_no_la_escribe(bool secure, bool focused)
    {
        (_screen.Secure, _screen.PasswordFocused) = (secure, focused);
        Assert.Equal("field", await Typer().TypeAsync("secreta"));
        Assert.DoesNotContain(_sink.Log, l => l.Contains("secreta") || l.StartsWith("0D"));
    }

    [Fact]
    public async Task Quita_la_imagen_de_bloqueo_y_espera_al_cuadro()
    {
        _screen.Secure = false;
        var typing = Typer().TypeAsync("clave");
        await Until(() => _sink.Log.Contains("11-"));
        Assert.DoesNotContain("text clave", _sink.Log);
        _screen.Secure = true;
        await typing;
        Assert.Contains("text clave", _sink.Log);
    }

    [Fact]
    public async Task Si_el_PIN_entra_solo_no_pulsa_Intro_en_otro_sitio()
    {
        var typing = new PasswordTyper(_screen, _sink, stepMs: 120, answerMs: 500).TypeAsync("1234");
        await Until(() => _sink.Log.Contains("text 1234"));
        _screen.Open = true;
        Assert.Null(await typing);
        Assert.DoesNotContain("0D+", _sink.Log);
    }

    [Fact]
    public void Las_teclas_dan_el_caracter_pedido_en_el_teclado_de_este_PC()
    {
        var layout = Native.GetKeyboardLayout(0);
        var found = 0;
        foreach (var caps in new[] { false, true })
            foreach (var c in "abzABZ0189 .,-_@#ñÑç€^´`~¨\"'")
            {
                if (KeyStroke.For(c, layout, caps) is not { } stroke) continue; // Se manda hecho.
                found++;
                Assert.Equal(c, KeyStroke.Result(stroke.Vk, stroke.Shift, stroke.AltGr, caps, layout));
                var presses = stroke.Presses.ToList();
                Assert.All(presses.GroupBy(p => p.Vk), g => Assert.Equal([true, false], g.Select(p => p.Down))); // Nada queda pulsado.
            }
        Assert.True(found > 30);
        Assert.NotEqual(KeyStroke.For('a', layout, false)!.Value.Shift, KeyStroke.For('a', layout, true)!.Value.Shift);
    }

    // --- Quién y qué puede ---

    [Fact]
    public async Task El_telefono_entra_en_la_pantalla_de_inicio_con_la_misma_clave_y_puede_menos()
    {
        string secret, id;
        int port;
        using (var normal = Servers.Listen(() => Normal()))
        {
            normal.Start();
            using var phone = new TestPhone(new Uri(normal.PairingUri()));
            var hello = await phone.PairAsync();
            Assert.False((bool)hello!["lock"]!["on"]!);
            (secret, id, port) = ((string)hello["secret"]!, phone.Id, normal.Port);
            SignInAccess.Write(_dir, normal.Config);
        }
        var file = File.ReadAllBytes(Path.Combine(_dir, "inicio.bin"));
        Assert.DoesNotContain(id, Encoding.Latin1.GetString(file)); // Cifrado.
        var before = File.ReadAllText(Path.Combine(_dir, "config.json"));

        using var server = AtSignIn(port);
        var first = 0;
        server.FirstPhone += () => first++;
        server.Start();
        var link = new Uri(server.PairingUri());

        using (var stranger = new TestPhone(link)) Assert.Equal("locked", (string?)(await stranger.PairAsync())!["why"]);
        using (var files = new TestPhone(link) { Id = id }) Assert.Equal("locked", (string?)(await files.FilesAsync(secret))!["why"]);
        using (var liar = new TestPhone(link) { Id = id }) Assert.Equal("unknown", (string?)(await liar.AuthAsync(AppConfig.Encode(new byte[32])))!["why"]);
        Assert.Equal(0, first);

        using var known = new TestPhone(link) { Id = id };
        var again = await known.AuthAsync(secret);
        Assert.True((bool)again!["lock"]!["on"]! && (bool)again["lock"]!["type"]!);
        Assert.Equal((null, null, 0), (again["media"], again["sound"], (int)again["files"]!));
        await Until(() => first == 1);

        foreach (var forbidden in new[] { "lock", "signout" }) await known.SendAsync(new() { ["t"] = "power", ["a"] = forbidden });
        await known.SendAsync(new() { ["t"] = "media", ["a"] = "play" });
        await known.SendAsync(new() { ["t"] = "zoom", ["d"] = 1 });
        await known.SendAsync(new() { ["t"] = "screen", ["a"] = "disable", ["d"] = "tv" });
        Assert.False((bool)(await known.ReadUntilAsync("screen"))["ok"]!);
        await known.SendAsync(new() { ["t"] = "power", ["a"] = "sleep" });
        await known.SendAsync(new() { ["t"] = "btn", ["b"] = "l", ["a"] = "click" });
        await Until(() => _sink.Log.Length == 3);
        Assert.Equal("power sleep", _sink.Log[0]);

        await known.SendAsync(new() { ["t"] = "signin", ["text"] = "mala" });
        Assert.Equal("wrong", (string?)(await known.ReadUntilAsync("signin"))["why"]);
        Assert.Contains("text mala", _sink.Log);
        Assert.Equal(before, File.ReadAllText(Path.Combine(_dir, "config.json"))); // El sistema no escribe en la carpeta de la persona.
    }

    [Fact]
    public async Task Una_contrasena_que_llega_con_el_PC_abierto_no_se_escribe()
    {
        using var server = Servers.Listen(() => Normal());
        server.Start();
        using var phone = new TestPhone(new Uri(server.PairingUri()));
        await phone.PairAsync();
        await phone.SendAsync(new() { ["t"] = "signin", ["text"] = "secreta" });
        Assert.Equal("open", (string?)(await phone.ReadUntilAsync("signin"))["why"]);
        Assert.Empty(_sink.Log);
    }

    [Fact]
    public async Task Sin_el_servicio_el_telefono_sabe_que_el_PC_esta_bloqueado()
    {
        using var server = Servers.Listen(() => Normal());
        server.Start();
        using var phone = new TestPhone(new Uri(server.PairingUri()));
        await phone.PairAsync();
        await Until(() => server.ConnectedCount == 1);
        server.SetLocked(true);
        var message = await phone.ReadUntilAsync("lock");
        Assert.True((bool)message["on"]!);
        Assert.False((bool)message["type"]!);
        server.Latest = "0.9.1";
        Assert.Equal("0.9.1", (string?)(await phone.ReadUntilAsync("latest"))["v"]);
    }

    [Fact]
    public async Task Al_bloquear_suelta_el_puerto_sin_cortar_una_copia()
    {
        var movie = Path.Combine(_dir, "peli.bin");
        File.WriteAllBytes(movie, new byte[30_000_000]);
        using var normal = Servers.Listen(() => Normal());
        normal.Start();
        using var phone = new TestPhone(new Uri(normal.PairingUri()));
        var secret = (string)(await phone.PairAsync())!["secret"]!;
        SignInAccess.Write(_dir, normal.Config);
        using var copy = new TestPhone(new Uri(normal.PairingUri())) { Id = phone.Id };
        await copy.FilesAsync(secret);
        await copy.SendAsync(new() { ["t"] = "get", ["path"] = movie, ["from"] = 0 });
        await copy.ReadUntilAsync("file");
        await copy.ReadDataSizeAsync(1_000_000);

        normal.HandOver();
        await Assert.ThrowsAnyAsync<Exception>(async () => { while (await phone.ReadAsync() is not null) { } throw new EndOfStreamException(); });
        using var locked = AtSignIn(normal.Port); // El mismo puerto, con la copia aún en marcha.
        locked.Start();
        using var again = new TestPhone(new Uri(locked.PairingUri())) { Id = phone.Id };
        Assert.Equal("hello", (string?)(await again.AuthAsync(secret))!["t"]);
        var rest = 30_000_000L - 1_000_000 / FileSessionChunk * FileSessionChunk;
        await copy.ReadDataSizeAsync(rest - FileSessionChunk);
    }

    private const int FileSessionChunk = 64 * 1024;

    [Fact]
    public void Un_acceso_estropeado_o_sin_telefonos_no_abre_nada()
    {
        Assert.Null(SignInAccess.Read(_dir));
        File.WriteAllText(Path.Combine(_dir, "inicio.bin"), "cualquier cosa");
        Assert.Null(SignInAccess.Read(_dir));
        Identity.LoadOrCreate(_dir);
        SignInAccess.Write(_dir, new AppConfig(_dir));
        Assert.Null(SignInAccess.Read(_dir));
        SignInAccess.Delete(_dir);
        Assert.False(File.Exists(Path.Combine(_dir, "inicio.bin")));
    }
}
