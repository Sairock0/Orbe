using System.Net;
using System.Net.Sockets;
using Orbe.Input;
using Orbe.Net;
using Orbe.Platform;
using Orbe.Security;

namespace Orbe.SignIn;

/// <summary>
/// El proceso que atiende al teléfono mientras Windows pide la contraseña. Lo abre <see cref="SignInService"/> y se cierra solo en
/// cuanto alguien entra; entonces sigue el Orbe de siempre, con el mismo puerto y la misma identidad. Aquí solo hay ratón, teclado,
/// pantallas y apagar: ni archivos, ni emparejar teléfonos.
/// </summary>
internal static class SignInScreen
{
    /// <summary><see cref="FreshArgument"/>: el PC acaba de arrancar, y sus monitores pueden seguir apagados.</summary>
    public const string Argument = "--sign-in", FreshArgument = "--fresh";

    public static int Run(StartupOptions options, bool fresh)
    {
        var session = WindowsSession.Mine;
        ISignInScreen screen = new WindowsSignInScreen(session);
        Func<bool> waiting = () => screen.Waiting && WindowsSession.Console == session;
#if DEBUG
        if (options.Simulate)
        {
            // En pruebas el PC está "bloqueado" hasta que aparece este archivo.
            var opened = Path.Combine(options.DataDirectory, "abierto");
            screen = new SimulatedScreen(() => !File.Exists(opened));
            waiting = () => screen.Waiting;
        }
#endif
        if (!options.Simulate)
        {
            if (!System.Security.Principal.WindowsIdentity.GetCurrent().IsSystem) return 1;
            InputDesktop.Follow = true;
        }
        OpenLog(options);
        AppDomain.CurrentDomain.UnhandledException += (_, a) => { if (a.ExceptionObject is Exception x) Log.Error("fatal", x); };
        TaskScheduler.UnobservedTaskException += (_, a) => a.SetObserved();

        while (waiting())
        {
            using var server = Open(options, screen, fresh);
            if (server is null)
            {
                Thread.Sleep(250); // Aún no hay teléfonos, o el Orbe de siempre está soltando el puerto.
                continue;
            }
            Log.Write($"Esperando la contraseña: se atiende al teléfono en el puerto {server.Port}");
            for (var looked = Environment.TickCount64; waiting(); Thread.Sleep(150))
            {
                if (Environment.TickCount64 - looked < 3000) continue;
                looked = Environment.TickCount64;
                (server.Displays as DisplayMap)?.RefreshIfChanged(); // Sin ventana propia, Windows no avisa.
            }
        }
        Log.Write("Ya no hace falta");
        return 0;
    }

    /// <summary>El registro va junto al programa: el sistema no debe escribir en carpetas donde la persona manda.</summary>
    public static void OpenLog(StartupOptions options) =>
        Log.Open(options.Simulate ? options.DataDirectory : Path.GetDirectoryName(Environment.ProcessPath)!, "registro-inicio");

    private static OrbeServer? Open(StartupOptions options, ISignInScreen screen, bool fresh)
    {
        if (SignInAccess.Read(options.DataDirectory) is not { } access) return null;
        var displays = new DisplayMap();
        IInputSink input = new WindowsInput(displays) { RealKeys = true };
#if DEBUG
        if (options.Simulate) input = new LogInput(Path.Combine(options.DataDirectory, "entrada.log"), displays);
#endif
        var identity = Identity.Open(access.Pfx);
        try
        {
            var server = new OrbeServer(new AppConfig(access.PcId, access.Devices), identity, input, displays, options.Port,
                options.Simulate ? IPAddress.Loopback : null, signIn: new PasswordTyper(screen, input));
            if (fresh && !options.Simulate) server.FirstPhone += () => Task.Run(() => LightUp(input, displays));
            server.Start();
            return server;
        }
        catch (SocketException)
        {
            identity.Dispose(); // Se vuelve a intentar enseguida: sin esto, cada vez quedaría una clave abierta.
            return null;
        }
    }

    /// <summary>Al encender el PC desde el teléfono, un monitor que se apagó por orden de Orbe o con su botón puede seguir apagado.</summary>
    private static void LightUp(IInputSink input, IDisplayMap displays)
    {
        try
        {
            input.Awaken();
            foreach (var display in displays.All) displays.Power(display.Id, on: true); // Al que ya está encendido no le hace nada.
        }
        catch (Exception e)
        {
            Log.Error("pantallas", e);
        }
    }

#if DEBUG
    private sealed class SimulatedScreen(Func<bool> waiting) : ISignInScreen
    {
        public bool Waiting => waiting();
        public bool Secure => true;
        public bool? PasswordFocused => true;
    }
#endif
}
