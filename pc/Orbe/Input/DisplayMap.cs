using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Orbe.Input;

/// <summary>Un monitor. Coordenadas en píxeles físicos del escritorio virtual.</summary>
public sealed record Display(string Id, string Name, int Left, int Top, int Right, int Bottom, double Scale, bool Primary)
{
    public bool Contains(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;
    public (int X, int Y) Center => ((Left + Right) / 2, (Top + Bottom) / 2);

    /// <summary>Las teles suelen anunciarse como "SONY TV", "LG TV", "SAMSUNG TV"…</summary>
    public bool LooksLikeTv => Name.Split(' ', '-', '_').Any(w => w.Equals("TV", StringComparison.OrdinalIgnoreCase))
        || Name.Contains("BRAVIA", StringComparison.OrdinalIgnoreCase);
}

public interface IDisplayMap
{
    IReadOnlyList<Display> All { get; }
    event Action? Changed;
}

/// <summary>Lista de monitores, actualizada cuando cambia la configuración de pantallas.</summary>
public sealed class DisplayMap : IDisplayMap, IDisposable
{
    private volatile IReadOnlyList<Display> _all = Read();

    public DisplayMap() => Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnChanged;

    public IReadOnlyList<Display> All => _all;
    public event Action? Changed;

    public void Dispose() => Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnChanged;

    private void OnChanged(object? sender, EventArgs e)
    {
        _all = Read();
        Changed?.Invoke();
    }

    private static List<Display> Read()
    {
        var names = FriendlyNames();
        var list = new List<Display>();
        Native.EnumDisplayMonitors(0, 0, (nint monitor, nint _, ref Native.RECT _, nint _) =>
        {
            var info = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf<Native.MONITORINFOEX>() };
            if (!Native.GetMonitorInfoW(monitor, ref info)) return true;
            var scale = Native.GetDpiForMonitor(monitor, 0, out var dpi, out var _) == 0 ? dpi / 96.0 : 1.0;
            var (name, path) = names.TryGetValue(info.szDevice, out var n) ? n : ("", info.szDevice);
            if (string.IsNullOrWhiteSpace(name)) name = info.szDevice.Replace(@"\\.\", "");
            var r = info.rcMonitor;
            list.Add(new Display(ShortId(path), name, r.Left, r.Top, r.Right, r.Bottom, scale, (info.dwFlags & 1) != 0));
            return true;
        }, 0);
        return [.. list.OrderBy(d => d.Left).ThenBy(d => d.Top)];
    }

    private static string ShortId(string path) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)))[..12].ToLowerInvariant();

    private static Dictionary<string, (string Name, string Path)> FriendlyNames()
    {
        const uint onlyActive = 2;
        var result = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
        if (Native.GetDisplayConfigBufferSizes(onlyActive, out var np, out var nm) != 0) return result;
        var paths = new Native.PathInfo[np];
        var modes = new Native.ModeInfo[nm];
        if (Native.QueryDisplayConfig(onlyActive, ref np, paths, ref nm, modes, 0) != 0) return result;
        foreach (var p in paths.Take((int)np))
        {
            var source = new Native.SourceDeviceName
            {
                header = new() { type = 1, size = (uint)Marshal.SizeOf<Native.SourceDeviceName>(), adapterId = p.source.adapterId, id = p.source.id }
            };
            var target = new Native.TargetDeviceName
            {
                header = new() { type = 2, size = (uint)Marshal.SizeOf<Native.TargetDeviceName>(), adapterId = p.target.adapterId, id = p.target.id }
            };
            if (Native.DisplayConfigGetDeviceInfo(ref source) == 0 && Native.DisplayConfigGetDeviceInfo(ref target) == 0)
                result.TryAdd(source.gdiName, (target.friendlyName ?? "", target.devicePath ?? ""));
        }
        return result;
    }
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
