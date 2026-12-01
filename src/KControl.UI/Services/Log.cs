using System.IO;

namespace KControl.UI.Services;

/// <summary>
/// Registro mínimo de errores en kcontrol.log (ver <see cref="AppPaths.LogFile"/>). Nunca se usa en el hilo de input.
/// </summary>
public static class Log
{
    public static string FilePath => AppPaths.LogFile;

    private static readonly Lock Sync = new();

    public static void Error(string message, Exception? ex = null) => Write("ERROR", ex is null ? message : $"{message}: {ex}");

    public static void Info(string message) => Write("INFO", message);

    private static void Write(string level, string message)
    {
        try
        {
            lock (Sync)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}{Environment.NewLine}");
            }
        }
        catch (IOException)
        {
            // Registrar nunca debe tumbar la app.
        }
    }
}
