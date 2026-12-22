using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Orbe.Media;

/// <summary>El volumen de un programa después de cambiarlo, para enseñarlo en el teléfono.</summary>
public sealed record ProgramVolume(string Name, int Level, bool Muted);

/// <summary>
/// Volumen de un programa en el mezclador de Windows. Spotify no tiene atajo de volumen y en YouTube las flechas
/// solo funcionan con el vídeo seleccionado; el mezclador sirve para todos sin tocar el volumen general.
/// </summary>
public static class AppVolume
{
    public const float Step = 0.05f;

    /// <summary>Procesos que ponen el sonido de otro programa: Stremio reproduce a veces con el navegador integrado de Windows.</summary>
    private static readonly string[] Helpers = ["msedgewebview2", "QtWebEngineProcess"];

    /// <summary>Lo que hay en el mezclador, en cualquier salida de sonido activa. Un navegador reproduce desde procesos hijos con su mismo nombre.</summary>
    public static IReadOnlyList<(string Process, float Volume, bool Muted, bool Playing)> List()
    {
        var found = new List<(string, float, bool, bool)>();
        foreach (var s in Sessions())
        {
            s.Volume.GetMasterVolume(out var level);
            s.Volume.GetMute(out var muted);
            found.Add((s.Process, level, muted, s.Playing));
        }
        return found;
    }

    /// <summary>
    /// Qué programa cambian los botones de volumen de Multimedia: el reproductor de delante o, si delante no hay ninguno,
    /// el que esté sonando de fondo. De fondo solo valen reproductores y navegadores: un mezclador, una llamada
    /// o un fondo de pantalla con sonido no se tocan sin tenerlos delante.
    /// </summary>
    internal static string? Choose(IReadOnlyList<(string Process, bool Playing)> sounding, string front, bool isPlayer)
    {
        bool Is(string process) => process.Equals(front, StringComparison.OrdinalIgnoreCase);
        var mine = sounding.Where(s => Is(s.Process)).ToArray();
        if (mine.Length > 0 && (isPlayer || (Players.IsBrowser(front) && mine.Any(s => s.Playing)))) return mine[0].Process;

        var playing = sounding.Where(s => s.Playing).Select(s => s.Process).ToArray();
        return playing.FirstOrDefault(p => Players.Match(p, "") != Players.Other)
            ?? playing.FirstOrDefault(Players.IsBrowser)
            ?? mine.FirstOrDefault().Process;
    }

    /// <param name="action">"volup", "voldown" o "mute".</param>
    /// <param name="front">Programa de delante.</param>
    /// <param name="player">El reproductor que es, según <see cref="Players.Match"/>.</param>
    /// <param name="background">Si el de delante no es un reproductor, vale otro que esté sonando.</param>
    /// <param name="simulate">En pruebas: recibe el programa elegido en vez de cambiarle el volumen.</param>
    /// <returns>Null si no hay ningún programa al que cambiárselo.</returns>
    public static ProgramVolume? Change(string action, string front, Player player, bool background, Action<string>? simulate = null)
    {
        var sessions = Sessions();
        var chosen = background
            ? Choose([.. sessions.Select(s => (s.Process, s.Playing))], front, player.OwnVolume)
            : player.OwnVolume ? front : null;
        if (string.IsNullOrEmpty(chosen)) return null;
        // Primero lo que suena: una sesión vieja puede haberse quedado con otro nivel.
        var mine = sessions.Where(s => s.Process.Equals(chosen, StringComparison.OrdinalIgnoreCase)).OrderByDescending(s => s.Playing).ToArray();
        if (mine.Length == 0) return null;

        var context = Guid.Empty;
        mine[0].Volume.GetMasterVolume(out var level);
        mine[0].Volume.GetMute(out var muted);
        if (action == "mute") muted = !muted;
        else level = Math.Clamp(level + (action == "volup" ? Step : -Step), 0f, 1f);
        if (action == "volup") muted = false; // Subir con el programa silenciado se haría a ciegas.

        if (simulate is not null) simulate(mine[0].Process);
        else foreach (var s in mine)
        {
            if (action != "mute") s.Volume.SetMasterVolume(level, ref context);
            if (action != "voldown") s.Volume.SetMute(muted, ref context);
        }
        var isFront = chosen.Equals(front, StringComparison.OrdinalIgnoreCase);
        return new ProgramVolume(NameOf(isFront ? player : Players.Match(chosen, ""), mine[0]), (int)Math.Round(level * 100), muted);
    }

