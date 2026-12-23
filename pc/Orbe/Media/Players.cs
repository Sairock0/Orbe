namespace Orbe.Media;

/// <summary>Un atajo: tecla y modificadores (códigos de tecla virtual de Windows).</summary>
public readonly record struct Combo(ushort Key, params ushort[] Modifiers)
{
    /// <summary>Una tecla multimedia: Windows se la da a quien esté sonando, aunque no esté delante.</summary>
    public bool Anywhere => Key is >= 0xAD and <= 0xB3;
}

/// <summary>Un reproductor y las teclas que entiende. Los botones del teléfono son "acciones"; cada programa las traduce a sus atajos.</summary>
/// <param name="OwnVolume">El volumen se cambia en el mezclador de Windows, solo para este programa.</param>
/// <param name="CanSeek">Admite que Windows le cambie el minuto del video.</param>
public sealed record Player(string Id, string Name, IReadOnlyDictionary<string, Combo> Keys, bool OwnVolume = false, bool CanSeek = true)
{
    /// <summary>Acciones en el orden en que las muestra el teléfono.</summary>
    public static readonly string[] Actions = ["play", "prev", "next", "back", "forward", "fullscreen", "subtitles", "audio", "episodes", "skip"];

    /// <summary>
    /// Siempre disponibles. Al verlas en la lista, el teléfono manda los botones de volumen como acción multimedia (desde 0.4.2).
    /// </summary>
    public static readonly string[] Volume = ["volup", "voldown", "mute"];

    public IEnumerable<string> Can => Actions.Where(Keys.ContainsKey).Concat(Volume);
}

public static class Players
{
    private const ushort Shift = 0x10, Alt = 0x12, Space = 0x20, Left = 0x25, Right = 0x27,
        MediaNext = 0xB0, MediaPrev = 0xB1, MediaPlay = 0xB3;

    private static Combo K(char letter, params ushort[] modifiers) => new(letter, modifiers);

    // Atajos comprobados en la documentación o el código de cada programa.
    // Stremio: shortcuts.json de stremio-web (las flechas saltan 10 s por defecto; Mayús+N, siguiente episodio;
    // S abre el menú de subtítulos, C solo los enciende y apaga; I abre la ficha lateral, que en una serie es la lista de
    // capítulos y temporadas: no hay tecla para el capítulo anterior).
    public static readonly Player Stremio = new("stremio", "Stremio", new Dictionary<string, Combo>
    {
        ["play"] = new(Space), ["back"] = new(Left), ["forward"] = new(Right), ["next"] = K('N', Shift),
        ["fullscreen"] = K('F'), ["subtitles"] = K('S'), ["audio"] = K('A'), ["episodes"] = K('I')
    }, OwnVolume: true);

    // YouTube: J y L saltan 10 s (las flechas solo 5).
    public static readonly Player YouTube = new("youtube", "YouTube", new Dictionary<string, Combo>
    {
        ["play"] = K('K'), ["back"] = K('J'), ["forward"] = K('L'), ["prev"] = K('P', Shift), ["next"] = K('N', Shift),
        ["fullscreen"] = K('F'), ["subtitles"] = K('C')
    }, OwnVolume: true);

    // Netflix: las flechas saltan 10 s; S salta la intro. Si el navegador le mueve el video por su cuenta, su reproductor
    // se para con un error (bugzilla 1880237): la barra solo informa. No tiene tecla para cambiar de capítulo.
    public static readonly Player Netflix = new("netflix", "Netflix", new Dictionary<string, Combo>
    {
        ["play"] = new(Space), ["back"] = new(Left), ["forward"] = new(Right), ["fullscreen"] = K('F'), ["skip"] = K('S')
    }, OwnVolume: true, CanSeek: false);

    // VLC: Alt+flecha es el "salto corto" (10 s); V cambia los subtítulos y B el audio.
    public static readonly Player Vlc = new("vlc", "VLC", new Dictionary<string, Combo>
    {
        ["play"] = new(Space), ["back"] = new(Left, Alt), ["forward"] = new(Right, Alt), ["prev"] = K('P'), ["next"] = K('N'),
        ["fullscreen"] = K('F'), ["subtitles"] = K('V'), ["audio"] = K('B')
    }, OwnVolume: true);

    // Spotify responde a las teclas multimedia, también en el navegador.
    public static readonly Player Spotify = new("spotify", "Spotify", new Dictionary<string, Combo>
    {
        ["play"] = new(MediaPlay), ["prev"] = new(MediaPrev), ["next"] = new(MediaNext)
    }, OwnVolume: true);

    /// <summary>Cualquier otro programa: teclas multimedia y flechas.</summary>
    public static readonly Player Other = new("", "", new Dictionary<string, Combo>
    {
        ["play"] = new(MediaPlay), ["prev"] = new(MediaPrev), ["next"] = new(MediaNext), ["back"] = new(Left), ["forward"] = new(Right)
    });

    private static readonly string[] Browsers = ["chrome", "msedge", "firefox", "brave", "opera", "opera_gx", "vivaldi", "applicationframehost"];

    public static bool IsBrowser(string process) => Browsers.Contains(process.ToLowerInvariant());

    /// <summary>Qué reproductor es la ventana de delante, por el nombre del programa y el título de la ventana.</summary>
    public static Player Match(string process, string title)
    {
        var name = process.ToLowerInvariant();
        if (name.Contains("stremio")) return Stremio;
        if (name is "vlc") return Vlc;
        if (name is "spotify") return Spotify;
        if (!IsBrowser(name)) return Other;
        if (title.Contains("YouTube", StringComparison.OrdinalIgnoreCase)) return YouTube;
        if (title.Contains("Netflix", StringComparison.OrdinalIgnoreCase)) return Netflix;
        if (title.Contains("Spotify", StringComparison.OrdinalIgnoreCase)) return Spotify;
        return Other;
    }

    /// <summary>Lo que se está viendo según el título de la ventana, si el programa lo pone ahí.</summary>
    public static string? TitleFrom(Player player, string title)
    {
        string? Before(string marker)
        {
            var i = title.LastIndexOf(marker, StringComparison.OrdinalIgnoreCase);
            return i > 0 ? title[..i].Trim() : null;
        }
        var shown = player.Id switch
        {
            "youtube" => Before(" - YouTube"),
            // "peli.mkv - VLC media player" o, en español, "peli.mkv - Reproductor multimedia VLC".
            "vlc" => title.LastIndexOf(" - ", StringComparison.Ordinal) is > 0 and var dash && title[dash..].Contains("VLC") ? title[..dash].Trim() : null,
            _ => null
        };
        // YouTube pone "(3) " delante cuando hay notificaciones.
        if (shown is not null && shown.StartsWith('(') && shown.IndexOf(") ", StringComparison.Ordinal) is > 0 and var end) shown = shown[(end + 2)..];
        return string.IsNullOrWhiteSpace(shown) ? null : shown;
    }
}
