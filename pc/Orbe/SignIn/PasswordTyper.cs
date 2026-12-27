using System.Runtime.InteropServices;
using Orbe.Input;
using Orbe.Platform;

namespace Orbe.SignIn;

/// <summary>Lo que hay que saber de la pantalla antes de escribir una contraseña en ella.</summary>
public interface ISignInScreen
{
    /// <summary>El PC sigue esperando la contraseña.</summary>
    bool Waiting { get; }
    /// <summary>Se está viendo el escritorio de la contraseña, no el de los programas.</summary>
    bool Secure { get; }
    /// <summary>El cursor está en un cuadro de contraseña o de PIN. Null: Windows no lo dice.</summary>
    bool? PasswordFocused { get; }
}

/// <summary>
/// Escribe la contraseña que llega del teléfono y pulsa Intro. Se comprueba dónde va a caer antes de cada paso: nunca puede acabar
/// en un programa ni en un cuadro donde se lea. No se guarda ni se anota.
/// </summary>
public sealed class PasswordTyper(ISignInScreen screen, IInputSink input, int stepMs = 350, int answerMs = 8000)
{
    private const ushort Ctrl = 0x11, Space = 0x20, Enter = 0x0D, A = 0x41;
    private int _busy;

    /// <returns>Null si Windows dejó entrar. Si no: "open", ya no hacía falta; "field", no se encontró el cuadro; "wrong", no entró; "busy".</returns>
    public async Task<string?> TypeAsync(string password)
    {
        if (Interlocked.Exchange(ref _busy, 1) != 0) return "busy";
        try
        {
            if (!screen.Waiting) return "open";
            if (!await FindFieldAsync()) return screen.Waiting ? "field" : "open";
            Press(A, Ctrl); // Lo que hubiera a medio escribir se sustituye.
            input.Text(password);
            await Task.Delay(Math.Min(stepMs, 150));
            // Un PIN entra solo al completarse: entonces este Intro iría a parar a lo que hubiera abierto.
            if (screen is { Waiting: true, Secure: true }) Press(Enter);
            for (var waited = 0; waited < answerMs; waited += stepMs)
            {
                if (!screen.Waiting) return null;
                await Task.Delay(stepMs);
            }
            return screen.Waiting ? "wrong" : null;
        }
        finally
        {
            Volatile.Write(ref _busy, 0);
        }
    }

    /// <summary>Quita la imagen de bloqueo, o el aviso de "contraseña incorrecta", hasta que el cuadro esté listo.</summary>
    private async Task<bool> FindFieldAsync()
    {
        for (var attempt = 0; attempt < 10 && screen.Waiting; attempt++)
        {
            if (screen is { Secure: true, PasswordFocused: true }) return true;
            if (attempt == 0) Press(Ctrl); // No escribe nada, esté lo que esté delante.
            else if (attempt == 3) Press(Space);
            await Task.Delay(stepMs);
        }
        return screen is { Waiting: true, Secure: true, PasswordFocused: not false };
    }

    private void Press(ushort key, ushort? with = null)
    {
        if (with is { } modifier) input.Key(modifier, true);
        input.Key(key, true);
        input.Key(key, false);
        if (with is { } held) input.Key(held, false);
    }
}

/// <summary>La pantalla de inicio de verdad.</summary>
internal sealed class WindowsSignInScreen(uint session) : ISignInScreen
{
    private static readonly Guid Automation = new("FF48DBA4-60EF-4201-AA87-54103EEF594E");
    private const int IsPassword = 30019;

    public bool Waiting => WindowsSession.Look(session) is SessionState.Locked or SessionState.SignedOut;
    public bool Secure => InputDesktop.IsSecure;

    public bool? PasswordFocused
    {
        get
        {
            bool? answer = null;
            // En un hilo aparte y nuevo: tiene que nacer en el escritorio que se ve, y si Windows no contesta no se queda nadie esperando.
            var thread = new Thread(() => answer = Ask()) { IsBackground = true, Name = "Orbe cuadro de la contraseña" };
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
            return thread.Join(2000) ? answer : null;
        }
    }

    internal static bool? Ask()
    {
        InputDesktop.Attach(now: true);
        try
        {
            var automation = (IUIAutomation)Activator.CreateInstance(Type.GetTypeFromCLSID(Automation, throwOnError: true)!)!;
            automation.GetFocusedElement(out var element);
            if (element is null) return null;
            element.GetCurrentPropertyValue(IsPassword, out var value);
            return value as bool?;
        }
        catch (Exception e) when (e is COMException or InvalidCastException or TimeoutException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // De la accesibilidad de Windows (la que usa el Narrador) solo se pregunta qué cuadro tiene el cursor y si es de contraseña.
    [ComImport, Guid("30CBE57D-D9D0-452A-AB13-7AC5AC4825EE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomation
    {
        void CompareElements(nint a, nint b, out int same);
        void CompareRuntimeIds(nint a, nint b, out int same);
        void GetRootElement(out nint root);
        void ElementFromHandle(nint window, out nint element);
        void ElementFromPoint(long point, out nint element);
        void GetFocusedElement(out IUIAutomationElement? element);
    }

    [ComImport, Guid("D22108AA-8AC5-49A5-837B-37BBB3D7591E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomationElement
    {
        void SetFocus();
        void GetRuntimeId(out nint id);
        void FindFirst(int scope, nint condition, out nint found);
        void FindAll(int scope, nint condition, out nint found);
        void FindFirstBuildCache(int scope, nint condition, nint cache, out nint found);
        void FindAllBuildCache(int scope, nint condition, nint cache, out nint found);
        void BuildUpdatedCache(nint cache, out nint updated);
        void GetCurrentPropertyValue(int property, [MarshalAs(UnmanagedType.Struct)] out object? value);
    }
}
