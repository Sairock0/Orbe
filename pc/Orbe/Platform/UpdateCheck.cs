using System.Diagnostics;
using System.Net.Http;
using System.Text.Json.Nodes;

namespace Orbe.Platform;

/// <summary>
/// Pregunta a GitHub cuál es la última versión publicada. Solo pregunta: no manda nada del PC y no descarga nada.
/// Lo hace otro proceso que dura un instante, porque cargar lo necesario para hablar con Internet ocuparía memoria todo el día.
/// </summary>
internal static class UpdateCheck
{
    public const string Argument = "--check-update", Home = "https://github.com/Sairock0/Orbe";
    private const string Api = "https://api.github.com/repos/Sairock0/Orbe/releases/latest";

    public static string PageOf(Version version) => $"{Home}/releases/tag/v{version.ToString(3)}";

    /// <summary>El proceso que pregunta: escribe la versión y termina.</summary>
    public static int Run()
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 1 << 20 };
            client.DefaultRequestHeaders.Add("User-Agent", "Orbe"); // GitHub rechaza las peticiones sin nombre.
            if (Parse(client.GetStringAsync(Api).GetAwaiter().GetResult()) is not { } version) return 1;
            Console.Out.WriteLine(version.ToString(3));
            return 0;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return 1; // Sin Internet: se volverá a preguntar mañana.
        }
    }

    /// <summary>La última versión publicada, o null si no se pudo saber.</summary>
    public static async Task<Version?> AskAsync()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, Argument)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true
            })!;
            var line = await process.StandardOutput.ReadLineAsync();
            await process.WaitForExitAsync();
            return ParseVersion(line);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException)
        {
            Log.Error("versiones", e);
            return null;
        }
    }

    internal static Version? Parse(string json)
    {
        try
        {
            return JsonNode.Parse(json) is JsonObject release && release["tag_name"] is JsonValue tag && tag.TryGetValue(out string? name)
                ? ParseVersion(name.TrimStart('v')) : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>Tres números y nada más: con ellos se forma una dirección que se abre en el navegador.</summary>
    internal static Version? ParseVersion(string? text) => Version.TryParse(text, out var version) && version is { Build: >= 0, Revision: < 0 } ? version : null;
}
