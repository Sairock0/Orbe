using Orbe.Input;

namespace Orbe.Tests;

public class InputTests
{
    private readonly RecordingInput _sink = new();
    private static int U(double px) => (int)(px * RemoteInput.Units);

    [Fact]
    public void Un_paquete_perdido_se_recupera_con_el_siguiente()
    {
        var input = new RemoteInput(_sink);
        input.ApplyTotals(1, U(10), U(5), 0, 0);
        input.ApplyTotals(3, U(30), U(15), 0, 0); // el 2 se perdió
        Assert.Equal((30, 15), (_sink.X, _sink.Y));
    }

    [Fact]
    public void Los_paquetes_repetidos_o_desordenados_se_ignoran()
    {
        var input = new RemoteInput(_sink);
        Assert.True(input.ApplyTotals(5, U(50), 0, 0, 0));
        Assert.False(input.ApplyTotals(5, U(50), 0, 0, 0));
        Assert.False(input.ApplyTotals(4, U(40), 0, 0, 0));
        Assert.Equal(50, _sink.X);
    }

    [Fact]
    public void El_total_puede_dar_la_vuelta_sin_saltos()
    {
        var input = new RemoteInput(_sink);
        input.ApplyTotals(1, int.MaxValue, 0, 0, 0);
        var before = _sink.X;
        input.ApplyTotals(2, unchecked(int.MaxValue + U(3)), 0, 0, 0);
        Assert.Equal(3, _sink.X - before, 3);
    }

    [Fact]
    public void La_rueda_acumula_los_pasos_minusculos()
    {
        var input = new RemoteInput(_sink);
        input.ApplyTotals(1, 0, 0, 0, 5);
        Assert.Empty(_sink.Log);
        input.ApplyTotals(2, 0, 0, 0, 12);
        Assert.Equal(["wheel 12 0"], _sink.Log);
    }

    [Fact]
    public void Al_desconectarse_no_queda_nada_pulsado()
    {
        var input = new RemoteInput(_sink);
        input.Button(MouseButton.Left, true);
        input.Hold(0x10, true);
        input.Close();
        Assert.Contains("Left up @0,0", _sink.Log);
        Assert.Contains("10-", _sink.Log);
        input.Click(MouseButton.Left);
        Assert.Equal(4, _sink.Log.Length);
    }

    [Fact]
    public void Ctrl_C_pulsa_y_suelta_en_orden()
    {
        new RemoteInput(_sink).Type("c", [0x11]);
        Assert.Equal(["11+", "43+", "43-", "11-"], _sink.Log);
    }

    [Theory]
    [InlineData("enter", 0x0D)]
    [InlineData("f12", 0x7B)]
    [InlineData("a", 0x41)]
    [InlineData("play", 0xB3)]
    public void Teclas_conocidas(string name, int vk) => Assert.Equal((ushort)vk, Keys.Find(name));

    [Fact]
    public void Las_teclas_desconocidas_se_rechazan()
    {
        Assert.Null(Keys.Find("power"));
        Assert.Null(Keys.Find(null));
    }

    [Fact]
    public void En_un_hueco_entre_monitores_se_queda_en_el_borde()
    {
        var all = new FakeDisplays().All;
        Assert.Equal((0, 20), PointerMath.Clamp(all, -10, 20));         // sale por donde no hay monitor al lado
        Assert.Equal((-500, 90), PointerMath.Clamp(all, -500, 20));     // movimiento amplio: pasa al lateral
        Assert.Equal((2559, 700), PointerMath.Clamp(all, 9000, 700));   // a la derecha de todo
        Assert.Equal((-3000, 500), PointerMath.Clamp(all, -3000, 500)); // dentro de la TV
    }

    [Fact]
    public void La_conversion_a_SendInput_cae_en_el_pixel_exacto()
    {
        const int origin = -5760, size = 8320;
        for (var px = origin; px < origin + size; px++)
        {
            var n = PointerMath.Normalize(px, origin, size);
            Assert.Equal(px - origin, (int)((long)n * size / 65536));
        }
    }

    [Theory]
    [InlineData("TCL TV", true)]
    [InlineData("LG TV SSCR2", true)]
    [InlineData("MONITOR1", false)]
    [InlineData("TVT2400", false)]
    public void Reconoce_la_tele_por_el_nombre(string name, bool tv) => Assert.Equal(tv, (FakeDisplays.Main with { Name = name }).LooksLikeTv);

    /// <summary>El mismo vector está en las pruebas de Android: los dos lados cifran idéntico.</summary>
    [Fact]
    public void El_paquete_cifrado_coincide_con_el_del_telefono()
    {
        using var key = new System.Security.Cryptography.AesGcm([.. Enumerable.Range(0, 32).Select(i => (byte)i)], 16);
        var packet = Orbe.Net.PointerPacket.Seal(key, 0x0102030405060708, 9, 640, -320, 0, 120);
        Assert.Equal("4f520101010203040506070800000000000000093692bba6c13d204f8094c8e4b1e2bdd8be48b7095d1472baa2fd5a225bdca6ae", Convert.ToHexStringLower(packet));
    }
}
