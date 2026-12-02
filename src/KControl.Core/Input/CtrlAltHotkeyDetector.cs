using System.Runtime.CompilerServices;

namespace KControl.Core.Input;

/// <summary>
/// Detecta un atajo <b>Ctrl + Alt + tecla</b> pulsado en un mismo teclado (cualquiera, incluido uno
/// bloqueado: el detector ve las teclas ANTES de decidir si se bloquean).
/// </summary>
/// <remarks>
/// Como lo vemos a nivel de driver (Interception), funciona aunque el juego esté en pantalla completa
/// o tenga el foco: no depende de RegisterHotKey ni de que nuestra ventana esté activa.
/// Los modificadores se siguen por teclado para que no salte por casualidad entre dos jugadores
/// (uno con Ctrl pulsado, otro con Alt...). Vale Ctrl/Alt izquierdo o derecho.
/// Solo se usa desde el hilo de input; sin asignaciones de memoria en <see cref="Process"/>.
/// </remarks>
public sealed class CtrlAltHotkeyDetector
{
    private const ushort LeftCtrl = 0x001D;
    private const ushort RightCtrl = 0xE01D;
    private const ushort LeftAlt = 0x0038;
    private const ushort RightAlt = 0xE038;

    /// <summary>Esc: tecla de pánico.</summary>
    public const ushort Esc = 0x0001;

    /// <summary>F12: activar/pausar el modo juego.</summary>
    public const ushort F12 = 0x0058;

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

    private readonly ushort _triggerKey;
    private readonly Mods[] _mods;

    public CtrlAltHotkeyDetector(ushort triggerKey, int maxDeviceId = 32)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDeviceId);
        _triggerKey = triggerKey;
        _mods = new Mods[maxDeviceId + 1];
    }

    /// <summary>Texto para mostrar al usuario, p. ej. "Ctrl + Alt + Esc".</summary>
    public string Description => $"Ctrl + Alt + {KeyCodes.GetName(_triggerKey)}";

    /// <summary>
    /// Olvida los Ctrl/Alt mantenidos de un teclado que se desconectó (su "soltó" ya no llegará).
    /// Sin esto, un Ctrl pulsado al desenchufar haría que Alt+Esc solo dispare el pánico.
    /// </summary>
    public void ForgetDevice(int deviceId)
    {
        if (deviceId > 0 && deviceId < _mods.Length) _mods[deviceId] = Mods.None;
    }

    /// <summary>Devuelve true si este evento completa el atajo.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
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
        return keyEvent.KeyCode == _triggerKey
            && keyEvent.IsKeyDown
            && (current & Mods.AnyCtrl) != 0
            && (current & Mods.AnyAlt) != 0;
    }
}
