using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Orbe.Platform;

namespace Orbe.UI;

/// <summary>Un teléfono de la lista de la ventana.</summary>
internal sealed record PhoneRow(string Id, string Name, bool Connected, DateTime LastSeen);

/// <summary>Todo lo que la ventana necesita saber para pintarse.</summary>
/// <param name="Listening">False mientras falta el permiso del firewall.</param>
/// <param name="PairingUri">Enlace nuevo para el QR, o null si sigue valiendo el que se ve.</param>
internal sealed record PcState(bool Spanish, bool Listening, IReadOnlyList<PhoneRow> Phones, string? PairingUri)
{
    /// <summary>Versión nueva publicada, si la hay.</summary>
    public string? Latest { get; init; }
    /// <summary>Se eligió usar Orbe sin instalarlo.</summary>
    public bool Portable { get; init; }
    public bool CheckUpdates { get; init; } = true;

    public JsonObject ToJson() => new()
    {
        ["t"] = "state", ["es"] = Spanish, ["listening"] = Listening, ["uri"] = PairingUri,
        ["latest"] = Latest, ["portable"] = Portable, ["updates"] = CheckUpdates,
        ["phones"] = new JsonArray([.. Phones.Select(p => (JsonNode)new JsonObject
        {
            ["id"] = p.Id, ["name"] = p.Name, ["on"] = p.Connected, ["seen"] = p.LastSeen.ToString("O", CultureInfo.InvariantCulture)
        })])
    };

    public static PcState From(JsonObject m) => new((bool)m["es"]!, (bool)m["listening"]!,
        [.. m["phones"]!.AsArray().Select(p => new PhoneRow((string)p!["id"]!, (string)p["name"]!, (bool)p["on"]!,
            DateTime.Parse((string)p["seen"]!, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)))],
        (string?)m["uri"])
    {
        Latest = (string?)m["latest"], Portable = (bool)m["portable"]!, CheckUpdates = (bool)m["updates"]!
    };
}

/// <summary>
/// La ventana vive en otro proceso: al cerrarla, Windows recupera toda su memoria y en segundo plano solo queda lo que
/// atiende al teléfono. Se hablan por la entrada y la salida estándar, un mensaje por línea. Si uno de los dos
/// desaparece, el otro lo nota porque su lado se cierra.
/// </summary>
internal sealed class WindowProcess : IDisposable
{
    public const string Argument = "--window";
    public static readonly Encoding Utf8 = new UTF8Encoding(false);

    private readonly Process _process;
    // Se escribe desde otra tarea: una ventana atascada no puede dejar esperando a este lado.
    private readonly Channel<string> _outbox = Channel.CreateBounded<string>(new BoundedChannelOptions(256) { SingleReader = true });

    /// <param name="received">Mensaje de la ventana. Llega desde otro hilo.</param>
    /// <param name="closed">La ventana ya no existe. Llega desde otro hilo.</param>
    public WindowProcess(StartupOptions options, Action<JsonObject> received, Action closed)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true,
            StandardInputEncoding = Utf8, StandardOutputEncoding = Utf8
        };
        foreach (var argument in options.ForWindow()) start.ArgumentList.Add(argument);
        _process = Process.Start(start)!;
        Foreground.Allow(_process.Id);
        _ = Task.Run(WriteAsync);
        _ = Task.Run(async () =>
        {
            try
            {
                while (await _process.StandardOutput.ReadLineAsync() is { } line)
                    if (Parse(line) is { } message) received(message);
            }
            catch (Exception e)
            {
                Log.Error("ventana", e);
            }
            _outbox.Writer.TryComplete();
            closed();
        });
    }

    public void Send(JsonObject message) => _outbox.Writer.TryWrite(message.ToJsonString());

    /// <summary>Trae delante la ventana que ya está abierta.</summary>
    public void Show()
    {
        Foreground.Allow(_process.Id);
        Send(new JsonObject { ["t"] = "show" });
    }

    /// <summary>Cierra la ventana si sigue abierta.</summary>
    public void Dispose()
    {
        _outbox.Writer.TryComplete(); // Al acabar de escribir se cierra su entrada, y la ventana entiende que debe irse.
        try
        {
            if (!_process.WaitForExit(2000)) _process.Kill();
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
        }
        _process.Dispose();
    }

    private async Task WriteAsync()
    {
        try
        {
            await foreach (var line in _outbox.Reader.ReadAllAsync())
            {
                await _process.StandardInput.WriteLineAsync(line);
                await _process.StandardInput.FlushAsync();
            }
            _process.StandardInput.Close();
        }
        catch (Exception e) when (e is IOException or InvalidOperationException)
        {
            // La ventana se cerró mientras se le escribía.
        }
    }

    internal static JsonObject? Parse(string line)
    {
        try
        {
            return JsonNode.Parse(line) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>Windows solo deja ponerse delante a quien el usuario acaba de tocar; ese permiso se puede ceder a otro proceso.</summary>
internal static class Foreground
{
    public static void AllowAnyone() => AllowSetForegroundWindow(-1);
    public static void Allow(int process) => AllowSetForegroundWindow(process);

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int process);
}
