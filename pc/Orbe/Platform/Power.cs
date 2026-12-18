using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Orbe.Platform;

/// <summary>Bloquear, suspender, apagar… Lo mismo que el menú Inicio, sin forzar: un programa con algo sin guardar puede pedir que esperes.</summary>
public static class Power
{
    public static readonly string[] Actions = ["lock", "screen", "sleep", "restart", "shutdown", "signout"];

    public static void Run(string action)
    {
        Log.Write($"Encendido: {action}");
        switch (action)
        {
            case "lock": LockWorkStation(); break;
            // Se publica sin esperar: con SendMessage, una ventana colgada nos dejaría esperando.
            case "screen": PostMessage(0xFFFF, 0x0112, 0xF170, 2); break;
            // Suspender no vuelve hasta que el PC despierta: que no se quede esperando el hilo de la red.
            case "sleep": Task.Run(() => SetSuspendState(false, false, false)); break;
            case "restart": Shutdown("/r /t 0"); break;
            // Con el "inicio rápido" activado, el menú Inicio apaga en modo híbrido: hacemos lo mismo.
            case "shutdown": Shutdown(FastStartup ? "/s /hybrid /t 0" : "/s /t 0"); break;
            case "signout": Shutdown("/l"); break;
        }
    }

    private static bool FastStartup =>
        Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", 0) is 1;

    private static void Shutdown(string arguments)
    {
        try
        {
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), arguments)
            {
                UseShellExecute = false, CreateNoWindow = true
            })?.Dispose();
        }
        catch (Exception e)
        {
            Log.Error("No se pudo ejecutar shutdown", e);
        }
    }

    [DllImport("user32.dll")] private static extern bool LockWorkStation();
    [DllImport("user32.dll")] private static extern bool PostMessage(nint hwnd, uint msg, nint wParam, nint lParam);
    [DllImport("powrprof.dll")] private static extern bool SetSuspendState(bool hibernate, bool force, bool disableWake);
}
