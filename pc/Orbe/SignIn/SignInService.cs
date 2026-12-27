using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Orbe.Platform;

namespace Orbe.SignIn;

/// <summary>
/// El servicio de Windows. No escucha en la red ni toca el ratón: solo mira si el PC está esperando la contraseña y, mientras lo
/// esté, tiene abierto <see cref="SignInScreen"/> en la pantalla. Cuando alguien entra, abre el Orbe de siempre sin esperar a que
/// Windows llegue a él, que puede tardar medio minuto.
/// </summary>
internal static class SignInService
{
    private const uint OwnProcess = 0x10, AcceptStop = 0x1, AcceptShutdown = 0x4, AcceptSession = 0x80;
    private const uint AllAccess = 0xF01FF, UnicodeEnvironment = 0x400, NoWindow = 0x08000000;

    // Windows los llama por su cuenta: en campos estáticos para que el recolector no se los lleve.
    private static readonly MainProc Main = Serve;
    private static readonly HandlerProc Handler = Handle;
    private static readonly AutoResetEvent Wake = new(false);
    private static StartupOptions _options = null!;
    private static nint _status;
    private static volatile bool _stop;

    public static int Run(StartupOptions options)
    {
        _options = options;
        var name = Marshal.StringToHGlobalUni(WindowsService.Name);
        // Vuelve cuando el servicio termina. Falla si no lo abrió Windows como servicio.
        return StartServiceCtrlDispatcherW([new() { name = name, main = Marshal.GetFunctionPointerForDelegate(Main) }, default]) ? 0 : 1;
    }

    private static void Serve(uint count, nint arguments)
    {
        _status = RegisterServiceCtrlHandlerExW(WindowsService.Name, Handler, 0);
        SignInScreen.OpenLog(_options);
        Report(4);
        Log.Write($"Servicio {Upgrade.Mine.ToString(3)} en marcha");
        var watch = new SessionWatch();
        using var screen = new Child();
        try
        {
            while (!_stop)
            {
                try
                {
                    Step(watch, screen);
                }
                catch (Exception e)
                {
                    Log.Error("servicio", e);
                }
                // Windows avisa de los cambios de sesión; lo demás es por si el proceso de la pantalla se cerró, o si faltó un aviso.
                Wake.WaitOne(watch.Waiting ? 1000 : 5000);
            }
        }
        finally
        {
            screen.Close();
            Report(1);
        }
    }

    private static uint Handle(uint control, uint type, nint data, nint context)
    {
        if (control is 1 or 5) // Parar, o Windows se apaga
        {
            Report(3);
            _stop = true;
        }
        if (control is 1 or 5 or 14) Wake.Set(); // 14: cambió la sesión
        return 0;
    }

    private static void Step(SessionWatch watch, Child screen)
    {
        if (WindowsSession.Console is not { } session) return;
        var (open, fresh, welcome) = watch.Look(session, WindowsSession.Look(session));
        if (!open) screen.CloseSoon(); // Se cierra solo al ver que ya entró alguien; esto es por si no lo hiciera.
        else if (screen.Alive) screen.Keep();
        else screen.Start(session, $"{SignInScreen.Argument} {Common}{(fresh ? $" {SignInScreen.FreshArgument}" : "")}");
        if (welcome) Welcome(session);
    }

    private static string Common => $"--data \"{_options.DataDirectory}\" --port {_options.Port}";

    /// <summary>Abre el Orbe de siempre con los permisos de quien acaba de entrar, si es su dueño. Él mismo decide si debía abrirse al iniciar.</summary>
    private static void Welcome(uint session)
    {
        if (!WTSQueryUserToken(session, out var token)) return;
        nint environment = 0;
        try
        {
            using (var who = new WindowsIdentity(token))
                if (who.User?.Value != _options.User) return;
            if (!CreateEnvironmentBlock(out environment, token, false)) throw new Win32Exception();
            CloseHandle(Launch(token, $"--minimized {StartupOptions.AutostartArgument}", "winsta0\\default", environment));
            Log.Write("Entró su dueño: se abre Orbe");
        }
        finally
        {
            if (environment != 0) DestroyEnvironmentBlock(environment);
            CloseHandle(token);
        }
    }

