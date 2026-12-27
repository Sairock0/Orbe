using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;
using Orbe.UI;

namespace Orbe.Platform;

/// <summary>
/// Orbe se instala a sí mismo: el .exe descargado se copia a Archivos de programa y deja allí todo lo que antes se hacía a mano
/// (permiso del firewall, acceso en el menú Inicio, "Aplicaciones instaladas"), con un solo aviso de administrador.
/// </summary>
internal static class Installer
{
    public const string InstallArgument = "--install", SignInArgument = "--sign-in-setup", UninstallArgument = "--uninstall", RemoveArgument = "--uninstall-all";
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Orbe";

    public static string Directory { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Orbe");
    public static string Exe { get; } = Path.Combine(Directory, "Orbe.exe");
    private static string Shortcut => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "Orbe.lnk");

    /// <summary>Este programa es el instalado, no una descarga suelta.</summary>
    public static bool IsInstalledCopy => string.Equals(Environment.ProcessPath, Exe, StringComparison.OrdinalIgnoreCase);
    /// <summary>Ya hay uno instalado: se ofrece actualizarlo.</summary>
    public static bool Exists => File.Exists(Exe);

    // --- Desde la ventana, sin permisos ---

    /// <summary>Pide permiso de administrador e instala. Devuelve false si se rechaza o algo falla.</summary>
    public static Task<bool> RequestInstallAsync(StartupOptions options, bool signIn) => ElevateAsync(InstallArgument, options, signIn);

    /// <summary>Activa o quita lo de escribir la contraseña desde el teléfono en un Orbe ya instalado.</summary>
    public static Task<bool> RequestSignInAsync(StartupOptions options, bool on) => ElevateAsync(SignInArgument, options, on);

    private static async Task<bool> ElevateAsync(string what, StartupOptions options, bool signIn)
    {
        var code = await RunElevatedAsync([what, signIn ? "on" : "off", "--data", options.DataDirectory, "--port", options.Port.ToString(),
            "--user", WindowsIdentity.GetCurrent().User!.Value, "--language", Texts.Spanish ? "es" : "en"]);
        Log.Write($"{what} (contraseña desde el teléfono: {(signIn ? "sí" : "no")}): {code switch { 0 => "hecho", null => "rechazado", _ => $"fallo {code}" }}");
        return code == 0;
    }

