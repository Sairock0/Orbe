using System.Runtime.InteropServices;

namespace Orbe.SignIn;

/// <summary>
/// Windows reparte las ventanas en "escritorios" separados: el normal y el de la contraseña ("Winlogon"), al que solo llega el
/// sistema. El ratón y el teclado simulados van al escritorio del hilo que los manda, así que en la pantalla de inicio cada hilo
/// tiene que pasarse al que se esté viendo. En el Orbe de siempre esto no hace nada.
/// </summary>
internal static class InputDesktop
{
    private const uint GenericAll = 0x10000000;
    private const int CheckMs = 200;

    [ThreadStatic] private static nint _mine;
    [ThreadStatic] private static long _checked;

    /// <summary>Solo lo activa el proceso de la pantalla de inicio.</summary>
    public static bool Follow { get; set; }

    /// <summary>Pasa este hilo al escritorio que se ve. Con <paramref name="now"/>, sin fiarse de lo que se miró hace un momento.</summary>
    public static void Attach(bool now = false)
    {
        if (!Follow || !now && _mine != 0 && Environment.TickCount64 - _checked < CheckMs) return;
        var desktop = OpenInputDesktop(0, false, GenericAll);
        if (desktop == 0) return;
        if (!SetThreadDesktop(desktop))
        {
            CloseDesktop(desktop);
            return;
        }
        if (_mine != 0) CloseDesktop(_mine);
        (_mine, _checked) = (desktop, Environment.TickCount64);
    }

    /// <summary>Lo que se ve ahora mismo es el escritorio de la contraseña, y no el de los programas de nadie.</summary>
    public static bool IsSecure
    {
        get
        {
            var desktop = OpenInputDesktop(0, false, 0x1); // Solo leer
            if (desktop == 0) return false;
            try
            {
                var name = new char[64];
                return GetUserObjectInformationW(desktop, 2, name, name.Length * 2, out var bytes) && new string(name, 0, Math.Max(0, bytes / 2 - 1)) == "Winlogon";
            }
            finally
            {
                CloseDesktop(desktop);
            }
        }
    }

    [DllImport("user32.dll")] private static extern nint OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] private static extern bool SetThreadDesktop(nint desktop);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(nint desktop);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetUserObjectInformationW(nint handle, int index, [Out] char[] info, int size, out int needed);
}
