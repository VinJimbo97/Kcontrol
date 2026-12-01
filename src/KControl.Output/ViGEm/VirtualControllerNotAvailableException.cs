namespace KControl.Output.ViGEm;

/// <summary>El driver ViGEmBus no está instalado, no es compatible o no se puede abrir.</summary>
public sealed class VirtualControllerNotAvailableException(string message, Exception? inner = null)
    : Exception(message, inner);