    private static nint Launch(nint token, string arguments, string desktop, nint environment)
    {
        var start = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFO>(), lpDesktop = desktop };
        var folder = Path.GetDirectoryName(Environment.ProcessPath)!;
        if (!CreateProcessAsUserW(token, Environment.ProcessPath!, new System.Text.StringBuilder($"\"{Environment.ProcessPath}\" {arguments}"), 0, 0, false,
                UnicodeEnvironment | NoWindow, environment, folder, ref start, out var process)) throw new Win32Exception();
        CloseHandle(process.thread);
        return process.process;
    }

    private static void Report(uint state)
    {
        var status = new Status { type = OwnProcess, state = state, accepts = state == 4 ? AcceptStop | AcceptShutdown | AcceptSession : 0, hint = state == 3 ? 5000u : 0 };
        SetServiceStatus(_status, ref status);
    }

    /// <summary>El proceso de la pantalla. Si el servicio muere, Windows se lo lleva también.</summary>
    private sealed class Child : IDisposable
    {
        private readonly nint _job = CreateJobObjectW(0, null);
        private nint _process;
        private long _started, _closeAt;

        public Child()
        {
            var limits = new JobLimits { flags = 0x2000 }; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
            SetInformationJobObject(_job, 9, ref limits, Marshal.SizeOf<JobLimits>());
        }

        public bool Alive
        {
            get
            {
                if (_process == 0) return false;
                if (WaitForSingleObject(_process, 0) != 0) return true;
                CloseHandle(_process);
                _process = 0;
                return false;
            }
        }

        public void Start(uint session, string arguments)
        {
            // Si se cerrara nada más abrirse, no se insiste sin parar.
            if (_started != 0 && Environment.TickCount64 - _started < 2000) return;
            (_started, _closeAt) = (Environment.TickCount64, 0);
            if (!OpenProcessToken(GetCurrentProcess(), AllAccess, out var mine)) throw new Win32Exception();
            nint token = 0;
            try
            {
                // Los mismos permisos que el servicio, pero en la sesión que se ve: los servicios viven en una sin pantalla.
                if (!DuplicateTokenEx(mine, AllAccess, 0, 2, 1, out token) || !SetTokenInformation(token, 12, ref session, 4)) throw new Win32Exception();
                _process = Launch(token, arguments, "winsta0\\winlogon", 0); // Hereda del servicio dónde están sus bibliotecas.
                AssignProcessToJobObject(_job, _process);
            }
            finally
            {
                if (token != 0) CloseHandle(token);
                CloseHandle(mine);
            }
        }

        /// <summary>Vuelve a hacer falta: Windows, al arrancar, a veces entra y bloquea enseguida él solo.</summary>
        public void Keep() => _closeAt = 0;

        public void CloseSoon()
        {
            if (!Alive) return;
            if (_closeAt == 0) _closeAt = Environment.TickCount64 + 4000;
            else if (Environment.TickCount64 > _closeAt) Close();
        }

        public void Close()
        {
            if (Alive) TerminateProcess(_process, 0);
        }

        public void Dispose()
        {
            Close();
            CloseHandle(_job);
        }
    }

    private delegate void MainProc(uint count, nint arguments);
    private delegate uint HandlerProc(uint control, uint type, nint data, nint context);

    [StructLayout(LayoutKind.Sequential)] private struct TableEntry { public nint name, main; }
    [StructLayout(LayoutKind.Sequential)] private struct Status { public uint type, state, accepts, exit, specific, check, hint; }
    [StructLayout(LayoutKind.Sequential)] private struct PROCESS_INFORMATION { public nint process, thread; public uint processId, threadId; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFO
    {
        public int cb;
        public string? lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public nint lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    // JOBOBJECT_EXTENDED_LIMIT_INFORMATION: solo se usan las banderas; lo demás es sitio.
    [StructLayout(LayoutKind.Explicit, Size = 144)] private struct JobLimits { [FieldOffset(16)] public uint flags; }

    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool StartServiceCtrlDispatcherW([In] TableEntry[] table);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] private static extern nint RegisterServiceCtrlHandlerExW(string name, HandlerProc handler, nint context);
    [DllImport("advapi32.dll")] private static extern bool SetServiceStatus(nint service, ref Status status);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(nint process, uint access, out nint token);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool DuplicateTokenEx(nint token, uint access, nint attributes, int level, int type, out nint copy);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool SetTokenInformation(nint token, int kind, ref uint value, int size);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessAsUserW(nint token, string application, System.Text.StringBuilder command, nint processAttributes, nint threadAttributes, bool inherit, uint flags,
        nint environment, string directory, ref STARTUPINFO start, out PROCESS_INFORMATION process);
    [DllImport("wtsapi32.dll", SetLastError = true)] private static extern bool WTSQueryUserToken(uint session, out nint token);
    [DllImport("userenv.dll", SetLastError = true)] private static extern bool CreateEnvironmentBlock(out nint environment, nint token, bool inherit);
    [DllImport("userenv.dll")] private static extern bool DestroyEnvironmentBlock(nint environment);
    [DllImport("kernel32.dll")] private static extern nint GetCurrentProcess();
    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(nint handle, uint ms);
    [DllImport("kernel32.dll")] private static extern bool TerminateProcess(nint process, uint code);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint CreateJobObjectW(nint attributes, string? name);
    [DllImport("kernel32.dll")] private static extern bool SetInformationJobObject(nint job, int kind, ref JobLimits limits, int size);
    [DllImport("kernel32.dll")] private static extern bool AssignProcessToJobObject(nint job, nint process);
}

/// <summary>Sigue lo que pasa con la sesión, separado de Windows para poder probarlo.</summary>
internal sealed class SessionWatch
{
    private uint? _session, _welcomed;
    private bool _fresh;

    /// <summary>El PC está pidiendo la contraseña.</summary>
    public bool Waiting { get; private set; }

    /// <returns>Si hay que atender al teléfono en la pantalla de inicio; si es un arranque reciente; y si acaba de entrar alguien.</returns>
    public (bool Open, bool Fresh, bool Welcome) Look(uint session, SessionState state)
    {
        var first = _session is null;
        if (_session != session)
        {
            _session = session;
            _fresh = true; // Arrancar el PC, también con el "inicio rápido", o cerrar la sesión crean una nueva.
            // Al instalar el servicio la persona ya está dentro, y su Orbe ya está abierto.
            if (first && state is SessionState.Open or SessionState.Locked) (_welcomed, _fresh) = (session, state == SessionState.Locked);
        }
        Waiting = state is SessionState.SignedOut or SessionState.Locked;
        if (state != SessionState.Open) return (Waiting, _fresh, false);
        _fresh = false; // A partir de aquí bloquear el PC no enciende los monitores: puede que se apagaran a propósito.
        if (_welcomed == session) return (false, false, false);
        _welcomed = session;
        return (false, false, true);
    }
}
