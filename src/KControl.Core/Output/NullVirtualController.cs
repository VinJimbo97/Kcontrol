namespace KControl.Core.Output;

/// <summary>
/// Mando que no hace nada (no toca ningún driver). Sirve para el calentamiento del JIT y para medir
/// el coste de NUESTRO código sin el del driver.
/// </summary>
public sealed class NullVirtualController : IVirtualController
{
    private ControllerButtonSet _pending;

    /// <summary>Último estado "enviado".</summary>
    public ControllerButtonSet Sent { get; private set; }

    public int Reports { get; private set; }

    public int PlayerIndex => -1;

    public void Connect()
    {
    }

    public bool SetButton(ControllerButton button, bool pressed)
    {
        var before = _pending;
        _pending = _pending.With(button, pressed);
        return before != _pending;
    }

    public bool ReleaseAll()
    {
        var changed = !_pending.IsEmpty;
        _pending = default;
        return changed;
    }

    public void SubmitReport()
    {
        Sent = _pending;
        Reports++;
    }

    public void Dispose()
    {
    }
}
