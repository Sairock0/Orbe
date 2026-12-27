using static Orbe.Input.Native;

namespace Orbe.Input;

/// <summary>
/// Encender y apagar un monitor hablándole por su propio cable (DDC/CI). Windows no se entera: las ventanas no se mueven.
/// Casi ninguna tele lo entiende, y algunos monitores lo traen quitado en su menú. Cada pregunta tarda unas décimas.
/// </summary>
internal static class MonitorPower
{
    private const byte PowerMode = 0xD6;
    private const uint On = 1, Off = 4; // El 5 apaga "del todo": muchos ya no vuelven sin tocar su botón.

    /// <summary>Null: el monitor no contesta.</summary>
    public static bool? Read(nint monitor) => Ask(monitor, handle =>
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (GetVCPFeatureAndVCPFeatureReply(handle, PowerMode, out _, out var now, out _)) return now is >= 1 and <= 5 ? now == On : (bool?)null;
            Thread.Sleep(40); // El monitor pide un respiro entre preguntas.
        }
        return null;
    });

    public static bool Write(nint monitor, bool on) => Ask(monitor, handle =>
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (SetVCPFeature(handle, PowerMode, on ? On : Off)) return true;
            Thread.Sleep(60);
        }
        return false;
    });

    private static T? Ask<T>(nint monitor, Func<nint, T> what)
    {
        if (!GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out var count) || count == 0) return default;
        var list = new PhysicalMonitor[count];
        if (!GetPhysicalMonitorsFromHMONITOR(monitor, count, list)) return default;
        try
        {
            return what(list[0].handle);
        }
        finally
        {
            foreach (var m in list) DestroyPhysicalMonitor(m.handle);
        }
    }
}
