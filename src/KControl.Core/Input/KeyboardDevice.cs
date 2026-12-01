namespace KControl.Core.Input;

/// <summary>Un teclado físico detectado por la fuente de input.</summary>
/// <param name="DeviceId">Identificador que usa el driver para este teclado.</param>
/// <param name="HardwareId">
/// ID de hardware de Windows, p. ej. <c>HID\VID_258A&amp;PID_0049&amp;REV_0100&amp;MI_00</c>.
/// Dos teclados del mismo modelo tienen el mismo HardwareId; por eso la asignación
/// a un perfil se hará con "presiona una tecla" (Fase 5).
/// </param>
public sealed record KeyboardDevice(int DeviceId, string HardwareId);
