using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Orbe.Input;

namespace Orbe.Media;

/// <summary>Una ventana a la vista en el PC.</summary>
public sealed record AppWindow(nint Handle, string Process, string Title);

/// <summary>Lo que <see cref="MediaWatcher"/> necesita saber de las ventanas. En pruebas se cambia por unas de mentira.</summary>
public interface IOpenWindows
{
    AppWindow Front();
    /// <summary>De delante a atrás.</summary>
    IReadOnlyList<AppWindow> All();
    /// <summary>La pone delante y espera a que atienda el teclado. False: Windows no dejó.</summary>
    bool BringToFront(AppWindow window);
}

internal sealed class OpenWindows : IOpenWindows
{
    private readonly Lock _gate = new();
    private Dictionary<uint, string> _names = [];

    public AppWindow Front()
    {
        var window = Native.GetForegroundWindow();
        lock (_gate) return window == 0 ? new(0, "", "") : new(window, NameOf(window, _names, _names), TitleOf(window));
    }

    public IReadOnlyList<AppWindow> All()
    {
        var found = new List<AppWindow>();
        lock (_gate)
        {
            var names = new Dictionary<uint, string>(); // Solo se recuerdan los programas que siguen con ventanas.
            EnumWindowsProc each = (window, _) =>
            {
                if (IsWindowVisible(window) && TitleOf(window) is { Length: > 0 } title) found.Add(new(window, NameOf(window, _names, names), title));
                return true;
            };
            EnumWindows(each, 0);
            GC.KeepAlive(each);
            _names = names;
        }
        return found;
    }

    public bool BringToFront(AppWindow window)
    {
        if (IsIconic(window.Handle)) ShowWindowAsync(window.Handle, 9); // SW_RESTORE
        Native.ClaimInput(); // Sin esto Windows no deja cambiar la ventana de delante.
        SetForegroundWindow(window.Handle);
        for (var i = 0; i < 40; i++)
        {
            if (Native.GetForegroundWindow() == window.Handle)
            {
                Thread.Sleep(100); // Stremio y los navegadores le pasan el teclado a su página un momento después.
                return true;
            }
            Thread.Sleep(10);
        }
        return false;
    }

    /// <summary>El nombre del programa; preguntarlo cuesta, así que se guarda en <paramref name="names"/>.</summary>
    private static string NameOf(nint window, Dictionary<uint, string> known, Dictionary<uint, string> names)
    {
        Native.GetWindowThreadProcessId(window, out var pid);
        if (names.TryGetValue(pid, out var name)) return name;
        if (!known.TryGetValue(pid, out name))
        {
            try { using var p = Process.GetProcessById((int)pid); name = p.ProcessName; }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException) { name = ""; } // Se cerró justo ahora.
        }
        return names[pid] = name;
    }

    private static string TitleOf(nint window)
    {
        var text = new StringBuilder(512);
        GetWindowText(window, text, text.Capacity);
        return text.ToString();
    }

    private delegate bool EnumWindowsProc(nint window, nint data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc each, nint data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(nint window, int how);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint window, StringBuilder text, int max);
}
