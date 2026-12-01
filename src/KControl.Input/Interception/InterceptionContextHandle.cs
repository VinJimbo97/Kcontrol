using Microsoft.Win32.SafeHandles;

namespace KControl.Input.Interception;

/// <summary>
/// Envuelve el puntero InterceptionContext en un <see cref="System.Runtime.InteropServices.SafeHandle"/>.
/// </summary>
/// <remarks>
/// Un SafeHandle es la forma estándar en .NET de poseer un recurso nativo:
/// garantiza que <see cref="ReleaseHandle"/> se ejecute una sola vez, ya sea por Dispose()
/// o, si alguien lo olvida, por el finalizador cuando el GC recoja el objeto.
/// Además impide que se libere el contexto mientras una llamada nativa lo está usando
/// (el marshalling hace AddRef/Release alrededor de cada llamada).
///
/// Importante para la seguridad del usuario: aunque el proceso muera de golpe (crash,
/// "Finalizar tarea"), Windows cierra todos sus handles al driver, y el driver deja de
/// filtrar. Es decir: los teclados nunca se quedan bloqueados por un proceso muerto.
/// </remarks>
internal sealed class InterceptionContextHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    // El marshaller de LibraryImport necesita un constructor público sin parámetros.
    public InterceptionContextHandle() : base(ownsHandle: true)
    {
    }

    protected override bool ReleaseHandle()
    {
        InterceptionNative.DestroyContext(handle);
        return true;
    }
}
