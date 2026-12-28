using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;
using Orbe.Files;
using Orbe.Input;
using Orbe.Media;
using Orbe.Platform;
using Orbe.Security;
using Orbe.SignIn;
using Orbe.View;

namespace Orbe.Net;

/// <summary>Escucha a los teléfonos: TLS para órdenes y UDP cifrado para el movimiento.</summary>
public sealed class OrbeServer : IDisposable
{
    public const int DefaultPort = 48620;
    private const int MaxConnections = 32;
    /// <summary>De una misma dirección solo pueden estar sin identificarse unas pocas a la vez: un extraño en la red no deja sin sitio a los teléfonos.</summary>
    internal const int MaxStrangers = 4;

    private readonly ConcurrentDictionary<ulong, ClientSession> _sessions = new(), _fileSessions = new(), _viewSessions = new();
    private readonly Dictionary<IPAddress, int> _strangers = [];
    private readonly CancellationTokenSource _stop = new();
    private readonly X509Certificate2 _certificate;
    private readonly TcpListener _tcp;
    private readonly Socket _udp;
    private readonly byte[] _pcId;
    private Timer? _cursorTimer, _mediaTimer, _soundTimer;
    private string? _cursorDisplay, _mediaSent;
    private SoundState? _soundSent;
    private MediaTime? _timeSent;
    private long _timeSentAt;
    private int _timeAgain;
    private int _mediaBusy, _soundBusy;
    private long _awakenAt; // 0: en cuanto se pueda.
    private int _connections, _greeted;
    private volatile bool _locked, _handedOver;
    private volatile string? _latest;

    public OrbeServer(AppConfig config, X509Certificate2 certificate, IInputSink input, IDisplayMap displays, int port = DefaultPort, IPAddress? bind = null,
        IMediaWatcher? media = null, IAudioOutputs? sound = null, Func<string, Task<bool>>? open = null, PasswordTyper? signIn = null,
        Func<ViewRequest, IViewer>? view = null)
    {
        SignIn = signIn;
        (Config, _certificate, Input, Displays) = (config, certificate, input, displays);
        Media = media ?? new MediaWatcher();
        Sound = sound ?? new AudioOutputs();
        OpenFile = open ?? FileOpener.OpenAsync;
        OpenViewer = view ?? (request => new ViewProcess(request));
        _ = AppConfig.TryDecode(config.PcId, out _pcId);
        _tcp = new TcpListener(bind ?? IPAddress.Any, port);
        _tcp.Start();
        Port = ((IPEndPoint)_tcp.LocalEndpoint).Port;
        _udp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        const int sioUdpConnReset = -1744830452; // Sin esto, un teléfono que se va puede cortar la recepción.
        _udp.IOControl(sioUdpConnReset, [0], null);
        _udp.Bind(new IPEndPoint(bind ?? IPAddress.Any, Port));
    }

    public AppConfig Config { get; }
    public PairingGate Pairing { get; } = new();
    public int Port { get; }
    internal IInputSink Input { get; }
    internal IDisplayMap Displays { get; }
    internal IMediaWatcher Media { get; }
    internal IAudioOutputs Sound { get; }
    internal Func<string, Task<bool>> OpenFile { get; }
    internal Func<ViewRequest, IViewer> OpenViewer { get; }

    /// <summary>Solo en la pantalla de inicio de Windows: quien escribe la contraseña. Ahí el teléfono puede hacer mucho menos.</summary>
    internal PasswordTyper? SignIn { get; }

    /// <summary>Cambió la lista de teléfonos emparejados o conectados.</summary>
    public event Action? Changed;
    /// <summary>Entró el primer teléfono.</summary>
    public event Action? FirstPhone;

    public bool IsConnected(string deviceId) => _sessions.Values.Any(s => s.DeviceId == deviceId);
    public int ConnectedCount => _sessions.Values.Select(s => s.DeviceId).Distinct().Count();

