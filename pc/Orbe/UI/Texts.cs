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
    public static string InstallTitle(bool update) => update ? T("Actualizar Orbe", "Update Orbe") : T("Instalar Orbe", "Install Orbe");
    public static string InstallHelp => T("Windows te pedirá confirmación de administrador una sola vez. Después podrás borrar el archivo que descargaste.",
        "Windows will ask for administrator approval once. Afterwards you can delete the file you downloaded.");
    public static string Install(bool update) => update ? T("Actualizar", "Update") : T("Instalar", "Install");
    public static string InstallLater => T("Usar sin instalar", "Use without installing");
    public static string InstallOpen => T("Instalar…", "Install…");
    public static string InstallFailed => T("No se pudo instalar. Vuelve a intentarlo y acepta el aviso de Windows.", "Couldn't install. Try again and accept the Windows prompt.");
    public static string SignIn => T("Escribir la contraseña de Windows desde el teléfono", "Type the Windows password from your phone");
    public static string SignInHelp => T("El teléfono podrá conectarse antes de que entres, por ejemplo al encender el PC desde la cama. La contraseña no se guarda: la escribes cada vez. Añade un servicio de Windows.",
        "Your phone will be able to connect before you sign in, for example after turning the PC on from bed. The password is never stored: you type it each time. Adds a Windows service.");
    public static string Updates => T("Avisar de versiones nuevas (pregunta a GitHub)", "Tell me about new versions (asks GitHub)");
    public static string NewVersion(string version) => T($"Orbe {version} está disponible", $"Orbe {version} is available");
    public static string NewVersionHelp => T("Abre Orbe para descargarla.", "Open Orbe to download it.");
    public static string Download => T("Descargar", "Download");
    public static string ServiceTitle => T("Orbe (contraseña desde el teléfono)", "Orbe (password from your phone)");
    public static string ServiceDescription => T("Permite que tus teléfonos emparejados usen el ratón y el teclado en la pantalla de inicio de Windows. Se quita desde la ventana de Orbe.",
        "Lets your paired phones use the mouse and keyboard on the Windows sign-in screen. You can remove it from the Orbe window.");
    public static string ShortcutDescription => T("Controla el PC desde tu teléfono", "Control this PC from your phone");
    public static string UninstallQuestion => T("¿Quitar Orbe de este PC?\n\nLos teléfonos emparejados se conservan por si lo vuelves a instalar.",
        "Remove Orbe from this PC?\n\nPaired phones are kept in case you install it again.");
    public static string PortBusy(int port) => T($"Otro programa está usando el puerto {port}. Ciérralo y vuelve a abrir Orbe.",
        $"Another program is using port {port}. Close it and open Orbe again.");
    public static string Licenses => T("Licencias", "Licenses");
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
