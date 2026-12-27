using System.IO.Enumeration;
using System.Runtime.InteropServices;
using System.Text;

namespace Orbe.Files;

/// <summary>Carpeta conocida de Windows. El nombre visible lo pone el teléfono, en su idioma.</summary>
public sealed record Place(string Kind, string Path);

public sealed record Drive(string Path, string Label, long Size, long Free);

public readonly record struct Item(string Name, bool Folder, long Size, DateTimeOffset Modified);

/// <summary>Lo que se puede ver y recibir del disco. Aquí no hay nada que borre, mueva ni sobrescriba lo que ya existía.</summary>
internal static class Folders
{
    private const int MaxName = 200;
    private const string PartPrefix = "~orbe-", PartSuffix = ".tmp";

    /// <summary>Lo mismo que enseña el Explorador: ni ocultos ni del sistema.</summary>
    private static readonly EnumerationOptions Visible = new()
    {
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
        IgnoreInaccessible = false // Solo afecta a la propia carpeta: sin permiso se dice, no se enseña vacía.
    };

    public static string Downloads
    {
        get
        {
            var id = new Guid("374DE290-123F-4565-9164-39C4925E467B");
            return SHGetKnownFolderPath(id, 0, 0, out var path) == 0 ? path : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }
    }

    public static IReadOnlyList<Place> Places() =>
    [
        .. new Place[]
        {
            new("desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)),
            new("downloads", Downloads),
            new("documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
            new("pictures", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)),
            new("videos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)),
            new("music", Environment.GetFolderPath(Environment.SpecialFolder.MyMusic))
        }.Where(p => p.Path.Length > 0 && Directory.Exists(p.Path))
    ];

    /// <summary>Un disco dormido o una unidad de red apagada pueden tardar mucho en contestar: pasado un momento, salen sin nombre ni tamaño.</summary>
    public static async Task<IReadOnlyList<Drive>> DrivesAsync()
    {
        var limit = Task.Delay(1500);
        var asking = DriveInfo.GetDrives().Select(d => (Info: d, Answer: Task.Run(() => Describe(d)))).ToList();
        await Task.WhenAny(Task.WhenAll(asking.Select(a => a.Answer)), limit);
        return [.. asking.Select(a => a.Answer.IsCompleted ? a.Answer.Result : new Drive(a.Info.Name, "", 0, 0)).OfType<Drive>()];
    }

    private static Drive? Describe(DriveInfo d)
    {
        try
        {
            return d.IsReady ? new Drive(d.Name, d.VolumeLabel, d.TotalSize, d.AvailableFreeSpace) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static IEnumerable<Item> List(string path) =>
        new FileSystemEnumerable<Item>(path, (ref FileSystemEntry e) => new(e.FileName.ToString(), e.IsDirectory, e.IsDirectory ? 0 : e.Length, e.LastWriteTimeUtc), Visible)
            .Where(i => IsText(i.Name) && !(i.Name.StartsWith(PartPrefix) && i.Name.EndsWith(PartSuffix)));

    /// <summary>Nombre de lo que está llegando. No se enseña en el teléfono hasta que recibe el suyo.</summary>
    public static string PartName() => $"{PartPrefix}{Guid.NewGuid():N}{PartSuffix}";

    // Windows admite nombres con medio carácter; no se pueden escribir en un mensaje ni volver a pedir.
    private static bool IsText(string name)
    {
        foreach (var rune in name.EnumerateRunes())
            if (rune == Rune.ReplacementChar) return false;
        return true;
    }

    /// <summary>La ruta tal como la entiende Windows, o null si no es de un disco: relativa, dispositivo, tubería…</summary>
    public static string? Clean(string? path)
    {
        if (path is not { Length: > 0 and < 32000 } || path.Contains('\0') || !Path.IsPathFullyQualified(path)) return null;
        var full = Path.GetFullPath(path);
        // Se dice lo que vale y no lo que no: Windows entiende varias formas de nombrar un dispositivo ("\\?\", "\\.\", "\??\"…).
        var disk = full.Length >= 3 && char.IsAsciiLetter(full[0]) && full[1] == ':' && full[2] == '\\';
        var network = full.Length >= 3 && full.StartsWith(@"\\") && full[2] is not ('?' or '.' or '\\');
        return (disk || network) && full.IndexOf(':', 2) < 0 ? full : null; // Otro ":" sería un contenido oculto dentro de un archivo.
    }

    /// <summary>Un nombre válido en Windows a partir del que manda el teléfono. Nunca puede señalar a otra carpeta.</summary>
    public static string SafeName(string? name)
    {
        var bad = Path.GetInvalidFileNameChars();
        var clean = new string([.. (name ?? "").Select(c => bad.Contains(c) || char.IsControl(c) || Reorders(c) ? '_' : c)]).Trim().TrimEnd('.', ' ');
        var extension = Path.GetExtension(clean);
        if (extension.Length > 20) extension = "";
        var stem = clean[..^extension.Length];
        if (stem.Length + extension.Length > MaxName) stem = stem[..(MaxName - extension.Length)].TrimEnd('.', ' ');
        if (stem.Length > 0 && char.IsHighSurrogate(stem[^1])) stem = stem[..^1];
        if (stem.Length == 0) (stem, extension) = (extension.Length > 1 ? extension : "archivo", ""); // ".gitignore" es un nombre entero.
        return (IsDevice(stem.Split('.')[0].TrimEnd()) ? "_" : "") + stem + extension;
    }

    /// <summary>Los signos invisibles que dan la vuelta al texto: con ellos, "foto?gpj.exe" se ve como "fotoexe.jpg".</summary>
    private static bool Reorders(char c) => c is '\u061C' or '\u200E' or '\u200F' or (>= '\u202A' and <= '\u202E') or (>= '\u2066' and <= '\u2069');

    /// <summary>
    /// Anota en el archivo que vino de fuera, como hacen los navegadores: así Windows avisa antes de abrir un programa que llegó
    /// del teléfono. En un disco que no admite la marca (FAT32, exFAT) se queda sin ella.
    /// </summary>
    public static void MarkAsReceived(string path)
    {
        try
        {
            File.WriteAllText(path + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
        }
    }

    private static bool IsDevice(string stem) => stem.ToUpperInvariant() is "CON" or "PRN" or "AUX" or "NUL" ||
        stem.Length == 4 && stem[..3].ToUpperInvariant() is "COM" or "LPT" && (char.IsDigit(stem[3]) || stem[3] is '¹' or '²' or '³');

    /// <summary>Le pone su nombre a un archivo ya recibido. Si ese nombre existe, "foto (1).jpg", "foto (2).jpg"…</summary>
    public static string Settle(string temporary, string folder, string name)
    {
        var (stem, extension) = (Path.GetFileNameWithoutExtension(name), Path.GetExtension(name));
        for (var n = 0; ; n++)
        {
            var final = n == 0 ? name : $"{stem} ({n}){extension}";
            var target = Path.Combine(folder, final);
            if (Path.Exists(target)) continue;
            try
            {
                File.Move(temporary, target, overwrite: false);
                return final;
            }
            catch (IOException) when (Path.Exists(target) && n < 10000)
            {
                // Alguien creó ese nombre justo ahora: se prueba el siguiente.
            }
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath(in Guid id, uint flags, nint token, [MarshalAs(UnmanagedType.LPWStr)] out string path);
}
