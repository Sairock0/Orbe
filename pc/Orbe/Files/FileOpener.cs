using System.ComponentModel;
using System.Diagnostics;
using Orbe.Input;
using Orbe.Platform;
using Orbe.UI;

namespace Orbe.Files;

/// <summary>
/// Abre un archivo con su programa de siempre. Lo hace otro proceso, que desaparece enseguida: abrir algo carga
/// medio Explorador de Windows dentro de quien lo pide, y el programa en segundo plano no puede engordar.
/// </summary>
internal static class FileOpener
{
    public const string Argument = "--open";

    public static async Task<bool> OpenAsync(string path)
    {
        try
        {
            // Sin esto, el programa se abre detrás de los demás y solo parpadea en la barra de tareas.
            Native.ClaimInput();
            Foreground.AllowAnyone();
            using var helper = Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { ArgumentList = { Argument, path } });
            if (helper is null) return false;
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            try
            {
                await helper.WaitForExitAsync(limit.Token);
            }
            catch (OperationCanceledException)
            {
                return true; // Windows está preguntando algo en el PC, por ejemplo con qué programa abrirlo.
            }
            return helper.ExitCode == 0;
        }
        catch (Win32Exception e)
        {
            Log.Error("No se pudo pedir que se abriera un archivo", e);
            return false;
        }
    }

    /// <summary>El papel del otro proceso.</summary>
    public static int Run(string path)
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(path)
            {
                UseShellExecute = true, ErrorDialog = true, WorkingDirectory = Path.GetDirectoryName(path) ?? path
            });
            return 0;
        }
        catch (Exception e) when (e is Win32Exception or FileNotFoundException or InvalidOperationException)
        {
            return 1;
        }
    }
}
