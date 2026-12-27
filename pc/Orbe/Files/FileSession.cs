using System.Buffers;
using System.Runtime.InteropServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Orbe.Net;
using Orbe.Platform;

namespace Orbe.Files;

/// <summary>
/// Una conexión solo para archivos: mirar carpetas, abrir y copiar. Va aparte de la de las órdenes para que un disco
/// lento o un archivo enorme nunca hagan esperar a un clic. Atiende una petición detrás de otra.
/// </summary>
internal sealed class FileSession(Stream stream, Func<string, Task<bool>> open)
{
    public const int ChunkSize = 64 * 1024;
    private const int MaxItems = 20_000, PageItems = 400;
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(60), StallTimeout = TimeSpan.FromSeconds(60);
    private static readonly JsonWriterOptions Compact = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    // Un solo búfer para toda la conexión: copiar un archivo de gigas no crea basura que limpiar.
    private readonly byte[] _buffer = new byte[Frames.HeaderSize + ChunkSize];

    public async Task RunAsync(CancellationToken stop)
    {
        while (true)
        {
            JsonObject? request;
            using (var idle = CancellationTokenSource.CreateLinkedTokenSource(stop))
            {
                idle.CancelAfter(IdleTimeout);
                try
                {
                    request = await Frames.ReadAsync(stream, 64 * 1024, idle.Token);
                }
                catch (OperationCanceledException) when (!stop.IsCancellationRequested)
                {
                    return; // El teléfono ya no la usa; si vuelve a hacer falta, abre otra.
                }
            }
            if (request is null) return;
            using var stall = CancellationTokenSource.CreateLinkedTokenSource(stop);
            stall.CancelAfter(StallTimeout);
            try
            {
                await HandleAsync(request, stall);
            }
            catch (DiskException e)
            {
                // Al registro va solo el tipo de fallo: los nombres de los archivos son cosa del dueño.
                Log.Write($"archivos: {request.Text("t")}: {e.Why} (0x{e.InnerException?.HResult ?? 0:X8})");
                await ReplyAsync(new() { ["t"] = "error", ["why"] = e.Why }, stall.Token);
                if (e.Broken) return; // A media copia ya no se sabe qué parte del flujo es qué: se corta.
            }
        }
    }

    private Task HandleAsync(JsonObject m, CancellationTokenSource stall) => m.Text("t") switch
    {
        "roots" => RootsAsync(stall.Token),
        "list" => ListAsync(PathOf(m), stall),
        "open" => OpenAsync(PathOf(m), stall.Token),
        "get" => GetAsync(PathOf(m), m.Long("from"), stall),
        "put" => PutAsync(m, stall),
        _ => throw new DiskException("bad")
    };

    private static string PathOf(JsonObject m) => Folders.Clean(m.Text("path")) ?? throw new DiskException("bad");

    private async Task ReplyAsync(JsonObject message, CancellationToken ct) => await stream.WriteAsync(Frames.Encode(message), ct);

    private async Task RootsAsync(CancellationToken ct)
    {
        var drives = await Folders.DrivesAsync();
        await ReplyAsync(new()
        {
            ["t"] = "roots",
            ["places"] = new JsonArray([.. Folders.Places().Select(p => (JsonNode)new JsonObject { ["k"] = p.Kind, ["path"] = p.Path })]),
            ["drives"] = new JsonArray([.. drives.Select(d => (JsonNode)new JsonObject { ["path"] = d.Path, ["n"] = d.Label, ["s"] = d.Size, ["f"] = d.Free })])
        }, ct);
    }

    /// <summary>La carpeta sale en trozos según se lee: una con miles de archivos no se junta entera en memoria.</summary>
    private async Task ListAsync(string path, CancellationTokenSource stall)
    {
        var page = new ArrayBufferWriter<byte>(32 * 1024);
        using var items = Disk(() => Folders.List(path).GetEnumerator());
        var total = 0;
        while (true)
        {
            page.ResetWrittenCount();
            page.GetSpan(Frames.HeaderSize);
            page.Advance(Frames.HeaderSize);
            bool more = true, cut = false;
            using (var json = new Utf8JsonWriter(page, Compact))
            {
                json.WriteStartObject();
                json.WriteString("t", "list");
                json.WriteStartArray("items");
                for (var n = 0; n < PageItems; n++)
                {
                    more = Disk(items.MoveNext);
                    if (!more) break;
                    if (++total > MaxItems)
                    {
                        (more, cut) = (false, true);
                        break;
                    }
                    var item = items.Current;
                    json.WriteStartObject();
                    json.WriteString("n", item.Name);
                    if (item.Folder) json.WriteNumber("d", 1);
                    else json.WriteNumber("s", item.Size);
                    json.WriteNumber("m", item.Modified.ToUnixTimeMilliseconds());
                    json.WriteEndObject();
                }
                json.WriteEndArray();
                if (more) json.WriteNumber("more", 1);
                if (cut) json.WriteNumber("cut", 1);
                json.WriteEndObject();
            }
            Frames.WriteHeader(MemoryMarshal.AsMemory(page.WrittenMemory).Span, Frames.JsonType);
            await stream.WriteAsync(page.WrittenMemory, stall.Token);
            if (!more) return;
            stall.CancelAfter(StallTimeout);
        }
    }

    private async Task OpenAsync(string path, CancellationToken ct)
    {
        if (!Path.Exists(path)) throw new DiskException("missing");
        if (!await open(path)) throw new DiskException("open");
        await ReplyAsync(new() { ["t"] = "done" }, ct);
    }

