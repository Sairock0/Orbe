using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Orbe.Platform;

namespace Orbe.UI;

/// <summary>
/// Icono junto al reloj y bucle de mensajes del hilo principal, hechos directamente con Win32: cargar WPF o
/// Windows Forms solo para esto multiplicaría la memoria de un programa que pasa el día en segundo plano.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    internal const string ClassName = "Orbe.Icono"; // No cambiarlo: por él encuentra una versión nueva a la vieja (Upgrade).
    private const uint TrayMessage = 0x8001, RunMessage = 0x8002; // WM_APP + 1 y + 2
    private const int RetryTimer = 1;

    private readonly ConcurrentQueue<Action> _queue = new();
    private readonly WndProc _procedure; // Se guarda para que el recolector no lo borre mientras Windows lo usa.
    private readonly uint _taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
    private readonly nint _window, _icon;
    private string _tooltip;
    private bool _added;

    public TrayIcon(string tooltip)
    {
        _tooltip = tooltip;
        _procedure = Handle;
        var module = GetModuleHandleW(null);
        var type = new WNDCLASSW { lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_procedure), hInstance = module, lpszClassName = ClassName };
        RegisterClassW(ref type);
        // Una ventana normal que nunca se enseña: las de "solo mensajes" no reciben los avisos de pantallas ni de la barra de tareas.
        _window = CreateWindowExW(0, type.lpszClassName, "Orbe", 0, 0, 0, 0, 0, 0, 0, module, 0);
        if (_window == 0) throw new System.ComponentModel.Win32Exception();
        // 32512: el icono que el compilador pone dentro del .exe.
        _icon = LoadImageW(module, 32512, 1, GetSystemMetrics(49), GetSystemMetrics(50), 0);
        WindowsSession.Notify(_window);
        Add();
    }

    /// <summary>Clic en el icono, o "Abrir" en su menú.</summary>
    public event Action? Opened;
    public event Action? ExitRequested;
    public event Action? DisplaysChanged;
    /// <summary>Se bloqueó (true) o se desbloqueó (false) la sesión.</summary>
    public event Action<bool>? LockChanged;

    public string Tooltip
    {
        set
        {
            _tooltip = value;
            if (_added) Shell_NotifyIconW(1, Data(4)); // NIM_MODIFY, NIF_TIP
        }
    }

    public void Balloon(string title, string text)
    {
        var data = Data(0x10); // NIF_INFO
        data.szInfoTitle = title;
        data.szInfo = text;
        Shell_NotifyIconW(1, data);
    }

    /// <summary>Ejecuta algo en el hilo principal. Se puede llamar desde cualquier hilo.</summary>
    public void Post(Action action)
    {
        _queue.Enqueue(action);
        PostMessageW(_window, RunMessage, 0, 0);
    }

    /// <summary>Atiende a Windows hasta que se pida <see cref="Quit"/>.</summary>
    public void Run()
    {
        while (GetMessageW(out var message, 0, 0, 0) > 0)
        {
            TranslateMessage(ref message);
            DispatchMessageW(ref message);
        }
    }

    public void Quit() => PostQuitMessage(0);

    public void Dispose()
    {
        if (_added) Shell_NotifyIconW(2, Data(0)); // NIM_DELETE
        _added = false;
        DestroyWindow(_window);
        DestroyIcon(_icon);
    }

    private void Add()
    {
        _added = Shell_NotifyIconW(0, Data(7)); // NIM_ADD con mensaje, icono y texto
        // Al iniciar Windows la barra de tareas puede no estar lista: se insiste hasta que lo esté.
        if (_added) KillTimer(_window, RetryTimer);
        else SetTimer(_window, RetryTimer, 2000, 0);
    }

    private NOTIFYICONDATAW Data(uint flags) => new()
    {
        cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(), hWnd = _window, uID = 1, uFlags = flags,
        uCallbackMessage = TrayMessage, hIcon = _icon, szTip = _tooltip, szInfo = "", szInfoTitle = ""
    };

    private nint Handle(nint window, uint message, nint w, nint l)
    {
        try
        {
            switch (message)
            {
                case TrayMessage:
                    if ((l & 0xFFFF) == 0x0202) // Soltar el botón izquierdo
                    {
                        SetForegroundWindow(_window); // Quien está delante puede abrir otro proceso delante: así la ventana no sale tapada.
                        Opened?.Invoke();
                    }
                    else if ((l & 0xFFFF) == 0x0205) ShowMenu(); // Soltar el derecho
                    return 0;
                case RunMessage:
                    while (_queue.TryDequeue(out var action)) action();
                    return 0;
                case 0x0113 when w == RetryTimer: // WM_TIMER
                    Add();
                    return 0;
                case 0x007E: // WM_DISPLAYCHANGE
                    DisplaysChanged?.Invoke();
                    return 0;
                case 0x02B1 when w is 7 or 8: // WM_WTSSESSION_CHANGE
                    LockChanged?.Invoke(w == 7);
                    return 0;
                case 0x0010: // WM_CLOSE: una versión nueva pide el sitio, o alguien que el programa termine.
                case 0x0016 when w != 0: // WM_ENDSESSION: Windows se apaga o se cierra la sesión.
                    ExitRequested?.Invoke();
                    return 0;
            }
            if (message == _taskbarCreated) Add(); // El Explorador se reinició y los iconos se perdieron.
        }
        catch (Exception e)
        {
            Log.Error("icono", e); // Una excepción no puede atravesar el código de Windows: cerraría el programa.
        }
        return DefWindowProcW(window, message, w, l);
    }

    private void ShowMenu()
    {
        const int open = 1, exit = 2;
        var menu = CreatePopupMenu();
        AppendMenuW(menu, 0, open, Texts.Open);
        AppendMenuW(menu, 0x800, 0, null); // Separador
        AppendMenuW(menu, 0, exit, Texts.Exit);
        GetCursorPos(out var at);
        SetForegroundWindow(_window); // Sin esto el menú no se cierra al pulsar fuera.
        var chosen = TrackPopupMenuEx(menu, 0x0182, at.X, at.Y, _window, 0); // Botón derecho, sin avisos y devolviendo lo elegido
        PostMessageW(_window, 0, 0, 0);
        DestroyMenu(menu);
        if (chosen == open) Opened?.Invoke();
        else if (chosen == exit) ExitRequested?.Invoke();
    }

    private delegate nint WndProc(nint window, uint message, nint w, nint l);

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG { public nint hwnd; public uint message; public nint wParam, lParam; public uint time; public POINT pt; public uint extra; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSW
    {
        public uint style;
        public nint lpfnWndProc;
        public int cbClsExtra, cbWndExtra;
        public nint hInstance, hIcon, hCursor, hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private sealed class NOTIFYICONDATAW
    {
        public uint cbSize;
        public nint hWnd;
        public uint uID, uFlags, uCallbackMessage;
        public nint hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip = "";
        public uint dwState, dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo = "";
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle = "";
        public uint dwInfoFlags;
        public Guid guidItem;
        public nint hBalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern bool Shell_NotifyIconW(uint action, NOTIFYICONDATAW data);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandleW(string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern ushort RegisterClassW(ref WNDCLASSW type);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowExW(uint exStyle, string type, string name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint module, nint param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint window);
    [DllImport("user32.dll")] private static extern nint DefWindowProcW(nint window, uint message, nint w, nint l);
    [DllImport("user32.dll")] private static extern int GetMessageW(out MSG message, nint window, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref MSG message);
    [DllImport("user32.dll")] private static extern nint DispatchMessageW(ref MSG message);
    [DllImport("user32.dll")] private static extern bool PostMessageW(nint window, uint message, nint w, nint l);
    [DllImport("user32.dll")] private static extern void PostQuitMessage(int code);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32.dll")] private static extern nint LoadImageW(nint module, nint name, uint type, int w, int h, uint flags);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(nint icon);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern nint SetTimer(nint window, nint id, uint ms, nint procedure);
    [DllImport("user32.dll")] private static extern bool KillTimer(nint window, nint id);
    [DllImport("user32.dll")] private static extern nint CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool AppendMenuW(nint menu, uint flags, nint id, string? text);
    [DllImport("user32.dll")] private static extern bool DestroyMenu(nint menu);
    [DllImport("user32.dll")] private static extern int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint window, nint parameters);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
}
