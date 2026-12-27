using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Orbe.Platform;

namespace Orbe.Input;

/// <summary>Un monitor. Coordenadas en píxeles físicos del escritorio virtual.</summary>
/// <param name="On">Encendido o apagado, si el monitor obedece por el cable. Null: no contesta o aún no se le ha preguntado.</param>
public sealed record Display(string Id, string Name, int Left, int Top, int Right, int Bottom, double Scale, bool Primary, bool? On = null)
{
    public bool Contains(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;
    public (int X, int Y) Center => ((Left + Right) / 2, (Top + Bottom) / 2);
    public bool LooksLikeTv => IsTvName(Name);

    /// <summary>Las teles suelen anunciarse como "TCL TV", "LG TV", "SAMSUNG TV"…</summary>
    public static bool IsTvName(string name) => name.Split(' ', '-', '_').Any(w => w.Equals("TV", StringComparison.OrdinalIgnoreCase))
        || name.Contains("BRAVIA", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Una pantalla enchufada que Windows no está usando.</summary>
public sealed record DisabledDisplay(string Id, string Name);

public interface IDisplayMap
{
    IReadOnlyList<Display> All { get; }
    IReadOnlyList<DisabledDisplay> Disabled { get; }
    event Action? Changed;

    /// <summary>Vuelve a mirar qué pantallas hay y pregunta a cada monitor si está encendido. Puede tardar: nunca desde el hilo de los clics.</summary>
    bool Look();
    /// <summary>Enciende o apaga el monitor sin que Windows deje de contar con él. Puede tardar.</summary>
    bool Power(string id, bool on);
    /// <summary>Activa o desactiva la pantalla en Windows. Puede tardar.</summary>
    bool Enable(string id, bool on);
}

/// <summary>Lista de monitores, actualizada cuando cambia la configuración de pantallas.</summary>
public sealed class DisplayMap : IDisplayMap
{
    private readonly Lock _reading = new();
    // Aparte: mientras Windows cambia las pantallas avisa al hilo principal, que llama a Refresh. Con un solo candado se esperarían el uno al otro.
    private readonly Lock _ordering = new();
    private readonly ConcurrentDictionary<string, bool> _power = new(); // Solo los monitores que contestan.
    private volatile IReadOnlyList<Display> _all = [];
    private volatile IReadOnlyList<DisabledDisplay> _disabled = [];

    public DisplayMap() => Read();

    public IReadOnlyList<Display> All => _all;
    public IReadOnlyList<DisabledDisplay> Disabled => _disabled;
    public event Action? Changed;

    /// <summary>Windows avisa de que cambiaron las pantallas (se encendió la TV, otra resolución…).</summary>
    public void Refresh()
    {
        Read();
        Changed?.Invoke();
    }

    /// <summary>Para quien no recibe los avisos de Windows y tiene que mirar cada cierto tiempo.</summary>
    public void RefreshIfChanged()
    {
        var (all, disabled) = (_all, _disabled);
        Read();
        if (!all.SequenceEqual(_all) || !disabled.SequenceEqual(_disabled)) Changed?.Invoke();
    }

    public bool Look()
    {
        lock (_ordering)
        {
            // Un monitor que Orbe apagó puede no contestar mientras duerme: se queda con lo último que se supo.
            foreach (var (monitor, display, _) in Monitors()) if (MonitorPower.Read(monitor) is { } on) _power[display.Id] = on;
        }
        Refresh();
        return true;
    }

    public bool Power(string id, bool on)
    {
        lock (_ordering)
        {
            var monitor = Monitors().Where(m => m.Display.Id == id).Select(m => m.Handle).FirstOrDefault();
            var done = monitor != 0 && MonitorPower.Write(monitor, on);
            Log.Write($"Pantallas: {(on ? "encender" : "apagar")}, {(done ? "enviado" : "sin respuesta")}");
            if (!done) return false;
            _power[id] = on;
        }
        Refresh();
        return true;
    }

    public bool Enable(string id, bool on)
    {
        lock (_ordering)
        {
            var path = on ? DisplaySetup.Disabled().FirstOrDefault(t => ShortId(t.Path) == id)?.Path : Monitors().FirstOrDefault(m => m.Display.Id == id).Path;
            if (path is null || !DisplaySetup.Enable(path, on)) return false;
            _power.TryRemove(id, out _); // Con otra señal, el monitor pudo encenderse solo.
            if (Monitors().Where(m => m.Display.Id == id).Select(m => MonitorPower.Read(m.Handle)).FirstOrDefault() is { } lit) _power[id] = lit;
        }
        Refresh();
        return true;
    }

    private void Read()
    {
        lock (_reading)
        {
            _all = [.. Monitors().Select(m => _power.TryGetValue(m.Display.Id, out var on) ? m.Display with { On = on } : m.Display).OrderBy(d => d.Left).ThenBy(d => d.Top)];
            _disabled = [.. DisplaySetup.Disabled().Select(t => new DisabledDisplay(ShortId(t.Path), t.Name))];
        }
    }

    private static List<(nint Handle, Display Display, string Path)> Monitors()
    {
        var names = DisplaySetup.InUse();
        var list = new List<(nint, Display, string)>();
        Native.EnumDisplayMonitors(0, 0, (nint monitor, nint _, ref Native.RECT _, nint _) =>
        {
            var info = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf<Native.MONITORINFOEX>() };
            if (!Native.GetMonitorInfoW(monitor, ref info)) return true;
            var scale = Native.GetDpiForMonitor(monitor, 0, out var dpi, out var _) == 0 ? dpi / 96.0 : 1.0;
            var (path, name) = names.TryGetValue(info.szDevice, out var n) ? n : new(info.szDevice, "");
            if (string.IsNullOrWhiteSpace(name)) name = info.szDevice.Replace(@"\\.\", "");
            var r = info.rcMonitor;
            list.Add((monitor, new Display(ShortId(path), name, r.Left, r.Top, r.Right, r.Bottom, scale, (info.dwFlags & 1) != 0), path));
            return true;
        }, 0);
        return list;
    }

    private static string ShortId(string path) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)))[..12].ToLowerInvariant();
}

/// <summary>Cálculo del destino del puntero, separado de Win32 para poder probarlo.</summary>
public static class PointerMath
{
    public static Display Nearest(IReadOnlyList<Display> displays, int x, int y)
    {
        Display? best = null;
        var bestDistance = long.MaxValue;
        foreach (var d in displays)
        {
            long dx = Math.Max(Math.Max(d.Left - x, 0), x - (d.Right - 1));
            long dy = Math.Max(Math.Max(d.Top - y, 0), y - (d.Bottom - 1));
            var distance = dx * dx + dy * dy;
            if (distance < bestDistance) (best, bestDistance) = (d, distance);
        }
        return best ?? throw new InvalidOperationException("No hay monitores");
    }

    /// <summary>Si el destino cae en un hueco entre monitores, se queda pegado al borde más cercano.</summary>
    public static (int X, int Y) Clamp(IReadOnlyList<Display> displays, int x, int y)
    {
        var d = Nearest(displays, x, y);
        return (Math.Clamp(x, d.Left, d.Right - 1), Math.Clamp(y, d.Top, d.Bottom - 1));
    }

    /// <summary>Convierte un píxel a la escala 0..65535 de SendInput sin perder exactitud.</summary>
    public static int Normalize(int pixel, int origin, int size) => (int)((((long)(pixel - origin) * 65536) + size - 1) / size);
}
