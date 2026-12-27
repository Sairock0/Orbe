using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Orbe.Platform;

/// <summary>
/// Alta, baja y consulta del servicio de Windows que atiende al teléfono en la pantalla de la contraseña
/// (lo que hace está en <see cref="SignIn.SignInService"/>). Dar de alta o de baja exige ser administrador.
/// </summary>
internal static class WindowsService
{
    public const string Name = "Orbe", Argument = "--service";
    private const uint Connect = 0x1, CreateService = 0x2, QueryConfig = 0x1, ChangeConfig = 0x2, QueryStatus = 0x4, StartRight = 0x10, StopRight = 0x20, Delete = 0x10000;
    private const uint OwnProcess = 0x10, AutoStart = 2, NormalError = 1;
    private const int Stopped = 1, Running = 4;

    /// <summary>Con qué opciones está dado de alta, o null si no lo está. Lo puede preguntar cualquiera.</summary>
    public static StartupOptions? Installed => Use<StartupOptions?>(Connect, QueryConfig, null, service =>
    {
        QueryServiceConfigW(service, 0, 0, out var size);
        if (size <= 0) return null;
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            // QUERY_SERVICE_CONFIG: tres números y, alineada, la orden con la que se abre.
            return QueryServiceConfigW(service, buffer, size, out _) && Marshal.PtrToStringUni(Marshal.ReadIntPtr(buffer, 16)) is { } line
                ? StartupOptions.Parse(Upgrade.Split(line)) : null;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    });

    /// <summary>Está instalado para estos datos: en un PC con varias cuentas, el servicio atiende a los teléfonos de una sola.</summary>
    public static bool IsFor(StartupOptions options) =>
        Installed is { } it && it.Port == options.Port && it.DataDirectory.Equals(options.DataDirectory, StringComparison.OrdinalIgnoreCase);

    /// <summary>Además, está en marcha.</summary>
    public static bool Serves(StartupOptions options) => IsFor(options) && Use(Connect, QueryStatus, false, service => State(service) == Running);

    /// <summary>La orden que guarda Windows. Va entre comillas: sin ellas, "C:\Program" sería otro programa.</summary>
    internal static string CommandLine(string exe, string dataDirectory, int port, string user) =>
        $"\"{exe}\" {Argument} --data \"{dataDirectory.TrimEnd('\\')}\" --port {port} --user {user}";

    /// <summary>Da de alta el servicio, o lo pone al día, y lo arranca.</summary>
    public static void Install(string exe, StartupOptions options, string user)
    {
        var command = CommandLine(exe, options.DataDirectory, options.Port, user);
        var manager = OpenSCManagerW(null, null, Connect | CreateService);
        if (manager == 0) throw new Win32Exception();
        try
        {
            const uint rights = ChangeConfig | QueryStatus | StartRight | StopRight;
            var service = OpenServiceW(manager, Name, rights);
            if (service == 0) service = CreateServiceW(manager, Name, Title, rights, OwnProcess, AutoStart, NormalError, command, null, 0, null, null, null);
            else if (!ChangeServiceConfigW(service, OwnProcess, AutoStart, NormalError, command, null, 0, null, null, null, Title)) throw new Win32Exception();
            if (service == 0) throw new Win32Exception();
            try
            {
                Describe(service);
                // Un .exe único deja sus bibliotecas en la carpeta temporal antes de arrancar. Las de este tienen que estar donde solo
                // escribe un administrador: quien pudiera cambiarlas mandaría en todo el PC.
                using (var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{Name}", writable: true))
                    key!.SetValue("Environment", new[] { $"DOTNET_BUNDLE_EXTRACT_BASE_DIR={Path.Combine(Path.GetDirectoryName(exe)!, "lib")}" }, RegistryValueKind.MultiString);
                Stop(service);
                if (!StartServiceW(service, 0, 0)) throw new Win32Exception();
            }
            finally
            {
                CloseServiceHandle(service);
            }
        }
        finally
        {
            CloseServiceHandle(manager);
        }
    }

    /// <summary>Lo para si está en marcha, para poder cambiar su programa.</summary>
    public static void Stop() => Use(Connect, QueryStatus | StopRight, false, service => { Stop(service); return true; });

    /// <summary>Lo para y lo da de baja. No pasa nada si no estaba.</summary>
    public static void Remove() => Use(Connect, QueryStatus | StopRight | Delete, false, service =>
    {
        Stop(service);
        return DeleteService(service) ? true : throw new Win32Exception();
    });

    private static string Title => UI.Texts.ServiceTitle;

    private static void Describe(nint service)
    {
        var text = Marshal.StringToHGlobalUni(UI.Texts.ServiceDescription);
        var actions = Marshal.AllocHGlobal(16);
        try
        {
            ChangeServiceConfig2W(service, 1, ref text); // SERVICE_CONFIG_DESCRIPTION
            // Si se cierra por un fallo, Windows lo vuelve a abrir a los 5 segundos, dos veces al día como mucho.
            foreach (var (at, value) in new[] { (0, 1), (4, 5000), (8, 1), (12, 5000) }) Marshal.WriteInt32(actions, at, value);
            var failure = new FailureActions { reset = 86400, count = 2, actions = actions };
            ChangeServiceConfig2W(service, 2, ref failure);
        }
        finally
        {
            Marshal.FreeHGlobal(text);
            Marshal.FreeHGlobal(actions);
        }
    }

    private static void Stop(nint service)
    {
        if (State(service) == Stopped) return;
        ControlService(service, 1, out _);
        for (var wait = Stopwatch.StartNew(); State(service) != Stopped;)
        {
            if (wait.Elapsed > TimeSpan.FromSeconds(10)) throw new TimeoutException();
            Thread.Sleep(100);
        }
    }

    private static int State(nint service) => QueryServiceStatus(service, out var status) ? status.state : 0;

    private static T Use<T>(uint managerRights, uint rights, T missing, Func<nint, T> what)
    {
        var manager = OpenSCManagerW(null, null, managerRights);
        if (manager == 0) return missing;
        try
        {
            var service = OpenServiceW(manager, Name, rights);
            if (service == 0) return missing;
            try
            {
                return what(service);
            }
            finally
            {
                CloseServiceHandle(service);
            }
        }
        finally
        {
            CloseServiceHandle(manager);
        }
    }

    [StructLayout(LayoutKind.Sequential)] private struct Status { public uint type; public int state; public uint accepts, exit, specific, check, hint; }
    [StructLayout(LayoutKind.Sequential)] private struct FailureActions { public uint reset; public nint message, command; public uint count; public nint actions; }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint OpenSCManagerW(string? machine, string? database, uint access);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint OpenServiceW(nint manager, string name, uint access);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateServiceW(nint manager, string name, string title, uint access, uint type, uint start, uint error, string path, string? group, nint tag, string? depends, string? account, string? password);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool ChangeServiceConfigW(nint service, uint type, uint start, uint error, string path, string? group, nint tag, string? depends, string? account, string? password, string title);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] private static extern bool ChangeServiceConfig2W(nint service, uint level, ref nint text);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] private static extern bool ChangeServiceConfig2W(nint service, uint level, ref FailureActions actions);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryServiceConfigW(nint service, nint config, int size, out int needed);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool StartServiceW(nint service, uint count, nint arguments);
    [DllImport("advapi32.dll")] private static extern bool ControlService(nint service, uint control, out Status status);
    [DllImport("advapi32.dll")] private static extern bool QueryServiceStatus(nint service, out Status status);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool DeleteService(nint service);
    [DllImport("advapi32.dll")] private static extern bool CloseServiceHandle(nint handle);
}
