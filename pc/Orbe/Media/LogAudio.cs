#if DEBUG
namespace Orbe.Media;

/// <summary>Para pruebas: enseña las salidas reales del PC, pero los cambios solo se anotan y se recuerdan.</summary>
public sealed class LogAudio(string path) : IAudioOutputs
{
    private readonly Lock _gate = new();
    private SoundState _state = new AudioOutputs().Read();

    public SoundState Read() { lock (_gate) return _state; }

    public bool Select(string id)
    {
        lock (_gate)
        {
            if (_state.Outputs.FirstOrDefault(o => o.Id == id) is not { } output) return false;
            _state = _state with { Current = id };
            Note($"salida {output.Name} ({output.Device})");
            return true;
        }
    }

    public void SetLevel(int percent) { lock (_gate) { _state = _state with { Level = percent }; Note($"nivel {percent}"); } }
    public void SetMuted(bool muted) { lock (_gate) { _state = _state with { Muted = muted }; Note($"silencio {muted}"); } }
    private void Note(string what) => File.AppendAllText(path, $"{DateTime.Now:HH:mm:ss.fff} sonido {what}\n");
}
#endif
