using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace KControl.Input.Interception;

/*
 * Puente P/Invoke a interception.dll (la librería en C que viene con el driver).
 *
 * ¿Qué es P/Invoke? (Platform Invoke)
 *   C# corre en el runtime de .NET (código "administrado": el GC mueve objetos en memoria,
 *   comprueba tipos, etc.). interception.dll es código nativo en C. P/Invoke es el mecanismo
 *   para llamar a funciones de una DLL nativa desde C#: declaramos la firma de la función en C#
 *   y el runtime se encarga de cargar la DLL, buscar la función por nombre y traducir
 *   ("marshalling") los argumentos entre los dos mundos.
 *
 * ¿Por qué [LibraryImport] y no el clásico [DllImport]?
 *   [LibraryImport] genera el código de marshalling en tiempo de COMPILACIÓN (source generator)
 *   en vez de en tiempo de ejecución. Es más rápido y se puede leer el código generado.
 *   Por eso los métodos son "static partial": el compilador escribe la otra mitad.
 *
 * Correspondencia de tipos C → C#:
 *   InterceptionContext (void*)   → nint (entero del tamaño de un puntero: 64 bits en x64)
 *   InterceptionDevice (int)      → int
 *   InterceptionFilter (ushort)   → ushort
 *   unsigned long (en Windows!)   → uint  (en Windows "long" es de 32 bits, a diferencia de Linux)
 *   InterceptionStroke*           → Stroke*  (puntero a nuestro struct con el mismo layout)
 *
 * Convención de llamada: la DLL usa cdecl (cómo se pasan los argumentos por la pila/registros).
 * En x64 en realidad solo existe una convención, pero lo declaramos explícito por claridad.
 *
 * Referencia: https://github.com/oblitum/Interception/blob/master/library/interception.h
 */
internal static unsafe partial class InterceptionNative
{
    private const string Dll = "interception.dll";

    /// <summary>Interception numera los dispositivos 1–10 (teclados) y 11–20 (ratones).</summary>
    public const int MaxKeyboard = 10;

    public const ushort FilterKeyNone = 0x0000;
    public const ushort FilterKeyAll = 0xFFFF;

    /// <summary>
    /// Copia en C# de InterceptionStroke. En C es un buffer de bytes del tamaño del struct
    /// más grande (el de ratón, 20 bytes). Para teclados solo se usan los primeros 8:
    ///   unsigned short code; unsigned short state; unsigned int information;
    /// Ponemos Size = 20 para que, si algún día llegara un stroke de ratón, el driver
    /// no escriba fuera de nuestro struct (corrupción de memoria).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Size = 20)]
    public struct Stroke
    {
        public ushort Code;        // scan code
        public ushort State;       // KeyFlags: Up / E0 / E1
        public uint Information;   // datos extra del driver; hay que reenviarlos tal cual
    }

    [LibraryImport(Dll, EntryPoint = "interception_create_context")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial InterceptionContextHandle CreateContext();

    [LibraryImport(Dll, EntryPoint = "interception_destroy_context")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void DestroyContext(nint context);

    /// <summary>
    /// Le dice al driver qué capturar. Para cada dispositivo (1–20) el driver llama a
    /// <paramref name="predicate"/>; si devuelve != 0, aplica <paramref name="filter"/> a ese dispositivo.
    /// </summary>
    [LibraryImport(Dll, EntryPoint = "interception_set_filter")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void SetFilter(
        InterceptionContextHandle context,
        delegate* unmanaged[Cdecl]<int, int> predicate,
        ushort filter);

    /// <summary>
    /// Bloquea el hilo hasta que algún dispositivo filtrado tenga un stroke, o hasta el timeout.
    /// Devuelve el número de dispositivo, o 0 si venció el timeout.
    /// </summary>
    [LibraryImport(Dll, EntryPoint = "interception_wait_with_timeout")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int WaitWithTimeout(InterceptionContextHandle context, uint milliseconds);

    /// <summary>Saca strokes de la cola del dispositivo. Devuelve cuántos leyó.</summary>
    [LibraryImport(Dll, EntryPoint = "interception_receive")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int Receive(InterceptionContextHandle context, int device, Stroke* stroke, uint strokeCount);

    /// <summary>
    /// Reinyecta strokes en la pila de input de Windows. Si capturamos una tecla y NO la
    /// reenviamos con esto, Windows nunca la ve: así es como se "bloquea".
    /// </summary>
    [LibraryImport(Dll, EntryPoint = "interception_send")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int Send(InterceptionContextHandle context, int device, Stroke* stroke, uint strokeCount);

    /// <summary>
    /// Escribe el Hardware ID del dispositivo (UTF-16, varias cadenas separadas por '\0').
    /// Devuelve los BYTES escritos; 0 si no hay dispositivo en ese número.
    /// </summary>
    [LibraryImport(Dll, EntryPoint = "interception_get_hardware_id")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial uint GetHardwareId(InterceptionContextHandle context, int device, void* buffer, uint bufferSizeInBytes);

    public static bool IsKeyboard(int device) => device is >= 1 and <= MaxKeyboard;

    /// <summary>
    /// Predicado que el driver llama desde código nativo. [UnmanagedCallersOnly] convierte
    /// este método estático en una función C "de verdad", de la que podemos pasar un puntero
    /// (<c>&amp;IsKeyboardPredicate</c>). Al ser estático no lo puede mover ni borrar el GC,
    /// así que el puntero siempre es válido (con un delegate normal habría que mantenerlo vivo a mano).
    /// </summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    public static int IsKeyboardPredicate(int device) => IsKeyboard(device) ? 1 : 0;
}
