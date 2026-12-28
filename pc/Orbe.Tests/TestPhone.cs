using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Web;
using Orbe.Files;
using Orbe.Input;
using Orbe.Net;
using Orbe.Security;

namespace Orbe.Tests;

/// <summary>Un teléfono de mentira que habla el protocolo real.</summary>
internal sealed class TestPhone(Uri pairing) : IDisposable
{
    private readonly System.Collections.Specialized.NameValueCollection _q = HttpUtility.ParseQueryString(pairing.Query);
    private readonly TcpClient _tcp = new();
    private readonly UdpClient _udp = new(new IPEndPoint(IPAddress.Loopback, 0));
    private SslStream? _tls;
    private AesGcm? _key;
    private ulong _sid;

    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Token => _q["t"]!;
    public int Port => int.Parse(_q["p"]!);

    public async Task ConnectAsync()
    {
        await _tcp.ConnectAsync(IPAddress.Loopback, Port);
        _tls = new SslStream(_tcp.GetStream(), false,
            (_, cert, _, _) => AppConfig.Encode(SHA256.HashData(cert!.GetRawCertData())) == _q["f"]);
        await _tls.AuthenticateAsClientAsync("orbe");
    }

    public async Task SendAsync(JsonObject m) => await _tls!.WriteAsync(Frames.Encode(m));

    public async Task<JsonObject?> ReadAsync()
    {
        using var timeout = new CancellationTokenSource(5000);
        return await Frames.ReadAsync(_tls!, 1 << 20, timeout.Token);
    }

    public async Task<JsonObject> ReadUntilAsync(string type)
    {
        while (true)
        {
            var m = await ReadAsync() ?? throw new EndOfStreamException($"Sin '{type}'");
            if ((string?)m["t"] == type) return m;
        }
    }

    public async Task<JsonObject?> HelloAsync(JsonObject first)
    {
        await ConnectAsync();
        first["v"] = 1;
        first["id"] = Id;
        await SendAsync(first);
        var reply = await ReadAsync();
        if ((string?)reply?["t"] == "hello")
        {
            _sid = Convert.ToUInt64((string)reply["udp"]!["sid"]!, 16);
            AppConfig.TryDecode((string)reply["udp"]!["key"]!, out var key);
            _key = new AesGcm(key, 16);
        }
        return reply;
    }

    public Task<JsonObject?> PairAsync(string? token = null) => HelloAsync(new() { ["t"] = "pair", ["token"] = token ?? Token, ["name"] = "Prueba" });
    public Task<JsonObject?> AuthAsync(string secret) => HelloAsync(new() { ["t"] = "auth", ["secret"] = secret });

    public Task<JsonObject?> FilesAsync(string secret) => HelloAsync(new() { ["t"] = "files", ["secret"] = secret });

    /// <summary>Abre una conexión de otra clase, como la de ver la pantalla.</summary>
    public Task<JsonObject?> OpenAsync(JsonObject first) => HelloAsync(first);

    public async Task<(byte Type, byte[] Body)> ReadRawAsync()
    {
        using var timeout = new CancellationTokenSource(5000);
        var header = new byte[Frames.HeaderSize];
        await _tls!.ReadExactlyAsync(header, timeout.Token);
        var body = new byte[System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header) - 1];
        await _tls!.ReadExactlyAsync(body, timeout.Token);
        return (header[4], body);
    }

    public async Task SendDataAsync(byte[] data)
    {
        var frame = new byte[Frames.HeaderSize + data.Length];
        data.CopyTo(frame, Frames.HeaderSize);
        Frames.WriteHeader(frame, Frames.DataType);
        await _tls!.WriteAsync(frame);
    }

    /// <summary>Junta los trozos de un archivo hasta tener <paramref name="length"/> bytes.</summary>
    public async Task<byte[]> ReadDataAsync(long length)
    {
        var all = new MemoryStream();
        var buffer = new byte[FileSession.ChunkSize + Frames.HeaderSize];
        using var timeout = new CancellationTokenSource(20000);
        while (all.Length < length) all.Write(buffer, 0, await Frames.ReadDataAsync(_tls!, buffer, timeout.Token));
        return all.ToArray();
    }

    /// <summary>Como el anterior, sin guardar nada: para archivos grandes.</summary>
    public async Task ReadDataSizeAsync(long length)
    {
        var buffer = new byte[FileSession.ChunkSize + Frames.HeaderSize];
        while (length > 0) length -= await Frames.ReadDataAsync(_tls!, buffer, CancellationToken.None);
    }

    public byte[] Packet(ulong seq, double x, double y) =>
        PointerPacket.Seal(_key!, _sid, seq, (int)(x * RemoteInput.Units), (int)(y * RemoteInput.Units), 0, 0);

    public void SendUdp(byte[] packet) => _udp.Send(packet, new IPEndPoint(IPAddress.Loopback, Port));

    public async Task<byte[]?> ReceiveUdpAsync()
    {
        using var timeout = new CancellationTokenSource(1000);
        try { return (await _udp.ReceiveAsync(timeout.Token)).Buffer; }
        catch (OperationCanceledException) { return null; }
    }

    public void Dispose()
    {
        _tls?.Dispose();
        _tcp.Dispose();
        _udp.Dispose();
    }
}
