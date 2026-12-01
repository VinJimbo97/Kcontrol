namespace KControl.Core.Input;

/// <summary>
/// Decide si una tecla se bloquea según el teclado del que viene, evitando "teclas pegadas".
/// </summary>
/// <remarks>
/// <para>
/// El problema de las teclas pegadas: Windows lleva la cuenta de qué teclas están pulsadas.
/// Si le dejamos pasar el "presionó W" pero luego bloqueamos el "soltó W" (porque activamos el
/// bloqueo justo en medio), Windows cree que W sigue pulsada para siempre.
/// </para>
/// <para>
/// Regla para evitarlo: <b>la liberación de una tecla recibe siempre la misma decisión que su
/// pulsación</b>, y mientras una tecla está mantenida (auto-repetición) también se repite la
/// decisión. El estado de bloqueo solo se consulta al pulsar una tecla que estaba suelta.
/// </para>
/// <para>
/// Hilos: <see cref="Process"/> se llama SOLO desde el hilo de input. <see cref="SetBlocked"/> y
/// <see cref="Enabled"/> pueden cambiarse desde cualquier hilo (escrituras atómicas con Volatile).
/// Sin asignaciones de memoria en <see cref="Process"/>: todo son arrays creados en el constructor.
/// </para>
/// </remarks>
public sealed class KeyBlocker
{
    // Hay 3 "bancos" de 256 scan codes: sin prefijo, E0 y E1 → 768 teclas posibles por teclado.
    private const int KeysPerDevice = 3 * 256;
    private const int WordsPerDevice = KeysPerDevice / 64; // bits empaquetados en ulong: 12 por teclado

    private readonly int _maxDeviceId;
    private readonly bool[] _blockedDevices;
    private readonly ulong[] _held;          // bit = 1 → la tecla está pulsada ahora
    private readonly ulong[] _heldBlocked;   // bit = 1 → y su pulsación se bloqueó
    private volatile bool _enabled = true;

    public KeyBlocker(int maxDeviceId = 32)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDeviceId);
        _maxDeviceId = maxDeviceId;
        _blockedDevices = new bool[maxDeviceId + 1];
        _held = new ulong[(maxDeviceId + 1) * WordsPerDevice];
        _heldBlocked = new ulong[(maxDeviceId + 1) * WordsPerDevice];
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

    public InputDecision Process(in KeyEvent keyEvent)
    {
        var device = keyEvent.DeviceId;
        if (device <= 0 || device > _maxDeviceId) return InputDecision.Pass;

        var bit = KeyIndex(keyEvent.KeyCode);
        var word = device * WordsPerDevice + (bit >> 6);  // bit >> 6 == bit / 64
        var mask = 1UL << (bit & 63);                      // bit & 63 == bit % 64

        if (keyEvent.IsKeyDown)
        {
            if ((_held[word] & mask) != 0)
            {
                // Auto-repetición de una tecla ya pulsada: misma decisión que la primera vez.
                return (_heldBlocked[word] & mask) != 0 ? InputDecision.Block : InputDecision.Pass;
            }

            var block = _enabled && Volatile.Read(ref _blockedDevices[device]);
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
