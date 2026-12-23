namespace Orbe.Platform;

/// <summary>Opciones de arranque. Las de prueba no tocan la configuración real.</summary>
public sealed record StartupOptions(string DataDirectory, int Port, bool Minimized, bool SkipFirewall, bool Simulate, string? PairFile)
{
    private static string RealData => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Orbe");

    /// <summary>Es el Orbe de verdad, no uno de pruebas con sus datos en otra carpeta: solo ese toca el inicio con Windows.</summary>
    public bool IsReal => !Simulate && DataDirectory.Equals(RealData, StringComparison.OrdinalIgnoreCase);

    /// <summary>Argumentos para abrir la ventana de este mismo programa en otro proceso.</summary>
    internal IEnumerable<string> ForWindow() =>
        [UI.WindowProcess.Argument, "--data", DataDirectory, "--port", Port.ToString(), .. PairFile is null ? Array.Empty<string>() : ["--pair-file", PairFile]];

    public static StartupOptions Parse(string[] args)
    {
        string? Value(string name)
        {
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        var data = Value("--data") ?? RealData;
        var port = int.TryParse(Value("--port"), out var p) && p is > 0 and < 65536 ? p : Net.OrbeServer.DefaultPort;
#if DEBUG
        // Solo en compilaciones de desarrollo: anotar en vez de mover el ratón, y dejar el enlace del QR en un archivo.
        return new(Path.GetFullPath(data), port, args.Contains("--minimized"), args.Contains("--no-firewall"), args.Contains("--simulate"), Value("--pair-file"));
#else
        return new(Path.GetFullPath(data), port, args.Contains("--minimized"), args.Contains("--no-firewall"), false, null);
#endif
    }
}
