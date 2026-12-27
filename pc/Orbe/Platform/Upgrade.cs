using System.Diagnostics;
using System.Runtime.InteropServices;
using Orbe.UI;

namespace Orbe.Platform;

/// <summary>
/// Abrir una versión nueva con la vieja en marcha: la vieja se cierra y la nueva ocupa su sitio. Cada versión es un .exe con
/// otro nombre; antes solo aparecía la ventana de la que ya estaba abierta y parecía que no había cambiado nada.
/// </summary>
internal static class Upgrade
{
    private const uint WmClose = 0x0010, QueryLimited = 0x1000;
    private const int CommandLineInformation = 60;

    /// <summary>Se queda con el sitio de una versión anterior que use los mismos datos. False: la que está abierta no es anterior.</summary>
    public static bool TakeOver(Mutex single, string dataDirectory)
    {
        var closing = false;
        for (nint window = 0; (window = FindWindowExW(0, window, TrayIcon.ClassName, null)) != 0;)
        {
            GetWindowThreadProcessId(window, out var pid);
            if (pid == Environment.ProcessId || Look(pid) is not { } other) continue;
            // Puede haber otro Orbe con otra carpeta de datos: ese no estorba.
            if (!other.Options.DataDirectory.Equals(dataDirectory, StringComparison.OrdinalIgnoreCase) || !IsOlder(VersionOf(other.Path), Mine)) continue;
            closing |= PostMessageW(window, WmClose, 0, 0); // Como pulsar "Salir": cierra bien las conexiones y su ventana.
        }
        if (!closing) return false;
        try
        {
            return single.WaitOne(TimeSpan.FromSeconds(8));
        }
        catch (AbandonedMutexException)
        {
            return true; // Terminó sin soltarlo, que es lo normal: ya es nuestro.
        }
    }

    /// <summary>Cierra los Orbe abiertos con estos datos, sean de la versión que sean, y espera a que terminen.</summary>
    public static void CloseAll(string dataDirectory)
    {
        for (nint window = 0; (window = FindWindowExW(0, window, TrayIcon.ClassName, null)) != 0;)
        {
            GetWindowThreadProcessId(window, out var pid);
            if (pid == Environment.ProcessId || Look(pid) is not { } other || !other.Options.DataDirectory.Equals(dataDirectory, StringComparison.OrdinalIgnoreCase)) continue;
            PostMessageW(window, WmClose, 0, 0);
            WaitFor((int)pid, 8);
        }
    }

    public static void WaitFor(int pid, int seconds)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            process.WaitForExit(TimeSpan.FromSeconds(seconds));
        }
        catch (Exception e) when (e is ArgumentException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // Ya había terminado.
        }
    }

    public static Version Mine => typeof(Upgrade).Assembly.GetName().Version!;

    /// <summary>Null si no existe o no lo dice.</summary>
    public static Version? VersionOf(string path)
    {
        try
        {
            return Version.TryParse(FileVersionInfo.GetVersionInfo(path).FileVersion, out var version) ? version : null;
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    /// <summary>Sin contar la última cifra, que Windows añade y unas veces falta y otras es cero.</summary>
    public static bool IsOlder(Version? other, Version mine) =>
        other is not null && (other.Major, other.Minor, other.Build).CompareTo((mine.Major, mine.Minor, mine.Build)) < 0;

    /// <summary>Dónde está un Orbe abierto y con qué opciones se abrió.</summary>
    private static (string Path, StartupOptions Options)? Look(uint pid)
    {
        var process = OpenProcess(QueryLimited, false, pid);
        if (process == 0) return null;
        try
        {
            var path = new char[1024];
            var length = path.Length;
            if (!QueryFullProcessImageNameW(process, 0, path, ref length)) return null;
            return CommandLineOf(process) is { } line ? (new string(path, 0, length), StartupOptions.Parse(Split(line))) : null;
        }
        finally
        {
            CloseHandle(process);
        }
    }

    private static string? CommandLineOf(nint process)
    {
        NtQueryInformationProcess(process, CommandLineInformation, 0, 0, out var size);
        if (size <= 0) return null;
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            // UNICODE_STRING: bytes que ocupa el texto y dónde está.
            return NtQueryInformationProcess(process, CommandLineInformation, buffer, size, out _) == 0
                ? Marshal.PtrToStringUni(Marshal.ReadIntPtr(buffer, nint.Size), (ushort)Marshal.ReadInt16(buffer) / 2)
                : null;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>Los argumentos de una línea de órdenes, sin el programa.</summary>
    internal static string[] Split(string line)
    {
        var list = CommandLineToArgvW(line, out var count);
        if (list == 0) return [];
        try
        {
            return [.. Enumerable.Range(1, Math.Max(count - 1, 0)).Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(list, i * nint.Size))!)];
        }
        finally
        {
            LocalFree(list);
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindowExW(nint parent, nint after, string type, string? title);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint pid);
    [DllImport("user32.dll")] private static extern bool PostMessageW(nint window, uint message, nint w, nint l);
    [DllImport("kernel32.dll")] private static extern nint OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageNameW(nint process, uint flags, [Out] char[] path, ref int length);
    [DllImport("kernel32.dll")] private static extern nint LocalFree(nint memory);
    [DllImport("ntdll.dll")] private static extern int NtQueryInformationProcess(nint process, int kind, nint info, int size, out int length);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern nint CommandLineToArgvW(string line, out int count);
}
