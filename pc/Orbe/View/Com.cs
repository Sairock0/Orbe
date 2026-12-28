using Windows.Win32;
using Windows.Win32.System.Com;

namespace Orbe.View;

/// <summary>Un objeto de Direct3D o de Media Foundation: se suelta al salir del bloque, como cualquier otro recurso.</summary>
internal sealed unsafe class Com<T> : IDisposable where T : unmanaged, IComIID
{
    private T* _pointer;

    public Com(T* pointer) => _pointer = pointer;

    public T* Ptr => _pointer;
    public IUnknown* Unknown => (IUnknown*)_pointer;

    /// <summary>Otra cara del mismo objeto. Null si no la tiene.</summary>
    public Com<U>? TryAs<U>() where U : unmanaged, IComIID
    {
        void* other;
        fixed (Guid* id = &U.Guid) return Unknown->QueryInterface(id, &other).Succeeded ? new Com<U>((U*)other) : null;
    }

    public Com<U> As<U>() where U : unmanaged, IComIID => TryAs<U>() ?? throw new NotSupportedException(typeof(U).Name);

    public void Dispose()
    {
        if (_pointer != null) Unknown->Release();
        _pointer = null;
    }
}
