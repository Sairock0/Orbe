using System.Runtime.InteropServices;

namespace Orbe.Platform;

internal enum SessionState
{
    /// <summary>Windows no lo dice. Se trata como abierta: ante la duda, no se escribe ninguna contraseña.</summary>
    Unknown,
    /// <summary>La pantalla de inicio, sin nadie dentro todavía.</summary>
    SignedOut,
    Locked,
    Open
}

/// <summary>Quién está delante del PC: nadie todavía, alguien con la sesión bloqueada o alguien dentro.</summary>
internal static class WindowsSession
{
    private const int SessionInfoEx = 25, OffsetFlags = 16, OffsetUser = 20 + 33 * 2;

    /// <summary>La sesión que se ve en las pantallas del PC. Null mientras Windows pasa de una a otra.</summary>
    public static uint? Console => WTSGetActiveConsoleSessionId() is not uint.MaxValue and var id ? id : null;

    public static uint Mine => ProcessIdToSessionId((uint)Environment.ProcessId, out var id) ? id : 0;

    public static SessionState Look(uint session)
    {
        if (!WTSQuerySessionInformationW(0, session, SessionInfoEx, out var data, out var size)) return SessionState.Unknown;
        try
        {
            if (size < OffsetUser + 2 || Marshal.ReadInt32(data) != 1) return SessionState.Unknown;
            var someone = Marshal.ReadInt16(data, OffsetUser) != 0;
            return Decide(someone, Marshal.ReadInt32(data, OffsetFlags));
        }
        finally
        {
            WTSFreeMemory(data);
        }
    }

    /// <param name="flags">Lo que cuenta Windows desde la versión 8: 0 bloqueada, 1 abierta.</param>
    internal static SessionState Decide(bool someone, int flags) => !someone ? SessionState.SignedOut : flags switch
    {
        0 => SessionState.Locked,
        1 => SessionState.Open,
        _ => SessionState.Unknown
    };

    /// <summary>Pide a Windows que avise a la ventana al bloquear y desbloquear (WM_WTSSESSION_CHANGE).</summary>
    public static void Notify(nint window) => WTSRegisterSessionNotification(window, 0);

    [DllImport("kernel32.dll")] private static extern uint WTSGetActiveConsoleSessionId();
    [DllImport("kernel32.dll")] private static extern bool ProcessIdToSessionId(uint process, out uint session);
    [DllImport("wtsapi32.dll")] private static extern bool WTSQuerySessionInformationW(nint server, uint session, int kind, out nint data, out int size);
    [DllImport("wtsapi32.dll")] private static extern void WTSFreeMemory(nint memory);
    [DllImport("wtsapi32.dll")] private static extern bool WTSRegisterSessionNotification(nint window, uint flags);
}