    private static string NameOf(Player player, Session session)
    {
        if (player.Name.Length > 0) return player.Name;
        try
        {
            using var process = Process.GetProcessById((int)session.Pid);
            if (process.MainModule?.FileVersionInfo.FileDescription is { } name && !string.IsNullOrWhiteSpace(name)) return name.Trim();
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { } // Se cerró o no deja mirar.
        return session.Process;
    }

    /// <param name="Pid">El programa dueño del sonido, que no siempre es el proceso que lo reproduce.</param>
    private sealed record Session(uint Pid, string Process, bool Playing, ISimpleAudioVolume Volume);

    private static List<Session> Sessions()
    {
        var found = new List<Session>();
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        if (enumerator.EnumAudioEndpoints(Render, Active, out var devices) != 0) return found;
        devices.GetCount(out var count);
        var owners = new Dictionary<uint, (uint Pid, string Name)>();
        for (uint i = 0; i < count; i++)
        {
            if (devices.Item(i, out var device) != 0) continue;
            var iid = typeof(IAudioSessionManager2).GUID;
            if (device.Activate(ref iid, ClsctxAll, 0, out var activated) != 0) continue;
            if (((IAudioSessionManager2)activated).GetSessionEnumerator(out var sessions) != 0) continue;
            sessions.GetCount(out var n);
            for (var j = 0; j < n; j++)
            {
                if (sessions.GetSession(j, out var session) != 0) continue;
                if (session.GetProcessId(out var pid) != 0 || pid == 0) continue; // 0: sonidos del sistema
                if (!owners.TryGetValue(pid, out var owner)) owners[pid] = owner = OwnerOf(pid);
                if (owner.Name.Length == 0) continue;
                session.GetState(out var state);
                found.Add(new Session(owner.Pid, owner.Name, state == StateActive, (ISimpleAudioVolume)session));
            }
        }
        return found;
    }

    /// <summary>Quién abrió un proceso auxiliar; los demás son dueños de su propio sonido.</summary>
    private static (uint Pid, string Name) OwnerOf(uint pid)
    {
        var name = NameOf(pid);
        for (var step = 0; step < 4 && Helpers.Contains(name, StringComparer.OrdinalIgnoreCase); step++)
        {
            var parent = ParentOf(pid);
            if (NameOf(parent) is not { Length: > 0 } above) break;
            (pid, name) = (parent, above);
        }
        return (pid, name);
    }

    private static string NameOf(uint pid)
    {
        if (pid == 0) return "";
        try { using var p = Process.GetProcessById((int)pid); return p.ProcessName; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return ""; }
    }

    internal static uint ParentOf(uint pid)
    {
        var process = OpenProcess(QueryLimited, false, pid);
        if (process == 0) return 0;
        var info = new nint[6]; // PROCESS_BASIC_INFORMATION: el último campo es el proceso que lo abrió.
        var status = NtQueryInformationProcess(process, 0, info, info.Length * nint.Size, out _);
        CloseHandle(process);
        return status == 0 ? (uint)info[5] : 0;
    }

    private const uint QueryLimited = 0x1000;

    [DllImport("kernel32.dll")] private static extern nint OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("ntdll.dll")] private static extern int NtQueryInformationProcess(nint process, int kind, [Out] nint[] info, int size, out int length);

    private const int Render = 0, Active = 1, StateActive = 1, ClsctxAll = 0x17;

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(nint group, int flags, nint control);
        [PreserveSig] int GetSimpleAudioVolume(nint group, int flags, nint volume);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, out IAudioSessionControl2 session);
    }

    // Solo se llama a GetState y GetProcessId; los demás métodos están para respetar el orden de la tabla COM.
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName(out nint name);
        [PreserveSig] int SetDisplayName(nint name, nint context);
        [PreserveSig] int GetIconPath(out nint path);
        [PreserveSig] int SetIconPath(nint path, nint context);
        [PreserveSig] int GetGroupingParam(out Guid group);
        [PreserveSig] int SetGroupingParam(nint group, nint context);
        [PreserveSig] int RegisterAudioSessionNotification(nint client);
        [PreserveSig] int UnregisterAudioSessionNotification(nint client);
        [PreserveSig] int GetSessionIdentifier(out nint id);
        [PreserveSig] int GetSessionInstanceIdentifier(out nint id);
        [PreserveSig] int GetProcessId(out uint pid);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float level, ref Guid context);
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}
