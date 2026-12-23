using System.Diagnostics;
using Orbe.Input;

namespace Orbe.Tests;

/// <summary>Mide milisegundos: con las demás pruebas a la vez, el equipo tarda en atenderla y parece que falla el puntero.</summary>
[CollectionDefinition("Con cronómetro", DisableParallelization = true)]
public class Timed;

[Collection("Con cronómetro")]
public class PacerTests
{
    [Fact]
    public void Tres_paquetes_juntos_se_reparten_en_vez_de_saltar()
    {
        var pacer = new PointerPacer();
        pacer.Add(30, 0); // tres paquetes de 10 llegados a la vez
        var steps = new List<double>();
        while (!pacer.Idle) steps.Add(pacer.Take(2).X);
        Assert.True(steps[0] < 10, $"El primer paso fue de {steps[0]:0.#}");
        Assert.True(steps.Count >= 8);
        Assert.Equal(30, steps.Sum(), 6);
    }

    [Fact]
    public void Un_movimiento_constante_sale_casi_igual_de_constante()
    {
        var pacer = new PointerPacer();
        var outSteps = new List<double>();
        for (var i = 0; i < 200; i++)
        {
            if (i % 4 == 0) pacer.Add(8, 0); // 8 cuentas cada 8 ms, revisado cada 2 ms
            outSteps.Add(pacer.Take(2).X);
        }
        var steady = outSteps.Skip(40).ToList();
        Assert.InRange(steady.Min(), 1.3, 2.0);
        Assert.InRange(steady.Max(), 2.0, 2.8);
    }

    [Fact]
    public void Soltarlo_todo_vacia_lo_pendiente()
    {
        var pacer = new PointerPacer();
        pacer.Add(5, -7);
        Assert.Equal((5.0, -7.0), pacer.TakeAll());
        Assert.True(pacer.Idle);
    }

    [Fact]
    public void El_hilo_suelta_poco_a_poco_y_no_pierde_nada()
    {
        var moves = new List<(long At, int X, int Y)>();
        using var pointer = new PacedPointer((x, y) => { lock (moves) moves.Add((Stopwatch.GetTimestamp(), x, y)); }, () => false);
        pointer.Move(40.4, -20.2);
        SpinWait.SpinUntil(() => { lock (moves) return moves.Sum(m => m.X) == 40; }, 2000);
        Thread.Sleep(50);
        lock (moves)
        {
            Assert.Equal(40, moves.Sum(m => m.X));
            Assert.Equal(-20, moves.Sum(m => m.Y));
            Assert.True(moves.Count >= 6, $"Solo {moves.Count} pasos");
            Assert.True(moves.Max(m => m.X) <= 12, $"Un paso de {moves.Max(m => m.X)}");
            var spread = Stopwatch.GetElapsedTime(moves[0].At, moves[^1].At).TotalMilliseconds;
            Assert.InRange(spread, 8, 120);
        }
    }

    [Fact]
    public void Un_clic_suelta_antes_lo_pendiente()
    {
        var moved = 0;
        using var pointer = new PacedPointer((x, _) => Interlocked.Add(ref moved, x), () => false);
        pointer.Move(25, 0);
        pointer.Flush();
        Assert.Equal(25, moved);
    }
}
