namespace KControl.Core.Input;

/// <summary>
/// Banderas de una pulsación, con los mismos valores que usa el driver Interception
/// (INTERCEPTION_KEY_UP, INTERCEPTION_KEY_E0, INTERCEPTION_KEY_E1).
/// </summary>
[Flags]
public enum KeyFlags : ushort
{
    /// <summary>Tecla presionada (no hay bandera "Down": es la ausencia de <see cref="Up"/>).</summary>
    None = 0x00,

    /// <summary>La tecla se soltó.</summary>
    Up = 0x01,

    /// <summary>
    /// Prefijo E0: tecla "extendida". Distingue, por ejemplo, la flecha arriba (E0 48)
    /// del 8 del teclado numérico (48), que comparten scan code.
    /// </summary>
    E0 = 0x02,

    /// <summary>Prefijo E1: solo lo usa la tecla Pausa.</summary>
    E1 = 0x04,
}
