using KControl.Core.Input;
using KControl.Core.Output;
using KControl.Core.Profiles;

namespace KControl.Core.Mapping;

/// <summary>Qué pasó al procesar una tecla (para informar a la UI / consola).</summary>
public enum RouteResultKind
{
    /// <summary>Nada que contar (tecla que pasó a Windows, tecla sin botón, repetición...).</summary>
    None,

    /// <summary>Un teclado nuevo se identificó (modo "pulsa una tecla"). Queda reservado y bloqueado.</summary>
    KeyboardIdentified,

    /// <summary>Cambió el estado del mando de este teclado y se envió.</summary>
    ControllerUpdated,

    /// <summary>Se pulsó la tecla de pánico: todo suelto y bloqueo desactivado.</summary>
    Panic,

    /// <summary>Se pulsó el atajo de modo juego: <see cref="InputRouter.Enabled"/> cambió.</summary>
    GameModeToggled,

    /// <summary>Se capturó una tecla (modo "pulsa la tecla que quieres asignar"). La tecla se consumió.</summary>
    KeyCaptured,
}

/// <param name="Kind">Qué pasó.</param>
/// <param name="DeviceId">Teclado de la tecla.</param>
/// <param name="Buttons">Si <see cref="RouteResultKind.ControllerUpdated"/>: botones pulsados AHORA en ese mando.</param>
public readonly record struct RouteResult(RouteResultKind Kind, int DeviceId, ControllerButtonSet Buttons);

/// <summary>
/// El camino caliente completo: tecla de un teclado físico → botón de SU mando virtual.
/// </summary>
/// <remarks>
/// <para>Orden en cada tecla:</para>
/// <list type="number">
///   <item>Pánico (Ctrl+Alt+Esc en cualquier teclado) → suelta todo y desactiva el bloqueo.</item>
///   <item>Modo juego (Ctrl+Alt+F12 en cualquier teclado) → activa/pausa.</item>
///   <item>Captura de tecla (editor de perfiles): si está activa, la siguiente tecla se consume y se informa.</item>
///   <item>Identificación: si está activa, el primer teclado nuevo que pulse algo queda reservado.</item>
///   <item><see cref="KeyBlocker"/>: decide Pass/Block (teclas pegadas y atajos de Windows).</item>
///   <item>Si se bloqueó y el teclado tiene perfil: tabla del perfil → SOCD → mando.</item>
/// </list>
/// <para>
/// Aislamiento: cada teclado tiene su propio <see cref="DeviceSlot"/> (perfil compilado, mando,
/// contadores y SOCD). Lo que pasa en un teclado nunca toca el estado de otro.
/// </para>
/// <para>
/// Hilos: <see cref="Process"/> corre en el hilo de input; <see cref="Assign"/>,
/// <see cref="Unassign"/>, <see cref="Enabled"/>... los llama la UI. Todo se protege con un
/// <see cref="Lock"/>. Sin competencia (lo normal), entrar y salir de un lock cuesta unos
/// nanosegundos y no crea objetos. Lo lento (compilar perfiles, conectar mandos) se hace FUERA del lock.
/// </para>
/// </remarks>
public sealed class InputRouter
{
    private readonly Lock _sync = new();
    private readonly int _maxDeviceId;
    private readonly KeyBlocker _blocker;
    private readonly CtrlAltHotkeyDetector _panic;
    private readonly CtrlAltHotkeyDetector _gameModeToggle;
    private readonly DeviceSlot?[] _slots;
    private readonly bool[] _reserved;
    private bool _enabled = true;
    private bool _identifyNewKeyboards;
    private bool _captureNextKey;

