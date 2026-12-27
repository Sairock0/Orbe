using System.Runtime.InteropServices;
using Orbe.Input;

namespace Orbe.Tests;

public sealed class DisplaySetupTests
{
    private static Native.ModeInfo At(int x, int y) => new() { infoType = 1, x = x, y = y };

    [Fact]
    public void Las_estructuras_miden_lo_que_Windows_espera()
    {
        Assert.Equal((72, 64), (Marshal.SizeOf<Native.PathInfo>(), Marshal.SizeOf<Native.ModeInfo>()));
        Assert.Equal((28, 32), ((int)Marshal.OffsetOf<Native.ModeInfo>("x"), (int)Marshal.OffsetOf<Native.ModeInfo>("y")));
    }

    [Fact]
    public void Al_desactivar_la_principal_otra_ocupa_su_sitio_y_las_demas_la_siguen()
    {
        Native.ModeInfo[] modes = [At(0, 0), At(-1920, 90), At(-5760, 86)];
        DisplaySetup.KeepPrimary([1, 2], modes);
        Assert.Equal((0, 0, -3840, -4), (modes[1].x, modes[1].y, modes[2].x, modes[2].y));
    }

    [Fact]
    public void Si_la_principal_sigue_nada_se_mueve()
    {
        Native.ModeInfo[] modes = [At(0, 0), At(-1920, 90), At(-5760, 86)];
        DisplaySetup.KeepPrimary([2, 0, 0xFFFFFFFF], modes);
        Assert.Equal((0, -5760, 86), (modes[0].x, modes[2].x, modes[2].y));
    }

    /// <summary>Con las pantallas de este PC, pero solo preguntando a Windows si lo aceptaría: no cambia nada.</summary>
    [Fact]
    public void Windows_aceptaria_activar_y_desactivar_las_pantallas_de_este_PC()
    {
        var used = DisplaySetup.InUse().Values.ToList();
        foreach (var off in DisplaySetup.Disabled()) Assert.True(DisplaySetup.Enable(off.Path, true, test: true), off.Name);
        if (used.Count == 1) Assert.False(DisplaySetup.Enable(used[0].Path, false, test: true));
        else foreach (var on in used) Assert.True(DisplaySetup.Enable(on.Path, false, test: true), on.Name);
        Assert.Equal(used, DisplaySetup.InUse().Values);
    }
}
