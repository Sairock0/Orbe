using System.Runtime.InteropServices;
using Orbe.Platform;
using static Orbe.Input.Native;

namespace Orbe.Input;

/// <summary>Qué pantallas usa Windows: lo mismo que "Desconectar esta pantalla" en Configuración › Pantalla.</summary>
internal static class DisplaySetup
{
    private const uint AllPaths = 1, OnlyActive = 2;                       // QDC_…
    private const uint Topology = 0x10, Supplied = 0x20, Validate = 0x40, Apply = 0x80, Save = 0x200, AllowChanges = 0x400, AnyOrder = 0x2000; // SDC_…
    private const uint NoMode = 0xFFFFFFFF, Active = 1;

    /// <summary>Una pantalla enchufada, la use Windows o no. Path: su nombre interno, siempre el mismo.</summary>
    internal sealed record Target(string Path, string Name);

    /// <summary>Las pantallas en uso, según el nombre que les da Windows ("\\.\DISPLAY1").</summary>
    public static Dictionary<string, Target> InUse()
    {
        var result = new Dictionary<string, Target>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Query(OnlyActive).Paths)
        {
            var source = new SourceDeviceName
            {
                header = new() { type = 1, size = (uint)Marshal.SizeOf<SourceDeviceName>(), adapterId = p.source.adapterId, id = p.source.id }
            };
            if (DisplayConfigGetDeviceInfo(ref source) == 0 && Describe(p.target) is { } target) result.TryAdd(source.gdiName, target);
        }
        return result;
    }

    /// <summary>Las que están enchufadas pero desactivadas en Windows.</summary>
    public static List<Target> Disabled()
    {
        var used = Query(OnlyActive).Paths.Select(p => Key(p.target)).ToHashSet();
        return [.. Query(AllPaths).Paths.Where(p => p.target.targetAvailable != 0 && used.Add(Key(p.target)))
            .Select(p => Describe(p.target)).OfType<Target>().Where(t => t.Path.Length > 0)];
    }

    /// <summary>Activa o desactiva una pantalla. La última en uso no se puede desactivar. Puede tardar un par de segundos.</summary>
    /// <param name="test">Solo pregunta a Windows si lo aceptaría.</param>
    public static bool Enable(string path, bool on, bool test = false)
    {
        var (active, modes) = Query(OnlyActive);
        var mine = active.FirstOrDefault(p => Describe(p.target)?.Path == path);
        if (mine.flags != 0 == on) return true; // Ya estaba así.
        return on ? TurnOn(path, active, modes, test) : TurnOff(mine, active, modes, test);
    }

    private static bool TurnOn(string path, PathInfo[] active, ModeInfo[] modes, bool test)
    {
        var busy = active.Select(p => (p.source.adapterId.Low, p.source.adapterId.High, p.source.id)).ToHashSet();
        var add = Query(AllPaths).Paths.FirstOrDefault(p => p.target.targetAvailable != 0 && Describe(p.target)?.Path == path
            && !busy.Contains((p.source.adapterId.Low, p.source.adapterId.High, p.source.id))); // Con una fuente ocupada saldría duplicada.
        if (add.target.targetAvailable == 0) return false;
        add.flags = Active;
        // Windows recuerda cómo estaban puestas la última vez que se usaron juntas: sitio, resolución y cuál era la principal.
        PathInfo[] bare = [.. active.Append(add).Select(WithoutModes)];
        if (Set(bare, null, Topology | AnyOrder, test, "activar")) return true;
        return Set([.. active, WithoutModes(add)], modes, Supplied | AllowChanges | (test ? 0 : Save), test, "activar sin recuerdo");
    }

    private static bool TurnOff(PathInfo mine, PathInfo[] active, ModeInfo[] modes, bool test)
    {
        // Si se va la principal, mejor que la nueva sea un monitor: la tele puede estar apagada.
        PathInfo[] rest = [.. active.Where(p => Key(p.target) != Key(mine.target)).OrderBy(p => Display.IsTvName(Describe(p.target)?.Name ?? ""))];
        if (rest.Length == 0) return false;
        KeepPrimary([.. rest.Select(p => p.source.modeInfoIdx)], modes);
        return Set(rest, modes, Supplied | AllowChanges | (test ? 0 : Save), test, "desactivar");
    }

    /// <summary>La principal es la que está en el punto 0,0. Si se fue, pasa a serlo la primera y las demás se mueven con ella.</summary>
    internal static void KeepPrimary(uint[] used, ModeInfo[] modes)
    {
        var sources = used.Where(i => i < modes.Length).Distinct().ToArray();
        if (sources.Length == 0 || sources.Any(i => modes[i] is { x: 0, y: 0 })) return;
        var (x, y) = (modes[sources[0]].x, modes[sources[0]].y);
        foreach (var i in sources)
        {
            modes[i].x -= x;
            modes[i].y -= y;
        }
    }

    private static bool Set(PathInfo[] paths, ModeInfo[]? modes, uint flags, bool test, string what)
    {
        var code = SetDisplayConfig((uint)paths.Length, paths, (uint)(modes?.Length ?? 0), modes, flags | (test ? Validate : Apply));
        if (!test) Log.Write($"Pantallas: {what}, código {code}");
        return code == 0;
    }

    private static PathInfo WithoutModes(PathInfo p)
    {
        p.source.modeInfoIdx = p.target.modeInfoIdx = NoMode;
        return p;
    }

    private static (uint, int, uint) Key(PathTarget t) => (t.adapterId.Low, t.adapterId.High, t.id);

    private static Target? Describe(PathTarget t)
    {
        var name = new TargetDeviceName
        {
            header = new() { type = 2, size = (uint)Marshal.SizeOf<TargetDeviceName>(), adapterId = t.adapterId, id = t.id }
        };
        return DisplayConfigGetDeviceInfo(ref name) == 0 ? new(name.devicePath ?? "", name.friendlyName ?? "") : null;
    }

    private static (PathInfo[] Paths, ModeInfo[] Modes) Query(uint which)
    {
        // Entre preguntar cuántas hay y pedirlas puede cambiar algo: se repite.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (GetDisplayConfigBufferSizes(which, out var np, out var nm) != 0) break;
            var paths = new PathInfo[np];
            var modes = new ModeInfo[nm];
            if (QueryDisplayConfig(which, ref np, paths, ref nm, modes, 0) == 0) return (paths[..(int)np], modes[..(int)nm]);
        }
        return ([], []);
    }
}
