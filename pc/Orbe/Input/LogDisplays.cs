#if DEBUG
namespace Orbe.Input;

/// <summary>Para pruebas: parte de las pantallas reales, pero apagarlas o desactivarlas solo se anota y se recuerda.</summary>
public sealed class LogDisplays : IDisplayMap
{
    private readonly Lock _gate = new();
    private readonly string _path;
    private readonly Dictionary<string, Display> _before = [];
    private List<Display> _all;
    private List<DisabledDisplay> _disabled;

    public LogDisplays(string path, DisplayMap real)
    {
        real.Look();
        (_path, _all, _disabled) = (path, [.. real.All], [.. real.Disabled]);
    }

    public IReadOnlyList<Display> All { get { lock (_gate) return _all; } }
    public IReadOnlyList<DisabledDisplay> Disabled { get { lock (_gate) return _disabled; } }
    public event Action? Changed;

    public bool Look() => Do("mirar", "", () => true);

    public bool Power(string id, bool on) => Do(on ? "encender" : "apagar", id, () =>
    {
        if (_all.Find(d => d.Id == id) is not { On: not null }) return false;
        _all = [.. _all.Select(d => d.Id == id ? d with { On = on } : d)];
        return true;
    });

    public bool Enable(string id, bool on) => Do(on ? "activar" : "desactivar", id, () =>
    {
        if (on)
        {
            if (_disabled.Find(d => d.Id == id) is not { } off) return false;
            var left = _all.Min(d => d.Left);
            _all = [.. _all.Append(_before.GetValueOrDefault(id) ?? new(id, off.Name, left - 1920, 0, left, 1080, 1, false)).OrderBy(d => d.Left)];
            _disabled = [.. _disabled.Where(d => d.Id != id)];
            return true;
        }
        if (_all.Count < 2 || _all.Find(d => d.Id == id) is not { } display) return false;
        _before[id] = display;
        _all = [.. _all.Where(d => d.Id != id)];
        _disabled = [.. _disabled, new(id, display.Name)];
        return true;
    });

    private bool Do(string what, string id, Func<bool> how)
    {
        Thread.Sleep(what == "mirar" ? 150 : 1200); // Lo que tarda de verdad, para ver la espera en el teléfono.
        bool done;
        lock (_gate) done = how();
        File.AppendAllText(_path, $"{DateTime.Now:HH:mm:ss.fff} pantalla {what} {id} {(done ? "hecho" : "no se pudo")}\n");
        if (done) Changed?.Invoke();
        return done;
    }
}
#endif
