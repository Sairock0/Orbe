using System.Security.Cryptography;
using System.Text.Json;
using Orbe.Platform;
using Orbe.Security;

namespace Orbe.SignIn;

/// <summary>
/// Lo que necesita el servicio para atender a los teléfonos antes de que nadie entre en Windows: la identidad de este PC y las
/// huellas de las claves de los teléfonos emparejados. Nunca la contraseña de Windows, que no se guarda en ningún sitio.
/// La identidad de siempre está cifrada con la cuenta de la persona, y hasta que entra no se puede abrir: aquí va cifrada con el PC,
/// en su misma carpeta, que solo pueden leer ella, el sistema y los administradores.
/// </summary>
internal sealed record SignInAccess(string PcId, byte[] Pfx, IReadOnlyList<PairedDevice> Devices)
{
    private const int MaxBytes = 256 * 1024;

    private static string PathIn(string directory) => Path.Combine(directory, "inicio.bin");

    public static void Write(string directory, AppConfig config)
    {
        if (Identity.ReadPfx(directory) is not { } pfx) return;
        var data = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(new SignInAccess(config.PcId, pfx, config.Devices)), null, DataProtectionScope.LocalMachine);
        var path = PathIn(directory);
        File.WriteAllBytes(path + ".tmp", data);
        File.Move(path + ".tmp", path, overwrite: true);
    }

    /// <summary>Null si no hay, si no se entiende o si ningún teléfono está emparejado. Aquí nunca se escribe en la carpeta de la persona.</summary>
    public static SignInAccess? Read(string directory)
    {
        try
        {
            var file = new FileInfo(PathIn(directory));
            if (!file.Exists || file.Length > MaxBytes) return null;
            var data = ProtectedData.Unprotect(File.ReadAllBytes(file.FullName), null, DataProtectionScope.LocalMachine);
            return JsonSerializer.Deserialize<SignInAccess>(data) is { PcId.Length: > 0, Pfx.Length: > 0, Devices.Count: > 0 } access ? access : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or JsonException)
        {
            Log.Write($"No se pudo leer el acceso: {e.GetType().Name}");
            return null;
        }
    }

    public static void Delete(string directory)
    {
        try
        {
            File.Delete(PathIn(directory));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
