namespace KControl.Core.Input;

/// <summary>
/// Se invoca en el hilo de input por cada tecla. Debe ser rapidísimo:
/// sin LINQ, sin logs pesados, sin crear objetos, sin async.
/// </summary>
/// <remarks><c>in</c> pasa el struct por referencia de solo lectura, sin copiarlo.</remarks>
public delegate InputDecision KeyEventHandler(in KeyEvent keyEvent);

/// <summary>
/// Fuente de teclas que sabe de qué teclado físico viene cada una
/// y puede bloquearlas. La implementación real está en KControl.Input (Interception).
/// </summary>
public interface IInputSource : IDisposable
{
    /// <summary>Teclados conectados ahora mismo.</summary>
    IReadOnlyList<KeyboardDevice> GetKeyboards();

    /// <summary>
    /// Empieza a capturar en un hilo dedicado de prioridad alta.
    /// <paramref name="handler"/> se llama desde ESE hilo, no desde el que llama a Start.
    /// </summary>
    void Start(KeyEventHandler handler);

    /// <summary>Deja de capturar y libera todos los teclados.</summary>
    void Stop();
}