    /// <summary>Del PC al teléfono. <paramref name="from"/>: por dónde seguir si la Wi-Fi se cortó a medias.</summary>
    private async Task GetAsync(string path, long from, CancellationTokenSource stall)
    {
        await using var file = Disk(() => new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.ReadWrite | FileShare.Delete, // Aunque otro programa lo tenga abierto.
            Options = FileOptions.Asynchronous | FileOptions.SequentialScan, BufferSize = 0
        }));
        var size = Disk(() => file.Length);
        if (from < 0 || from > size) throw new DiskException("changed");
        file.Position = from;
        await ReplyAsync(new() { ["t"] = "file", ["s"] = size, ["m"] = Disk(() => new DateTimeOffset(File.GetLastWriteTimeUtc(file.SafeFileHandle)).ToUnixTimeMilliseconds()) }, stall.Token);
        for (var left = size - from; left > 0;)
        {
            stall.CancelAfter(StallTimeout);
            var n = await DiskAsync(file.ReadAsync(_buffer.AsMemory(Frames.HeaderSize, (int)Math.Min(ChunkSize, left)), stall.Token));
            if (n == 0) throw new DiskException("changed", broken: true); // Alguien lo recortó mientras se copiaba.
            Frames.WriteHeader(_buffer.AsSpan(0, Frames.HeaderSize + n), Frames.DataType);
            await stream.WriteAsync(_buffer.AsMemory(0, Frames.HeaderSize + n), stall.Token);
            left -= n;
        }
    }

    /// <summary>Del teléfono al PC. Se escribe con otro nombre y solo recibe el suyo cuando ha llegado entero.</summary>
    private async Task PutAsync(JsonObject m, CancellationTokenSource stall)
    {
        var folder = m.Text("path") is { Length: > 0 } ? PathOf(m) : Folders.Downloads;
        var (name, size) = (Folders.SafeName(m.Text("name")), m.Long("s"));
        if (!Directory.Exists(folder)) throw new DiskException("missing");
        var temporary = Path.Combine(folder, Folders.PartName());
        var final = "";
        try
        {
            // Reservar el sitio desde el principio: si no cabe, se sabe antes de mandar nada. El tamaño es solo una pista:
            // algunas apps de Android lo dicen mal. Que está entero lo dice el trozo vacío del final.
            await using (var file = Disk(() => new FileStream(temporary, new FileStreamOptions
            {
                Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None,
                Options = FileOptions.Asynchronous, BufferSize = 0, PreallocationSize = Math.Max(0, size)
            })))
            {
                await ReplyAsync(new() { ["t"] = "go" }, stall.Token);
                while (true)
                {
                    stall.CancelAfter(StallTimeout);
                    var n = await Frames.ReadDataAsync(stream, _buffer, stall.Token);
                    if (n == 0) break;
                    await DiskAsync(file.WriteAsync(_buffer.AsMemory(0, n), stall.Token));
                }
            }
            Folders.MarkAsReceived(temporary); // Antes que la fecha: escribir la marca la cambia.
            if (m.Long("m") is > 0 and < 32_503_680_000_000 and var modified) // La fecha de la foto, no la de la copia.
                Disk(() => { File.SetLastWriteTimeUtc(temporary, DateTimeOffset.FromUnixTimeMilliseconds(modified).UtcDateTime); return 0; });
            final = Disk(() => Folders.Settle(temporary, folder, name));
        }
        finally
        {
            if (final.Length == 0) Discard(temporary);
        }
        await ReplyAsync(new() { ["t"] = "done", ["name"] = final }, stall.Token);
    }

    /// <summary>Quita la copia a medias que hizo esta misma conexión. Es lo único que Orbe borra.</summary>
    private static void Discard(string temporary)
    {
        try
        {
            File.Delete(temporary);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write($"archivos: quedó una copia a medias (0x{e.HResult:X8})");
        }
    }

    // --- Fallos del disco, separados de los de la red ---

    private static T Disk<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (Exception e) when (IsDisk(e))
        {
            throw new DiskException(Why(e), e);
        }
    }

    private static async ValueTask<int> DiskAsync(ValueTask<int> action)
    {
        try
        {
            return await action;
        }
        catch (Exception e) when (IsDisk(e))
        {
            throw new DiskException(Why(e), e, broken: true);
        }
    }

    private static async ValueTask DiskAsync(ValueTask action)
    {
        try
        {
            await action;
        }
        catch (Exception e) when (IsDisk(e))
        {
            throw new DiskException(Why(e), e, broken: true);
        }
    }

    private static bool IsDisk(Exception e) => e is IOException or UnauthorizedAccessException or System.Security.SecurityException or NotSupportedException or ArgumentException;

    private static string Why(Exception e) => (e, e.HResult & 0xFFFF) switch
    {
        (UnauthorizedAccessException or System.Security.SecurityException, _) => "access",
        (FileNotFoundException or DirectoryNotFoundException or DriveNotFoundException, _) => "missing",
        (_, 32 or 33) => "busy", // Otro programa lo tiene bloqueado.
        (_, 39 or 112) => "full",
        (_, 223) => "toobig", // Un pendrive FAT32 no admite más de 4 GB por archivo.
        _ => "disk"
    };

    /// <summary>Un fallo que se le cuenta al teléfono. <see cref="Broken"/>: ocurrió con la copia empezada.</summary>
    private sealed class DiskException(string why, Exception? inner = null, bool broken = false) : Exception(null, inner)
    {
        public string Why => why;
        public bool Broken => broken;
    }
}
