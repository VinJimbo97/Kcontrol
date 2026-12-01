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

    /// <summary>
    /// Guarda un perfil. Si <paramref name="existingPath"/> es null crea un archivo nuevo con un nombre
    /// derivado del nombre del perfil (sin repetir uno existente). Devuelve la ruta usada.
    /// </summary>
    public static string Save(Profile profile, string directory, string? existingPath = null)
    {
        var path = existingPath ?? UniquePath(directory, ToFileName(profile.Name));
        ProfileSerializer.Save(profile, path);
        return path;
    }

    public static void Delete(string path)
    {
        if (File.Exists(path)) File.Delete(path);
    }

    /// <summary>"Guilty Gear – Jugador 1" → "guilty-gear-jugador-1.json" (sin tildes ni caracteres raros).</summary>
    public static string ToFileName(string? profileName)
    {
        var normalized = (profileName ?? "").Normalize(System.Text.NormalizationForm.FormD);
        var builder = new System.Text.StringBuilder();
        var lastWasDash = true; // evita guion al principio

        foreach (var c in normalized)
        {
            // FormD separa "á" en "a" + tilde; las tildes son NonSpacingMark y se descartan.
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;

            if (char.IsAsciiLetterOrDigit(c))
            {
                builder.Append(char.ToLowerInvariant(c));
                lastWasDash = false;
            }
            else if (!lastWasDash)
            {
                builder.Append('-');
                lastWasDash = true;
            }
        }

        var slug = builder.ToString().TrimEnd('-');
        return (slug.Length == 0 ? "perfil" : slug) + ".json";
    }

    private static string UniquePath(string directory, string fileName)
    {
        var path = Path.Combine(directory, fileName);
        var stem = Path.GetFileNameWithoutExtension(fileName);
        for (var i = 2; File.Exists(path); i++)
        {
            path = Path.Combine(directory, $"{stem}-{i}.json");
        }
        return path;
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
