using System.Net;
using System.Security.Authentication;
using System.Text.Json.Nodes;
using Orbe.Net;
using Orbe.Security;

namespace Orbe.Tests;

public sealed class ServerTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("orbe-test").FullName;
    private readonly RecordingInput _sink = new() { CurrentDisplay = FakeDisplays.Main };
    private readonly FakeDisplays _displays = new();
    private readonly FakeMedia _media = new();
    private readonly FakeSound _sound = new();
    private readonly OrbeServer _server;

    public ServerTests()
    {
        _server = Servers.Listen(() => new OrbeServer(new AppConfig(_dir), Identity.LoadOrCreate(_dir), _sink, _displays, 0, IPAddress.Loopback, _media, _sound));
        _server.Start();
    }

    public void Dispose()
    {
        _server.Dispose();
        Directory.Delete(_dir, true);
    }

    private TestPhone Phone(string? id = null) => id is null ? new(new Uri(_server.PairingUri())) : new(new Uri(_server.PairingUri())) { Id = id };

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition());
    }

    [Fact]
    public async Task Empareja_una_vez_y_luego_entra_con_su_clave()
    {
        using var first = Phone();
        var hello = await first.PairAsync();
        Assert.Equal("hello", (string?)hello!["t"]);
        Assert.Equal(3, hello["displays"]!.AsArray().Count);
        Assert.True((bool)hello["displays"]![0]!["tv"]!);
        Assert.Equal((-5760, 86), ((int)hello["displays"]![0]!["x"]!, (int)hello["displays"]![0]!["y"]!)); // Para dibujar cómo están puestas.
        var secret = (string)hello["secret"]!;
        Assert.DoesNotContain(secret, File.ReadAllText(Path.Combine(_dir, "config.json")));

        using var again = Phone(first.Id);
        Assert.Equal("hello", (string?)(await again.AuthAsync(secret))!["t"]);
        Assert.Single(_server.Config.Devices);
    }

    [Fact]
    public async Task Un_extrano_no_ocupa_el_sitio_de_todos()
    {
        using var phone = Phone();
        await phone.PairAsync();
        var strangers = new List<System.Net.Sockets.TcpClient>();
        try
        {
            // Conexiones que no dicen nada: a partir de unas pocas por dirección, se cierran nada más llegar.
            for (var i = 0; i < 40; i++)
            {
                var one = new System.Net.Sockets.TcpClient();
                await one.ConnectAsync(IPAddress.Loopback, _server.Port);
                strangers.Add(one);
            }
            async Task<bool> Closed(System.Net.Sockets.TcpClient c)
            {
                try
                {
                    using var limit = new CancellationTokenSource(700);
                    return await c.GetStream().ReadAsync(new byte[1], limit.Token) == 0;
                }
                catch (OperationCanceledException)
                {
                    return false;
                }
                catch (IOException)
                {
                    return true;
                }
            }
            var closed = await Task.WhenAll(strangers.Select(Closed));
            Assert.Equal(OrbeServer.MaxStrangers, closed.Count(c => !c));
            await phone.SendAsync(new() { ["t"] = "ping", ["n"] = 5 });
            Assert.Equal(5, (int)(await phone.ReadUntilAsync("pong"))["n"]!); // El que ya estaba ni se entera.
        }
        finally
        {
            foreach (var one in strangers) one.Dispose();
        }
        using var later = Phone();
        await Until(() => true);
        Assert.Equal("hello", (string?)(await Retry(later))!["t"]); // Y al irse, el sitio queda libre.
    }

    private async Task<System.Text.Json.Nodes.JsonObject?> Retry(TestPhone phone)
    {
        await Task.Delay(300);
        return await phone.PairAsync();
    }

    [Fact]
    public async Task El_codigo_QR_solo_vale_una_vez()
    {
        using var first = Phone();
        await first.PairAsync();
        using var second = Phone();
        Assert.Equal("token", (string?)(await second.PairAsync(first.Token))!["why"]);
    }

    [Fact]
    public async Task Con_la_ventana_cerrada_no_se_puede_emparejar()
    {
        using var phone = Phone();
        _server.Pairing.Close();
        Assert.Equal("denied", (string?)(await phone.PairAsync())!["t"]);
        Assert.Empty(_server.Config.Devices);
    }

    [Fact]
    public async Task Una_clave_falsa_o_un_telefono_quitado_no_entran()
    {
        using var phone = Phone();
        var secret = (string)(await phone.PairAsync())!["secret"]!;
        using var liar = Phone(phone.Id);
        Assert.Equal("denied", (string?)(await liar.AuthAsync(AppConfig.Encode(new byte[32])))!["t"]);

        await Until(() => _server.IsConnected(phone.Id));
        _server.Forget(phone.Id);
        await Until(() => !_server.IsConnected(phone.Id));
        using var removed = Phone(phone.Id);
        Assert.Equal("denied", (string?)(await removed.AuthAsync(secret))!["t"]);
    }

    [Fact]
    public async Task El_telefono_rechaza_un_PC_con_otro_certificado()
    {
        var uri = _server.PairingUri();
        using var phone = new TestPhone(new Uri(uri.Replace("&f=", "&f=X")));
        await Assert.ThrowsAsync<AuthenticationException>(phone.ConnectAsync);
    }

    [Fact]
    public async Task Antes_de_identificarse_no_se_acepta_ninguna_orden()
    {
        using var phone = Phone();
        await phone.HelloAsync(new JsonObject { ["t"] = "btn", ["b"] = "l", ["a"] = "click" });
        await Task.Delay(100);
        Assert.Empty(_sink.Log);
    }

    [Fact]
    public async Task El_movimiento_por_UDP_llega_y_se_confirma()
    {
        using var phone = Phone();
        await phone.PairAsync();
        await Until(() => _server.IsConnected(phone.Id));
        phone.SendUdp(phone.Packet(1, 12, 7));
        await phone.ReadUntilAsync("udpok");
        Assert.Equal((12, 7), (_sink.X, _sink.Y));
    }

    [Fact]
    public async Task Un_paquete_UDP_manipulado_o_repetido_no_mueve_nada()
    {
        using var phone = Phone();
        await phone.PairAsync();
        await Until(() => _server.IsConnected(phone.Id));
        var good = phone.Packet(1, 10, 0);
        var bad = phone.Packet(2, 500, 0);
        bad[25] ^= 1;
        phone.SendUdp(bad);
        phone.SendUdp(good);
        phone.SendUdp(good);
        await phone.ReadUntilAsync("udpok");
        await Task.Delay(100);
        Assert.Equal(10, _sink.X);
    }

    [Fact]
    public async Task El_clic_ocurre_donde_toca_aunque_el_UDP_se_retrase()
    {
        using var phone = Phone();
        await phone.PairAsync();
        await Until(() => _server.IsConnected(phone.Id));
        var late = phone.Packet(1, 100, 40);
        await phone.SendAsync(new() { ["t"] = "btn", ["b"] = "l", ["a"] = "click", ["s"] = 2, ["x"] = 100 * 64, ["y"] = 40 * 64, ["wx"] = 0, ["wy"] = 0 });
        await Until(() => _sink.Log.Length == 2);
        phone.SendUdp(late);
        await Task.Delay(100);
        Assert.Equal(["Left down @100,40", "Left up @100,40"], _sink.Log);
        Assert.Equal(100, _sink.X);
    }

    [Fact]
    public async Task Si_se_corta_a_mitad_de_un_arrastre_suelta_el_boton()
    {
        using (var phone = Phone())
        {
            await phone.PairAsync();
            await phone.SendAsync(new() { ["t"] = "btn", ["b"] = "l", ["a"] = "down" });
            await Until(() => _sink.Log.Length == 1);
        }
        await Until(() => _sink.Log.Contains("Left up @0,0"));
    }

    [Fact]
    public async Task Texto_teclas_y_salto_a_la_tele()
    {
        using var phone = Phone();
        await phone.PairAsync();
        await phone.SendAsync(new() { ["t"] = "text", ["text"] = "Holá ñ 😀" });
        await phone.SendAsync(new() { ["t"] = "key", ["k"] = "tab", ["m"] = new JsonArray("alt") });
        await phone.SendAsync(new() { ["t"] = "key", ["k"] = "inventada" });
        await phone.SendAsync(new() { ["t"] = "jump", ["d"] = "tv" });
        var moved = await phone.ReadUntilAsync("cursor");
        while ((string?)moved["d"] != "tv") moved = await phone.ReadUntilAsync("cursor");
        Assert.Equal(["text Holá ñ 😀", "12+", "09+", "09-", "12-", "jump TCL TV"], _sink.Log);
    }

    [Fact]
    public async Task El_telefono_encuentra_al_PC_si_cambio_de_direccion()
    {
        using var phone = Phone();
        AppConfig.TryDecode(_server.Config.PcId, out var id);
        byte[] ask = [(byte)'O', (byte)'R', 1, PointerPacket.TypeFind, .. id, 1, 2, 3, 4, 5, 6, 7, 8];
        phone.SendUdp(ask);
        var reply = await phone.ReceiveUdpAsync();
        Assert.NotNull(reply);
        Assert.Equal(PointerPacket.TypeFound, reply[3]);
        Assert.Equal(_server.Port, reply[28] << 8 | reply[29]);

        ask[10] ^= 1; // otro PC: silencio
        phone.SendUdp(ask);
        Assert.Null(await phone.ReceiveUdpAsync());
    }

    [Fact]
    public async Task Basura_en_el_puerto_no_tumba_el_servidor()
    {
        using (var raw = new System.Net.Sockets.TcpClient())
        {
            await raw.ConnectAsync(IPAddress.Loopback, _server.Port);
            await raw.GetStream().WriteAsync("GET / HTTP/1.1\r\n\r\n"u8.ToArray());
        }
        using var phone = Phone();
        phone.SendUdp([1, 2, 3]);
        phone.SendUdp(new byte[300]);
        Assert.Equal("hello", (string?)(await phone.PairAsync())!["t"]);
        phone.SendUdp(phone.Packet(1, 1, 0));
        await phone.ReadUntilAsync("udpok");
    }

    [Fact]
    public async Task Las_ordenes_de_encendido_llegan_y_las_desconocidas_no()
    {
        using var phone = Phone();
        var hello = await phone.PairAsync();
        await Until(() => _server.IsConnected(phone.Id));
        await phone.SendAsync(new() { ["t"] = "power", ["a"] = "format" });
        await phone.SendAsync(new() { ["t"] = "power", ["a"] = "lock" });
        await Until(() => _sink.Log.Length == 1);
        Assert.Equal(["power lock"], _sink.Log);
        // Para encenderlo luego: dirección física de 12 cifras hexadecimales.
        if (hello!["wake"] is JsonObject wake) Assert.Matches("^[0-9a-f]{12}$", (string)wake["mac"]!);
    }

    [Fact]
    public void La_difusion_se_calcula_con_la_mascara()
    {
        Assert.Equal("192.168.1.255", Orbe.Platform.WakeInfo.Broadcast(IPAddress.Parse("192.168.1.2"), IPAddress.Parse("255.255.255.0")).ToString());
        Assert.Equal("10.0.15.255", Orbe.Platform.WakeInfo.Broadcast(IPAddress.Parse("10.0.12.7"), IPAddress.Parse("255.255.252.0")).ToString());
    }

    [Fact]
    public async Task Los_botones_multimedia_usan_los_atajos_del_reproductor_de_delante()
    {
        _media.Player = Orbe.Media.Players.Vlc;
        _media.Title = "Peli";
        using var phone = Phone();
        var hello = await phone.PairAsync();
        var media = hello!["media"]!.AsObject();
        Assert.Equal("vlc", (string?)media["app"]);
        Assert.Equal("Peli", (string?)media["title"]);
        Assert.Contains("audio", media["can"]!.AsArray().Select(n => (string?)n));
        Assert.DoesNotContain("skip", media["can"]!.AsArray().Select(n => (string?)n));
        await Until(() => _server.IsConnected(phone.Id));

        await phone.SendAsync(new() { ["t"] = "media", ["a"] = "skip" }); // VLC no tiene "saltar intro": no hace nada.
        await phone.SendAsync(new() { ["t"] = "media", ["a"] = "back" });
        await Until(() => _sink.Log.Length == 4);
        Assert.Equal(["12+", "25+", "25-", "12-"], _sink.Log); // Alt+Izquierda

        // Cambia el programa de delante: el teléfono se entera solo.
        _media.Player = Orbe.Media.Players.YouTube;
        var change = await phone.ReadUntilAsync("media");
        Assert.Equal("youtube", (string?)change["app"]);
        await phone.SendAsync(new() { ["t"] = "media", ["a"] = "forward" });
        await Until(() => _sink.Log.Length == 6);
        Assert.Equal(["4C+", "4C-"], _sink.Log[4..]); // L
    }

    [Fact]
    public async Task Los_botones_del_telefono_cambian_el_reproductor_de_delante_y_si_no_el_general()
    {
        _media.Player = Orbe.Media.Players.Spotify;
        using var phone = Phone();
        var hello = await phone.PairAsync();
        Assert.Contains("volup", hello!["media"]!["can"]!.AsArray().Select(n => (string?)n));
        await Until(() => _server.IsConnected(phone.Id));

        await phone.SendAsync(new() { ["t"] = "media", ["a"] = "voldown" });
        await Until(() => _media.Volumes.Count == 1);
        Assert.Equal(["voldown Spotify"], _media.Volumes);
        Assert.Empty(_sink.Log); // Spotify: no se toca el volumen general.

        _media.Player = Orbe.Media.Players.Other;
        _media.Behind = "Spotify";
        await phone.SendAsync(new() { ["t"] = "media", ["a"] = "volup" });
        await Until(() => _sink.Log.Length == 2);
        Assert.Equal(["AF+", "AF-"], _sink.Log); // Sin reproductor delante: la tecla de subir volumen de siempre.
        Assert.Single(_media.Volumes);
    }

    [Fact]
    public async Task Los_botones_de_Multimedia_cambian_un_programa_y_nunca_el_general()
    {
        _media.Player = Orbe.Media.Players.Stremio;
        using var phone = Phone();
        await phone.PairAsync();
        await Until(() => _server.IsConnected(phone.Id));

        await phone.SendAsync(new() { ["t"] = "media", ["a"] = "voldown", ["app"] = 1 });
        var answer = await phone.ReadUntilAsync("volume");
        Assert.Equal(("Stremio", 45, false), ((string?)answer["name"], (int)answer["level"]!, (bool)answer["muted"]!));

        _media.Player = Orbe.Media.Players.Other;
        _media.Behind = "Spotify"; // Suena de fondo.
        await phone.SendAsync(new() { ["t"] = "media", ["a"] = "volup", ["app"] = 1 });
        Assert.Equal("Spotify", (string?)(await phone.ReadUntilAsync("volume"))["name"]);

        _media.Behind = null; // No suena nada: se avisa, sin tocar el volumen general.
        await phone.SendAsync(new() { ["t"] = "media", ["a"] = "volup", ["app"] = 1 });
        Assert.Null((await phone.ReadUntilAsync("volume"))["name"]);
        Assert.Equal(["voldown Stremio", "volup Spotify"], _media.Volumes);
        Assert.Empty(_sink.Log);
    }

    [Fact]
    public async Task El_telefono_ve_por_donde_va_el_video_y_salta_a_otro_punto()
    {
        static (int, int, int, bool) Bar(JsonObject m) => ((int)m["n"]!, (int)m["pos"]!, (int)m["dur"]!, (bool)m["seek"]!);
        _media.Time = new(7, TimeSpan.FromSeconds(60), TimeSpan.FromMinutes(40), false, 1, true);
        using var phone = Phone();
        var hello = await phone.PairAsync();
        Assert.Equal((7, 60_000, 2_400_000, true), Bar(hello!["time"]!.AsObject()));
        await Until(() => _server.IsConnected(phone.Id));

        await phone.SendAsync(new() { ["t"] = "seek", ["n"] = 7, ["v"] = 900_000 });
        JsonObject time;
        while ((int)(time = (await phone.ReadUntilAsync("time"))!)["pos"]! == 60_000) { }
        Assert.Equal((7, 900_000, 2_400_000, true), Bar(time));

        // Un salto para el capítulo anterior no hace nada, pero se contesta con la posición de verdad.
        await phone.SendAsync(new() { ["t"] = "seek", ["n"] = 6, ["v"] = 5_000 });
        Assert.Equal((7, 900_000, 2_400_000, true), Bar(await phone.ReadUntilAsync("time")));

        _media.Time = null; // Se cerró el video: la barra desaparece.
        Assert.Equal(0, (int)(await phone.ReadUntilAsync("time"))["dur"]!);
        Assert.Empty(_sink.Log);
    }

    [Fact]
    public async Task El_telefono_ve_las_salidas_de_sonido_y_cambia_de_una_a_otra()
    {
        using var phone = Phone();
        var sound = (await phone.PairAsync())!["sound"]!.AsObject();
        Assert.Equal("cascos", (string?)sound["now"]);
        Assert.Equal(["tele", "cascos"], sound["outputs"]!.AsArray().Select(o => (string?)o!["id"]));
        Assert.Equal("screen", (string?)sound["outputs"]![0]!["kind"]);
        await Until(() => _server.IsConnected(phone.Id));

        await phone.SendAsync(new() { ["t"] = "sound", ["a"] = "output", ["d"] = "tele" });
        while ((string?)(sound = (await phone.ReadUntilAsync("sound"))!)["now"] != "tele") { }

        await phone.SendAsync(new() { ["t"] = "sound", ["a"] = "level", ["v"] = 65 });
        await phone.SendAsync(new() { ["t"] = "sound", ["a"] = "mute", ["on"] = 1 });
        while (!(bool)(sound = (await phone.ReadUntilAsync("sound"))!)["muted"]!) { }
        Assert.Equal(65, (int)sound["level"]!);

        _sound.Unplug("tele"); // La tele se apaga: el PC avisa sin que el teléfono pregunte.
        while ((sound = (await phone.ReadUntilAsync("sound"))!)["outputs"]!.AsArray().Count != 1) { }
        Assert.Equal("cascos", (string?)sound["now"]);
        Assert.Empty(_sink.Log);
    }

    [Fact]
    public async Task El_telefono_apaga_enciende_y_desactiva_pantallas()
    {
        static string Ids(JsonNode? list) => string.Join(' ', list!.AsArray().Select(d => (string?)d!["id"]));
        using var phone = Phone();
        var hello = await phone.PairAsync();
        Assert.Empty(hello!["disabled"]!.AsArray());
        Assert.Null(hello["displays"]![2]!["on"]); // Aún no se le ha preguntado al monitor.
        await Until(() => _server.IsConnected(phone.Id));

        async Task<(JsonObject List, bool Ok)> Order(string action, string id = "", bool lists = true)
        {
            await phone.SendAsync(new() { ["t"] = "screen", ["a"] = action, ["d"] = id });
            var list = lists ? await phone.ReadUntilAsync("displays") : [];
            var answer = await phone.ReadUntilAsync("screen");
            Assert.Equal((action, id), ((string?)answer["a"], (string?)answer["d"]));
            return (list, (bool)answer["ok"]!);
        }

        var (list, ok) = await Order("look");
        Assert.True(ok && (bool)list["list"]![2]!["on"]!);
        Assert.Null(list["list"]![0]!["on"]); // La tele no contesta: el teléfono no ofrece apagarla.
        (list, _) = await Order("off", "main");
        Assert.False((bool)list["list"]![2]!["on"]!);
        Assert.Equal("tv side main", Ids(list["list"])); // Apagada, pero Windows sigue contando con ella.
        Assert.False((await Order("off", "tv", lists: false)).Ok);

        (list, ok) = await Order("disable", "tv");
        Assert.True(ok);
        Assert.Equal(("side main", "tv"), (Ids(list["list"]), Ids(list["disabled"])));
        Assert.True((bool)list["disabled"]![0]!["tv"]!);
        await Order("disable", "side");
        Assert.False((await Order("disable", "main", lists: false)).Ok); // La última no: el PC se quedaría a ciegas.

        using var again = Phone();
        Assert.Equal("tv side", Ids((await again.PairAsync())!["disabled"]));
        (list, _) = await Order("enable", "tv");
        Assert.Equal("side", Ids(list["disabled"]));
        Assert.False((await Order("explotar", "tv", lists: false)).Ok);
    }

    [Fact]
    public async Task Si_el_telefono_desperto_al_PC_se_enciende_la_pantalla()
    {
        _sink.WokeAlone = true;
        await Task.Delay(700);
        Assert.Empty(_sink.Log); // Sin teléfono (una alarma de Windows, por ejemplo) se queda a oscuras.

        using var phone = Phone();
        await phone.PairAsync();
        await Until(() => _sink.Log.Length == 1);
        Assert.Equal(["awaken"], _sink.Log);
        await Task.Delay(700);
        Assert.Single(_sink.Log); // Se repite cada cierto tiempo, no sin parar.
    }

    [Fact]
    public async Task Con_el_PC_en_uso_conectar_no_enciende_nada()
    {
        using var phone = Phone();
        await phone.PairAsync();
        await Until(() => _server.IsConnected(phone.Id));
        await Task.Delay(700);
        Assert.Empty(_sink.Log); // Tras "Apagar todas", abrir la app no enciende las pantallas.
    }

    [Fact]
    public async Task Un_monitor_lento_no_hace_esperar_a_los_clics()
    {
        using var phone = Phone();
        await phone.PairAsync();
        await Until(() => _server.IsConnected(phone.Id));
        _displays.Gate.Reset();
        try
        {
            await phone.SendAsync(new() { ["t"] = "screen", ["a"] = "look" });
            await phone.SendAsync(new() { ["t"] = "btn", ["b"] = "l", ["a"] = "click" });
            await Until(() => _sink.Log.Length == 2);
        }
        finally
        {
            _displays.Gate.Set();
        }
        Assert.True((bool)(await phone.ReadUntilAsync("screen"))["ok"]!);
    }

    [Fact]
    public async Task Un_fallo_del_sonido_no_corta_al_telefono()
    {
        _sound.Broken = true;
        using var phone = Phone();
        Assert.Null((await phone.PairAsync())!["sound"]);
        await Until(() => _server.IsConnected(phone.Id));
        await phone.SendAsync(new() { ["t"] = "sound", ["a"] = "output", ["d"] = "tele" });
        await phone.SendAsync(new() { ["t"] = "key", ["k"] = "enter" });
        await Until(() => _sink.Log.Length == 2);
        Assert.Equal(["0D+", "0D-"], _sink.Log);
    }
}
