using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace KControl.UI.Services;

/// <summary>
/// Comprueba si los drivers están instalados y lanza sus instaladores (incluidos en Drivers\).
/// </summary>
/// <remarks>
/// <para>
/// Un driver instalado se registra como "servicio" en
/// <c>HKLM\SYSTEM\CurrentControlSet\Services\&lt;nombre&gt;</c>. Interception crea el servicio "keyboard"
/// (y "mouse"); ViGEmBus crea "ViGEmBus". Mirar el registro nos dice si están INSTALADOS, aunque
/// Interception, además, necesita reiniciar el PC para estar ACTIVO.
/// </para>
/// <para>
/// Instalar un driver requiere permisos de administrador: lanzamos el instalador con el verbo "runas",
/// que muestra el aviso de UAC ("¿Quieres permitir que esta aplicación haga cambios?").
/// </para>
/// </remarks>
public static class Drivers
{
    public static bool IsInterceptionInstalled => ServiceExists("keyboard");

    public static bool IsViGEmInstalled => ServiceExists("ViGEmBus");

    public static string InterceptionInstaller => Path.Combine(AppPaths.DriversDirectory, "Interception", "install-interception.exe");

    public static string? ViGEmInstaller =>
        Directory.Exists(Path.Combine(AppPaths.DriversDirectory, "ViGEmBus"))
            ? Directory.GetFiles(Path.Combine(AppPaths.DriversDirectory, "ViGEmBus"), "ViGEmBus_*.exe").FirstOrDefault()
            : null;

    /// <summary>Ejecuta "install-interception.exe /install" como administrador y espera. True si terminó bien.</summary>
    public static Task<bool> InstallInterceptionAsync() => RunElevatedAsync(InterceptionInstaller, "/install", hidden: true);

    /// <summary>Abre el instalador de ViGEmBus (con su propio asistente) como administrador y espera.</summary>
    public static Task<bool> InstallViGEmAsync() =>
        ViGEmInstaller is { } path ? RunElevatedAsync(path, "", hidden: false) : Task.FromResult(false);

    /// <summary>Abre otra copia de KControl y cierra esta (para volver a intentar iniciar los drivers).</summary>
    public static void RestartApp()
    {
        var exe = Environment.ProcessPath;
        if (exe is null) return;
        // La nueva copia espera un momento a que esta suelte el mutex de instancia única.
        Process.Start(new ProcessStartInfo(exe, "--wait-for-previous") { UseShellExecute = true });
    }

    private static bool ServiceExists(string name)
    {
        using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{name}");
        return key is not null;
    }

    private static async Task<bool> RunElevatedAsync(string file, string arguments, bool hidden)
    {
        if (!File.Exists(file))
        {
            Log.Error($"No se encuentra el instalador: {file}");
            return false;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo(file, arguments)
            {
                UseShellExecute = true,      // necesario para "runas"
                Verb = "runas",              // pedir permisos de administrador (UAC)
                WindowStyle = hidden ? ProcessWindowStyle.Hidden : ProcessWindowStyle.Normal,
            });
            if (process is null) return false;
            await process.WaitForExitAsync();
            Log.Info($"{Path.GetFileName(file)} {arguments} terminó con código {process.ExitCode}");
            return process.ExitCode == 0;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) // ERROR_CANCELLED: el usuario dijo "No" en UAC
        {
            Log.Info($"Instalación cancelada por el usuario: {Path.GetFileName(file)}");
            return false;
        }
    }
}
