using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Orbe.Input;
using Orbe.Media;
using Orbe.Net;
using Orbe.Platform;
using Orbe.Security;
using Orbe.SignIn;
using Orbe.UI;
using Orbe.View;

namespace Orbe;

/// <summary>
/// El programa que se queda junto al reloj: atiende a los teléfonos y abre la ventana cuando se pide.
/// Aquí no se usa WPF; todo lo de este archivo corre en el hilo principal salvo que se diga otra cosa.
/// </summary>
internal sealed class Background
{
    private readonly StartupOptions _options;
    private readonly AppConfig _config;
    private readonly IDisplayMap _displays;
    private readonly TrayIcon _tray;
    private OrbeServer? _server;
    private OrbeServer? _before; // Soltó el puerto al bloquearse el PC, pero puede estar acabando de copiar archivos.
    private bool _handedOver; // Mientras el PC está bloqueado atiende al teléfono la pantalla de inicio (SignInScreen).
    private Timer? _updates;
    private WindowProcess? _window;
    private string _knownPhones = "";
    private string? _sharedPhones, _latest;
    private bool _trayHintShown;

    public static int Run(StartupOptions options)
    {
        if (options.Autostart && !Autostart.Enabled) return 0;
        var instance = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(options.DataDirectory.ToUpperInvariant())))[..16];
        using var single = new Mutex(true, $@"Local\Orbe.{instance}", out var first);
        using var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\Orbe.{instance}.Show");
        if (!first && !Upgrade.TakeOver(single, options.DataDirectory))
        {
            if (options.Minimized) return 0; // Al entrar en Windows lo abren el servicio y el propio Windows: el segundo sobra.
            // Ya hay un Orbe abierto, igual o más nuevo: se le cede el permiso para ponerse delante y se le pide que enseñe la ventana.
            Foreground.AllowAnyone();
            showSignal.Set();
            return 0;
        }

        Log.Open(options.DataDirectory);
        AppDomain.CurrentDomain.UnhandledException += (_, a) => { if (a.ExceptionObject is Exception x) Log.Error("fatal", x); };
        TaskScheduler.UnobservedTaskException += (_, a) =>
        {
            Log.Error("tarea", a.Exception.InnerException ?? a.Exception);
            a.SetObserved();
        };

        var background = new Background(options);
        ThreadPool.RegisterWaitForSingleObject(showSignal, (_, _) => background._tray.Post(background.ShowWindow), null, Timeout.Infinite, false);
        background.Start();
        background._tray.Run();
        background.Stop();
        return 0;
    }

    private Background(StartupOptions options)
    {
        _options = options;
        _config = new AppConfig(options.DataDirectory);
        Texts.Use(_config.Language);
        _tray = new TrayIcon(Texts.Tooltip(0));
        _tray.Opened += ShowWindow;
        _tray.ExitRequested += _tray.Quit;
        var displays = new DisplayMap();
        _displays = displays;
#if DEBUG
        if (options.Simulate) _displays = new LogDisplays(Path.Combine(options.DataDirectory, "entrada.log"), displays);
#endif
        _tray.DisplaysChanged += displays.Refresh;
        _tray.LockChanged += OnLockChanged;
    }

    private void Start()
    {
        var allowed = _options.SkipFirewall || Firewall.IsAllowed(_options.Port);
        Log.Write($"Orbe {typeof(Background).Assembly.GetName().Version?.ToString(3)} arranca. Permiso del firewall: {(allowed ? "sí" : "no")}");
        ShareAccess();
        // Windows puede abrir Orbe con la sesión todavía bloqueada: entonces el puerto lo tiene la pantalla de inicio.
        if (allowed && WindowsSession.Look(WindowsSession.Mine) == SessionState.Locked && SignInServes) _handedOver = true;
        else if (allowed && !StartServer()) return;
        if (!_options.Minimized || _server is null && !_handedOver) ShowWindow();
        WatchUpdates();
        // Mirar las reglas del firewall crea cientos de objetos que ya no hacen falta: se devuelven antes de quedarse esperando.
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive);
        GC.WaitForPendingFinalizers();
    }

    private void Stop()
    {
        _updates?.Dispose();
        _server?.Dispose();
        _before?.Dispose();
        _tray.Dispose();
        _window?.Dispose();
    }

    private bool SignInServes => !_options.Simulate && WindowsService.Serves(_options);

    /// <summary>
    /// Se bloqueó o se desbloqueó el PC. Con el servicio instalado, el teléfono pasa a hablar con la pantalla de inicio y vuelve
    /// aquí al entrar; sin él, solo se le avisa.
    /// </summary>
    private void OnLockChanged(bool locked)
    {
        if (locked && _server is not null && SignInServes)
        {
            Log.Write("PC bloqueado: el teléfono pasa a la pantalla de inicio");
            _handedOver = true;
            _before?.Dispose();
            _before = _server;
            _server = null;
            _before.HandOver();
        }
        else if (!locked && _handedOver) Retake(attempt: 0);
        else _server?.SetLocked(locked);
    }

    /// <summary>La pantalla de inicio tarda un instante en soltar el puerto.</summary>
    private void Retake(int attempt)
    {
        if (!_handedOver) return;
        if (!StartServer(quiet: attempt < 40))
        {
            if (attempt < 40) _ = Task.Delay(150).ContinueWith(_ => _tray.Post(() => Retake(attempt + 1)));
            return;
        }
        _handedOver = false;
        _tray.Tooltip = Texts.Tooltip(0);
        SendState(newCode: true); // El código que se vea en la ventana era del servidor de antes.
    }

    /// <summary>Deja al servicio lo que necesita para reconocer a los teléfonos o, si no está instalado, lo borra.</summary>
    private void ShareAccess()
    {
        try
        {
            if (_options.Simulate || WindowsService.IsFor(_options)) SignInAccess.Write(_options.DataDirectory, _config);
            else SignInAccess.Delete(_options.DataDirectory);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            Log.Write($"No se pudo preparar la pantalla de inicio: {e.GetType().Name}");
        }
    }

    private void WatchUpdates()
    {
        _updates?.Dispose();
        _updates = null;
        if (_options.PretendLatest is { } pretend) Announce(Version.Parse(pretend));
        // A los dos minutos de abrirse, para no estorbar al arrancar el PC, y después una vez al día.
        if (_options.IsReal && _config.CheckUpdates)
            _updates = new Timer(async _ => { if (await UpdateCheck.AskAsync() is { } version) _tray.Post(() => Announce(version)); }, null, TimeSpan.FromMinutes(2), TimeSpan.FromHours(24));
    }

    private void Announce(Version version)
    {
        if (!Upgrade.IsOlder(Upgrade.Mine, version)) return;
        _latest = version.ToString(3);
        if (_server is not null) _server.Latest = _latest;
        SendState(newCode: false);
        if (_config.Announced == _latest) return; // Junto al reloj se avisa una sola vez; en la ventana y en el teléfono se queda puesto.
        _config.Announced = _latest;
        if (_window is null) _tray.Balloon(Texts.NewVersion(_latest), Texts.NewVersionHelp);
    }

    /// <summary>Empieza a escuchar. Se llama al arrancar o al conceder el permiso del firewall. False: no se pudo y, salvo con <paramref name="quiet"/>, Orbe se cierra.</summary>
    private bool StartServer(bool quiet = false)
    {
        if (_server is not null) return true;
        try
        {
            _server = new OrbeServer(_config, Identity.LoadOrCreate(_options.DataDirectory), CreateInput(), _displays, _options.Port,
                _options.Simulate ? IPAddress.Loopback : null, // En pruebas solo escucha dentro del PC: así Windows no pregunta por el firewall.
                new MediaWatcher(_options.Simulate ? SimulatedMedia : null), CreateSound(), _options.Simulate ? SimulatedOpen : null,
                view: _options.Simulate ? request => new ViewProcess(request, pattern: true) : null);
        }
        catch (SocketException e)
        {
            if (quiet) return false;
            Log.Error("puerto", e);
            _ = MessageBoxW(0, Texts.PortBusy(_options.Port), "Orbe", 0x10030); // Aviso, delante de lo demás
            _tray.Quit();
            return false;
        }
        _server.Changed += () => _tray.Post(Refresh); // Llega desde los hilos de red.
        _server.Latest = _latest;
        _server.Start();
        if (_options.IsReal) Autostart.Renew(); // Ya con permiso y en marcha: es la versión que se va a usar.
        Log.Write($"Escuchando en el puerto {_server.Port}: {string.Join(", ", OrbeServer.LocalAddresses())}");
        return true;
    }

    // En pruebas, el volumen de los programas y los saltos en el video se anotan en vez de hacerse.
    private void SimulatedMedia(string action, string program) =>
        File.AppendAllText(Path.Combine(_options.DataDirectory, "entrada.log"), $"{DateTime.Now:HH:mm:ss.fff} media {action} {program}\n");

    private Task<bool> SimulatedOpen(string path)
    {
        File.AppendAllText(Path.Combine(_options.DataDirectory, "entrada.log"), $"{DateTime.Now:HH:mm:ss.fff} open {path}\n");
        return Task.FromResult(true);
    }

    private IAudioOutputs CreateSound()
    {
#if DEBUG
        if (_options.Simulate) return new LogAudio(Path.Combine(_options.DataDirectory, "entrada.log"));
#endif
        return new AudioOutputs();
    }

    private IInputSink CreateInput()
    {
#if DEBUG
        if (_options.Simulate) return new LogInput(Path.Combine(_options.DataDirectory, "entrada.log"), _displays);
#endif
        var input = new WindowsInput(_displays);
        input.Jumped += (x, y, display) => CursorHighlight.Play(x, y, display.Scale);
        return input;
    }

    private void ShowWindow()
    {
        if (_window is not null)
        {
            _window.Show();
            return;
        }
        try
        {
            WindowProcess? window = null;
            window = new WindowProcess(_options, m => _tray.Post(() => Handle(m)), () => _tray.Post(() => OnWindowClosed(window!)));
            _window = window;
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            Log.Error("No se pudo abrir la ventana", e);
            return;
        }
        SendState(newCode: true);
    }

    private void OnWindowClosed(WindowProcess window)
    {
        window.Dispose();
        if (_window != window) return;
        _window = null;
        _server?.Pairing.Close();
        if (_server is null && !_handedOver)
        {
            _tray.Quit(); // Sin permiso no hace nada: mejor cerrarse que quedarse oculto.
            return;
        }
        if (_trayHintShown || _options.PairFile is not null) return;
        _trayHintShown = true;
        _tray.Balloon("Orbe", Texts.Running);
    }

    /// <summary>Lo que pide la ventana.</summary>
    private void Handle(JsonObject message)
    {
        switch ((string?)message["t"])
        {
            case "code": // El código del QR está a punto de caducar.
                SendState(newCode: true);
                break;
            case "remove":
                if ((string?)message["id"] is { } id)
                {
                    _before?.Forget(id);
                    _server?.Forget(id);
                }
                break;
            case "installed": // Ya hay un Orbe en Archivos de programa: sigue ese.
                Foreground.AllowAnyone();
                System.Diagnostics.Process.Start(Installer.Exe, ["--after", Environment.ProcessId.ToString()]).Dispose();
                _tray.Quit();
                break;
            case "portable":
                _config.Portable = true;
                SendState(newCode: false);
                break;
            case "access": // Se activó o se quitó escribir la contraseña desde el teléfono.
                ShareAccess();
                break;
            case "updates":
                _config.CheckUpdates = !_config.CheckUpdates;
                WatchUpdates();
                SendState(newCode: false);
                break;
            case "listen": // Permiso concedido, o "Seguir sin permitir".
                if (StartServer()) SendState(newCode: true);
                break;
            case "language":
                _config.Language = Texts.Spanish ? "en" : "es";
                Texts.Use(_config.Language);
                Refresh();
                break;
        }
    }

    private void Refresh()
    {
        _tray.Tooltip = Texts.Tooltip(_server?.ConnectedCount ?? 0);
        SendState(newCode: false);
    }

    /// <summary>Pone la ventana al día. El código es de un solo uso: si alguien se empareja, va uno nuevo.</summary>
    private void SendState(bool newCode)
    {
        var devices = _server is null ? [] : _config.Devices;
        var phones = string.Join('|', devices.Select(d => d.SecretHash));
        if (_server is not null && phones != _sharedPhones)
        {
            _sharedPhones = phones;
            ShareAccess();
        }
        if (_window is null) return;
        string? uri = null;
        if (_server is not null && (newCode || phones != _knownPhones))
        {
            uri = _server.PairingUri();
            if (_options.PairFile is { } file) File.WriteAllText(file, uri);
        }
        _knownPhones = phones;
        _window.Send(new PcState(Texts.Spanish, _server is not null || _handedOver,
            [.. devices.Select(d => new PhoneRow(d.Id, d.Name, _server!.IsConnected(d.Id), d.LastSeen))], uri)
        {
            Latest = _latest, Portable = _config.Portable, CheckUpdates = _config.CheckUpdates
        }.ToJson());
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int MessageBoxW(nint owner, string text, string title, uint type);
}
