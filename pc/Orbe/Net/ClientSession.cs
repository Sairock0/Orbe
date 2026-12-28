using System.Buffers.Binary;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Orbe.Files;
using Orbe.Input;
using Orbe.Media;
using Orbe.Platform;
using Orbe.Security;
using Orbe.View;

namespace Orbe.Net;

/// <summary>Un teléfono conectado, desde el saludo hasta que se va.</summary>
/// <param name="known">Se identificó. False: ya hay demasiados conectados.</param>
internal sealed class ClientSession(OrbeServer server, TcpClient tcp, X509Certificate2 certificate, Func<bool> known) : IDisposable
{
    public const int ProtocolVersion = 1;
    private static readonly TimeSpan HandshakeTimeout = TimeSpan.FromSeconds(10), IdleTimeout = TimeSpan.FromSeconds(12);

    private readonly Channel<byte[]> _outbox = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(256) { SingleReader = true });
    private readonly RemoteInput _input = new(server.Input);
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);
    private AesGcm? _cipher;
    private ulong _udpSeq;
    private bool _udpSeen;
    private int _disposed;

    public ulong Id { get; } = BinaryPrimitives.ReadUInt64BigEndian(RandomNumberGenerator.GetBytes(8));
    public string DeviceId { get; private set; } = "";

    /// <summary>Cómo fue el saludo, para el registro.</summary>
    public string Outcome { get; private set; } = "sin saludo";

    public async Task RunAsync(CancellationToken stop)
    {
        tcp.NoDelay = true;
        await using var tls = new SslStream(tcp.GetStream(), leaveInnerStreamOpen: false);
        JsonObject hello;
        string? kind;
        ViewRequest view;
        using (var handshake = CancellationTokenSource.CreateLinkedTokenSource(stop))
        {
            handshake.CancelAfter(HandshakeTimeout);
            await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
            {
                ServerCertificate = certificate,
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13
            }, handshake.Token);
            var first = await Frames.ReadAsync(tls, 4096, handshake.Token);
            if (first is null) return;
            var (accepted, reply) = Welcome(first);
            if (!accepted)
            {
                await tls.WriteAsync(Frames.Encode(reply), handshake.Token);
                await tls.ShutdownAsync();
                return;
            }
            if (!known()) return;
            hello = reply;
            kind = first.Text("t");
            view = new(first.Text("d") is { Length: <= 64 } display ? display : "", first.Int("w"), first.Int("h"));
        }

        if (kind == "files")
        {
            server.RegisterFiles(this);
            await tls.WriteAsync(Frames.Encode(hello), stop);
            await new FileSession(tls, server.OpenFile).RunAsync(stop);
            return;
        }
        if (kind == "view")
        {
            server.RegisterView(this);
            await tls.WriteAsync(Frames.Encode(hello), stop);
            await new ViewSession(tls, server.OpenViewer(view)).RunAsync(stop);
            return;
        }

        _cipher = new AesGcm(_key, PointerPacket.TagSize);
        Send(hello);
        server.Register(this);
        Log.Write($"{(tcp.Client.RemoteEndPoint as System.Net.IPEndPoint)?.Address}: {Outcome}");
        var writer = WriteAsync(tls, stop);
        try
        {
            while (true)
            {
                using var idle = CancellationTokenSource.CreateLinkedTokenSource(stop);
                idle.CancelAfter(IdleTimeout);
                if (await Frames.ReadAsync(tls, 64 * 1024, idle.Token) is not { } message) return;
                Handle(message);
            }
        }
        finally
        {
            _input.Close();
            _outbox.Writer.TryComplete();
            try { await writer; } catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { }
        }
    }

    private (bool Accepted, JsonObject Reply) Welcome(JsonObject m)
    {
        (bool, JsonObject) Deny(string why)
        {
            Outcome = $"rechazado ({why})";
            return (false, new JsonObject { ["t"] = "denied", ["why"] = why });
        }

        if (m.Int("v") != ProtocolVersion) return Deny("version");
        var id = m.Text("id") ?? "";
        if (id.Length is < 8 or > 64) return Deny("unknown");
        // En la pantalla de inicio de Windows solo entran teléfonos ya emparejados, y solo a ratón y teclado.
        var signIn = server.SignIn is not null;
        if (signIn && m.Text("t") is "pair" or "files" or "view") return Deny("locked");

        string? secret = null;
        switch (m.Text("t"))
        {
            case "pair":
                if (!server.Pairing.TryConsume(m.Text("token") ?? "")) return Deny("token");
                var name = new string([.. (m.Text("name") ?? "").Where(c => !char.IsControl(c)).Take(40)]).Trim();
                secret = server.Config.Pair(id, name.Length > 0 ? name : "Android");
                break;
            case "auth":
                if (server.Config.Authenticate(id, m.Text("secret") ?? "") is null) return Deny("unknown");
                break;
            case "files":
                if (server.Config.Authenticate(id, m.Text("secret") ?? "") is null) return Deny("unknown");
                (DeviceId, Outcome) = (id, "archivos");
                return (true, new JsonObject { ["t"] = "files", ["v"] = ProtocolVersion });
            case "view":
                if (server.Config.Authenticate(id, m.Text("secret") ?? "") is null) return Deny("unknown");
                (DeviceId, Outcome) = (id, "ver la pantalla");
                return (true, new JsonObject { ["t"] = "view", ["v"] = ProtocolVersion });
            default:
                return Deny("unknown");
        }

        var media = signIn ? null : server.Media.Read();
        DeviceId = id;
        Outcome = secret is null ? "conectado" : "emparejado";
        return (true, new JsonObject
        {
            ["t"] = "hello",
            ["v"] = ProtocolVersion,
            ["secret"] = secret,
            ["pc"] = new JsonObject { ["id"] = server.Config.PcId, ["name"] = AppConfig.PcName, ["version"] = Upgrade.Mine.ToString(3) },
            ["udp"] = new JsonObject { ["sid"] = Id.ToString("x16"), ["key"] = AppConfig.Encode(_key) },
            ["displays"] = server.DisplaysJson(),
            ["disabled"] = server.DisabledJson(),
            ["cursor"] = server.Input.CurrentDisplay?.Id,
            ["media"] = media?.ToJson(),
            ["time"] = media is null ? null : MediaTime.ToJson(media.Time),
            ["sound"] = signIn ? null : server.SoundJson(),
            ["files"] = signIn ? 0 : 1,
            ["view"] = signIn ? 0 : 1,
            ["lock"] = server.LockJson(),
            ["latest"] = server.Latest
        });
    }

    private void Handle(JsonObject m)
    {
        // Los clics llevan el total de movimiento: así nunca se hace clic antes de que llegue el puntero.
        if (m["s"] is not null) _input.ApplyTotals(m.Seq("s"), m.Int("x"), m.Int("y"), m.Int("wx"), m.Int("wy"));

        if (server.SignIn is not null && !AtSignIn(m)) return;
        switch (m.Text("t"))
        {
            case "signin":
                SignIn(m.Text("text"));
                break;
            case "ping":
                Send(new JsonObject { ["t"] = "pong", ["n"] = m.Int("n"), ["u"] = Volatile.Read(ref _udpSeq) });
                break;
            case "btn":
                MouseButton? button = m.Text("b") switch { "l" => MouseButton.Left, "r" => MouseButton.Right, "m" => MouseButton.Middle, _ => null };
                if (button is not { } b) break;
                switch (m.Text("a"))
                {
                    case "click": _input.Click(b); break;
                    case "down": _input.Button(b, true); break;
                    case "up": _input.Button(b, false); break;
                }
                break;
            case "zoom":
                _input.Zoom(m.Int("d"));
                break;
            case "key":
                if (Keys.Find(m.Text("k")) is not { } key) break;
                switch (m.Text("a"))
                {
                    case "down": _input.Hold(key, true); break;
                    case "up": _input.Hold(key, false); break;
                    default: _input.Press(key, Modifiers(m)); break;
                }
                break;
            case "text":
                if (m.Text("text") is { Length: > 0 and <= 4096 } text) _input.Type(text, Modifiers(m));
                break;
            case "media":
                if (m.Text("a") is not { } what) break;
                if (Player.Volume.Contains(what))
                {
                    if (m.Int("app") == 1)
                    {
                        // Botones de Multimedia: siempre un programa, nunca el general. Se contesta cuál fue.
                        var changed = server.Media.Volume(what, background: true);
                        Send(new JsonObject { ["t"] = "volume", ["name"] = changed?.Name, ["level"] = changed?.Level ?? 0, ["muted"] = changed?.Muted ?? false });
                    }
                    // Botones del teléfono: el reproductor de delante y, si no hay, el general, como las teclas de volumen.
                    else if (server.Media.Volume(what, background: false) is null && Keys.Find(what) is { } vk) _input.Press(vk, []);
                }
                else if (server.Media.Act(what) is { } combo)
                {
                    _input.Press(combo.Key, combo.Modifiers);
                }
                break;
            case "seek":
                server.Media.Seek(m.Int("n"), TimeSpan.FromMilliseconds(m.Int("v")));
                server.CheckMedia(moved: true); // Se contesta siempre, también si no se pudo: así la barra no se queda en falso.
                break;
            case "sound":
                try
                {
                    switch (m.Text("a"))
                    {
                        case "output": if (m.Text("d") is { Length: < 300 } output) server.Sound.Select(output); break;
                        case "level": server.Sound.SetLevel(m.Int("v")); break;
                        case "mute": server.Sound.SetMuted(m.Int("on") != 0); break;
                    }
                }
                catch (Exception e)
                {
                    Log.Error("sonido", e);
                }
                server.CheckSound(); // El teléfono marca la salida cuando el PC confirma que cambió.
                break;
            case "power":
                if (m.Text("a") is { } action && Power.Actions.Contains(action)) server.Input.Power(action);
                break;
            case "screen":
                server.OrderScreen(this, m.Text("a") ?? "", m.Text("d") ?? "");
                break;
            case "jump":
                var id = m.Text("d");
                if (server.Displays.All.FirstOrDefault(d => d.Id == id) is { } display) _input.Jump(display);
                break;
            case "at": // Tocar sobre la imagen de la pantalla: el puntero va a ese punto, contado de 0 a 65535 a lo ancho y a lo alto.
                var on = m.Text("d");
                if (server.Displays.All.FirstOrDefault(d => d.Id == on) is { } seen) _input.Place(seen, m.Int("x"), m.Int("y"));
                break;
        }
    }

    /// <summary>Lo que se atiende mientras Windows pide la contraseña: lo mismo que puede hacer quien esté sentado delante.</summary>
    private static bool AtSignIn(JsonObject m) => m.Text("t") switch
    {
        "ping" or "btn" or "key" or "text" or "jump" or "screen" or "signin" => true,
        "power" => m.Text("a") is "screen" or "sleep" or "restart" or "shutdown",
        _ => false
    };

    /// <summary>
    /// Escribe la contraseña y contesta solo si no se pudo: al entrar, la conexión se corta y el teléfono vuelve con el Orbe de siempre.
    /// Con el PC abierto no se hace nada: iría a parar al programa que esté delante.
    /// </summary>
    private void SignIn(string? password) => _ = Task.Run(async () =>
    {
        var why = "open";
        try
        {
            if (server.SignIn is { } typer && password is { Length: > 0 and <= 256 } && !password.Any(char.IsControl)) why = await typer.TypeAsync(password);
        }
        catch (Exception e)
        {
            Log.Write($"contraseña: {e.GetType().Name}"); // Sin el mensaje, por si llevara algo.
            why = "field";
        }
        Log.Write($"Contraseña desde el teléfono: {why ?? "entró"}");
        Send(new JsonObject { ["t"] = "signin", ["why"] = why });
    });

    private static List<ushort> Modifiers(JsonObject m) => m["m"] is not JsonArray list ? [] :
        [.. list.Select(n => n is JsonValue v && v.TryGetValue(out string? s) ? s : null)
            .Where(s => s is "ctrl" or "alt" or "shift" or "win").Distinct().Select(s => Keys.Find(s)!.Value)];

    /// <summary>Se llama siempre desde el hilo UDP.</summary>
    public void OnPointer(ReadOnlySpan<byte> packet)
    {
        if (_cipher is not { } cipher || Volatile.Read(ref _disposed) != 0) return;
        if (!PointerPacket.TryOpen(cipher, packet, out var seq, out var x, out var y, out var wx, out var wy)) return;
        if (seq > _udpSeq) Volatile.Write(ref _udpSeq, seq);
        _input.ApplyTotals(seq, x, y, wx, wy);
        if (_udpSeen) return;
        _udpSeen = true;
        Send(new JsonObject { ["t"] = "udpok" });
    }

    public void Send(JsonObject message) => _outbox.Writer.TryWrite(Frames.Encode(message));

    private async Task WriteAsync(SslStream tls, CancellationToken stop)
    {
        await foreach (var frame in _outbox.Reader.ReadAllAsync(stop)) await tls.WriteAsync(frame, stop);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _input.Close();
        _outbox.Writer.TryComplete();
        tcp.Dispose();
    }
}
