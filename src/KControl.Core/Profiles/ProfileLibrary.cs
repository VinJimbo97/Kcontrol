namespace KControl.Core.Profiles;

/// <summary>Resultado de cargar un archivo de perfil: el perfil si es válido, o sus errores.</summary>
public sealed record ProfileLoadResult(string Path, Profile? Profile, IReadOnlyList<string> Errors)
{
    public bool IsValid => Profile is not null && Errors.Count == 0;
}

/// <summary>Carpeta de perfiles: un archivo .json por perfil.</summary>
public static class ProfileLibrary
{
    /// <summary>%APPDATA%\KControl\profiles — la carpeta estándar de Windows para datos de usuario de una app.</summary>
    public static string DefaultDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KControl", "profiles");

    /// <summary>Carga todos los .json de la carpeta, ordenados por nombre de archivo.</summary>
    public static IReadOnlyList<ProfileLoadResult> LoadAll(string directory)
    {
        if (!Directory.Exists(directory)) return [];

        var files = Directory.GetFiles(directory, "*.json");
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);

        var results = new List<ProfileLoadResult>(files.Length);
        foreach (var file in files)
        {
            results.Add(LoadOne(file));
        }
        return results;
    }

    /// <summary>Si la carpeta no tiene perfiles, crea el de ejemplo. Devuelve true si creó algo.</summary>
    public static bool EnsureDefaults(string directory)
    {
        if (Directory.Exists(directory) && Directory.GetFiles(directory, "*.json").Length > 0) return false;

        ProfileSerializer.Save(DefaultProfiles.FightingWasd(), Path.Combine(directory, "fighting-wasd.json"));
        return true;
    }

    private static ProfileLoadResult LoadOne(string file)
    {
        try
        {
            var profile = ProfileSerializer.Load(file);
            return new ProfileLoadResult(file, profile, ProfileValidator.Validate(profile));
        }
        catch (Exception ex) when (ex is ProfileFormatException or IOException or UnauthorizedAccessException)
        {
            return new ProfileLoadResult(file, null, [ex.Message]);
        }
    }
}
