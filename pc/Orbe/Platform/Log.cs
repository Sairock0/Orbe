using System.Text;
using System.Text.RegularExpressions;

namespace Orbe.Platform;

/// <summary>
/// Registro breve en registro.txt, junto a la configuración, para entender un fallo en el PC de alguien.
/// Nunca guarda claves ni códigos de emparejamiento, y tampoco direcciones de la red ni el nombre de la cuenta de Windows:
/// está pensado para poder adjuntarlo en público.
/// </summary>
public static partial class Log
{
    /// <summary>Al llegar aquí se empieza otro archivo y se conserva solo el anterior: nadie puede llenar el disco a base de conexiones.</summary>
    internal const long MaxBytes = 256 * 1024;
    private static readonly string Profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    private static readonly Lock Gate = new();
    private static string? _path;
    private static long _size;

    public static void Open(string directory, string name = "registro")
    {
        Directory.CreateDirectory(directory);
        lock (Gate)
        {
            _path = Path.Combine(directory, name + ".txt");
            var file = new FileInfo(_path);
            _size = file.Exists ? file.Length : 0;
        }
    }

    public static void Write(string line)
    {
        if (_path is null) return;
        lock (Gate)
        {
            try
            {
                if (_size > MaxBytes)
                {
                    File.Move(_path, Path.ChangeExtension(_path, null) + "-anterior.txt", overwrite: true);
                    _size = 0;
                }
                var text = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {Clean(line)}{Environment.NewLine}";
                File.AppendAllText(_path, text);
                _size += Encoding.UTF8.GetByteCount(text);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>
    /// Los mensajes de error de Windows pueden llevar rutas con el nombre de la cuenta, y los de red, direcciones. De una dirección
    /// se deja solo la última cifra, que basta para distinguir dos teléfonos; y todo cabe en una línea corta.
    /// </summary>
    internal static string Clean(string line)
    {
        if (Profile.Length > 3) line = line.Replace(Profile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        line = Address().Replace(line, m => m.Value.StartsWith("127.") ? m.Value : $"x.x.x.{m.Groups[1].Value}");
        line = line.ReplaceLineEndings(" ");
        return line.Length > 500 ? line[..500] : line;
    }

    [GeneratedRegex(@"\b(?:\d{1,3}\.){3}(\d{1,3})\b")] private static partial Regex Address();

    public static void Error(string where, Exception e) => Write($"{where}: {e.GetType().Name}: {e.Message}");
}
