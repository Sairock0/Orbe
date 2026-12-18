using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using Orbe.Input;
using Orbe.Media;
using Orbe.Net;
using Orbe.Platform;
using Orbe.Security;
using Orbe.UI;
using Forms = System.Windows.Forms;

namespace Orbe;

public partial class App : Application
{
    private Mutex? _single;
    private EventWaitHandle? _showSignal;
    private AppConfig _config = null!;
    private DisplayMap? _displays;
    private OrbeServer? _server;
    private Forms.NotifyIcon? _tray;
    private MainWindow? _window;
    private CursorHighlight? _highlight;
    private StartupOptions _options = null!;
    private bool _trayHintShown;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is [Firewall.InstallArgument, var portText])
        {
            Environment.Exit(int.TryParse(portText, out var port) ? Firewall.Install(port) : 1);
        }

        _options = StartupOptions.Parse(e.Args);
        var instance = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(_options.DataDirectory.ToUpperInvariant())))[..16];
        _single = new Mutex(true, $@"Local\Orbe.{instance}", out var first);
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\Orbe.{instance}.Show");
        if (!first)
        {
            _showSignal.Set();
            Shutdown();
            return;
        }
        ThreadPool.RegisterWaitForSingleObject(_showSignal, (_, _) => Dispatcher.BeginInvoke(ShowWindow), null, Timeout.Infinite, false);

        Log.Open(_options.DataDirectory);
        DispatcherUnhandledException += (_, a) => Log.Error("ventana", a.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, a) => { if (a.ExceptionObject is Exception x) Log.Error("fatal", x); };
        TaskScheduler.UnobservedTaskException += (_, a) =>
        {
            Log.Error("tarea", a.Exception.InnerException ?? a.Exception);
            a.SetObserved();
        };
        var allowed = _options.SkipFirewall || Firewall.IsAllowed(_options.Port);
        Log.Write($"Orbe {typeof(App).Assembly.GetName().Version?.ToString(3)} arranca. Permiso del firewall: {(allowed ? "sí" : "no")}");

        _config = new AppConfig(_options.DataDirectory);
        Texts.Use(_config.Language);
        _displays = new DisplayMap();
        CreateTray();
        if (allowed) StartServer();
        if (!_options.Minimized || _server is null) ShowWindow();
    }

    /// <summary>Empieza a escuchar. Se llama al arrancar o al conceder el permiso del firewall.</summary>
    internal OrbeServer? StartServer()
    {
        if (_server is not null) return _server;
        try
        {
            _server = new OrbeServer(_config, Identity.LoadOrCreate(_options.DataDirectory), CreateInput(), _displays!, _options.Port,
                _options.Simulate ? IPAddress.Loopback : null, // En pruebas solo escucha dentro del PC: así Windows no pregunta por el firewall.
                new MediaWatcher(_options.Simulate ? SimulatedVolume : null));
        }
        catch (SocketException e)
        {
            Log.Error("puerto", e);
            MessageBox.Show(Texts.PortBusy(_options.Port), "Orbe", MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown();
            return null;
        }
        _server.Changed += () => Dispatcher.BeginInvoke(() =>
        {
            _tray!.Text = Texts.Tooltip(_server.ConnectedCount);
            _window?.Refresh();
        });
        _server.Start();
        Log.Write($"Escuchando en el puerto {_server.Port}: {string.Join(", ", OrbeServer.LocalAddresses())}");
        return _server;
    }

    // En pruebas el volumen de los programas se anota en vez de cambiarlo.
    private void SimulatedVolume(string action) =>
        File.AppendAllText(Path.Combine(_options.DataDirectory, "entrada.log"), $"{DateTime.Now:HH:mm:ss.fff} appvolume {action}\n");

    private IInputSink CreateInput()
    {
#if DEBUG
        if (_options.Simulate) return new LogInput(Path.Combine(_options.DataDirectory, "entrada.log"), _displays!);
#endif
        var input = new WindowsInput(_displays!);
        input.Jumped += (x, y, display) => Dispatcher.BeginInvoke(() => (_highlight ??= new CursorHighlight()).Play(x, y, display.Scale));
        return input;
    }

    private void CreateTray()
    {
        using var icon = GetResourceStream(new Uri("pack://application:,,,/Assets/orbe.ico")).Stream;
        _tray = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(icon, Forms.SystemInformation.SmallIconSize),
            Text = Texts.Tooltip(0), ContextMenuStrip = CreateMenu(), Visible = true
        };
        _tray.MouseClick += (_, a) => { if (a.Button == Forms.MouseButtons.Left) ShowWindow(); };
    }

    private Forms.ContextMenuStrip CreateMenu()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(Texts.Open, null, (_, _) => ShowWindow());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(Texts.Exit, null, (_, _) => Shutdown());
        return menu;
    }

    internal void SwitchLanguage()
    {
        _config.Language = Texts.Spanish ? "en" : "es";
        Texts.Use(_config.Language);
        _tray!.ContextMenuStrip = CreateMenu();
        _tray.Text = Texts.Tooltip(_server?.ConnectedCount ?? 0);
        _window?.ApplyTexts();
    }

    private void ShowWindow()
    {
        if (_window is null)
        {
            // En pruebas automáticas la ventana no roba el foco.
            _window = new MainWindow(this, _server, _options) { ShowActivated = _options.PairFile is null };
            _window.Closed += (_, _) =>
            {
                _window = null;
                if (_server is null)
                {
                    Shutdown(); // Sin permiso no hace nada: mejor cerrarse que quedarse oculto.
                    return;
                }
                if (_trayHintShown) return;
                _trayHintShown = true;
                _tray?.ShowBalloonTip(4000, "Orbe", Texts.Running, Forms.ToolTipIcon.None);
            };
            _window.Show();
        }
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        if (_window.ShowActivated) _window.Activate();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _server?.Dispose();
        _displays?.Dispose();
        _tray?.Dispose();
        base.OnExit(e);
    }
}
