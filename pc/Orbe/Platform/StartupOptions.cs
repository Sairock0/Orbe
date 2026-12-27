namespace Orbe.Platform;

/// <summary>Opciones de arranque. Las de prueba no tocan la configuración real.</summary>
public sealed record StartupOptions(string DataDirectory, int Port, bool Minimized, bool SkipFirewall, bool Simulate, string? PairFile)
{
    public const string AutostartArgument = "--autostart";
    private const string PanelArgument = "--install-panel";

    /// <summary>Lo abre el servicio al entrar en Windows: solo sigue si la persona quiere que Orbe se abra al iniciar.</summary>
    public bool Autostart { get; init; }
    /// <summary>Proceso que tiene que terminar antes de empezar: el Orbe que acaba de instalar a este, o el que pidió desinstalarlo.</summary>
    public int? After { get; init; }
    /// <summary>Identificador de Windows de la cuenta a la que pertenece Orbe.</summary>
    public string? User { get; init; }
    /// <summary>Idioma elegido, para el proceso con permisos, que no lee la configuración.</summary>
    public string? Language { get; init; }
    /// <summary>Enseñar el panel de instalar aunque sea una prueba.</summary>
    public bool ForceInstallPanel { get; init; }

    /// <summary>Versión nueva de mentira, para ver el aviso sin publicar nada.</summary>
    public string? PretendLatest { get; init; }

    /// <summary>Un .exe suelto con los datos de verdad: se puede instalar.</summary>
    public bool CanInstall => ForceInstallPanel || IsReal && !Installer.IsInstalledCopy;

    private static string RealData => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Orbe");

    /// <summary>Es el Orbe de verdad, no uno de pruebas con sus datos en otra carpeta: solo ese toca el inicio con Windows.</summary>
    public bool IsReal => !Simulate && DataDirectory.Equals(RealData, StringComparison.OrdinalIgnoreCase);

    /// <summary>Argumentos para abrir la ventana de este mismo programa en otro proceso.</summary>
    internal IEnumerable<string> ForWindow() =>
        [UI.WindowProcess.Argument, "--data", DataDirectory, "--port", Port.ToString(), .. PairFile is null ? Array.Empty<string>() : ["--pair-file", PairFile],
            .. ForceInstallPanel ? [PanelArgument] : Array.Empty<string>()];

    public static StartupOptions Parse(string[] args)
    {
        string? Value(string name)
        {
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        var data = Value("--data") ?? RealData;
        var port = int.TryParse(Value("--port"), out var p) && p is > 0 and < 65536 ? p : Net.OrbeServer.DefaultPort;
        StartupOptions With(StartupOptions options) => options with
        {
            Autostart = args.Contains(AutostartArgument), User = Value("--user"), Language = Value("--language"),
            After = int.TryParse(Value("--after"), out var pid) ? pid : null
        };
#if DEBUG
        // Solo en compilaciones de desarrollo: anotar en vez de mover el ratón, y dejar el enlace del QR en un archivo.
        return With(new(Path.GetFullPath(data), port, args.Contains("--minimized"), args.Contains("--no-firewall"), args.Contains("--simulate"), Value("--pair-file"))
        {
            ForceInstallPanel = args.Contains(PanelArgument), PretendLatest = Value("--pretend-latest")
        });
#else
        return With(new(Path.GetFullPath(data), port, args.Contains("--minimized"), args.Contains("--no-firewall"), false, null));
#endif
    }
}
