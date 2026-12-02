using System.Runtime.CompilerServices;
using System.Diagnostics;
using KControl.Core.Input;

namespace KControl.Input.Interception;

/// <summary>
/// <see cref="IInputSource"/> basada en el driver Interception.
/// </summary>
/// <remarks>
/// <para>
/// Cómo funciona Interception: es un "filter driver" que se instala en la pila de drivers
/// de teclado de Windows, ENTRE el driver del hardware y el resto del sistema. Cuando
/// activamos un filtro, cada tecla de los teclados filtrados se desvía a nuestra app en vez
/// de seguir hacia Windows. Nosotros decidimos: reenviarla (<c>Send</c>) o tragárnosla.
/// Como el driver sabe de qué dispositivo viene cada tecla, podemos distinguir teclados,
/// cosa que con la API normal de Windows (hooks) es imposible.
/// </para>
/// <para>
/// Consecuencia peligrosa: mientras el filtro está activo, si nuestro hilo se cuelga o deja de
/// reenviar, ese teclado queda "muerto". Por eso: reenviar ante cualquier error, quitar el
/// filtro en <c>finally</c> y liberar el contexto en <see cref="Dispose"/>.
/// </para>
/// </remarks>
public sealed unsafe class InterceptionInputSource : IInputSource
{
    /// <summary>
    /// Cada cuánto el hilo de input se despierta aunque no haya teclas, para ver si debe parar.
    /// No afecta a la latencia: con una tecla pendiente, Wait vuelve al instante.
    /// </summary>
    private const uint WaitTimeoutMs = 100;

    private readonly InterceptionContextHandle _context;

    /// <summary>
    /// Segundo contexto, SOLO para consultar qué teclados hay (<see cref="GetKeyboards"/>, lo llama la UI cada
    /// 0,5 s). Cada contexto abre sus propios handles al driver. Los handles de Interception son síncronos, y
    /// Windows atiende de una en una las operaciones sobre un mismo handle síncrono: con un único contexto, la
    /// consulta de la UI y el Receive del hilo de input podrían esperar uno al otro. Si no se puede abrir, se
    /// usa el principal (igual que antes).
    /// </summary>
    private readonly InterceptionContextHandle _queryContext;
    private Thread? _thread;
    private volatile bool _running;
    private KeyEventHandler? _handler;
    private Exception? _lastHandlerError;
    private int _handlerErrorCount;

    /// <exception cref="InterceptionNotAvailableException">Falta la DLL o el driver.</exception>
    public InterceptionInputSource()
    {
        try
        {
            _context = InterceptionNative.CreateContext();
        }
        catch (DllNotFoundException ex)
        {
            throw new InterceptionNotAvailableException(
                "No se encontró interception.dll: tiene que estar en la misma carpeta que KControl.exe. " +
                "(Si compilas desde el código: ejecuta build\\get-drivers.ps1.)", ex);
        }

        if (_context.IsInvalid)
        {
            throw new InterceptionNotAvailableException(
                "El driver Interception no responde. ¿Está instalado y reiniciaste el PC después? (ver README.md).");
        }

        var query = InterceptionNative.CreateContext();
        if (query.IsInvalid)
        {
            query.Dispose();
            query = _context;
        }
        _queryContext = query;
    }

    /// <summary>
    /// Último error lanzado por el handler (si lo hubo). Cuando el handler falla,
    /// la tecla se deja pasar para no bloquear el teclado.
    /// </summary>
    public Exception? LastHandlerError => Volatile.Read(ref _lastHandlerError);

    /// <summary>Cuántas veces falló el handler desde que arrancó (para avisar a la UI).</summary>
    public int HandlerErrorCount => Volatile.Read(ref _handlerErrorCount);

    public bool IsRunning => _running;

    /// <summary>Qué consiguió el hilo de input al arrancar (para el log): prioridad TIME_CRITICAL y MMCSS.</summary>
    public string SchedulingInfo { get; private set; } = "";

    public IReadOnlyList<KeyboardDevice> GetKeyboards()
    {
        ObjectDisposedException.ThrowIf(_context.IsClosed, this);

        var result = new List<KeyboardDevice>();
        // stackalloc: buffer temporal en la pila (no en el heap), se libera solo al salir.
        Span<char> buffer = stackalloc char[512];

        for (var device = 1; device <= InterceptionNative.MaxKeyboard; device++)
        {
            uint bytes;
            fixed (char* ptr = buffer)
            {
                bytes = InterceptionNative.GetHardwareId(_queryContext, device, ptr, (uint)(buffer.Length * sizeof(char)));
            }

            if (bytes == 0) continue; // no hay teclado en este número

            // El resultado es una lista de cadenas separadas por '\0'. Nos quedamos con la primera,
            // que es la más específica (incluye VID/PID/REV/MI).
            var chars = buffer[..Math.Min((int)bytes / sizeof(char), buffer.Length)];
            var end = chars.IndexOf('\0');
            var hardwareId = (end >= 0 ? chars[..end] : chars).ToString();

            result.Add(new KeyboardDevice(device, hardwareId));
        }

        return result;
    }

