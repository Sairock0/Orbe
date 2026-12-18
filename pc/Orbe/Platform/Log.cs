namespace Orbe.Platform;

/// <summary>
/// Registro breve en registro.txt, junto a la configuración, para entender un fallo en el PC de alguien.
/// Nunca guarda claves ni códigos de emparejamiento.
/// </summary>
public static class Log
{
    private const long MaxBytes = 256 * 1024;
    private static readonly Lock Gate = new();
    private static string? _path;

    public static void Open(string directory)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "registro.txt");
        try
        {
            if (File.Exists(path) && new FileInfo(path).Length > MaxBytes)
                File.Move(path, Path.Combine(directory, "registro-anterior.txt"), overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
        _path = path;
    }

    public static void Write(string line)
    {
        if (_path is null) return;
        lock (Gate)
        {
            try
            {
                File.AppendAllText(_path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {line}{Environment.NewLine}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    public static void Error(string where, Exception e) => Write($"{where}: {e.GetType().Name}: {e.Message}");
}
