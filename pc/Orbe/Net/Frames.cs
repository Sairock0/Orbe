using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Orbe.Net;

/// <summary>Mensajes sobre TLS: 4 bytes de longitud, 1 byte de tipo y el contenido.</summary>
public static class Frames
{
    public const byte JsonType = 1;

    public static byte[] Encode(JsonObject message)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(message);
        var frame = new byte[5 + body.Length];
        BinaryPrimitives.WriteInt32BigEndian(frame, body.Length + 1);
        frame[4] = JsonType;
        body.CopyTo(frame, 5);
        return frame;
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
    public static ulong Seq(this JsonObject o, string key) => o[key] is JsonValue v && v.TryGetValue(out ulong u) ? u : 0;
}