    /// <summary>Null si la persona rechaza el aviso de administrador.</summary>
    private static async Task<int?> RunElevatedAsync(IEnumerable<string> arguments)
    {
        try
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            using var process = Process.Start(start);
            if (process is null) return null;
            await process.WaitForExitAsync();
            return process.ExitCode;
        }
        catch (Win32Exception)
        {
            return null;
        }
    }

    /// <summary>"Desinstalar" en la configuración de Windows. Corre como la persona, que es quien tiene el inicio con Windows y los teléfonos.</summary>
    public static int Uninstall(StartupOptions options)
    {
        Texts.Use(new Security.AppConfig(options.DataDirectory).Language);
        if (MessageBoxW(0, Texts.UninstallQuestion, "Orbe", 0x10124) != 6) return 1; // Sí/No, con "No" por defecto y delante de lo demás
        Upgrade.CloseAll(options.DataDirectory);
        if (RunElevatedAsync([RemoveArgument]).GetAwaiter().GetResult() != 0) return 1;
        Autostart.Remove();
        SignIn.SignInAccess.Delete(options.DataDirectory);
        return 0;
    }

    // --- Ya como administrador ---

    /// <returns>0, o en qué paso falló.</returns>
    public static int Install(StartupOptions options, bool signIn)
    {
        var step = 1;
        try
        {
            Texts.Use(options.Language);
            WindowsService.Stop(); // Usa el mismo programa que se va a cambiar.
            step = 2;
            Copy(Environment.ProcessPath!, Exe);
            step = 3;
            if (Firewall.Install(options.Port, Exe) != 0) return step;
            step = 4;
            CreateShortcut(Shortcut, Exe);
            Register();
            step = 5;
            return SetSignIn(options, signIn);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception or TimeoutException or COMException)
        {
            return step;
        }
    }

    public static int SetSignIn(StartupOptions options, bool on)
    {
        try
        {
            Texts.Use(options.Language);
            // El servicio manda en todo el PC: solo puede ser el programa de una carpeta donde nadie más escribe.
            if (options.DataDirectory.Contains('"')) return 6; // Rompería la orden del servicio, que va entre comillas.
            if (on && options.User is { } user && File.Exists(Exe)) WindowsService.Install(Exe, options, new SecurityIdentifier(user).Value);
            else WindowsService.Remove();
            return 0;
        }
        catch (Exception e) when (e is Win32Exception or TimeoutException or ArgumentException or IOException or UnauthorizedAccessException)
        {
            return 6;
        }
    }

    public static int Remove()
    {
        try
        {
            WindowsService.Remove();
            Firewall.Remove(Exe);
            File.Delete(Shortcut);
            Registry.LocalMachine.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);
            // Un programa abierto no puede borrarse: lo hace otro cuando este y el que lo llamó hayan terminado.
            var retry = $"/d /c for /l %i in (1,1,30) do (rd /s /q \"{Directory}\" 2>nul & if not exist \"{Directory}\" exit) & ping -n 2 127.0.0.1 >nul";
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), retry)
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory
            })?.Dispose();
            return 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception or TimeoutException or COMException)
        {
            return 1;
        }
    }

    /// <summary>
    /// Copia el programa aunque el de antes siga abierto: Windows no deja sustituirlo, pero sí cambiarle el nombre.
    /// Se copia el contenido y no el archivo, para no arrastrar la marca de "descargado de Internet".
    /// </summary>
    internal static void Copy(string from, string to)
    {
        if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase)) return;
        var folder = System.IO.Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        foreach (var old in folder.EnumerateFiles("*.viejo")) TryDelete(old.FullName);
        var fresh = to + ".nuevo";
        using (var source = File.OpenRead(from))
        using (var target = File.Create(fresh)) source.CopyTo(target);
        if (File.Exists(to))
        {
            var old = $"{to}.{Guid.NewGuid():N}.viejo";
            File.Move(to, old);
            TryDelete(old);
        }
        File.Move(fresh, to);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Sigue abierto: se quitará en la próxima instalación.
        }
    }

    /// <summary>Para que salga en "Aplicaciones instaladas" y se pueda quitar desde ahí.</summary>
    private static void Register()
    {
        using var key = Registry.LocalMachine.CreateSubKey(UninstallKey);
        key.SetValue("DisplayName", "Orbe");
        key.SetValue("DisplayVersion", Upgrade.Mine.ToString(3));
        key.SetValue("DisplayIcon", Exe);
        key.SetValue("Publisher", "Orbe");
        key.SetValue("URLInfoAbout", UpdateCheck.Home);
        key.SetValue("InstallLocation", Directory);
        key.SetValue("UninstallString", $"\"{Exe}\" {UninstallArgument}");
        key.SetValue("EstimatedSize", (int)(new FileInfo(Exe).Length / 1024), RegistryValueKind.DWord);
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
    }

    internal static void CreateShortcut(string path, string target)
    {
        var link = (IShellLink)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"), throwOnError: true)!)!;
        link.SetPath(target);
        link.SetWorkingDirectory(Path.GetDirectoryName(target)!);
        link.SetDescription(Texts.ShortcutDescription);
        ((IPersistFile)link).Save(path, true);
        Marshal.FinalReleaseComObject(link);
    }

    // Solo se usan tres funciones, pero las de antes tienen que estar para que cada una quede en su sitio.
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLink
    {
        void GetPath(nint file, int size, nint data, uint flags);
        void GetIDList(out nint list);
        void SetIDList(nint list);
        void GetDescription(nint text, int size);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
        void GetWorkingDirectory(nint directory, int size);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string directory);
        void GetArguments(nint arguments, int size);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);
        void GetHotkey(out short key);
        void SetHotkey(short key);
        void GetShowCmd(out int show);
        void SetShowCmd(int show);
        void GetIconLocation(nint path, int size, out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        void Resolve(nint window, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }

    [ComImport, Guid("0000010B-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPersistFile
    {
        void GetClassID(out Guid id);
        [PreserveSig] int IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string file, uint mode);
        void Save([MarshalAs(UnmanagedType.LPWStr)] string file, [MarshalAs(UnmanagedType.Bool)] bool remember);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int MessageBoxW(nint owner, string text, string title, uint type);
}
