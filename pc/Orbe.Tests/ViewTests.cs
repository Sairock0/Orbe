using System.IO.Pipelines;
using System.Net;
using System.Text.Json.Nodes;
using Orbe.Net;
using Orbe.Security;
using Orbe.View;

namespace Orbe.Tests;

public sealed class ViewTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("orbe-test").FullName;
    private readonly RecordingInput _sink = new() { CurrentDisplay = FakeDisplays.Main };
    private readonly List<FakeViewer> _viewers = [];
    private readonly OrbeServer _server;

    public ViewTests()
    {
        _server = Servers.Listen(() => new OrbeServer(new AppConfig(_dir), Identity.LoadOrCreate(_dir), _sink, new FakeDisplays(), 0, IPAddress.Loopback, new FakeMedia(),
            new FakeSound(), view: request =>
            {
                var viewer = new FakeViewer(request);
                lock (_viewers) _viewers.Add(viewer);
                return viewer;
            }));
        _server.Start();
    }

    public void Dispose()
    {
        _server.Dispose();
        Directory.Delete(_dir, true);
    }

    private sealed class FakeViewer(ViewRequest request) : IViewer
    {
        private readonly Pipe _video = new(), _orders = new();
        public ViewRequest Request => request;
        public Stream Output => _video.Reader.AsStream();
        public Stream Orders => _orders.Writer.AsStream();
        public Stream Video => _video.Writer.AsStream(leaveOpen: true);
        public Stream Received => _orders.Reader.AsStream(leaveOpen: true);
        public volatile bool Closed;

        public void Dispose()
        {
            Closed = true;
            _video.Writer.Complete();
            _orders.Writer.Complete();
        }
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 300 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition());
    }

    private async Task<(TestPhone Phone, string Secret)> Paired()
    {
        var phone = new TestPhone(new Uri(_server.PairingUri()));
        var hello = await phone.PairAsync();
        Assert.Equal(1, (int)hello!["view"]!);
        return (phone, (string)hello["secret"]!);
    }

    private async Task<(TestPhone Phone, FakeViewer Viewer)> Watch(string id, string secret)
    {
        var before = _viewers.Count;
        var phone = new TestPhone(new Uri(_server.PairingUri())) { Id = id };
        var reply = await phone.OpenAsync(new() { ["t"] = "view", ["v"] = 1, ["id"] = id, ["secret"] = secret, ["d"] = "side", ["w"] = 1280, ["h"] = 720 });
        Assert.Equal("view", (string?)reply!["t"]);
        await Until(() => _viewers.Count > before);
        return (phone, _viewers[^1]);
    }

    [Fact]
    public async Task El_video_pasa_entero_y_las_respuestas_vuelven()
    {
        var (phone, secret) = await Paired();
        using var _ = phone;
        var (watching, viewer) = await Watch(phone.Id, secret);
        using var __ = watching;
        Assert.Equal(new ViewRequest("side", 1280, 720), viewer.Request);

        // Más grande que el búfer por el que pasa, para que vaya en varios trozos.
        var image = new byte[200_000];
        Random.Shared.NextBytes(image);
        var frame = new byte[Frames.HeaderSize + image.Length];
        Frames.WriteHeader(frame, 3);
        image.CopyTo(frame, Frames.HeaderSize);
        await viewer.Video.WriteAsync(frame);
        await viewer.Video.FlushAsync();
        var (type, body) = await watching.ReadRawAsync();
        Assert.Equal(3, type);
        Assert.Equal(image, body);

        await watching.SendAsync(new() { ["t"] = "power", ["a"] = "shutdown" }); // Por aquí no se dan órdenes al PC.
        await watching.SendAsync(new() { ["t"] = "got", ["n"] = 1 });
        Assert.Equal(1, (int)(await Frames.ReadAsync(viewer.Received, 4096, CancellationToken.None))!["n"]!);
        Assert.Empty(_sink.Log);
    }

    [Fact]
    public async Task Al_irse_el_telefono_nadie_sigue_mirando()
    {
        var (phone, secret) = await Paired();
        using var _ = phone;
        var (watching, viewer) = await Watch(phone.Id, secret);
        Assert.False(viewer.Closed);
        watching.Dispose();
        await Until(() => viewer.Closed);
    }

    [Fact]
    public async Task Al_quitar_el_telefono_o_abrir_otra_se_corta_la_de_antes()
    {
        var (phone, secret) = await Paired();
        using var _ = phone;
        var (first, before) = await Watch(phone.Id, secret);
        using var __ = first;
        var (second, now) = await Watch(phone.Id, secret);
        using var ___ = second;
        await Until(() => before.Closed);
        Assert.False(now.Closed);
        _server.Forget(phone.Id);
        await Until(() => now.Closed);
    }

    [Fact]
    public async Task Sin_clave_no_se_ve_nada()
    {
        var (phone, _) = await Paired();
        using var __ = phone;
        using var liar = new TestPhone(new Uri(_server.PairingUri())) { Id = phone.Id };
        var reply = await liar.OpenAsync(new() { ["t"] = "view", ["v"] = 1, ["id"] = phone.Id, ["secret"] = AppConfig.Encode(new byte[32]) });
        Assert.Equal("denied", (string?)reply!["t"]);
        Assert.Empty(_viewers);
    }

    [Fact]
    public async Task Al_bloquearse_el_PC_se_deja_de_ver()
    {
        var (phone, secret) = await Paired();
        using var _ = phone;
        var (watching, viewer) = await Watch(phone.Id, secret);
        using var __ = watching;
        _server.HandOver();
        await Until(() => viewer.Closed);
    }

    [Fact]
    public async Task Tocar_la_imagen_lleva_el_puntero_a_ese_punto_antes_del_clic()
    {
        var (phone, _) = await Paired();
        using var __ = phone;
        await phone.SendAsync(new() { ["t"] = "at", ["d"] = "side", ["x"] = 32768, ["y"] = 0 });
        await phone.SendAsync(new() { ["t"] = "btn", ["b"] = "l", ["a"] = "click" });
        await phone.SendAsync(new() { ["t"] = "at", ["d"] = "tv", ["x"] = 65535, ["y"] = 99999 }); // Nunca se sale de la pantalla.
        await phone.SendAsync(new() { ["t"] = "at", ["d"] = "ninguna", ["x"] = 1, ["y"] = 1 });
        await Until(() => _sink.Log.Length >= 4);
        Assert.Equal(["at -960 90", "Left down @0,0", "Left up @0,0", "at -1921 2245"], _sink.Log);
    }

    // --- Piezas sueltas ---

    [Theory]
    [InlineData(2560, 1440, 1920, 1080, 1920, 1080)]
    [InlineData(1440, 2560, 1920, 1080, 1080, 1920)] // Un monitor de pie.
    [InlineData(3440, 1440, 1920, 1080, 1920, 804)]
    [InlineData(1366, 768, 1920, 1080, 1366, 768)] // No se agranda.
    [InlineData(3840, 2160, 1280, 720, 1280, 720)]
    public void El_video_cabe_en_el_telefono(int width, int height, int maxWidth, int maxHeight, int w, int h) =>
        Assert.Equal((w, h), VideoSize.Fit(width, height, maxWidth, maxHeight));

    [Fact]
    public void Con_la_red_lenta_no_se_acumulan_imagenes()
    {
        var pace = new Pace(8_000_000);
        for (var i = 0; i < Pace.MaxOnTheWay; i++)
        {
            Assert.True(pace.Room);
            pace.Sent(i * 16);
        }
        Assert.False(pace.Room);
        pace.Received(1, 60);
        Assert.True(pace.Room);
        Assert.False(pace.Received(99, 70)); // Un teléfono que dice haber recibido más de lo enviado no cuenta.
        Assert.False(pace.Received(0, 70));
    }

    [Fact]
    public void La_calidad_baja_con_la_red_justa_y_vuelve_despacio()
    {
        var pace = new Pace(8_000_000);
        long now = 0, n = 0;
        bool Frame(int took)
        {
            pace.Sent(now);
            now += took;
            return pace.Received(++n, now);
        }
        for (var i = 0; i < 3; i++) Assert.False(Frame(200));
        Assert.True(Frame(200));
        Assert.Equal(4_000_000, pace.Bitrate);
        for (var i = 0; i < 40; i++) Frame(200);
        Assert.Equal(2_000_000, pace.Bitrate); // De ahí no baja.
        var changes = 0;
        for (var i = 0; i < 1000; i++) if (Frame(20)) changes++; // Veinte segundos buenos.
        Assert.Equal((2, 8_000_000), (changes, pace.Bitrate));
    }

    [Fact]
    public void Se_reconoce_una_imagen_completa()
    {
        byte[] whole = [0, 0, 0, 1, 9, 16, 0, 0, 0, 1, 0x67, 1, 2, 0, 0, 0, 1, 0x68, 3, 0, 0, 1, 0x65, 7, 7];
        byte[] bare = [0, 0, 0, 1, 0x65, 7, 7];
        byte[] change = [0, 0, 0, 1, 0x41, 7, 0, 0, 1, 0x65];
        Assert.True(H264.IsWhole(whole) && H264.HasHeader(whole));
        Assert.True(H264.IsWhole(bare) && !H264.HasHeader(bare));
        Assert.False(H264.IsWhole(change) || H264.HasHeader(change));
    }

    [Fact]
    public void El_puntero_en_color_lleva_la_transparencia_aplicada()
    {
        var cursor = CursorImage.From(2, 2, 1, 8, [10, 20, 200, 255, 10, 20, 200, 128])!;
        Assert.Equal([200, 20, 10, 255, 100, 10, 5, 128], cursor.Pixels);
    }

    [Fact]
    public void La_barra_de_texto_se_ve_sobre_cualquier_fondo()
    {
        // Una raya vertical que invierte lo de debajo: 8×3, máscara que conserva todo y otra que invierte la columna 3.
        byte[] masks = [0xFF, 0, 0xFF, 0, 0xFF, 0, 0x10, 0, 0x10, 0, 0x10, 0];
        var cursor = CursorImage.From(1, 8, 6, 2, masks)!;
        Assert.Equal((8, 3), (cursor.Width, cursor.Height));
        byte[] Pixel(int x, int y) => cursor.Pixels[((y * 8 + x) * 4)..((y * 8 + x) * 4 + 4)];
        Assert.Equal([255, 255, 255, 255], Pixel(3, 1));
        Assert.Equal([0, 0, 0, 255], Pixel(2, 1));
        Assert.Equal([0, 0, 0, 255], Pixel(4, 0));
        Assert.Equal([0, 0, 0, 0], Pixel(6, 1));
        Assert.Null(CursorImage.From(2, 64, 64, 256, new byte[100])); // Datos que no cuadran.
    }
}
