using System.Runtime.CompilerServices;
using Orbe.Files;
using Orbe.Platform;
using Orbe.SignIn;
using Orbe.UI;
using Orbe.View;

namespace Orbe;

/// <summary>El mismo .exe hace todos los papeles: el programa en segundo plano, su ventana, instalarse, el servicio, abrir un archivo…</summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is [Firewall.InstallArgument, var portText]) return int.TryParse(portText, out var port) ? Firewall.Install(port) : 1;
        if (args is [FileOpener.Argument, var file]) return FileOpener.Run(file);
        var options = StartupOptions.Parse(args);
        if (options.After is { } before) Upgrade.WaitFor(before, 15);
        switch (args.FirstOrDefault())
        {
            case Installer.InstallArgument: return Installer.Install(options, On(args));
            case Installer.SignInArgument: return Installer.SetSignIn(options, On(args));
            case Installer.UninstallArgument: return Installer.Uninstall(options);
            case Installer.RemoveArgument: return Installer.Remove();
            case WindowsService.Argument: return SignInService.Run(options);
            case SignInScreen.Argument: return SignInScreen.Run(options, args.Contains(SignInScreen.FreshArgument));
            case UpdateCheck.Argument: return UpdateCheck.Run();
            case ScreenStreamer.Argument: return ScreenStreamer.Run(args);
        }
        return args.Contains(WindowProcess.Argument) ? RunWindow(options) : Background.Run(options);
    }

    private static bool On(string[] args) => args.Length > 1 && args[1] == "on";

    // Aparte de Main para que el programa en segundo plano no llegue a cargar WPF.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunWindow(StartupOptions options)
    {
        var app = new App { Options = options };
        app.InitializeComponent();
        return app.Run();
    }
}
