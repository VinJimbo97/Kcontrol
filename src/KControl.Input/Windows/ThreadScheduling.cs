using System.Runtime.InteropServices;

namespace KControl.Input.Windows;

/// <summary>
/// Prioridad del hilo de input: sube SOLO ese hilo, en vez de todo el proceso.
/// </summary>
/// <remarks>
/// <para>
/// Cómo prioriza Windows: cada hilo tiene una prioridad 0–31 = "clase del proceso" + "ajuste del hilo".
/// Con el proceso en <c>High</c> (13) y el hilo en <c>Highest</c> (+2) daba 15. Pero así TODO el proceso sube:
/// también el hilo de la UI de WPF, que redibuja la ventana, y los hilos del GC, que compiten con el juego.
/// <c>THREAD_PRIORITY_TIME_CRITICAL</c> pone al hilo en 15 sea cual sea la clase del proceso (salvo tiempo
/// real): el hilo de input queda igual de alto y el resto de KControl en prioridad normal.
/// </para>
/// <para>
/// MMCSS ("Multimedia Class Scheduler Service") es el servicio de Windows que usan el audio y los juegos para
/// que un hilo corto y periódico no sufra retrasos aunque el PC esté ocupado. Registrar el hilo en la tarea
/// "Games" le da ese trato. Si el servicio no está o falla, se sigue sin él.
/// </para>
/// </remarks>
public static partial class ThreadScheduling
{
    private const int ThreadPriorityTimeCritical = 15;

    /// <summary>Pone el hilo actual en TIME_CRITICAL. Devuelve false si Windows lo rechazó.</summary>
    public static bool SetCurrentThreadTimeCritical() => SetThreadPriority(GetCurrentThread(), ThreadPriorityTimeCritical);

    /// <summary>Registra el hilo actual en la tarea MMCSS "Games". Devuelve el handle (0 si falló).</summary>
    public static nint JoinGamesTask()
    {
        uint taskIndex = 0;
        try
        {
            return AvSetMmThreadCharacteristics("Games", ref taskIndex);
        }
        catch (DllNotFoundException)
        {
            return 0; // Windows sin avrt.dll (p. ej. algunas ediciones N/Server): seguimos sin MMCSS
        }
        catch (EntryPointNotFoundException)
        {
            return 0;
        }
    }

    /// <summary>Saca el hilo de MMCSS (llamar desde el MISMO hilo, en el finally).</summary>
    public static void LeaveTask(nint handle)
    {
        if (handle != 0) AvRevertMmThreadCharacteristics(handle);
    }

    [LibraryImport("kernel32.dll")]
    private static partial nint GetCurrentThread();

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetThreadPriority(nint thread, int priority);

    [LibraryImport("avrt.dll", EntryPoint = "AvSetMmThreadCharacteristicsW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint AvSetMmThreadCharacteristics(string taskName, ref uint taskIndex);

    [LibraryImport("avrt.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AvRevertMmThreadCharacteristics(nint handle);
}
