using System.Security.Cryptography;
using System.Text.Json;

namespace Orbe.Security;

public sealed class PairedDevice
{
    public required string Id { get; init; }
    public required string Name { get; set; }
    public required string SecretHash { get; set; }
    public DateTime Added { get; init; }
    public DateTime LastSeen { get; set; }
}

/// <summary>Configuración del PC y teléfonos emparejados. De cada clave solo se guarda su huella.</summary>
public sealed class AppConfig
{
    private sealed class Data
    {
        public string PcId { get; set; } = "";
        public string? Language { get; set; }
        public List<PairedDevice> Devices { get; set; } = [];
    }

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly Lock _gate = new();
    private readonly string _path;
    private readonly Data _data;

    public AppConfig(string directory)
    {
        Directory.CreateDirectory(directory);
        DirectoryPath = directory;
        _path = Path.Combine(directory, "config.json");
        _data = Load(_path);
        if (_data.PcId.Length == 0)
        {
            _data.PcId = Encode(RandomNumberGenerator.GetBytes(16));
            Save();
        }
    }

    public string DirectoryPath { get; }
    public string PcId => _data.PcId;
    public static string PcName => Environment.MachineName;

    /// <summary>"es", "en" o null para seguir a Windows.</summary>
    public string? Language
    {
        get => _data.Language;
        set { lock (_gate) { _data.Language = value; Save(); } }
    }

    public IReadOnlyList<PairedDevice> Devices { get { lock (_gate) return [.. _data.Devices]; } }

    /// <summary>Registra el teléfono y devuelve su clave. Es la única vez que la clave existe en claro en el PC.</summary>
    public string Pair(string id, string name)
    {
        var secret = RandomNumberGenerator.GetBytes(32);
        lock (_gate)
        {
            _data.Devices.RemoveAll(d => d.Id == id);
            _data.Devices.Add(new PairedDevice
            {
                Id = id, Name = name, SecretHash = Hash(secret), Added = DateTime.UtcNow, LastSeen = DateTime.UtcNow
            });
            Save();
        }
        return Encode(secret);
    }

    public PairedDevice? Authenticate(string id, string secret)
    {
        if (!TryDecode(secret, out var bytes)) return null;
        lock (_gate)
        {
            var device = _data.Devices.Find(d => d.Id == id);
            if (device is null || !CryptographicOperations.FixedTimeEquals(
                    Convert.FromHexString(device.SecretHash), SHA256.HashData(bytes))) return null;
            device.LastSeen = DateTime.UtcNow;
            Save();
            return device;
        }
    }

    public void Remove(string id)
    {
        lock (_gate)
        {
            if (_data.Devices.RemoveAll(d => d.Id == id) > 0) Save();
        }
    }

    private static string Hash(byte[] secret) => Convert.ToHexString(SHA256.HashData(secret));

    public static string Encode(ReadOnlySpan<byte> bytes) => System.Buffers.Text.Base64Url.EncodeToString(bytes);

    public static bool TryDecode(string text, out byte[] bytes)
    {
        try
        {
            bytes = System.Buffers.Text.Base64Url.DecodeFromChars(text);
            return true;
        }
        catch (FormatException)
        {
            bytes = [];
            return false;
        }
    }

    private static Data Load(string path)
    {
        if (!File.Exists(path)) return new Data();
        try
        {
            return JsonSerializer.Deserialize<Data>(File.ReadAllText(path)) ?? new Data();
        }
        catch (JsonException)
        {
            // Un archivo dañado no debe impedir arrancar: se aparta y se vuelve a emparejar.
            File.Move(path, path + ".dañado", overwrite: true);
            return new Data();
        }
    }

    private void Save()
    {
        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(_data, Json));
        File.Move(temp, _path, overwrite: true);
    }
}
