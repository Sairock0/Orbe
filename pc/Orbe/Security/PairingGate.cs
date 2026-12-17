using System.Security.Cryptography;

namespace Orbe.Security;

/// <summary>Código de un solo uso que va en el QR. Solo vale mientras la ventana está abierta.</summary>
public sealed class PairingGate
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    private readonly Lock _gate = new();
    private byte[]? _token;
    private DateTime _expires;

    public string Open()
    {
        lock (_gate)
        {
            _token = RandomNumberGenerator.GetBytes(16);
            _expires = DateTime.UtcNow + Lifetime;
            return AppConfig.Encode(_token);
        }
    }

    public void Close()
    {
        lock (_gate) _token = null;
    }

    public bool TryConsume(string token)
    {
        if (!AppConfig.TryDecode(token, out var bytes)) return false;
        lock (_gate)
        {
            if (_token is null || DateTime.UtcNow > _expires || !CryptographicOperations.FixedTimeEquals(_token, bytes)) return false;
            _token = null;
            return true;
        }
    }
}
