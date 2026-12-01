using System.IO;
using KControl.Core.Profiles;

namespace KControl.UI.ViewModels;

/// <summary>Un archivo de perfil de la carpeta (válido o con errores). Inmutable: al recargar se crean nuevos.</summary>
public sealed class ProfileItemViewModel(ProfileLoadResult result)
{
    public string FilePath { get; } = result.Path;

    public string FileName => Path.GetFileName(FilePath);

    /// <summary>El perfil leído (puede tener errores de validación) o null si el JSON no se pudo leer.</summary>
    public Profile? Profile { get; } = result.Profile;

    public IReadOnlyList<string> Errors { get; } = result.Errors;

    public bool IsValid { get; } = result.IsValid;

    public string Name => string.IsNullOrWhiteSpace(Profile?.Name) ? FileName : Profile!.Name;

    public string Summary => IsValid
        ? $"{Profile!.Bindings.Count} teclas · {FileName}"
        : $"⚠ {Errors.Count} error(es) · {FileName}";

    public string ErrorsText => string.Join(Environment.NewLine, Errors.Select(e => "• " + e));
}
