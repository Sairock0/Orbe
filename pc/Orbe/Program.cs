using System.Runtime.CompilerServices;
using Orbe.Platform;
using Orbe.UI;

namespace Orbe;

/// <summary>El mismo .exe hace tres papeles: el programa en segundo plano, su ventana y dar el permiso del firewall.</summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is [Firewall.InstallArgument, var portText]) return int.TryParse(portText, out var port) ? Firewall.Install(port) : 1;
        var options = StartupOptions.Parse(args);
        return args.Contains(WindowProcess.Argument) ? RunWindow(options) : Background.Run(options);
    }

    // Aparte de Main para que el programa en segundo plano no llegue a cargar WPF.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunWindow(StartupOptions options)
    {
        var app = new App { Options = options };
        app.InitializeComponent();
        return app.Run();
    }
}
