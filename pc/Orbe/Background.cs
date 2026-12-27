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
using Orbe.UI;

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
    private WindowProcess? _window;
    private string _knownPhones = "";
    private bool _trayHintShown;

    public static int Run(StartupOptions options)
    {
        var instance = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(options.DataDirectory.ToUpperInvariant())))[..16];
        using var single = new Mutex(true, $@"Local\Orbe.{instance}", out var first);
        using var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\Orbe.{instance}.Show");
        if (!first && !Upgrade.TakeOver(single, options.DataDirectory))
        {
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
    }

    private void Start()
    {
        var allowed = _options.SkipFirewall || Firewall.IsAllowed(_options.Port);
        Log.Write($"Orbe {typeof(Background).Assembly.GetName().Version?.ToString(3)} arranca. Permiso del firewall: {(allowed ? "sí" : "no")}");
        if (allowed && !StartServer()) return;
        if (!_options.Minimized || _server is null) ShowWindow();
        // Mirar las reglas del firewall crea cientos de objetos que ya no hacen falta: se devuelven antes de quedarse esperando.
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive);
        GC.WaitForPendingFinalizers();
    }

    private void Stop()
    {
        _server?.Dispose();
        _tray.Dispose();
        _window?.Dispose();
    }

    /// <summary>Empieza a escuchar. Se llama al arrancar o al conceder el permiso del firewall. False: no se pudo y Orbe se cierra.</summary>
    private bool StartServer()
    {
        if (_server is not null) return true;
        try
        {
            _server = new OrbeServer(_config, Identity.LoadOrCreate(_options.DataDirectory), CreateInput(), _displays, _options.Port,
                _options.Simulate ? IPAddress.Loopback : null, // En pruebas solo escucha dentro del PC: así Windows no pregunta por el firewall.
                new MediaWatcher(_options.Simulate ? SimulatedMedia : null), CreateSound(), _options.Simulate ? SimulatedOpen : null);
        }
        catch (SocketException e)
        {
            Log.Error("puerto", e);
            _ = MessageBoxW(0, Texts.PortBusy(_options.Port), "Orbe", 0x10030); // Aviso, delante de lo demás
            _tray.Quit();
            return false;
        }
        _server.Changed += () => _tray.Post(Refresh); // Llega desde los hilos de red.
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
        if (_server is null)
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
                if ((string?)message["id"] is { } id) _server?.Forget(id);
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
        if (_window is null) return;
        var devices = _server is null ? [] : _config.Devices;
        var phones = string.Join('|', devices.Select(d => d.SecretHash));
        string? uri = null;
        if (_server is not null && (newCode || phones != _knownPhones))
        {
            uri = _server.PairingUri();
            if (_options.PairFile is { } file) File.WriteAllText(file, uri);
        }
        _knownPhones = phones;
        _window.Send(new PcState(Texts.Spanish, _server is not null,
            [.. devices.Select(d => new PhoneRow(d.Id, d.Name, _server!.IsConnected(d.Id), d.LastSeen))], uri).ToJson());
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int MessageBoxW(nint owner, string text, string title, uint type);
}
