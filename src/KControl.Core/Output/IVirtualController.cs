namespace KControl.Core.Output;

/// <summary>
/// Un mando virtual que el juego ve como real. Implementación: KControl.Output (ViGEm).
/// </summary>
/// <remarks>
/// Patrón "acumular y enviar": <see cref="SetButton"/> solo cambia el estado en memoria;
/// <see cref="SubmitReport"/> lo manda al driver en una sola llamada. Así, si varias teclas
/// cambian a la vez, el juego recibe un único informe coherente.
/// Una vez conectado, solo debe usarse desde UN hilo (el de input).
/// </remarks>
public interface IVirtualController : IDisposable
{
    /// <summary>"Enchufa" el mando virtual. A partir de aquí aparece en joy.cpl.</summary>
    void Connect();

    /// <summary>
    /// Número de jugador que Windows le asignó (0–3, la luz del mando), o -1 si aún no se sabe.
    /// </summary>
    int PlayerIndex { get; }

    /// <summary>Cambia el estado de un botón (aún sin enviarlo). Devuelve true si cambió algo.</summary>
    bool SetButton(ControllerButton button, bool pressed);

    /// <summary>Suelta todos los botones (aún sin enviarlo). Devuelve true si cambió algo.</summary>
    bool ReleaseAll();

    /// <summary>Envía al driver el estado acumulado de todos los botones.</summary>
    void SubmitReport();
}