    public void Start()
    {
        new Thread(ReceiveUdp) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "Orbe UDP" }.Start();
        // La red va por su cuenta, nunca por el hilo de la ventana: si la ventana se atasca, el teléfono sigue atendido.
        _ = Task.Run(AcceptAsync);
        _cursorTimer = new Timer(_ => { CheckCursor(); KeepAwake(); }, null, 300, 300);
        Displays.Changed += SendDisplays;
        if (SignIn is not null) return; // En la pantalla de inicio no hay programas ni sonido que contar.
        _mediaTimer = new Timer(_ => CheckMedia(), null, 500, 500);
        _soundTimer = new Timer(_ => CheckSound(), null, 500, 500);
    }

    /// <summary>
    /// Se bloqueó el PC y el teléfono pasa a hablar con la pantalla de inicio (<see cref="SignInScreen"/>): se suelta el puerto y se
    /// despide a los teléfonos, que vuelven a conectarse solos. Las copias de archivos en marcha siguen hasta terminar.
    /// </summary>
    public void HandOver()
    {
        _handedOver = true;
        StopListening();
        foreach (var s in _sessions.Values.Concat(_viewSessions.Values)) s.Dispose();
    }

    /// <summary>El PC se bloqueó o se desbloqueó y nadie más puede atender al teléfono: por lo menos, que lo sepa.</summary>
    public void SetLocked(bool locked)
    {
        _locked = locked;
        Tell(LockJson());
    }

    internal JsonObject LockJson() => new() { ["t"] = "lock", ["on"] = _locked || SignIn is not null, ["type"] = SignIn is not null };

    /// <summary>Hay una versión más nueva de Orbe. Los teléfonos se enteran por aquí y así no preguntan ellos a Internet.</summary>
    internal string? Latest
    {
        get => _latest;
        set
        {
            _latest = value;
            if (value is not null) Tell(new() { ["t"] = "latest", ["v"] = value });
        }
    }

    private void Tell(JsonObject message)
    {
        foreach (var s in _sessions.Values) s.Send(message);
    }

    public string PairingUri()
    {
        var hosts = string.Join(',', LocalAddresses().Take(4));
        return $"orbe://pair?v=1&id={Config.PcId}&n={Uri.EscapeDataString(AppConfig.PcName)}&h={hosts}&p={Port}" +
               $"&f={Identity.Fingerprint(_certificate)}&t={Pairing.Open()}";
    }

    public void Forget(string deviceId)
    {
        Config.Remove(deviceId);
        foreach (var s in _sessions.Values.Concat(_fileSessions.Values).Concat(_viewSessions.Values).Where(s => s.DeviceId == deviceId)) s.Dispose();
        Changed?.Invoke();
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _tcp.AcceptTcpClientAsync(_stop.Token);
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (Exception e)
            {
                if (_handedOver) return;
                Log.Error("aceptar", e);
                await Task.Delay(100);
                continue;
            }
            if (client.Client.RemoteEndPoint is not IPEndPoint { Address: var from } || !Enter(from))
            {
                client.Dispose();
                continue;
            }
            _ = ServeAsync(client, from);
        }
    }

    /// <summary>Los que ya se identificaron no cuentan aquí: su sitio no lo puede ocupar nadie sin clave.</summary>
    private bool Enter(IPAddress from)
    {
        lock (_strangers)
        {
            var here = _strangers.GetValueOrDefault(from);
            if (here >= MaxStrangers || _strangers.Values.Sum() >= MaxConnections) return false;
            _strangers[from] = here + 1;
            return true;
        }
    }

    private void Leave(IPAddress from)
    {
        lock (_strangers)
            if (_strangers[from] == 1) _strangers.Remove(from);
            else _strangers[from]--;
    }

    private async Task ServeAsync(TcpClient client, IPAddress from)
    {
        ClientSession? session = null;
        var known = false;
        try
        {
            session = new ClientSession(this, client, _certificate, () =>
            {
                known = true;
                Leave(from);
                return Interlocked.Increment(ref _connections) <= MaxConnections;
            });
            await session.RunAsync(_stop.Token);
            Log.Write($"{from}: {session.Outcome}; se fue");
        }
        catch (Exception e)
        {
            // Pase lo que pase en una conexión, se cierra y las demás siguen.
            Log.Write($"{from}: {session?.Outcome ?? "sin saludo"}; {e.GetType().Name}: {e.Message}");
        }
        finally
        {
            if (session is null) client.Dispose();
            else session.Dispose();
            if (known) Interlocked.Decrement(ref _connections);
            else Leave(from);
            if (session is not null) _fileSessions.TryRemove(session.Id, out _);
            if (session is not null) _viewSessions.TryRemove(session.Id, out _);
            if (session is not null && _sessions.TryRemove(session.Id, out _)) Changed?.Invoke();
        }
    }

    internal void Register(ClientSession session)
    {
        foreach (var old in _sessions.Values.Where(s => s.DeviceId == session.DeviceId)) old.Dispose();
        _sessions[session.Id] = session;
        Volatile.Write(ref _timeAgain, 1); // El saludo pudo llevar una posición vieja: se vuelve a mandar.
        Volatile.Write(ref _awakenAt, 0);
        if (_handedOver) session.Dispose(); // Entró justo al bloquearse el PC.
        if (Interlocked.Exchange(ref _greeted, 1) == 0) FirstPhone?.Invoke();
        Changed?.Invoke();
    }

    /// <summary>Una conexión de archivos no cuenta como "conectado", pero se corta igual al quitar el teléfono.</summary>
    internal void RegisterFiles(ClientSession session) => _fileSessions[session.Id] = session;

    /// <summary>Cada teléfono mira una sola vez: si abre otra, la anterior se quedó colgada.</summary>
    internal void RegisterView(ClientSession session)
    {
        foreach (var old in _viewSessions.Values.Where(s => s.DeviceId == session.DeviceId)) old.Dispose();
        _viewSessions[session.Id] = session;
        if (_handedOver) session.Dispose();
    }

    private void ReceiveUdp()
    {
        var buffer = new byte[256];
        var from = new SocketAddress(AddressFamily.InterNetwork); // Se reutiliza: recibir movimiento no crea basura que limpiar.
        while (!_stop.IsCancellationRequested)
        {
            int length;
            try
            {
                length = _udp.ReceiveFrom(buffer, SocketFlags.None, from);
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                if (_stop.IsCancellationRequested || _handedOver) return;
                continue;
            }
            var packet = buffer.AsSpan(0, length);
            if (PointerPacket.IsOrbe(packet, PointerPacket.TypePointer) && length == PointerPacket.Size)
            {
                if (_sessions.TryGetValue(PointerPacket.SessionId(packet), out var session)) session.OnPointer(packet);
            }
            else if (PointerPacket.IsOrbe(packet, PointerPacket.TypeFind) && length == 28 && packet.Slice(4, 16).SequenceEqual(_pcId))
            {
                Answer(packet, from);
            }
        }
    }

    // El teléfono pregunta "¿dónde está mi PC?" cuando el router cambió la dirección.
    private void Answer(ReadOnlySpan<byte> packet, SocketAddress to)
    {
        Span<byte> reply = stackalloc byte[30];
        packet.CopyTo(reply);
        reply[3] = PointerPacket.TypeFound;
        BinaryPrimitives.WriteUInt16BigEndian(reply[28..], (ushort)Port);
        try
        {
            _udp.SendTo(reply, SocketFlags.None, to);
        }
        catch (SocketException)
        {
        }
    }

    internal JsonArray DisplaysJson() => [.. Displays.All.Select(d => (JsonNode)new JsonObject
    {
        ["id"] = d.Id, ["name"] = d.Name, ["x"] = d.Left, ["y"] = d.Top, ["w"] = d.Right - d.Left, ["h"] = d.Bottom - d.Top, ["primary"] = d.Primary, ["tv"] = d.LooksLikeTv,
        ["on"] = d.On
    })];

    /// <summary>Van en otra lista: un teléfono con una versión anterior creería que puede llevar el puntero a ellas.</summary>
    internal JsonArray DisabledJson() => [.. Displays.Disabled.Select(d => (JsonNode)new JsonObject { ["id"] = d.Id, ["name"] = d.Name, ["tv"] = Display.IsTvName(d.Name) })];

    /// <summary>
    /// Cambiar las pantallas tarda un par de segundos y preguntar a un monitor, décimas: nunca en el hilo que atiende los clics.
    /// Antes de la respuesta salen las listas nuevas, por <see cref="IDisplayMap.Changed"/>.
    /// </summary>
    internal void OrderScreen(ClientSession from, string action, string id) => Task.Run(() =>
    {
        var done = false;
        try
        {
            done = action switch
            {
                "look" => Displays.Look(),
                "on" or "off" => Displays.Power(id, action == "on"),
                "enable" or "disable" when SignIn is null => Displays.Enable(id, action == "enable"),
                _ => false
            };
        }
        catch (Exception e)
        {
            Log.Error("pantallas", e);
        }
        from.Send(new JsonObject { ["t"] = "screen", ["a"] = action, ["d"] = id, ["ok"] = done });
    });

    private void SendDisplays()
    {
        var message = new JsonObject { ["t"] = "displays", ["list"] = DisplaysJson(), ["disabled"] = DisabledJson() };
        foreach (var s in _sessions.Values) s.Send(message);
    }

    /// <summary>Avisa a los teléfonos cuando cambia el reproductor de delante, lo que suena o por dónde va.</summary>
    /// <param name="moved">Se acaba de pedir un salto: la posición se manda en cualquier caso.</param>
    internal void CheckMedia(bool moved = false)
    {
        if (moved) Volatile.Write(ref _timeAgain, 1);
        if (_sessions.IsEmpty || Interlocked.Exchange(ref _mediaBusy, 1) != 0) return;
        try
        {
            var state = Media.Read();
            var message = state.ToJson();
            var text = message.ToJsonString();
            if (text != _mediaSent)
            {
                _mediaSent = text;
                foreach (var s in _sessions.Values) s.Send(message);
            }
            if (Interlocked.Exchange(ref _timeAgain, 0) == 0 && MediaTime.Expected(_timeSent, Stopwatch.GetElapsedTime(_timeSentAt), state.Time)) return;
            (_timeSent, _timeSentAt) = (state.Time, Stopwatch.GetTimestamp());
            var time = MediaTime.ToJson(state.Time);
            foreach (var s in _sessions.Values) s.Send(time);
        }
        catch (Exception e)
        {
            Log.Error("Fallo al mirar el reproductor", e);
        }
        finally
        {
            Interlocked.Exchange(ref _mediaBusy, 0);
        }
    }

    /// <summary>Avisa a los teléfonos cuando cambian las salidas de sonido, la elegida o el volumen general.</summary>
    internal void CheckSound()
    {
        if (_sessions.IsEmpty || Interlocked.Exchange(ref _soundBusy, 1) != 0) return;
        try
        {
            var state = Sound.Read();
            if (state == _soundSent) return;
            _soundSent = state;
            foreach (var s in _sessions.Values) s.Send(state.ToJson());
        }
        catch (Exception e)
        {
            Log.Error("Fallo al mirar las salidas de sonido", e);
        }
        finally
        {
            Interlocked.Exchange(ref _soundBusy, 0);
        }
    }

    /// <summary>Para el saludo. Un fallo del sonido no puede impedir que el teléfono se conecte.</summary>
    internal JsonObject? SoundJson()
    {
        try
        {
            return Sound.Read().ToJson();
        }
        catch (Exception e)
        {
            Log.Error("Fallo al mirar las salidas de sonido", e);
            return null;
        }
    }

    private void CheckCursor()
    {
        if (_sessions.IsEmpty || Input.CurrentDisplay?.Id is not { } id || id == _cursorDisplay) return;
        _cursorDisplay = id;
        foreach (var s in _sessions.Values) s.Send(new JsonObject { ["t"] = "cursor", ["d"] = id });
    }

    /// <summary>
    /// Si el PC despertó sin nadie delante, enciende la pantalla y no lo deja dormirse mientras siga conectado un teléfono. En cuanto alguien usa
    /// el PC manda Windows otra vez. Con "Apagar todas" no hace nada: ahí el PC no estaba dormido.
    /// </summary>
    private void KeepAwake()
    {
        if (_sessions.IsEmpty || !Input.WokeAlone) return;
        var last = Volatile.Read(ref _awakenAt);
        var now = Environment.TickCount64;
        if (last != 0 && now - last < 20_000) return;
        if (last == 0) Log.Write("El PC despertó sin nadie delante: se enciende la pantalla");
        Volatile.Write(ref _awakenAt, now);
        Input.Awaken();
    }

    /// <summary>Direcciones de este PC, primero las que tienen salida al router.</summary>
    public static IEnumerable<IPAddress> LocalAddresses() =>
        from nic in NetworkInterface.GetAllNetworkInterfaces()
        where nic.OperationalStatus == OperationalStatus.Up && nic.NetworkInterfaceType != NetworkInterfaceType.Loopback
        let ip = nic.GetIPProperties()
        let gateway = ip.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any))
        from a in ip.UnicastAddresses
        where a.Address.AddressFamily == AddressFamily.InterNetwork && !a.Address.ToString().StartsWith("169.254.")
        orderby gateway descending, nic.NetworkInterfaceType == NetworkInterfaceType.Ethernet descending
        select a.Address;

    private void StopListening()
    {
        Displays.Changed -= SendDisplays;
        _cursorTimer?.Dispose();
        _mediaTimer?.Dispose();
        _soundTimer?.Dispose();
        _tcp.Dispose();
        _udp.Dispose();
    }

    public void Dispose()
    {
        _stop.Cancel();
        StopListening();
        foreach (var s in _sessions.Values.Concat(_fileSessions.Values)) s.Dispose();
    }
}
