using System.Runtime.CompilerServices;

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
/// teclado normal</b>: así funcionan Alt+F4, Alt+Tab, Win+D, Ctrl+Shift+Esc... Cada teclado tiene su
/// propia lista: si el perfil de un teclado usa Ctrl como botón, se quita solo para ese teclado.
/// </para>
/// <para>
/// Hilos: NO es thread-safe por sí mismo, salvo <see cref="SetBlocked"/> y <see cref="Enabled"/>.
/// <see cref="Process"/> y la configuración de atajos deben llamarse desde el mismo hilo o bajo el
/// mismo lock (lo hace <c>InputRouter</c>). Sin asignaciones de memoria en <see cref="Process"/>.
/// </para>
/// </remarks>
public sealed class KeyBlocker
{
    private const int KeysPerDevice = KeyCodes.DenseIndexCount;      // 768
    private const int WordsPerDevice = KeysPerDevice / 64;           // bits empaquetados en ulong: 12 por teclado

    /// <summary>Modificadores de atajos por defecto.</summary>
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
    private readonly ulong[] _held;                 // bit = 1 → la tecla está pulsada ahora
    private readonly ulong[] _heldBlocked;          // bit = 1 → y su pulsación se bloqueó
    private readonly bool[] _isShortcutModifier;    // [teclado * 768 + tecla]
    private readonly int[][] _shortcutModifierIndexes; // por teclado: lista compacta para recorrer rápido
    private volatile bool _enabled = true;

