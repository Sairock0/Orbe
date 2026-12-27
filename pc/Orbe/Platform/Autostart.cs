using Microsoft.Win32;

namespace Orbe.Platform;

public static class Autostart
{
    private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run", ValueName = "Orbe";
    private static string Command => CommandFor(Environment.ProcessPath!);
    private static string CommandFor(string exe) => $"\"{exe}\" --minimized";

    public static bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
            return string.Equals(key?.GetValue(ValueName) as string, Command, StringComparison.OrdinalIgnoreCase);
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
            if (value) key.SetValue(ValueName, Command);
            else key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }

    /// <summary>Que al iniciar Windows se abra el Orbe recién instalado, y no este.</summary>
    public static void SetInstalled(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
        if (on) key.SetValue(ValueName, CommandFor(Installer.Exe));
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    public static void Remove() => SetInstalled(false);

    /// <summary>Si Windows abre al iniciar una versión anterior, pasa a abrir esta. Si no abre ninguna, se queda así.</summary>
    public static void Renew()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath, writable: true);
            if (key?.GetValue(ValueName) is not string command || !IsStale(command, Upgrade.Mine, File.Exists, Upgrade.VersionOf)) return;
            key.SetValue(ValueName, Command);
            Log.Write("El inicio con Windows pasa a abrir esta versión");
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Log.Error("No se pudo actualizar el inicio con Windows", e);
        }
    }

    /// <summary>Apunta a una versión anterior o a un archivo que ya no está.</summary>
    internal static bool IsStale(string command, Version mine, Func<string, bool> exists, Func<string, Version?> versionOf)
    {
        var path = command.StartsWith('"') && command.IndexOf('"', 1) is > 0 and var end ? command[1..end] : command.Split(' ')[0];
        return !exists(path) || Upgrade.IsOlder(versionOf(path), mine);
    }
}
