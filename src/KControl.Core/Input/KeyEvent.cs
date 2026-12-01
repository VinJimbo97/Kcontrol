namespace KControl.Core.Input;

/// <summary>
/// Una pulsación o liberación de tecla en un teclado físico concreto.
/// </summary>
/// <remarks>
/// Es un <c>struct</c> a propósito: se crea uno por cada tecla en el camino caliente,
/// y como struct vive en la pila, así que no genera basura para el recolector (GC).
/// </remarks>
/// <param name="DeviceId">Identificador del teclado según el driver (1–10 en Interception).</param>
/// <param name="ScanCode">Scan code "set 1" tal como lo envía el teclado (sin prefijo).</param>
/// <param name="Flags">Si es liberación y si lleva prefijo E0/E1.</param>
/// <param name="Timestamp">Momento de llegada, en ticks de <see cref="System.Diagnostics.Stopwatch"/>. Sirve para medir latencia.</param>
public readonly record struct KeyEvent(int DeviceId, ushort ScanCode, KeyFlags Flags, long Timestamp)
{
    public bool IsKeyUp => (Flags & KeyFlags.Up) != 0;

    public bool IsKeyDown => !IsKeyUp;

    /// <summary>
    /// Código único de la tecla (sin importar si es pulsación o liberación).
    /// Ver <see cref="KeyCodes.FromScanCode"/>.
    /// </summary>
    public ushort KeyCode => KeyCodes.FromScanCode(ScanCode, Flags);
}
