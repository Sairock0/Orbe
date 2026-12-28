using System.Buffers.Binary;
using System.Diagnostics;
using Orbe.Net;
using Orbe.Platform;

namespace Orbe.View;

/// <summary>Quien mira la pantalla: otro proceso o, en las pruebas, uno de mentira. Se hablan con los mensajes de <see cref="Frames"/>.</summary>
public interface IViewer : IDisposable
{
    Stream Output { get; }
    Stream Orders { get; }
}

/// <param name="Display">Monitor que se quiere ver; vacío, el principal.</param>
/// <param name="Width">Lo más grande que el teléfono sabe mostrar.</param>
public sealed record ViewRequest(string Display, int Width, int Height);

/// <summary><see cref="ScreenStreamer"/> en marcha. Al cerrarle la entrada, termina.</summary>
internal sealed class ViewProcess : IViewer
{
    private readonly Process _process;

    public ViewProcess(ViewRequest request, bool pattern = false)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true };
        foreach (var argument in (string[])[ScreenStreamer.Argument, "--display", request.Display, "--width", $"{request.Width}", "--height", $"{request.Height}"])
            start.ArgumentList.Add(argument);
        if (pattern) start.ArgumentList.Add("--pattern");
        _process = Process.Start(start)!;
    }

    public Stream Output => _process.StandardOutput.BaseStream;
    public Stream Orders => _process.StandardInput.BaseStream;

    public void Dispose()
    {
        try
        {
            _process.StandardInput.Close();
        }
        catch (Exception e) when (e is IOException or InvalidOperationException)
        {
        }
        _ = Task.Run(() =>
        {
            using (_process)
            {
                try
                {
                    if (!_process.WaitForExit(3000)) _process.Kill();
                }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                }
            }
        });
    }
}

/// <summary>
/// La conexión por la que un teléfono ve la pantalla. Aquí el vídeo solo pasa de largo, a trozos: el programa de fondo ni lo
/// entiende ni lo guarda.
/// </summary>
internal sealed class ViewSession(Stream phone, IViewer viewer)
{
    private const int MaxFrame = 8 * 1024 * 1024, MaxOrder = 4096;
    /// <summary>El teléfono contesta cada imagen y, con la pantalla quieta, da señales cada pocos segundos.</summary>
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(12);

    private readonly byte[] _buffer = new byte[64 * 1024];

    public async Task RunAsync(CancellationToken stop)
    {
        using var end = CancellationTokenSource.CreateLinkedTokenSource(stop);
        Task[] ways = [SendVideoAsync(end.Token), ReadOrdersAsync(end.Token)];
        try
        {
            await await Task.WhenAny(ways);
        }
        finally
        {
            end.Cancel();
            viewer.Dispose();
            await Task.WhenAll(ways).ContinueWith(t => _ = t.Exception, TaskScheduler.Default);
        }
    }

    private async Task SendVideoAsync(CancellationToken ct)
    {
        await Task.Yield(); // Leer de otro proceso puede bloquear.
        while (true)
        {
            var read = await viewer.Output.ReadAtLeastAsync(_buffer.AsMemory(0, Frames.HeaderSize), Frames.HeaderSize, throwOnEndOfStream: false, ct);
            if (read < Frames.HeaderSize) return;
            var left = BinaryPrimitives.ReadInt32BigEndian(_buffer) - 1;
            if (left is < 0 or > MaxFrame) throw new InvalidDataException("Imagen demasiado grande");
            for (var at = Frames.HeaderSize; ; at = 0)
            {
                var part = Math.Min(left, _buffer.Length - at);
                await viewer.Output.ReadExactlyAsync(_buffer.AsMemory(at, part), ct);
                await phone.WriteAsync(_buffer.AsMemory(0, at + part), ct);
                left -= part;
                if (left == 0) break;
            }
        }
    }

    private async Task ReadOrdersAsync(CancellationToken ct)
    {
        while (true)
        {
            using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
            idle.CancelAfter(IdleTimeout);
            if (await Frames.ReadAsync(phone, MaxOrder, idle.Token) is not { } order) return;
            if (order.Text("t") is not ("got" or "show" or "whole")) continue;
            await viewer.Orders.WriteAsync(Frames.Encode(order), idle.Token);
            await viewer.Orders.FlushAsync(idle.Token);
        }
    }
}
