using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Orbe.Media;

/// <summary>
/// Volumen de un programa en el mezclador de Windows. Spotify no tiene atajo de volumen y en YouTube las flechas
/// solo funcionan con el vídeo seleccionado; el mezclador sirve para todos sin tocar el volumen general.
/// </summary>
public static class AppVolume
{
    public const float Step = 0.05f;

    /// <summary>Lo que suena de un programa, en cualquier salida de sonido activa. Un navegador reproduce desde procesos hijos con su mismo nombre.</summary>
    public static IReadOnlyList<(string Process, float Volume, bool Muted)> List()
    {
        var found = new List<(string, float, bool)>();
        ForEachSession((name, volume) =>
        {
            volume.GetMasterVolume(out var level);
            volume.GetMute(out var muted);
            found.Add((name, level, muted));
        });
        return found;
    }

    /// <summary>"volup", "voldown" o "mute". Devuelve false si el programa no tiene sonido en el mezclador.</summary>
    public static bool Change(string process, string action)
    {
        if (process.Length == 0) return false;
        var mine = new List<ISimpleAudioVolume>();
        ForEachSession((name, volume) =>
        {
            if (name.Equals(process, StringComparison.OrdinalIgnoreCase)) mine.Add(volume);
        });
        if (mine.Count == 0) return false;

        var context = Guid.Empty;
        if (action == "mute")
        {
            mine[0].GetMute(out var muted);
            foreach (var v in mine) v.SetMute(!muted, ref context);
            return true;
        }
        mine[0].GetMasterVolume(out var level);
        var target = Math.Clamp(level + (action == "volup" ? Step : -Step), 0f, 1f);
        foreach (var v in mine)
        {
            v.SetMasterVolume(target, ref context);
            if (action == "volup") v.SetMute(false, ref context); // Subir con el programa silenciado se haría a ciegas.
        }
        return true;
    }

    private static void ForEachSession(Action<string, ISimpleAudioVolume> each)
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        if (enumerator.EnumAudioEndpoints(Render, Active, out var devices) != 0) return;
        devices.GetCount(out var count);
        var names = new Dictionary<uint, string>();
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
                if (!names.TryGetValue(pid, out var name))
                {
                    try { using var p = Process.GetProcessById((int)pid); name = p.ProcessName; }
                    catch (ArgumentException) { name = ""; }
                    names[pid] = name;
                }
                if (name.Length > 0) each(name, (ISimpleAudioVolume)session);
            }
        }
    }

    private const int Render = 0, Active = 1, ClsctxAll = 0x17;

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int state, out IMMDeviceCollection devices);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
    }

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

    // Solo se llama a GetProcessId; los demás métodos están para respetar el orden de la tabla COM.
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
