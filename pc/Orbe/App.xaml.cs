using System.Text.Json.Nodes;
using System.Windows;
using Orbe.Platform;
using Orbe.UI;

namespace Orbe;

/// <summary>
/// El proceso de la ventana. No sabe nada de teléfonos ni de red: pinta lo que le cuenta el programa en segundo plano
/// y le devuelve lo que se pulsa. Ver <see cref="WindowProcess"/>.
/// </summary>
public partial class App : Application
{
    private readonly StreamWriter _out = new(Console.OpenStandardOutput(), WindowProcess.Utf8) { AutoFlush = true };
    private MainWindow? _window;

    internal StartupOptions Options { get; init; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Log.Open(Options.DataDirectory);
        DispatcherUnhandledException += (_, a) => Log.Error("ventana", a.Exception);
        new Thread(Listen) { IsBackground = true, Name = "Orbe mensajes" }.Start();
    }

    internal void Send(string type, string? id = null)
    {
        try
        {
            _out.WriteLine(new JsonObject { ["t"] = type, ["id"] = id }.ToJsonString());
        }
        catch (IOException)
        {
            Shutdown(); // El programa ya no está.
        }
    }

    private void Listen()
    {
        try
        {
            using var input = new StreamReader(Console.OpenStandardInput(), WindowProcess.Utf8);
            while (input.ReadLine() is { } line)
                if (WindowProcess.Parse(line) is { } message) Dispatcher.BeginInvoke(() => Handle(message));
        }
        catch (IOException)
        {
        }
        Dispatcher.BeginInvoke(() => Shutdown()); // Se cerró el programa: la ventana se va con él.
    }

    private void Handle(JsonObject message)
    {
        switch ((string?)message["t"])
        {
            case "state":
                var state = PcState.From(message);
                Texts.Use(state.Spanish ? "es" : "en");
                if (_window is null) Open(state);
                else _window.Apply(state);
                break;
            case "show":
                Show();
                break;
        }
    }

    private void Open(PcState state)
    {
        // En pruebas automáticas la ventana no roba el foco.
        _window = new MainWindow(this, Options) { ShowActivated = Options.PairFile is null };
        _window.Closed += (_, _) => Shutdown();
        _window.Apply(state);
        _window.Show();
        Show();
    }

    private void Show()
    {
        if (_window is null) return;
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        if (_window.ShowActivated) _window.Activate();
    }
}
