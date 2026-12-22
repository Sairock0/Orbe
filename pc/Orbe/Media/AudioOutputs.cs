using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Orbe.Platform;

namespace Orbe.Media;

/// <summary>Un altavoz, unos auriculares, la tele… Cualquier sitio por el que el PC puede sonar.</summary>
/// <param name="Name">Lo que Windows enseña primero: "SONY TV", "Headphones".</param>
/// <param name="Device">El aparato al que pertenece. Hace falta porque puede haber dos "Headphones".</param>
/// <param name="Kind">"screen", "headphones", "speakers" o "digital", para elegir el dibujo.</param>
public sealed record AudioOutput(string Id, string Name, string Device, string Kind);

/// <param name="Level">Volumen general de la salida en uso, de 0 a 100.</param>
public sealed record SoundState(IReadOnlyList<AudioOutput> Outputs, string? Current, int Level, bool Muted)
{
    public JsonObject ToJson() => new()
    {
        ["t"] = "sound", ["now"] = Current, ["level"] = Level, ["muted"] = Muted,
        ["outputs"] = new JsonArray([.. Outputs.Select(o => (JsonNode)new JsonObject
        {
            ["id"] = o.Id, ["name"] = o.Name, ["device"] = o.Device, ["kind"] = o.Kind
        })])
    };
}

public interface IAudioOutputs
{
    SoundState Read();
    /// <summary>Pasa el sonido del PC a otra salida. False si ya no está conectada o Windows no quiso.</summary>
    bool Select(string id);
    void SetLevel(int percent);
    void SetMuted(bool muted);
}

/// <summary>
/// Salidas de sonido de Windows: las mismas que enseña su menú de sonido, sin abrir nada en la pantalla.
/// Windows avisa cuando cambian, así que consultar el estado a menudo no cuesta nada: solo se mira el volumen.
/// </summary>
public sealed class AudioOutputs : IAudioOutputs
{
    private const int Render = 0, Active = 1, ClsctxAll = 0x17, Console = 0, Multimedia = 1;

    // Windows se queda con la dirección del aviso sin contarlo como un uso. Si el recolector lo borra, el siguiente cambio
    // de sonido llama a memoria liberada y cierra el programa. Aquí se conserva aunque ya nadie use este objeto.
    private static readonly List<Watcher> Listening = [];

    private readonly Lock _gate = new();
    private readonly Watcher _watcher = new();
    private IMMDeviceEnumerator? _enumerator;
    private IReadOnlyList<AudioOutput> _outputs = [];
    private string? _current;
    private IAudioEndpointVolume? _volume;

    public SoundState Read()
    {
        lock (_gate)
        {
            if (Interlocked.Exchange(ref _watcher.Stale, 0) != 0) Refresh();
            if (_volume is null) return new(_outputs, _current, 0, false);
            if (_volume.GetMasterVolumeLevelScalar(out var level) != 0 | _volume.GetMute(out var muted) != 0) _watcher.Stale = 1;
            return new(_outputs, _current, (int)Math.Round(level * 100), muted);
        }
    }

    public bool Select(string id)
    {
        lock (_gate)
        {
            if (Enumerator().GetDevice(id, out var device) != 0 || device.GetState(out var state) != 0 || state != Active) return false;
            // Como el menú de Windows: la salida de las llamadas (Discord, Teams) es otra cosa y se queda donde esté.
            var policy = (IPolicyConfig)new PolicyConfigClient();
            var result = policy.SetDefaultEndpoint(id, Console) | policy.SetDefaultEndpoint(id, Multimedia);
            _watcher.Stale = 1;
            if (result != 0) Log.Write($"Windows no cambió la salida de sonido: 0x{result:X8}");
            return result == 0;
        }
    }

    public void SetLevel(int percent)
    {
        var context = Guid.Empty;
        lock (_gate) _volume?.SetMasterVolumeLevelScalar(Math.Clamp(percent, 0, 100) / 100f, ref context);
    }

    public void SetMuted(bool muted)
    {
        var context = Guid.Empty;
        lock (_gate) _volume?.SetMute(muted, ref context);
    }

    /// <summary>Para las pruebas: lo que Windows llama cuando cambia el sonido.</summary>
    internal object Listener => _watcher;

    private IMMDeviceEnumerator Enumerator()
    {
        if (_enumerator is not null) return _enumerator;
        _enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        lock (Listening) Listening.Add(_watcher);
        _enumerator.RegisterEndpointNotificationCallback(_watcher);
        return _enumerator;
    }

