namespace KControl.Core.Output;

/// <summary>
/// Conexión con el driver de mandos virtuales. Fabrica los mandos; al liberarse,
/// todos los mandos creados desaparecen del sistema.
/// </summary>
public interface IVirtualControllerHost : IDisposable
{
    /// <summary>XInput (la API de mandos de Xbox en Windows) admite como máximo 4 mandos.</summary>
    const int MaxControllers = 4;

    /// <summary>Crea un mando Xbox 360 virtual, todavía sin conectar.</summary>
    IVirtualController CreateXbox360Controller();
}
