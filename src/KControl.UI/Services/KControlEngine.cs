using System.Diagnostics;
using System.Threading.Channels;
using KControl.Core.Input;
using KControl.Core.Mapping;
using KControl.Core.Output;
using KControl.Core.Profiles;
using KControl.Input.Interception;
using KControl.Output.ViGEm;

namespace KControl.UI.Services;

public enum EngineEventKind
{
    KeyboardIdentified,
    ControllerUpdated,
    Panic,
    GameModeToggled,
    KeyCaptured,
}

/// <summary>Lo que el hilo de input le cuenta a la UI. Struct: no crea basura por tecla.</summary>
public readonly record struct EngineEvent(
    EngineEventKind Kind, int DeviceId, ushort KeyCode, ControllerButtonSet Buttons, long LatencyTicks);

/// <summary>
/// El "motor" de la app: une Interception (entrada), ViGEm (mandos) y el <see cref="InputRouter"/>.
/// </summary>
/// <remarks>
/// <para>
/// La UI nunca toca el hilo de input directamente: este le manda <see cref="EngineEvent"/> por un
/// <see cref="Channel{T}"/> y la UI lo VACÍA con un temporizador (<see cref="Events"/>, <c>TryRead</c>).
/// Importante: la UI no debe hacer <c>await ReadAsync</c>. Con un lector esperando, cada <c>TryWrite</c>
/// "despertaría" al hilo de la UI DESDE el hilo de input (Dispatcher.BeginInvoke: crea objetos y hace un
/// PostMessage) antes de devolver la decisión de la tecla. Sin lector esperando, escribir solo encola.
/// </para>
/// <para>
/// El canal tiene un límite (<see cref="EventCapacity"/>): si la UI se atasca, se descartan los eventos más
/// viejos en vez de crecer sin fin. La actividad de cada teclado (el puntito verde) ni siquiera pasa por el
/// canal: es una marca de tiempo por teclado (<see cref="GetLastKeyTimestamp"/>).
/// </para>
/// <para>
/// Los métodos públicos (asignar jugadores, etc.) se llaman desde el hilo de la UI.
/// </para>
/// </remarks>
public sealed class KControlEngine : IDisposable
{
    public const int MaxPlayers = IVirtualControllerHost.MaxControllers;

    private readonly InterceptionInputSource _source;
    private readonly ViGEmControllerHost _host;
    private readonly InputRouter _router = new();
    private readonly IVirtualController[] _pads = new IVirtualController[MaxPlayers];
    private readonly bool[] _padConnected = new bool[MaxPlayers];
    private readonly int?[] _playerDevice = new int?[MaxPlayers];

    // Lo necesario para reconectar a un jugador cuyo teclado se desenchufó:
    private readonly string?[] _playerHardwareId = new string?[MaxPlayers];
    private readonly Profile?[] _playerProfile = new Profile?[MaxPlayers];
    private IReadOnlyList<KeyboardDevice> _lastDevices = [];

    /// <summary>Eventos que caben en el canal antes de descartar los más viejos.</summary>
    public const int EventCapacity = 1024;

    private readonly Channel<EngineEvent> _events = CreateEventChannel();

    // Última tecla pulsada por teclado (ticks de Stopwatch). La escribe el hilo de input, la lee la UI.
    private readonly long[] _lastKeyTimestamp = new long[InterceptionDeviceSlots];

    /// <summary>Interception numera los teclados 1–10; dejamos margen (el router admite hasta 32).</summary>
    private const int InterceptionDeviceSlots = 33;

    private static Channel<EngineEvent> CreateEventChannel() =>
        Channel.CreateBounded<EngineEvent>(new BoundedChannelOptions(EventCapacity)
        {
            SingleReader = true,
            SingleWriter = true,
            FullMode = BoundedChannelFullMode.DropOldest,
        });

    private KControlEngine(InterceptionInputSource source, ViGEmControllerHost host)
    {
        _source = source;
        _host = host;
        for (var i = 0; i < MaxPlayers; i++) _pads[i] = host.CreateXbox360Controller();
    }

    /// <summary>Abre los drivers y empieza a capturar (sin bloquear nada hasta asignar jugadores).</summary>
    /// <exception cref="InterceptionNotAvailableException">Falta Interception.</exception>
    /// <exception cref="VirtualControllerNotAvailableException">Falta ViGEmBus.</exception>
    public static KControlEngine Start()
    {
        var source = new InterceptionInputSource();
        ViGEmControllerHost host;
        try
        {
            host = new ViGEmControllerHost();
        }
        catch
        {
            source.Dispose();
            throw;
        }

        var engine = new KControlEngine(source, host);
        engine.WarmUp();
        engine._lastDevices = source.GetKeyboards();
        source.Start(engine.OnKey);
        return engine;
    }

