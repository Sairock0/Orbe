using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Orbe.Net;

/// <summary>Mensajes sobre TLS: 4 bytes de longitud, 1 byte de tipo y el contenido.</summary>
public static class Frames
{
    /// <summary>Un trozo de archivo. Solo se usa en las conexiones de archivos; uno vacío significa "ya está todo".</summary>
    public const byte JsonType = 1, DataType = 2;
    public const int HeaderSize = 5;

    public static byte[] Encode(JsonObject message)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(message);
        var frame = new byte[HeaderSize + body.Length];
        body.CopyTo(frame, HeaderSize);
        WriteHeader(frame, JsonType);
        return frame;
    }

    /// <summary>Rellena la cabecera de un mensaje cuyo contenido ya está puesto detrás.</summary>
    public static void WriteHeader(Span<byte> frame, byte type)
    {
        BinaryPrimitives.WriteInt32BigEndian(frame, frame.Length - HeaderSize + 1);
        frame[4] = type;
    }

    /// <summary>Lee un trozo de archivo en <paramref name="buffer"/> y devuelve cuánto ocupa: 0 al terminar.</summary>
    public static async ValueTask<int> ReadDataAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        await stream.ReadExactlyAsync(buffer.AsMemory(0, HeaderSize), ct);
        var length = BinaryPrimitives.ReadInt32BigEndian(buffer) - 1;
        if (buffer[4] != DataType || length < 0 || length > buffer.Length) throw new InvalidDataException("Se esperaba un trozo de archivo");
        await stream.ReadExactlyAsync(buffer.AsMemory(0, length), ct);
        return length;
    }

    /// <summary>Devuelve null si el otro lado cerró la conexión.</summary>
    public static async Task<JsonObject?> ReadAsync(Stream stream, int maxLength, CancellationToken ct)
    {
        while (true)
        {
            var header = new byte[5];
            var read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, ct);
            if (read == 0) return null;
            if (read < header.Length) throw new EndOfStreamException();
            var length = BinaryPrimitives.ReadInt32BigEndian(header) - 1;
            if (length < 0 || length > maxLength) throw new InvalidDataException("Mensaje demasiado grande");
            var body = new byte[length];
            await stream.ReadExactlyAsync(body, ct);
            if (header[4] != JsonType) continue; // Tipos futuros: se ignoran.
            return JsonNode.Parse(body) as JsonObject ?? throw new InvalidDataException("Se esperaba un objeto");
        }
    }
}

internal static class JsonExtensions
{
    public static string? Text(this JsonObject o, string key) => o[key] is JsonValue v && v.TryGetValue(out string? s) ? s : null;
    public static int Int(this JsonObject o, string key) => o[key] is JsonValue v && v.TryGetValue(out int i) ? i : 0;
    public static long Long(this JsonObject o, string key) => o[key] is JsonValue v && v.TryGetValue(out long l) ? l : 0;
    public static ulong Seq(this JsonObject o, string key) => o[key] is JsonValue v && v.TryGetValue(out ulong u) ? u : 0;
}