    public void Start(KeyEventHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        ObjectDisposedException.ThrowIf(_context.IsClosed, this);
        if (_running) throw new InvalidOperationException("La captura ya está en marcha.");

        _handler = handler;
        _running = true;

        // Hilo propio (no del ThreadPool, no async): queremos que esté SIEMPRE listo,
        // sin competir con otras tareas, y con prioridad alta para que el planificador
        // de Windows lo despierte lo antes posible cuando llega una tecla.
        _thread = new Thread(InputLoop)
        {
            Name = "KControl input",
            IsBackground = true, // no impide que el proceso termine
            Priority = ThreadPriority.Highest,
        };
        _thread.Start();
    }

    public void Stop()
    {
        if (!_running) return;

        _running = false;
        // Como mucho tarda WaitTimeoutMs en ver la bandera y salir del bucle.
        _thread?.Join(TimeSpan.FromSeconds(2));
        _thread = null;
        _handler = null;
    }

    /// <summary>True si las consultas de dispositivos usan su propio contexto (lo normal).</summary>
    public bool HasSeparateQueryContext => !ReferenceEquals(_queryContext, _context);

    public void Dispose()
    {
        Stop();
        if (HasSeparateQueryContext) _queryContext.Dispose();
        _context.Dispose();
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void InputLoop()
    {
        var handler = _handler!;
        var stroke = default(InterceptionNative.Stroke);

        // Que Windows no ralentice este hilo aunque la app esté en segundo plano (ver PowerThrottling).
        Windows.PowerThrottling.DisableForCurrentThread();

        // Prioridad: solo ESTE hilo sube al máximo (ver ThreadScheduling), el resto de la app queda normal.
        var timeCritical = Windows.ThreadScheduling.SetCurrentThreadTimeCritical();
        var mmcss = Windows.ThreadScheduling.JoinGamesTask();
        SchedulingInfo = $"prioridad TIME_CRITICAL={timeCritical}, MMCSS Games={mmcss != 0}";

        // Los métodos P/Invoke también se compilan (JIT) en su primera llamada, que sería la primera tecla.
        // PrepareMethod fuerza esa compilación AHORA, sin llamarlos (no toca el driver).
        foreach (var name in (string[])[nameof(InterceptionNative.Receive), nameof(InterceptionNative.Send), nameof(InterceptionNative.WaitWithTimeout)])
        {
            RuntimeHelpers.PrepareMethod(typeof(InterceptionNative).GetMethod(name)!.MethodHandle);
        }

        try
        {
            // A partir de aquí TODAS las teclas de TODOS los teclados pasan por este bucle.
            InterceptionNative.SetFilter(_context, &InterceptionNative.IsKeyboardPredicate, InterceptionNative.FilterKeyAll);

            while (_running)
            {
                var device = InterceptionNative.WaitWithTimeout(_context, WaitTimeoutMs);
                if (device == 0) continue; // timeout: solo para revisar _running

                // `&stroke`: stroke es una variable local (vive en la pila), así que el GC no
                // la mueve y podemos pasar su dirección directamente a C sin "fijarla" (pin).
                if (InterceptionNative.Receive(_context, device, &stroke, 1) <= 0) continue;

                var keyEvent = new KeyEvent(device, stroke.Code, (KeyFlags)stroke.State, Stopwatch.GetTimestamp());

                var decision = InputDecision.Pass;
                try
                {
                    decision = handler(in keyEvent);
                }
                catch (Exception ex)
                {
                    // Nunca dejar morir el bucle por un fallo del handler: se pasa la tecla y se anota.
                    Volatile.Write(ref _lastHandlerError, ex);
                    Interlocked.Increment(ref _handlerErrorCount);
                }

                if (decision == InputDecision.Pass)
                {
                    InterceptionNative.Send(_context, device, &stroke, 1);
                }
            }
        }
        finally
        {
            // Pase lo que pase, dejamos de interceptar: las teclas vuelven a ir directo a Windows.
            // (Si el contexto ya se destruyó, el driver ya no filtra nada: no hay que hacer más.)
            try
            {
                InterceptionNative.SetFilter(_context, &InterceptionNative.IsKeyboardPredicate, InterceptionNative.FilterKeyNone);
            }
            catch (ObjectDisposedException)
            {
            }
            Windows.ThreadScheduling.LeaveTask(mmcss);
            _running = false;
        }
    }
}