    /// <summary>
    /// Compila (JIT) el camino caliente ANTES de la primera tecla real. Ver <see cref="InputRouter.WarmUp"/>.
    /// </summary>
    private void WarmUp()
    {
        var watch = Stopwatch.StartNew();
        InputRouter.WarmUp();

        // El canal de eventos también: el código de Channel<EngineEvent> se compila al primer uso.
        var channel = CreateEventChannel();
        for (var i = 0; i < 100; i++)
        {
            channel.Writer.TryWrite(new EngineEvent(EngineEventKind.ControllerUpdated, 1, 0x11, default, Stopwatch.GetTimestamp()));
            channel.Reader.TryRead(out _);
        }

        // Y nuestro propio OnKey, con una tecla de un teclado inexistente (el router la ignora).
        System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(
            typeof(KControlEngine).GetMethod(nameof(OnKey), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.MethodHandle);

        Log.Info($"Calentamiento del camino caliente: {watch.Elapsed.TotalMilliseconds:F1} ms");
    }

    /// <summary>Eventos del hilo de input. Leer SOLO con <c>TryRead</c> (ver la nota de la clase).</summary>
    public ChannelReader<EngineEvent> Events => _events.Reader;

    /// <summary>Momento (ticks de Stopwatch) de la última tecla pulsada en ese teclado; 0 si ninguna.</summary>
    public long GetLastKeyTimestamp(int deviceId) =>
        deviceId > 0 && deviceId < _lastKeyTimestamp.Length ? Volatile.Read(ref _lastKeyTimestamp[deviceId]) : 0;

    public Exception? LastInputError => _source.LastHandlerError;

    /// <summary>Prioridad que consiguió el hilo de input (vacío hasta que arranca).</summary>
    public string InputThreadScheduling =>
        _source.SchedulingInfo.Length == 0 ? "" : $"{_source.SchedulingInfo}, contexto aparte para consultas={_source.HasSeparateQueryContext}";

    /// <summary>Errores del hilo de input hasta ahora (cada uno dejó pasar su tecla a Windows).</summary>
    public int InputErrorCount => _source.HandlerErrorCount;

    public bool GameModeEnabled
    {
        get => _router.Enabled;
        set => _router.Enabled = value;
    }

    public bool IdentifyNewKeyboards
    {
        set => _router.IdentifyNewKeyboards = value;
    }

    public bool CaptureNextKey
    {
        set => _router.CaptureNextKey = value;
    }

    public IReadOnlyList<KeyboardDevice> GetKeyboards() => _source.GetKeyboards();

    public int? GetPlayerDevice(int slot) => _playerDevice[slot];

    /// <summary>HardwareId del teclado del jugador (también mientras espera reconexión); null si no tiene.</summary>
    public string? GetPlayerHardwareId(int slot) => _playerHardwareId[slot];

    /// <summary>El jugador perdió su teclado (desenchufado) y espera a que vuelva. Su mando sigue conectado.</summary>
    public bool IsWaitingForReconnect(int slot) => _playerDevice[slot] is null && _playerHardwareId[slot] is not null;

    /// <summary>
    /// Revisa si se desenchufó o reenchufó algún teclado (llamar cada ~0,5 s desde la UI).
    /// </summary>
    /// <remarks>
    /// Al desconectarse el teclado de un jugador: se sueltan sus botones (si tenía una tecla pulsada,
    /// el "soltó" nunca va a llegar) pero su MANDO SIGUE CONECTADO, para que el juego no pierda al
    /// jugador a mitad de partida. Si vuelve el mismo teclado (sin ambigüedad), se reasigna solo.
    /// </remarks>
    public IReadOnlyList<PlayerDeviceChange> CheckDevices(out IReadOnlyList<KeyboardDevice> devices, out bool listChanged)
    {
        devices = _source.GetKeyboards();
        listChanged = !DeviceReconciler.SameDevices(devices, _lastDevices);

        var players = new PlayerDeviceBinding[MaxPlayers];
        for (var slot = 0; slot < MaxPlayers; slot++)
        {
            players[slot] = new PlayerDeviceBinding(slot, _playerDevice[slot], _playerHardwareId[slot]);
        }

        var changes = DeviceReconciler.Reconcile(players, _lastDevices, devices);

        // Teclados que desaparecieron (o cuyo número ahora es de OTRO teclado): sus teclas mantenidas
        // nunca recibirán el "soltó". Se olvidan, sean de un jugador o no (ver InputRouter.ForgetDevice).
        foreach (var gone in DeviceReconciler.RemovedDevices(_lastDevices, devices))
        {
            _router.ForgetDevice(gone);
        }
        _lastDevices = devices;

        foreach (var change in changes)
        {
            switch (change.Kind)
            {
                case PlayerDeviceChangeKind.Disconnected:
                    _router.ForgetDevice(change.DeviceId); // suelta los botones de su mando y olvida sus teclas
                    _playerDevice[change.Slot] = null;
                    Log.Info($"Jugador {change.Slot + 1}: teclado {change.DeviceId} desconectado.");
                    break;

                case PlayerDeviceChangeKind.Reconnected when _playerProfile[change.Slot] is { } profile:
                    _router.Assign(change.DeviceId, profile, _pads[change.Slot]);
                    _playerDevice[change.Slot] = change.DeviceId;
                    Log.Info($"Jugador {change.Slot + 1}: teclado reconectado como {change.DeviceId}.");
                    break;
            }
        }

        return changes;
    }

    /// <summary>Cambia el perfil de un jugador que está esperando reconexión (se usará al volver).</summary>
    public void SetPendingProfile(int slot, Profile profile)
    {
        var errors = ProfileValidator.Validate(profile);
        if (errors.Count > 0) throw new ProfileValidationException(profile.Name, errors);
        _playerProfile[slot] = profile;
    }

    /// <summary>
    /// Asigna un teclado y un perfil a un jugador (0–3). Si el teclado era de otro jugador, se le quita.
    /// Conecta el mando del jugador si aún no lo estaba (tarda unos milisegundos).
    /// </summary>
    /// <exception cref="ProfileValidationException">Perfil con errores.</exception>
    public void AssignPlayer(int slot, int deviceId, Profile profile)
    {
        // Validar ANTES de tocar nada: si el perfil es inválido, todo queda como estaba.
        var errors = ProfileValidator.Validate(profile);
        if (errors.Count > 0) throw new ProfileValidationException(profile.Name, errors);

        // Conectar el mando también ANTES de quitarle el teclado a nadie: si ViGEm falla (driver ocupado,
        // ya hay 4 mandos...), la excepción sale y los demás jugadores quedan intactos.
        if (!_padConnected[slot])
        {
            try
            {
                _pads[slot].Connect();
            }
            catch
            {
                // Un mando cuyo Connect falló puede quedar a medias: se cambia por uno nuevo para reintentar.
                _pads[slot].Dispose();
                _pads[slot] = _host.CreateXbox360Controller();
                throw;
            }
            _padConnected[slot] = true;
        }

        for (var other = 0; other < MaxPlayers; other++)
        {
            if (other != slot && _playerDevice[other] == deviceId) UnassignPlayer(other);
        }

        if (_playerDevice[slot] is { } previous && previous != deviceId)
        {
            _router.Unassign(previous);
        }

        _router.Assign(deviceId, profile, _pads[slot]);
        _playerDevice[slot] = deviceId;
        _playerProfile[slot] = profile;
        _playerHardwareId[slot] = FindHardwareId(deviceId);
    }

    private string? FindHardwareId(int deviceId)
    {
        foreach (var device in _source.GetKeyboards())
        {
            if (device.DeviceId == deviceId) return device.HardwareId;
        }
        return null;
    }

    /// <summary>Quita el teclado del jugador y desconecta su mando (el juego deja de verlo).</summary>
    public void UnassignPlayer(int slot)
    {
        if (_playerDevice[slot] is { } device) _router.Unassign(device);
        _playerDevice[slot] = null;
        _playerHardwareId[slot] = null; // ya no se espera reconexión
        _playerProfile[slot] = null;

        if (_padConnected[slot])
        {
            // Un mando desconectado no se reutiliza: creamos uno nuevo para la próxima vez.
            _pads[slot].Dispose();
            _pads[slot] = _host.CreateXbox360Controller();
            _padConnected[slot] = false;
        }
    }

    /// <summary>Libera un teclado identificado que al final no se usó.</summary>
    public void ReleaseDevice(int deviceId)
    {
        for (var slot = 0; slot < MaxPlayers; slot++)
        {
            if (_playerDevice[slot] == deviceId) return; // es de un jugador: no tocar
        }
        _router.Unassign(deviceId);
    }

    public void Dispose()
    {
        // Orden importante: primero parar la captura (deja de bloquear), luego quitar los mandos.
        _source.Stop();
        foreach (var pad in _pads) pad.Dispose();
        _host.Dispose();
        _source.Dispose();
        _events.Writer.TryComplete();
    }

    /// <summary>HILO DE INPUT. Nada lento aquí: decidir y encolar un struct.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
    private InputDecision OnKey(in KeyEvent e)
    {
        var decision = _router.Process(e, out var result);

        // Indicador de actividad: solo una escritura en un array (nada de canal por cada tecla).
        if (e.IsKeyDown && (uint)e.DeviceId < (uint)_lastKeyTimestamp.Length)
        {
            Volatile.Write(ref _lastKeyTimestamp[e.DeviceId], e.Timestamp);
        }

        if (result.Kind == RouteResultKind.None) return decision;

        var kind = result.Kind switch
        {
            RouteResultKind.KeyboardIdentified => EngineEventKind.KeyboardIdentified,
            RouteResultKind.ControllerUpdated => EngineEventKind.ControllerUpdated,
            RouteResultKind.Panic => EngineEventKind.Panic,
            RouteResultKind.GameModeToggled => EngineEventKind.GameModeToggled,
            _ => EngineEventKind.KeyCaptured,
        };

        var latency = kind == EngineEventKind.ControllerUpdated ? Stopwatch.GetTimestamp() - e.Timestamp : 0;
        _events.Writer.TryWrite(new EngineEvent(kind, e.DeviceId, e.KeyCode, result.Buttons, latency));
        return decision;
    }
}
