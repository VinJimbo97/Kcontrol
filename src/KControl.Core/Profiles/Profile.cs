using KControl.Core.Output;

namespace KControl.Core.Profiles;

/// <summary>
/// Un perfil: cómo se convierte UN teclado en UN mando. Es lo que se guarda en JSON.
/// </summary>
/// <remarks>
/// El perfil NO guarda el teclado al que se aplica: eso se decide al jugar con
/// "presiona una tecla en tu teclado" (dos teclados iguales solo se distinguen así).
/// Por eso el mismo perfil puede usarse en varios teclados a la vez, cada uno con su mando.
/// </remarks>
public sealed class Profile
{
    public string Name { get; set; } = "";

    /// <summary>
    /// Si es true, Ctrl/Alt/Win que NO estén asignados a un botón funcionan como atajos de
    /// Windows (Alt+Tab, Alt+F4...). Si es false, todo el teclado es solo mando.
    /// </summary>
    public bool AllowWindowsShortcuts { get; set; } = true;

    public SocdSettings Socd { get; set; } = new();

    /// <summary>
    /// A dónde van las direcciones de la cruceta (ya resueltas por SOCD): a la cruceta, al stick izquierdo o
    /// a los dos. Algunos juegos o menús solo leen el stick.
    /// </summary>
    public DirectionsOutput DirectionsOutput { get; set; } = DirectionsOutput.DPad;

    public List<KeyBinding> Bindings { get; set; } = [];
}

/// <summary>Una asignación tecla → botón. <see cref="Key"/> es un nombre de <c>KeyCodes</c> ("W", "Up"...).</summary>
public sealed record KeyBinding(string Key, ControllerButton Button);

/// <summary>A dónde se envían las direcciones (ver <see cref="Profile.DirectionsOutput"/>).</summary>
public enum DirectionsOutput
{
    /// <summary>Solo la cruceta (lo de siempre).</summary>
    DPad,

    /// <summary>Solo el stick izquierdo (la cruceta queda suelta).</summary>
    LeftStick,

    /// <summary>Cruceta y stick izquierdo a la vez.</summary>
    Both,
}

/// <summary>Qué hacer cuando se pulsan dos direcciones opuestas a la vez, por eje.</summary>
public sealed class SocdSettings
{
    /// <summary>Izquierda + Derecha.</summary>
    public SocdMode Horizontal { get; set; } = SocdMode.Neutral;

    /// <summary>Arriba + Abajo.</summary>
    public SocdMode Vertical { get; set; } = SocdMode.Neutral;
}

/// <summary>
/// SOCD = "Simultaneous Opposing Cardinal Directions". Con un stick físico es imposible apuntar
/// a la izquierda y a la derecha a la vez, pero con teclas sí; cada juego reacciona distinto,
/// así que lo resolvemos nosotros antes de enviarlo al mando.
/// </summary>
public enum SocdMode
{
    /// <summary>Las dos a la vez = ninguna (neutral). Lo que exigen muchos torneos para izq. + der.</summary>
    Neutral,

    /// <summary>Gana la última dirección pulsada; al soltarla, vuelve la otra si sigue pulsada.</summary>
    LastWins,

    /// <summary>Gana siempre la dirección negativa: izquierda (eje horizontal) o abajo (eje vertical).</summary>
    NegativePriority,

    /// <summary>
    /// Gana siempre la dirección positiva: derecha (horizontal) o ARRIBA (vertical). En el eje vertical es
    /// el estándar de los controladores tipo Hitbox: arriba + abajo = arriba (y izq. + der. = neutral).
    /// </summary>
    PositivePriority,
}