    public InputRouter(int maxDeviceId = 32)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDeviceId);
        _maxDeviceId = maxDeviceId;
        _blocker = new KeyBlocker(maxDeviceId);
        _panic = new CtrlAltHotkeyDetector(CtrlAltHotkeyDetector.Esc, maxDeviceId);
        _gameModeToggle = new CtrlAltHotkeyDetector(CtrlAltHotkeyDetector.F12, maxDeviceId);
        _slots = new DeviceSlot?[maxDeviceId + 1];
        _reserved = new bool[maxDeviceId + 1];
    }

    /// <summary>Atajo de pánico, para mostrar al usuario.</summary>
    public const string PanicHotkey = "Ctrl + Alt + Esc";

    /// <summary>Atajo de activar/pausar el modo juego, para mostrar al usuario.</summary>
    public const string GameModeHotkey = "Ctrl + Alt + F12";

    /// <summary>
    /// Mientras sea true, la SIGUIENTE tecla pulsada (en cualquier teclado, la que sea) se consume y se
    /// informa con <see cref="RouteResultKind.KeyCaptured"/>; después vuelve sola a false.
    /// Es el "pulsa la tecla que quieres asignar" del editor de perfiles.
    /// </summary>
    public bool CaptureNextKey
    {
        get { lock (_sync) return _captureNextKey; }
        set { lock (_sync) _captureNextKey = value; }
    }

    /// <summary>
    /// Modo juego. En false: todos los botones se sueltan y ninguna tecla nueva se bloquea
    /// (los teclados vuelven a ser teclados). La tecla de pánico lo pone en false.
    /// </summary>
    public bool Enabled
    {
        get { lock (_sync) return _enabled; }
        set { lock (_sync) SetEnabledLocked(value); }
    }

    /// <summary>
    /// Mientras sea true, el primer teclado SIN perfil que pulse una tecla (que no sea un atajo)
    /// queda reservado y se informa con <see cref="RouteResultKind.KeyboardIdentified"/>.
    /// La app decide entonces si le asigna un perfil (<see cref="Assign"/>) o lo libera (<see cref="Unassign"/>).
    /// </summary>
    public bool IdentifyNewKeyboards
    {
        get { lock (_sync) return _identifyNewKeyboards; }
        set { lock (_sync) _identifyNewKeyboards = value; }
    }

    public bool IsAssigned(int deviceId)
    {
        lock (_sync) return InRange(deviceId) && _slots[deviceId] is not null;
    }

    /// <summary>¿Está reservado (identificado pero aún sin perfil)?</summary>
    public bool IsReserved(int deviceId)
    {
        lock (_sync) return InRange(deviceId) && _reserved[deviceId];
    }

    /// <summary>
    /// Asigna un perfil y un mando (ya conectado) a un teclado. Desde aquí, sus teclas mueven ese mando.
    /// </summary>
    /// <exception cref="ProfileValidationException">Perfil con errores.</exception>
    /// <exception cref="InvalidOperationException">El mando ya está asignado a otro teclado.</exception>
    public void Assign(int deviceId, Profile profile, IVirtualController controller)
    {
        ValidateDevice(deviceId);
        ArgumentNullException.ThrowIfNull(controller);
        var compiled = CompiledProfile.Compile(profile); // fuera del lock: puede tardar y lanzar

        lock (_sync)
        {
            for (var d = 1; d <= _maxDeviceId; d++)
            {
                if (d != deviceId && _slots[d]?.Controller == controller)
                {
                    throw new InvalidOperationException($"Ese mando ya está asignado al teclado {d}.");
                }
            }

            _slots[deviceId]?.ReleaseAll();
            _slots[deviceId] = new DeviceSlot(compiled, controller);
            _reserved[deviceId] = false;
            _blocker.SetShortcutModifiers(deviceId, compiled.ShortcutModifiers);
            _blocker.SetBlocked(deviceId, true);
        }
    }

    /// <summary>Quita el perfil (o la reserva) de un teclado: suelta sus botones y vuelve a ser teclado.</summary>
    public void Unassign(int deviceId)
    {
        ValidateDevice(deviceId);
        lock (_sync)
        {
            _slots[deviceId]?.ReleaseAll();
            _slots[deviceId] = null;
            _reserved[deviceId] = false;
            _blocker.SetBlocked(deviceId, false);
            _blocker.ResetShortcutModifiers(deviceId);
        }
    }

    /// <summary>Procesa una tecla. Solo desde el hilo de input.</summary>
    public InputDecision Process(in KeyEvent keyEvent, out RouteResult result)
    {
        lock (_sync)
        {
            return ProcessLocked(keyEvent, out result);
        }
    }

    private InputDecision ProcessLocked(in KeyEvent e, out RouteResult result)
    {
        result = default;
        var device = e.DeviceId;

        // 1. Pánico: antes que nada, funciona desde cualquier teclado (también uno bloqueado).
        if (_panic.Process(e))
        {
            SetEnabledLocked(false);
            _identifyNewKeyboards = false;
            _captureNextKey = false;
            result = new RouteResult(RouteResultKind.Panic, device, default);
            return InputDecision.Block; // ese Esc no llega al juego
        }

        // 2. Activar/pausar el modo juego.
        if (_gameModeToggle.Process(e))
        {
            SetEnabledLocked(!_enabled);
            result = new RouteResult(RouteResultKind.GameModeToggled, device, default);
            return InputDecision.Block; // ese F12 no llega al juego
        }

        if (!InRange(device)) return InputDecision.Pass;

        var forceBlock = false;
        var isFreshPress = e.IsKeyDown && !_blocker.IsHeld(device, e.KeyCode);

        // 3. Captura de una tecla para el editor de perfiles (cualquier tecla, de cualquier teclado).
        if (_captureNextKey && isFreshPress && !KeyCodes.IsFakeShift(e.KeyCode))
        {
            _captureNextKey = false;
            forceBlock = true; // la app se la queda: no llega a Windows (ni su liberación)
            result = new RouteResult(RouteResultKind.KeyCaptured, device, default);
        }
        // 4. Identificación de un teclado nuevo ("pulsa una tecla en tu teclado").
        else if (_identifyNewKeyboards
            && isFreshPress
            && _slots[device] is null
            && !_reserved[device]
            && !_blocker.IsShortcutModifier(device, e.KeyCode)
            && !_blocker.IsShortcutModifierHeld(device))
        {
            _reserved[device] = true;
            _blocker.SetBlocked(device, true);
            forceBlock = true; // esta misma tecla se consume (aunque el modo juego esté pausado)
            result = new RouteResult(RouteResultKind.KeyboardIdentified, device, default);
        }

        // 5. Bloqueo.
        var decision = _blocker.Process(e, forceBlock, out var isRepeat);

        // 6. Perfil → SOCD → mando. Solo teclas que el bloqueo se tragó (pulsación y liberación en pareja)
        //    y nunca las repeticiones (contarían doble).
        if (decision == InputDecision.Block && !isRepeat && !forceBlock && _slots[device] is { } slot && slot.Apply(e))
        {
            result = new RouteResult(RouteResultKind.ControllerUpdated, device, slot.Buttons);
        }

        return decision;
    }

    private void SetEnabledLocked(bool enabled)
    {
        _enabled = enabled;
        _blocker.Enabled = enabled;
        if (!enabled)
        {
            foreach (var slot in _slots) slot?.ReleaseAll();
        }
    }

    private bool InRange(int deviceId) => deviceId > 0 && deviceId <= _maxDeviceId;

    private void ValidateDevice(int deviceId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(deviceId);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(deviceId, _maxDeviceId);
    }

    /// <summary>Todo lo que pertenece a UN teclado: su perfil, su mando y su estado.</summary>
    private sealed class DeviceSlot(CompiledProfile profile, IVirtualController controller)
    {
        private static readonly int ButtonCount = Enum.GetValues<ControllerButton>().Length;

        // Cuántas teclas mantienen cada botón (un perfil puede asignar 2 teclas al mismo botón).
        private readonly int[] _heldCount = new int[ButtonCount];
        private AxisState _horizontal;
        private AxisState _vertical;

        public IVirtualController Controller { get; } = controller;

        /// <summary>Botones que el mando tiene pulsados ahora (lo último que se envió).</summary>
        public ControllerButtonSet Buttons { get; private set; }

        /// <summary>Aplica una tecla. Devuelve true si el mando cambió (y se envió).</summary>
        public bool Apply(in KeyEvent e)
        {
            if (!profile.TryGetButton(e.KeyCode, out var button)) return false;

            var pressed = e.IsKeyDown;
            switch (button)
            {
                case ControllerButton.DPadLeft: _horizontal.Update(AxisDirection.Negative, pressed); break;
                case ControllerButton.DPadRight: _horizontal.Update(AxisDirection.Positive, pressed); break;
                case ControllerButton.DPadDown: _vertical.Update(AxisDirection.Negative, pressed); break;
                case ControllerButton.DPadUp: _vertical.Update(AxisDirection.Positive, pressed); break;
                default:
                    ref var count = ref _heldCount[(int)button];
                    if (pressed) count++;
                    else if (count > 0) count--;
                    break;
            }

            return Commit(ComputeButtons());
        }

        public void ReleaseAll()
        {
            Array.Clear(_heldCount);
            _horizontal = default;
            _vertical = default;
            Commit(ControllerButtonSet.Empty);
        }

        private ControllerButtonSet ComputeButtons()
        {
            uint bits = 0;
            for (var i = 0; i < _heldCount.Length; i++)
            {
                if (_heldCount[i] > 0) bits |= 1u << i;
            }

            var (left, right) = _horizontal.Resolve(profile.HorizontalSocd);
            var (down, up) = _vertical.Resolve(profile.VerticalSocd);

            return new ControllerButtonSet(bits)
                .With(ControllerButton.DPadLeft, left)
                .With(ControllerButton.DPadRight, right)
                .With(ControllerButton.DPadDown, down)
                .With(ControllerButton.DPadUp, up);
        }

        /// <summary>Envía al mando solo los botones que cambiaron, en un único informe.</summary>
        private bool Commit(ControllerButtonSet desired)
        {
            if (desired == Buttons) return false;

            var changed = desired.Bits ^ Buttons.Bits;
            for (var i = 0; i < ButtonCount; i++)
            {
                if ((changed & (1u << i)) != 0)
                {
                    Controller.SetButton((ControllerButton)i, desired.Contains((ControllerButton)i));
                }
            }
            Controller.SubmitReport();
            Buttons = desired;
            return true;
        }
    }
}
