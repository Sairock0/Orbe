using System.Globalization;

namespace Orbe.UI;

/// <summary>Textos en español o inglés: los del idioma de Windows, salvo que se elija otro en la ventana.</summary>
public static class Texts
{
    public static bool Spanish { get; private set; }

    public static void Use(string? language)
    {
        Spanish = (language ?? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) is "es" or "ca" or "gl" or "eu";
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(Spanish ? "es" : "en"); // Nombres de los meses.
    }

    private static string T(string es, string en) => Spanish ? es : en;

    public static string Scan => T("Escanea con el teléfono", "Scan with your phone");
    public static string ScanHelp => T("Abre Orbe en el teléfono, toca “Conectar un PC” y apunta a este código. Los dos deben usar el mismo router.",
        "Open Orbe on your phone, tap “Connect a PC” and point it at this code. Both must use the same router.");
    public static string Phones => T("Tus teléfonos", "Your phones");
    public static string NoPhones => T("Cuando conectes un teléfono aparecerá aquí.", "Phones you connect will show up here.");
    public static string Connected => T("Conectado", "Connected");
    public static string LastSeen(DateTime when) => T($"Última vez: {when:d MMM, HH:mm}", $"Last seen: {when:MMM d, HH:mm}");
    public static string Remove => T("Quitar", "Remove");
    public static string Autostart => T("Abrir Orbe al iniciar Windows", "Open Orbe when Windows starts");
    public static string FirewallTitle => T("Falta un permiso de Windows", "Windows needs your permission");
    public static string FirewallHelp => T("Para que tu teléfono pueda entrar, Windows te pedirá confirmación de administrador una sola vez. Solo se permite tu red local.",
        "To let your phone in, Windows will ask for administrator approval once. Only your local network is allowed.");
    public static string FirewallAllow => T("Permitir", "Allow");
    public static string FirewallSkip => T("Seguir sin permitir", "Continue without it");
    public static string PortBusy(int port) => T($"Otro programa está usando el puerto {port}. Ciérralo y vuelve a abrir Orbe.",
        $"Another program is using port {port}. Close it and open Orbe again.");
    public static string OtherLanguage => Spanish ? "English" : "Español";
    public static string Open => T("Abrir Orbe", "Open Orbe");
    public static string Exit => T("Salir", "Exit");
    public static string Running => T("Orbe sigue abierto aquí, junto al reloj.", "Orbe keeps running here, next to the clock.");
    public static string Tooltip(int n) => n switch
    {
        0 => T("Orbe: sin teléfonos conectados", "Orbe: no phones connected"),
        1 => T("Orbe: 1 teléfono conectado", "Orbe: 1 phone connected"),
        _ => T($"Orbe: {n} teléfonos conectados", $"Orbe: {n} phones connected")
    };
}
