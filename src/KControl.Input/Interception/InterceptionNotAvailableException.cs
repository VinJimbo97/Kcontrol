namespace KControl.Input.Interception;

/// <summary>Falta interception.dll o el driver no está instalado/activo.</summary>
public sealed class InterceptionNotAvailableException(string message, Exception? inner = null)
    : Exception(message, inner);
