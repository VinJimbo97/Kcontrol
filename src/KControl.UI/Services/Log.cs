using System.IO;

namespace KControl.UI.Services;

/// <summary>
/// Registro mínimo de errores en kcontrol.log (ver <see cref="AppPaths.LogFile"/>). Nunca se usa en el hilo de input.
/// </summary>
public static class Log
{
    public static string FilePath => AppPaths.LogFile;

    private static readonly Lock Sync = new();

    /// <summary>Al pasar de este tamaño, kcontrol.log se renombra a kcontrol.old.log y se empieza uno nuevo.</summary>
    private const long MaxBytes = 1024 * 1024;

    public static void Error(string message, Exception? ex = null) => Write("ERROR", ex is null ? message : $"{message}: {ex}");

    public static void Info(string message) => Write("INFO", message);

    private static void Write(string level, string message)
    {
        try
        {
            lock (Sync)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                RotateIfTooBig();
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}{Environment.NewLine}");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Registrar nunca debe tumbar la app.
        }
    }

    /// <summary>Así el log nunca crece sin fin (la app puede pasar meses abierta en la bandeja).</summary>
    private static void RotateIfTooBig()
    {
        var info = new FileInfo(FilePath);
        if (!info.Exists || info.Length < MaxBytes) return;
        var old = Path.ChangeExtension(FilePath, ".old.log");
        File.Move(FilePath, old, overwrite: true);
    }
}
