using System.Runtime.InteropServices;

namespace KControl.Input.Windows;

/// <summary>
/// Pide a Windows que NO ralentice este proceso / hilo para ahorrar energía.
/// </summary>
/// <remarks>
/// <para>
/// Desde Windows 10/11 existe el "power throttling" (EcoQoS): si un proceso no tiene una ventana en
/// primer plano —por ejemplo KControl minimizado en la bandeja mientras juegas— Windows puede
/// ejecutarlo en núcleos de eficiencia o a menor frecuencia. Ahorra batería, pero añade latencia
/// justo cuando más importa. Con estas llamadas declaramos "soy sensible a la latencia".
/// </para>
/// <para>
/// Si el Windows es antiguo y no conoce estas funciones, simplemente devuelven false: no pasa nada.
/// </para>
/// </remarks>
public static partial class PowerThrottling
{
    private const int ProcessPowerThrottling = 4;   // PROCESS_INFORMATION_CLASS
    private const int ThreadPowerThrottling = 3;    // THREAD_INFORMATION_CLASS
    private const uint CurrentVersion = 1;          // *_POWER_THROTTLING_CURRENT_VERSION
    private const uint ExecutionSpeed = 0x1;        // *_POWER_THROTTLING_EXECUTION_SPEED

    /// <summary>Mismo layout que PROCESS_POWER_THROTTLING_STATE / THREAD_POWER_THROTTLING_STATE.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct PowerThrottlingState
    {
        public uint Version;
        public uint ControlMask; // qué políticas controlamos nosotros
        public uint StateMask;   // 0 en ExecutionSpeed = "nunca me ralentices"
    }

    /// <summary>Todo el proceso. Llamar al arrancar la app.</summary>
    public static bool DisableForCurrentProcess()
    {
        var state = new PowerThrottlingState { Version = CurrentVersion, ControlMask = ExecutionSpeed, StateMask = 0 };
        return SetProcessInformation(GetCurrentProcess(), ProcessPowerThrottling, ref state, (uint)Marshal.SizeOf<PowerThrottlingState>());
    }

    /// <summary>Solo el hilo que llama (el hilo de input).</summary>
    public static bool DisableForCurrentThread()
    {
        var state = new PowerThrottlingState { Version = CurrentVersion, ControlMask = ExecutionSpeed, StateMask = 0 };
        return SetThreadInformation(GetCurrentThread(), ThreadPowerThrottling, ref state, (uint)Marshal.SizeOf<PowerThrottlingState>());
    }

    // GetCurrentProcess/GetCurrentThread devuelven "pseudo-handles" (-1 / -2): no hay que cerrarlos.
    [LibraryImport("kernel32.dll")]
    private static partial nint GetCurrentProcess();

    [LibraryImport("kernel32.dll")]
    private static partial nint GetCurrentThread();

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetProcessInformation(nint process, int informationClass, ref PowerThrottlingState information, uint size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetThreadInformation(nint thread, int informationClass, ref PowerThrottlingState information, uint size);
}
