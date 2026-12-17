using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Orbe.Net;

/// <summary>
/// Paquete UDP de movimiento: cabecera (20) + totales cifrados con AES-256-GCM (16) + sello (16).
/// El número de secuencia hace de nonce y nunca se repite dentro de una sesión.
/// </summary>
public static class PointerPacket
{
    public const int HeaderSize = 20, BodySize = 16, TagSize = 16, Size = HeaderSize + BodySize + TagSize;
    public const byte Magic0 = (byte)'O', Magic1 = (byte)'R', Version = 1, TypePointer = 1, TypeFind = 2, TypeFound = 3;

    public static bool IsOrbe(ReadOnlySpan<byte> packet, byte type) =>
        packet.Length >= 4 && packet[0] == Magic0 && packet[1] == Magic1 && packet[2] == Version && packet[3] == type;

    public static ulong SessionId(ReadOnlySpan<byte> packet) => BinaryPrimitives.ReadUInt64BigEndian(packet[4..]);

    public static bool TryOpen(AesGcm key, ReadOnlySpan<byte> packet, out ulong seq, out int x, out int y, out int wx, out int wy)
    {
        seq = 0;
        x = y = wx = wy = 0;
        if (packet.Length != Size) return false;
        Span<byte> nonce = stackalloc byte[12], body = stackalloc byte[BodySize];
        packet.Slice(12, 8).CopyTo(nonce[4..]);
        try
        {
            key.Decrypt(nonce, packet.Slice(HeaderSize, BodySize), packet[(HeaderSize + BodySize)..], body, packet[..HeaderSize]);
        }
        catch (CryptographicException)
        {
            return false;
        }
        seq = BinaryPrimitives.ReadUInt64BigEndian(packet[12..]);
        x = BinaryPrimitives.ReadInt32BigEndian(body);
        y = BinaryPrimitives.ReadInt32BigEndian(body[4..]);
        wx = BinaryPrimitives.ReadInt32BigEndian(body[8..]);
        wy = BinaryPrimitives.ReadInt32BigEndian(body[12..]);
        return true;
    }

    public static byte[] Seal(AesGcm key, ulong session, ulong seq, int x, int y, int wx, int wy)
    {
        var packet = new byte[Size];
        (packet[0], packet[1], packet[2], packet[3]) = (Magic0, Magic1, Version, TypePointer);
        BinaryPrimitives.WriteUInt64BigEndian(packet.AsSpan(4), session);
        BinaryPrimitives.WriteUInt64BigEndian(packet.AsSpan(12), seq);
        Span<byte> nonce = stackalloc byte[12], body = stackalloc byte[BodySize];
        BinaryPrimitives.WriteUInt64BigEndian(nonce[4..], seq);
        BinaryPrimitives.WriteInt32BigEndian(body, x);
        BinaryPrimitives.WriteInt32BigEndian(body[4..], y);
        BinaryPrimitives.WriteInt32BigEndian(body[8..], wx);
        BinaryPrimitives.WriteInt32BigEndian(body[12..], wy);
        key.Encrypt(nonce, body, packet.AsSpan(HeaderSize, BodySize), packet.AsSpan(HeaderSize + BodySize), packet.AsSpan(0, HeaderSize));
        return packet;
    }
}
