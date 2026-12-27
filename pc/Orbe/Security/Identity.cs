using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Orbe.Security;

/// <summary>Certificado propio del PC. Su huella va en el QR: el teléfono solo confía en ese certificado.</summary>
public static class Identity
{
    public static X509Certificate2 LoadOrCreate(string directory)
    {
        var path = Path.Combine(directory, "identidad.bin");
        if (File.Exists(path))
        {
            try
            {
                return Open(ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser));
            }
            catch (CryptographicException)
            {
                // Copiado de otro PC o dañado: se crea una identidad nueva y habrá que emparejar otra vez.
            }
        }
        var pfx = Create();
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(path, ProtectedData.Protect(pfx, null, DataProtectionScope.CurrentUser));
        return Open(pfx);
    }

    /// <summary>El certificado con su clave, tal cual. Null si aún no hay o no es de esta cuenta.</summary>
    internal static byte[]? ReadPfx(string directory)
    {
        try
        {
            return ProtectedData.Unprotect(File.ReadAllBytes(Path.Combine(directory, "identidad.bin")), null, DataProtectionScope.CurrentUser);
        }
        catch (Exception e) when (e is IOException or CryptographicException)
        {
            return null;
        }
    }

    public static string Fingerprint(X509Certificate2 certificate) => AppConfig.Encode(SHA256.HashData(certificate.RawData));

    internal static byte[] Create()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=Orbe", key, HashAlgorithmName.SHA256);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-2), DateTimeOffset.UtcNow.AddYears(30));
        return certificate.Export(X509ContentType.Pfx);
    }

    internal static X509Certificate2 Open(byte[] pfx) =>
        X509CertificateLoader.LoadPkcs12(pfx, null, X509KeyStorageFlags.UserKeySet);
}
