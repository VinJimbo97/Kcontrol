namespace KControl.Core.Output;

/// <summary>Botones digitales de un mando Xbox 360.</summary>
public enum ControllerButton
{
    DPadUp,
    DPadDown,
    DPadLeft,
    DPadRight,
    A,
    B,
    X,
    Y,
    LeftShoulder,
    RightShoulder,
    LeftTrigger,
    RightTrigger,
    Back,
    Start,
    LeftThumb,
    RightThumb,
    Guide,

    // Stick izquierdo al tope en una dirección (desde un teclado el stick es digital: centro o borde).
    // Se pueden asignar a teclas, o salen solas de la cruceta con Profile.DirectionsOutput.
    LeftStickUp,
    LeftStickDown,
    LeftStickLeft,
    LeftStickRight,
}
