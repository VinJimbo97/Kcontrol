namespace KControl.Core.Input;

/// <summary>
/// Decide si una tecla se bloquea según el teclado del que viene, evitando "teclas pegadas"
/// y dejando pasar los atajos de Windows.
/// </summary>
/// <remarks>
/// <para>
/// <b>Teclas pegadas.</b> Windows lleva la cuenta de qué teclas están pulsadas. Si le dejamos
/// pasar el "presionó W" pero luego bloqueamos el "soltó W" (porque activamos el bloqueo justo
/// en medio), Windows cree que W sigue pulsada para siempre. Regla: <b>la liberación de una tecla
/// recibe siempre la misma decisión que su pulsación</b>, y la auto-repetición también. La decisión
/// solo se toma al pulsar una tecla que estaba suelta.
/// </para>
/// <para>
/// <b>Atajos de Windows.</b> Los modificadores de atajos (por defecto Ctrl, Alt y Win) nunca se
/// bloquean, y <b>mientras uno está mantenido en un teclado bloqueado, ese teclado vuelve a ser un
/// teclado normal</b>: así funcionan Alt+F4, Alt+Tab, Win+D, Ctrl+Shift+Esc... Si un perfil usa una
/// de esas teclas como botón del mando, se quita de la lista con <see cref="SetShortcutModifier"/>.
/// </para>
/// <para>
/// Hilos: <see cref="Process"/> se llama SOLO desde el hilo de input. <see cref="SetBlocked"/> y
/// <see cref="Enabled"/> pueden cambiarse desde cualquier hilo (escrituras atómicas con Volatile).
/// La configuración de atajos se hace antes de empezar a capturar.
/// Sin asignaciones de memoria en <see cref="Process"/>: todo son arrays creados en el constructor.
/// </para>
/// </remarks>
public sealed class KeyBlocker
{
    // Hay 3 "bancos" de 256 scan codes: sin prefijo, E0 y E1 → 768 teclas posibles por teclado.
    private const int KeysPerDevice = 3 * 256;
    private const int WordsPerDevice = KeysPerDevice / 64; // bits empaquetados en ulong: 12 por teclado

    /// <summary>Teclas que pueden actuar como modificador de atajos (las que se consideran por defecto).</summary>
    public static readonly IReadOnlyList<ushort> DefaultShortcutModifiers =
    [
        0x001D, // LeftCtrl
        0xE01D, // RightCtrl
        0x0038, // LeftAlt
        0xE038, // RightAlt (AltGr)
        0xE05B, // LeftWin
        0xE05C, // RightWin
    ];

    private readonly int _maxDeviceId;
    private readonly bool[] _blockedDevices;
    private readonly ulong[] _held;          // bit = 1 → la tecla está pulsada ahora
    private readonly ulong[] _heldBlocked;   // bit = 1 → y su pulsación se bloqueó
    private readonly bool[] _isShortcutModifier = new bool[KeysPerDevice];
    private int[] _shortcutModifierIndexes = [];
    private volatile bool _enabled = true;

    public KeyBlocker(int maxDeviceId = 32)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDeviceId);
        _maxDeviceId = maxDeviceId;
        _blockedDevices = new bool[maxDeviceId + 1];
        _held = new ulong[(maxDeviceId + 1) * WordsPerDevice];
        _heldBlocked = new ulong[(maxDeviceId + 1) * WordsPerDevice];

        foreach (var key in DefaultShortcutModifiers) SetShortcutModifier(key, true);
    }

    /// <summary>
    /// Interruptor general. En false no se bloquea ninguna tecla NUEVA (la tecla de pánico lo pone en false).
    /// </summary>
    public bool Enabled
    {
        get => _enabled;
        set => _enabled = value;
    }

    public void SetBlocked(int deviceId, bool blocked)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(deviceId);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(deviceId, _maxDeviceId);
        Volatile.Write(ref _blockedDevices[deviceId], blocked);
    }

    public bool IsBlocked(int deviceId) =>
        deviceId > 0 && deviceId <= _maxDeviceId && Volatile.Read(ref _blockedDevices[deviceId]);

    /// <summary>
    /// Marca o desmarca una tecla como modificador de atajos. Llamar antes de empezar a capturar.
    /// </summary>
    public void SetShortcutModifier(ushort keyCode, bool isModifier)
    {
        var index = KeyIndex(keyCode);
        _isShortcutModifier[index] = isModifier;

        // Lista compacta de índices, para recorrer solo los modificadores activos en Process.
        var indexes = new List<int>();
        for (var i = 0; i < _isShortcutModifier.Length; i++)
        {
            if (_isShortcutModifier[i]) indexes.Add(i);
        }
        _shortcutModifierIndexes = indexes.ToArray();
    }

    public bool IsShortcutModifier(ushort keyCode) => _isShortcutModifier[KeyIndex(keyCode)];

    public InputDecision Process(in KeyEvent keyEvent)
    {
        var device = keyEvent.DeviceId;
        if (device <= 0 || device > _maxDeviceId) return InputDecision.Pass;

        var index = KeyIndex(keyEvent.KeyCode);
        var word = device * WordsPerDevice + (index >> 6);  // index >> 6 == index / 64
        var mask = 1UL << (index & 63);                      // index & 63 == index % 64

        if (keyEvent.IsKeyDown)
        {
            if ((_held[word] & mask) != 0)
            {
                // Auto-repetición de una tecla ya pulsada: misma decisión que la primera vez.
                return (_heldBlocked[word] & mask) != 0 ? InputDecision.Block : InputDecision.Pass;
            }

            var block = _enabled
                && Volatile.Read(ref _blockedDevices[device])
                && !_isShortcutModifier[index]       // los modificadores de atajos nunca se bloquean
                && !IsShortcutModifierHeld(device);  // con uno mantenido, el teclado es teclado

            _held[word] |= mask;
            if (block) _heldBlocked[word] |= mask;
            else _heldBlocked[word] &= ~mask;
            return block ? InputDecision.Block : InputDecision.Pass;
        }

        // Liberación: copia la decisión de la pulsación y olvida la tecla.
        // (Si no la vimos pulsarse, p. ej. se pulsó antes de arrancar, se deja pasar.)
        var wasBlocked = (_held[word] & mask) != 0 && (_heldBlocked[word] & mask) != 0;
        _held[word] &= ~mask;
        _heldBlocked[word] &= ~mask;
        return wasBlocked ? InputDecision.Block : InputDecision.Pass;
    }

    /// <summary>
    /// ¿Hay algún modificador de atajos mantenido en este teclado que Windows SÍ vio pulsarse?
    /// Solo desde el hilo de input.
    /// </summary>
    public bool IsShortcutModifierHeld(int device)
    {
        if (device <= 0 || device > _maxDeviceId) return false;

        var baseWord = device * WordsPerDevice;
        foreach (var index in _shortcutModifierIndexes)
        {
            var word = baseWord + (index >> 6);
            var mask = 1UL << (index & 63);
            if ((_held[word] & mask) != 0 && (_heldBlocked[word] & mask) == 0) return true;
        }
        return false;
    }

    private static int KeyIndex(ushort keyCode)
    {
        var bank = (keyCode >> 8) switch
        {
            0xE0 => 1,
            0xE1 => 2,
            _ => 0,
        };
        return bank * 256 + (keyCode & 0xFF);
    }
}