    private void Refresh()
    {
        var enumerator = Enumerator();
        var found = new List<AudioOutput>();
        if (enumerator.EnumAudioEndpoints(Render, Active, out var devices) == 0)
        {
            devices.GetCount(out var count);
            for (uint i = 0; i < count; i++)
                if (devices.Item(i, out var device) == 0 && Describe(device) is { } output) found.Add(output);
        }
        (_outputs, _current, _volume) = (found, null, null);
        if (enumerator.GetDefaultAudioEndpoint(Render, Multimedia, out var current) != 0) return;
        if (current.GetId(out var id) == 0) _current = id;
        var iid = typeof(IAudioEndpointVolume).GUID;
        if (current.Activate(ref iid, ClsctxAll, 0, out var activated) == 0) _volume = (IAudioEndpointVolume)activated;
    }

    private static AudioOutput? Describe(IMMDevice device)
    {
        if (device.GetId(out var id) != 0 || device.OpenPropertyStore(0, out var store) != 0) return null;
        string Text(PropertyKey key)
        {
            if (store.GetValue(ref key, out var value) != 0) return "";
            try { return value.Type == 31 ? Marshal.PtrToStringUni(value.Pointer) ?? "" : ""; } // VT_LPWSTR
            finally { PropVariantClear(ref value); }
        }
        var formKey = FormFactor;
        var form = store.GetValue(ref formKey, out var f) == 0 && f.Type == 19 ? (int)f.Pointer : -1; // VT_UI4
        var (name, adapter) = (Text(DeviceDescription), Text(AdapterName));
        return new(id, name.Length > 0 ? name : adapter, adapter, KindOf(form, name));
    }

    /// <summary>Según el EndpointFormFactor de Windows (mmdeviceapi.h) y, si no aclara nada, el nombre.</summary>
    internal static string KindOf(int form, string name) => form switch
    {
        9 => "screen", // HDMI o DisplayPort
        3 or 5 => "headphones", // Auriculares, con o sin micrófono
        7 or 8 => "digital", // Salida digital u óptica
        _ when new[] { "headphone", "headset", "earphone", "auricular", "casco" }.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase)) => "headphones",
        _ => "speakers"
    };

    /// <summary>Windows llama aquí al enchufar, quitar o elegir una salida, desde su propio hilo: solo se anota.</summary>
    private sealed class Watcher : IMMNotificationClient
    {
        public int Stale = 1;
        public void OnDeviceStateChanged(string id, int state) => Stale = 1;
        public void OnDeviceAdded(string id) => Stale = 1;
        public void OnDeviceRemoved(string id) => Stale = 1;
        public void OnDefaultDeviceChanged(int flow, int role, string? id) => Stale = 1;
        public void OnPropertyValueChanged(string id, PropertyKey key) { }
    }

    private static readonly PropertyKey
        DeviceDescription = new(new("a45c254e-df1c-4efd-8020-67d146a850e0"), 2),
        AdapterName = new(new("b3f8fa53-0004-438e-9003-51a46e139bfc"), 6),
        FormFactor = new(new("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), 0);

    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant value);

    // Los métodos que no se usan están para respetar el orden de la tabla COM.
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(nint client);
        [PreserveSig] int UnregisterControlChangeNotify(nint client);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float decibels, ref Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float decibels);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float decibels, ref Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float decibels);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }

    // Windows no publica cómo cambiar la salida desde un programa. Esta interfaz es la que usa su propio panel de sonido,
    // igual desde Windows 7; la emplean también EarTrumpet y SoundSwitch.
    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
    private class PolicyConfigClient { }

    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat(nint id, nint format);
        [PreserveSig] int GetDeviceFormat(nint id, int isDefault, nint format);
        [PreserveSig] int ResetDeviceFormat(nint id);
        [PreserveSig] int SetDeviceFormat(nint id, nint endpoint, nint mix);
        [PreserveSig] int GetProcessingPeriod(nint id, int isDefault, nint standard, nint minimum);
        [PreserveSig] int SetProcessingPeriod(nint id, nint period);
        [PreserveSig] int GetShareMode(nint id, nint mode);
        [PreserveSig] int SetShareMode(nint id, nint mode);
        [PreserveSig] int GetPropertyValue(nint id, int store, nint key, nint value);
        [PreserveSig] int SetPropertyValue(nint id, int store, nint key, nint value);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
        [PreserveSig] int SetEndpointVisibility(nint id, int visible);
    }
}