    public KeyBlocker(int maxDeviceId = 32)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDeviceId);
        _maxDeviceId = maxDeviceId;
        _blockedDevices = new bool[maxDeviceId + 1];
        _held = new ulong[(maxDeviceId + 1) * WordsPerDevice];
        _heldBlocked = new ulong[(maxDeviceId + 1) * WordsPerDevice];
        _isShortcutModifier = new bool[(maxDeviceId + 1) * KeysPerDevice];
        _shortcutModifierIndexes = new int[maxDeviceId + 1][];

        for (var device = 0; device <= maxDeviceId; device++)
        {
            ApplyShortcutModifiers(device, DefaultShortcutModifiers);
        }
    }

    /// <summary>
    /// Interruptor general. En false no se bloquea ninguna tecla NUEVA (la tecla de pánico lo pone en false).
    /// </summary>
    public bool Enabled
    {
        get => _enabled;
        set => _enabled = value;
    }

    public int MaxDeviceId => _maxDeviceId;

    public void SetBlocked(int deviceId, bool blocked)
    {
        ValidateDevice(deviceId);
        Volatile.Write(ref _blockedDevices[deviceId], blocked);
    }

    public bool IsBlocked(int deviceId) =>
        deviceId > 0 && deviceId <= _maxDeviceId && Volatile.Read(ref _blockedDevices[deviceId]);

    /// <summary>Marca o desmarca una tecla como modificador de atajos en TODOS los teclados.</summary>
    public void SetShortcutModifier(ushort keyCode, bool isModifier)
    {
        for (var device = 1; device <= _maxDeviceId; device++)
        {
            var modifiers = new List<ushort>();
            foreach (var index in _shortcutModifierIndexes[device]) modifiers.Add(FromDenseIndex(index));
            modifiers.Remove(keyCode);
            if (isModifier) modifiers.Add(keyCode);
            ApplyShortcutModifiers(device, modifiers);
        }
    }

    /// <summary>Reemplaza la lista de modificadores de atajos de un teclado (vacía = sin atajos).</summary>
    public void SetShortcutModifiers(int deviceId, IEnumerable<ushort> keyCodes)
    {
        ValidateDevice(deviceId);
        ApplyShortcutModifiers(deviceId, keyCodes);
    }

    /// <summary>Vuelve a los modificadores por defecto (Ctrl, Alt, Win) en un teclado.</summary>
    public void ResetShortcutModifiers(int deviceId) => SetShortcutModifiers(deviceId, DefaultShortcutModifiers);

    public bool IsShortcutModifier(int deviceId, ushort keyCode) =>
        deviceId > 0 && deviceId <= _maxDeviceId
        && _isShortcutModifier[deviceId * KeysPerDevice + KeyCodes.ToDenseIndex(keyCode)];

    public InputDecision Process(in KeyEvent keyEvent) => Process(keyEvent, forceBlock: false, out _);

    public InputDecision Process(in KeyEvent keyEvent, out bool isRepeat) => Process(keyEvent, forceBlock: false, out isRepeat);

    /// <summary>
    /// Olvida qué teclas estaban pulsadas en un teclado. Solo para cuando el teclado se DESCONECTÓ:
    /// sus liberaciones pendientes ya no van a llegar nunca. Si no se olvidaran, al reconectarlo
    /// (normalmente con el mismo número) la primera pulsación de esas teclas parecería una
    /// auto-repetición: se bloquearía sin mover el mando.
    /// </summary>
    public void ForgetDevice(int deviceId)
    {
        ValidateDevice(deviceId);
        Array.Clear(_held, deviceId * WordsPerDevice, WordsPerDevice);
        Array.Clear(_heldBlocked, deviceId * WordsPerDevice, WordsPerDevice);
    }

    /// <summary>¿Está esta tecla pulsada ahora mismo en este teclado?</summary>
    public bool IsHeld(int deviceId, ushort keyCode)
    {
        if (deviceId <= 0 || deviceId > _maxDeviceId) return false;
        var index = KeyCodes.ToDenseIndex(keyCode);
        return (_held[deviceId * WordsPerDevice + (index >> 6)] & (1UL << (index & 63))) != 0;
    }

    /// <param name="keyEvent">La tecla.</param>
    /// <param name="forceBlock">
    /// Bloquear esta pulsación pase lo que pase (y por tanto también su liberación). Se usa cuando
    /// la tecla la "consume" la app: "pulsa una tecla para asignarla", "pulsa una tecla en tu teclado".
    /// </param>
    /// <param name="isRepeat">True si es una auto-repetición (pulsación de una tecla que ya estaba pulsada).</param>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public InputDecision Process(in KeyEvent keyEvent, bool forceBlock, out bool isRepeat)
    {
        isRepeat = false;
        var device = keyEvent.DeviceId;
        if (device <= 0 || device > _maxDeviceId) return InputDecision.Pass;

        var index = KeyCodes.ToDenseIndex(keyEvent.KeyCode);
        var word = device * WordsPerDevice + (index >> 6);  // index >> 6 == index / 64
        var mask = 1UL << (index & 63);                      // index & 63 == index % 64

        if (keyEvent.IsKeyDown)
        {
            if ((_held[word] & mask) != 0)
            {
                // Auto-repetición de una tecla ya pulsada: misma decisión que la primera vez.
                isRepeat = true;
                return (_heldBlocked[word] & mask) != 0 ? InputDecision.Block : InputDecision.Pass;
            }

            var block = forceBlock || _enabled
                && Volatile.Read(ref _blockedDevices[device])
                && !_isShortcutModifier[device * KeysPerDevice + index] // los modificadores nunca se bloquean
                && !IsShortcutModifierHeld(device);                       // con uno mantenido, el teclado es teclado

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

    /// <summary>¿Hay algún modificador de atajos mantenido en este teclado que Windows SÍ vio pulsarse?</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public bool IsShortcutModifierHeld(int device)
    {
        if (device <= 0 || device > _maxDeviceId) return false;

        var baseWord = device * WordsPerDevice;
        foreach (var index in _shortcutModifierIndexes[device])
        {
            var word = baseWord + (index >> 6);
            var mask = 1UL << (index & 63);
            if ((_held[word] & mask) != 0 && (_heldBlocked[word] & mask) == 0) return true;
        }
        return false;
    }

    private void ApplyShortcutModifiers(int device, IEnumerable<ushort> keyCodes)
    {
        Array.Clear(_isShortcutModifier, device * KeysPerDevice, KeysPerDevice);
        var indexes = new List<int>();
        foreach (var key in keyCodes)
        {
            var index = KeyCodes.ToDenseIndex(key);
            if (_isShortcutModifier[device * KeysPerDevice + index]) continue;
            _isShortcutModifier[device * KeysPerDevice + index] = true;
            indexes.Add(index);
        }
        _shortcutModifierIndexes[device] = indexes.ToArray();
    }

    private static ushort FromDenseIndex(int index) => (index >> 8) switch
    {
        1 => (ushort)(0xE000 | (index & 0xFF)),
        2 => (ushort)(0xE100 | (index & 0xFF)),
        _ => (ushort)(index & 0xFF),
    };

    private void ValidateDevice(int deviceId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(deviceId);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(deviceId, _maxDeviceId);
    }
}
