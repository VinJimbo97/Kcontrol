namespace KControl.Core.Input;

/// <summary>
/// Detecta la combinación de pánico <b>Ctrl + Alt + Esc</b> pulsada en un mismo teclado
/// (cualquiera, incluido uno bloqueado: el detector ve las teclas ANTES de decidir si se bloquean).
/// </summary>
/// <remarks>
/// Los modificadores se siguen por teclado para que no salte por casualidad entre dos jugadores
/// (uno con Ctrl pulsado, otro con Alt...). Vale Ctrl/Alt izquierdo o derecho.
/// Solo se usa desde el hilo de input; sin asignaciones de memoria en <see cref="Process"/>.
/// </remarks>
public sealed class PanicKeyDetector
{
    private const ushort LeftCtrl = 0x001D;
    private const ushort RightCtrl = 0xE01D;
    private const ushort LeftAlt = 0x0038;
    private const ushort RightAlt = 0xE038;
    private const ushort Esc = 0x0001;

    [Flags]
    private enum Mods : byte
    {
        None = 0,
        LeftCtrl = 1,
        RightCtrl = 2,
        LeftAlt = 4,
        RightAlt = 8,
        AnyCtrl = LeftCtrl | RightCtrl,
        AnyAlt = LeftAlt | RightAlt,
    }

    private readonly Mods[] _mods;

    public PanicKeyDetector(int maxDeviceId = 32)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDeviceId);
        _mods = new Mods[maxDeviceId + 1];
    }

    /// <summary>Texto para mostrar al usuario.</summary>
    public static string Description => "Ctrl + Alt + Esc";

    /// <summary>Devuelve true si este evento completa la combinación de pánico.</summary>
    public bool Process(in KeyEvent keyEvent)
    {
        var device = keyEvent.DeviceId;
        if (device <= 0 || device >= _mods.Length) return false;

        var mod = keyEvent.KeyCode switch
        {
            LeftCtrl => Mods.LeftCtrl,
            RightCtrl => Mods.RightCtrl,
            LeftAlt => Mods.LeftAlt,
            RightAlt => Mods.RightAlt,
            _ => Mods.None,
        };

        if (mod != Mods.None)
        {
            if (keyEvent.IsKeyDown) _mods[device] |= mod;
            else _mods[device] &= ~mod;
            return false;
        }

        var current = _mods[device];
        return keyEvent.KeyCode == Esc
            && keyEvent.IsKeyDown
            && (current & Mods.AnyCtrl) != 0
            && (current & Mods.AnyAlt) != 0;
    }
}
