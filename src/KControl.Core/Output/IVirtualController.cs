namespace KControl.Core.Output;

/// <summary>
/// Un mando virtual que el juego ve como real. La implementación (ViGEm) llegará
/// en la Fase 3, en KControl.Output.
/// </summary>
public interface IVirtualController : IDisposable
{
    /// <summary>"Enchufa" el mando virtual. A partir de aquí aparece en joy.cpl.</summary>
    void Connect();

    /// <summary>Cambia el estado de un botón (aún sin enviarlo).</summary>
    void SetButton(ControllerButton button, bool pressed);

    /// <summary>Envía al driver el estado acumulado de todos los botones.</summary>
    void SubmitReport();
}
