using System.IO;
using System.Reflection;

namespace KControl.UI.Services;

/// <summary>
/// Dónde guarda la app sus datos, y si es la versión portable.
/// </summary>
/// <remarks>
/// <para>
/// Versión instalada: datos en %APPDATA%\KControl (lo normal en Windows: cada usuario tiene los suyos
/// y Program Files no se puede escribir sin permisos de administrador).
/// </para>
/// <para>
/// Versión portable: si junto a KControl.exe existe el archivo <c>KControl.portable</c>, los datos van a
/// la carpeta <c>Data</c> junto al .exe. Así los perfiles viajan con el pendrive.
/// </para>
/// </remarks>
public static class AppPaths
{
    /// <summary>Carpeta del .exe. En un .exe "single-file", AppContext.BaseDirectory es su carpeta real.</summary>
    public static string AppDirectory { get; } = AppContext.BaseDirectory;

    public static bool IsPortable { get; } = File.Exists(Path.Combine(AppDirectory, "KControl.portable"));

    public static string DataDirectory { get; } = IsPortable
        ? Path.Combine(AppDirectory, "Data")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KControl");

    public static string ProfilesDirectory => Path.Combine(DataDirectory, "profiles");

    /// <summary>Jugadores de la última sesión (teclado por HardwareId + archivo de perfil).</summary>
    public static string PlayersFile => Path.Combine(DataDirectory, "players.json");

    public static string LogFile => Path.Combine(DataDirectory, "kcontrol.log");

    /// <summary>Instaladores de drivers incluidos en el paquete (instalador y portable).</summary>
    public static string DriversDirectory => Path.Combine(AppDirectory, "Drivers");

    /// <summary>"1.0.0" (de la propiedad Version del proyecto).</summary>
    public static string Version { get; } =
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? "dev";
}
