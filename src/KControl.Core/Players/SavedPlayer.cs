namespace KControl.Core.Players;

/// <summary>
/// Lo que se recuerda de un jugador entre sesiones: qué teclado usaba (por HardwareId, porque el número de
/// teclado de Interception puede cambiar al reiniciar) y con qué archivo de perfil.
/// </summary>
/// <param name="Slot">Jugador (0–3).</param>
/// <param name="HardwareId">HardwareId del teclado.</param>
/// <param name="ProfileFile">Nombre del archivo de perfil, sin carpeta ("fighting-wasd.json").</param>
public sealed record SavedPlayer(int Slot, string HardwareId, string ProfileFile);

/// <summary>Un jugador que se puede reasignar al arrancar.</summary>
public readonly record struct PlayerRestore(int Slot, int DeviceId, string ProfileFile);
